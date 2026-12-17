using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

partial class App {
    internal void FakeClient(){
        client=Path.Combine(Path.GetDirectoryName(db.DownloadPath),"qbittorrent.exe");
        if(!File.Exists(client))File.WriteAllBytes(client,new byte[0]);
        launchWeekly=delegate{throw new IOException("fixture launch rejected");};
    }
    internal bool AlreadyQueuedForTest(Hit hit){return WasHandedOff(hit.Magnet);}
}
partial class Tests {
    static Transfer[] SimulateQueue(string hash){
        var server=new TcpListener(IPAddress.Loopback,0);
        server.Start();
        try{
            int port=((IPEndPoint)server.LocalEndpoint).Port;
            var serving=Task.Run(()=>{
                using(var client=server.AcceptTcpClient())
                using(var stream=client.GetStream())
                using(var reader=new StreamReader(stream,Encoding.ASCII)){
                    stream.ReadTimeout=4000;
                    if(!reader.ReadLine().StartsWith("GET /api/v2/torrents/info "))throw new Exception("Unexpected request");
                    string line;do{line=reader.ReadLine();}while(!String.IsNullOrEmpty(line));
                    string json="[{\"hash\":\""+hash+"\",\"name\":\"unrelated display name\",\"state\":\"downloading\",\"progress\":0.3}]";
                    var data=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nConnection: close\r\nContent-Length: "+json.Length+"\r\n\r\n"+json);
                    stream.Write(data,0,data.Length);
                }
            });
            var rows=new QB(port).List();serving.GetAwaiter().GetResult();return rows.ToArray();
        }finally{server.Stop();}
    }
    static void HandoffTests(){
        var sample=new Entry{Title="星河 | Star",Number="3"};
        var app=Isolated();
        var path=Path.Combine(Path.GetDirectoryName(app.db.DownloadPath),"Data","library.xml");
        var three=WebSample(sample,"03");var six=WebSample(sample,"06");
        var initial=Weekly.Create(sample,three,new[]{three},DateTime.UtcNow.AddDays(-1));
        app.SaveWeekly(sample,initial,false);
        initial.Paused=true;initial.Done.Add(4);
        var later=Weekly.Create(sample,six,new[]{six},DateTime.UtcNow.AddHours(-1));
        app.SaveWeekly(sample,later,false);
        var item=app.db.Items.Single();
        var next=WebSample(item,"07");next.Torrent=null;
        var batch=new Batch{Successful=1};
        batch.Hits.AddRange(new[]{three,WebSample(sample,"05"),six,next});
        Assert(item.Weekly==later && later.Start==6 && later.Since>initial.Since && later.Done.Contains(4) &&
            later.Updates(item,batch.Hits,DateTime.UtcNow).Single().No==7,"same version re-subscription uses the approved new baseline and timestamp");
        app.FakeClient();
        var manual=new Delivery{Hash=new string('9',40),Series="Star",Season=3,Episode=7,Directory=app.db.DownloadPath};
        app.RecordJob(manual);
        Assert(app.RunWeekly(item,batch,false).Result==0 && later.State.Contains("已有下载任务") && !later.Done.Contains(7) &&
            later.Pending.Count==0,"a different manual release in progress blocks a duplicate weekly download for the same episode");
        app.db.Deliveries.Remove(manual);
        Assert(app.RunWeekly(item,batch,false).Result==0 && later.Pending.Count==0 && !later.Done.Contains(7) &&
            Library.Read(path).Items.Single().Weekly.Pending.Count==0 && later.State.Contains("可重试"),"known launch failure releases the on-disk reservation");
        int launches=0;bool durable=false;
        app.launchWeekly=delegate{
            launches++;
            durable=Library.Read(path).Items.Single().Weekly.Pending.Single().No==7;
        };
        Assert(app.RunWeekly(item,batch,false).Result==1 && launches==1 && durable && !later.Done.Contains(7) &&
            later.Pending.Count==1 && app.UI<Button>("ResolveFollow").Visibility==Visibility.Visible,"durable pending record precedes a real handoff");
        var replacement=WebSample(sample,"05","新组");
        bool rejected=false;
        try{app.SaveWeekly(sample,Weekly.Create(sample,replacement,new[]{replacement},DateTime.UtcNow),false,true);}
        catch(InvalidOperationException){rejected=true;}
        Assert(rejected && item==app.db.Items.Single() && item.Weekly==later && later.Pending.Single().No==7,
            "a delayed change of team cannot discard an outstanding acknowledgement");
        var reopened=new App(path);reopened.FakeClient();reopened.launchWeekly=delegate{launches++;};
        item=reopened.db.Items.Single();later=item.Weekly;
        Assert(reopened.RunWeekly(item,batch,false).Result==0 && launches==1 && later.Pending.Single().No==7 &&
            reopened.ReconcileWeekly(new[]{new Transfer{Title=next.Title,Hash=new string('d',40)}})==0,"restart and title collisions cannot confirm or repeat a pending task");
        var queue=SimulateQueue(Hit.Digest(next.Magnet).ToUpperInvariant());
        Assert(reopened.ReconcileWeekly(queue)==1 && later.Done.Contains(7) && later.Pending.Count==0 &&
            Library.Read(path).Items.Single().Weekly.Done.Contains(7) && reopened.ReconcileWeekly(queue)==0,"loopback qBittorrent response acknowledges the exact hash once");
        var eight=WebSample(item,"08");eight.Torrent=null;eight.Magnet=Hit.Link(new string('b',40));batch.Hits.Add(eight);
        reopened.RunWeekly(item,batch,false).Wait();
        reopened.ResolveOne(item,later.Pending.Single(),false);
        Assert(reopened.RunWeekly(item,batch,false).Result==1 && launches==3 && later.Pending.Single().No==8,"rejected handoff can be retried on next check");
        reopened.ResolveOne(item,later.Pending.Single(),true);
        Assert(reopened.RunWeekly(item,batch,false).Result==0 && later.Done.Contains(8) && launches==3,"manual confirmation is durable and prevents requeue");
        var other=WebSample(item,"06","另组");
        reopened.SaveWeekly(sample,Weekly.Create(sample,other,new[]{other},DateTime.UtcNow),false);
        Assert(reopened.db.Items.Single().Weekly.Done.Count==0 && reopened.db.Items.Single().Weekly.Pending.Count==0,
            "new group does not inherit an unrelated ledger");
        var pinned=reopened.db.Items.Single();
        var queued=WebSample(sample,"07","另组");queued.Magnet=Hit.Link(new string('e',40));queued.Torrent=null;
        pinned.Weekly.Since=DateTime.UtcNow.AddDays(-1).Ticks;
        reopened.ReconcileWeekly(new[]{new Transfer{Hash=new string('E',40)}});
        Assert(reopened.AlreadyQueuedForTest(queued),"the same live queue check also protects manual batch selection");
        var pending=new Batch{Successful=1};pending.Hits.Add(queued);
        Assert(reopened.RunWeekly(pinned,pending,false).Result==0 && pinned.Weekly.Done.Contains(7) && launches==3,
            "an exact hash already in the latest qBittorrent queue cannot be launched again");
        var delivered=WebSample(sample,"09","另组");delivered.Magnet=Hit.Link(new string('f',40));delivered.Torrent=null;
        pending.Hits.Add(delivered);
        reopened.db.Deliveries.Add(new Delivery{Series="Star",Season=3,Episode=9,Hash=new string('1',40),Imported=true});
        Assert(reopened.RunWeekly(pinned,pending,false).Result==0 && pinned.Weekly.Done.Contains(9) && launches==3,
            "an imported episode cannot be silently fetched from another release");
    }
}
