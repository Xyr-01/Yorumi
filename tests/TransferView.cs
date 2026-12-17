using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

partial class Tests {
    // A loopback fixture for the complete connect -> refresh -> disconnect UI.
    // Does not start, change or authenticate with any installed client.
    static void FakeWebUI(TcpListener server,string list){
        foreach(string route in new[]{"POST /api/v2/auth/login","GET /api/v2/torrents/info","GET /api/v2/torrents/info","POST /api/v2/auth/logout"}){
            using(var connection=server.AcceptTcpClient())
            using(var stream=connection.GetStream())
            using(var reader=new StreamReader(stream,Encoding.ASCII)){
                stream.ReadTimeout=5000;
                if(!reader.ReadLine().StartsWith(route+" "))throw new Exception("Unexpected client request");
                string header;int count=0;bool cookie=false;
                while(!String.IsNullOrEmpty(header=reader.ReadLine())){
                    if(header.StartsWith("Content-Length:",StringComparison.OrdinalIgnoreCase))count=Int32.Parse(header.Substring(15));
                    if(header.StartsWith("Cookie:",StringComparison.OrdinalIgnoreCase) && header.Contains("SID=testsession"))cookie=true;
                    if(header.ToLowerInvariant().Contains("100-continue")){
                        byte[] ready=Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");
                        stream.Write(ready,0,ready.Length);
                    }
                }
                if(count<0 || count>1024)throw new Exception("Unexpected test body length");
                var data=new char[count];reader.ReadBlock(data,0,count);
                bool login=route.EndsWith("/login");
                if(login?new string(data)!="username=fixture&password=sample%20only":!cookie)throw new Exception("Invalid test session");
                byte[] response=Encoding.UTF8.GetBytes(route.Contains("/info")?list:"Ok.");
                var head=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\n"+(login?"Set-Cookie: SID=testsession; Path=/; HttpOnly\r\n":"")+
                    "Content-Type: text/plain; charset=utf-8\r\nConnection: close\r\nContent-Length: "+response.Length+"\r\n\r\n");
                stream.Write(head,0,head.Length);stream.Write(response,0,response.Length);
            }
        }
    }
    static void TransferViewTests(){
        string hash=new string('f',40),second=new string('a',40),third=new string('b',40);
        var app=Isolated();app.db.OfflineHints=app.db.OfflineCovers=true;
        var history=new Transfer{Hash=Hit.Link(hash),Title="星河 S02 1080p",Series="星河 | Star",Season="2",Episode="01–12",
            Team="星组 × VCB-Studio",Kind="BD",State="等待下载完成",Seeds="— / 52",Format="1080p · HEVC · 日语 FLAC",Speed="2026-12-15 15:04"};
        var other=new Transfer{Hash=second,Series="放学后的乐队与我",Season="1",Episode="S1 · 03",Team="白砂字幕组",Kind="WEB",State="已提交",Speed="2026-12-15 15:08"};
        app.db.History.AddRange(new[]{history,other});
        var untrusted=new[]{new Transfer{Hash=hash,Private=true},new Transfer{Hash=null},new Transfer{Hash=third},new Transfer{Hash="broken"}};
        Transfer.AttachHistory(untrusted,new[]{history,new Transfer{Series="空标识"},new Transfer{Hash=third,Private=true,Series="内部"},
            new Transfer{Hash="broken",Series="无效标识"}});
        Assert(untrusted.All(x=>x.Series==null && x.Team==null),"private, missing and invalid identifiers cannot inherit a different task's release information");
        Assert(history.SeedLine=="做种 52" && other.SeedLine=="" && other.EpisodeLine=="第 1 季  第 3 集" &&
            new Transfer{Seeds="0 / —"}.SeedLine=="做种 0","history distinguishes unreported seeds from zero and never duplicates season labels");
        var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
        int port=((IPEndPoint)listener.LocalEndpoint).Port;
        var previous=SynchronizationContext.Current;
        try{
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            string json="[{\"hash\":\""+hash.ToUpperInvariant()+"\",\"name\":\"renamed.mkv\",\"state\":\"downloading\",\"progress\":0.6,\"num_seeds\":5,\"num_complete\":49,\"dlspeed\":7340032},"+
                "{\"hash\":\""+second+"\",\"name\":\"another.mkv\",\"state\":\"stalledDL\",\"num_seeds\":0,\"num_complete\":4},"+
                "{\"hash\":\""+third+"\",\"name\":\"renamed.mkv\",\"state\":\"pausedUP\",\"progress\":1}]";
            var service=Task.Run(()=>FakeWebUI(listener,json));
            app.UI<TabControl>("Tabs").SelectedIndex=App.DownloadPage;
            app.UI<TextBox>("Port").Text=port.ToString();app.UI<TextBox>("Account").Text="fixture";
            app.UI<PasswordBox>("Password").Password="sample only";app.UI<TextBlock>("DestinationHint").Text="按作品和季度归档";
            var grid=app.UI<DataGrid>("Transfers");
            Press(app,"History");grid.SelectedItem=history;
            Press(app,"Connect");
            WaitFor(()=>app.UI<Button>("Connect").IsEnabled,8);
            if(service.IsFaulted)service.GetAwaiter().GetResult();
            var row=grid.SelectedItem as Transfer;
            Assert(grid.Items.Count==3 && row!=null && row!=history && row.Heading=="星河" && row.EpisodeLine=="第 2 季  第 1–12 集" &&
                row.Team==history.Team && row.Kind=="BD" && row.Detail.Contains("1080p") && row.Title=="renamed.mkv" &&
                row.Speed!=history.Speed && row.SeedLine=="做种 5 / 49" && row.State=="下载中" && row.Percent.StartsWith("60") &&
                grid.Items.Cast<Transfer>().Single(x=>x.Hash==third).Series==null,"renamed task inherits group, episodes and format by hash, retains live seeds and speed");
            Assert(app.UI<PasswordBox>("Password").Password=="" && app.UI<Button>("RetrySearch").IsEnabled &&
                !File.ReadAllText(Path.Combine(Path.GetDirectoryName(app.db.DownloadPath),"Data","library.xml")).Contains("sample only"),
                "client credentials are cleared and live retry remains available");
            Press(app,"RefreshQB");
            WaitFor(()=>app.UI<Button>("Connect").IsEnabled,8);
            Assert(grid.SelectedItem!=row && grid.SelectedItem!=null && ((Transfer)grid.SelectedItem).Team==history.Team &&
                history.SeedLine=="做种 52" && history.State=="等待下载完成","refresh keeps the selected hash and does not rewrite local history");
            if(Environment.GetCommandLineArgs().Contains("--render")){
                var root=(FrameworkElement)app.win.Content;
                app.UI<ComboBox>("ThemeMode").SelectedIndex=2;
                Draw(root,1000,620,"transfers-small");
                CheckHighlight(grid);
                app.UI<ComboBox>("ThemeMode").SelectedIndex=1;
                Draw(root,2300,810,"transfers-wide");
                CheckHighlight(grid);
            }
            Press(app,"Disconnect");
            WaitFor(()=>service.IsCompleted,6);
            Assert(service.IsCompleted && grid.Items.Count==2 && grid.Items[0]==history,"disconnect logs out and restores untouched history");
            service.GetAwaiter().GetResult();
        }finally{listener.Stop();SynchronizationContext.SetSynchronizationContext(previous);}
    }
}
