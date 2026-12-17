using System;
using System.Net;
using System.Text;
using System.Security.Cryptography;
using System.Net.Sockets;
using System.Linq;
using System.IO;
using System.Diagnostics;
using System.Windows.Controls;
using System.Threading;
using System.Windows.Threading;
using System.Collections.Generic;

partial class App {
    internal void CacheSample(Hit h,Torrent t){h.Magnet=t.Magnet;h.Torrent=h.Url+".torrent";previews[h.CacheKey]=t;}
}
public partial class QB {
    internal void EndTestClient(){Request("app/shutdown","");}
}
partial class Tests {
    // A private, trackerless torrent of an MDN CC0 media sample. All output stays under build/.
    static Torrent SampleManifest(string url,byte[] original,string name){
        const int size=131072;
        var pieces=new List<byte>();
        using(var sha=SHA1.Create())
            for(int at=0;at<original.Length;at+=size)
                pieces.AddRange(sha.ComputeHash(original,at,Math.Min(size,original.Length-at)));
        var start=Encoding.ASCII.GetBytes("d4:infod6:lengthi"+original.Length+"e4:name"+name.Length+":"+name+"12:piece lengthi"+size+"e6:pieces"+pieces.Count+":");
        var end=Encoding.ASCII.GetBytes("7:privatei1ee8:url-list"+url.Length+":"+url+"e");
        return Torrent.Parse(start.Concat(pieces).Concat(end).ToArray());
    }
    static void ClientCheck(){
        if(!Environment.GetCommandLineArgs().Contains("--test-client"))return;
        string root=Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory);
        if(!root.StartsWith(Path.GetFullPath("build")+Path.DirectorySeparatorChar+"client-",StringComparison.OrdinalIgnoreCase))
            throw new Exception("Use a fresh build/client-... test folder");
        string profile=Path.Combine(root,"QBProfile");
        if(Directory.Exists(profile))throw new Exception("Use an unused profile for each test");
        var approved=File.ReadAllText("build/QBProfile/qBittorrent/config/qBittorrent.ini");
        if(!approved.Contains("[LegalNotice]") || !approved.Contains("Accepted=true"))throw new Exception("qBittorrent requires first launch");
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var app=Isolated();
        const string url="https://interactive-examples.mdn.mozilla.net/media/cc0-videos/flower.mp4";
        var data=Source.Bytes(url);
        Assert(data.Length>10000 && Encoding.ASCII.GetString(data,4,4)=="ftyp","public MDN sample video reachable");
        var local=new TcpListener(IPAddress.Loopback,0);local.Start();
        int port=((IPEndPoint)local.LocalEndpoint).Port;local.Stop();
        string password=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
        string config=Path.Combine(Directory.CreateDirectory(Path.Combine(profile,"qBittorrent","config")).FullName,"qBittorrent.ini");
        string baseIni=approved.Substring(0,approved.IndexOf("[Preferences]",StringComparison.Ordinal));
        if(baseIni.Contains("WebUI") || baseIni.Contains("Password"))throw new Exception("Not a clean QA template");
        string save=Path.Combine(root,"work").Replace('\\','/');
        string session="[WebUI]\r\nEnabled=true\r\nAddress=127.0.0.1\r\nPort="+port+
            "\r\nUseUPnP=false\r\nUsername=qatest\r\nPassword_PBKDF2=\"@ByteArray(";
        var salt=Guid.NewGuid().ToByteArray();
        using(var proof=new Rfc2898DeriveBytes(password,salt,100000,HashAlgorithmName.SHA512))
            session+=Convert.ToBase64String(salt)+":"+Convert.ToBase64String(proof.GetBytes(64))+")\"\r\n";
        baseIni=baseIni.Replace("[BitTorrent]","[BitTorrent]\r\nSession\\DefaultSavePath="+save+
            "\r\nSession\\DHTEnabled=false\r\nSession\\PeXEnabled=false\r\nSession\\LSDEnabled=false");
        File.WriteAllText(config,baseIni+session+"[Preferences]\r\nGeneral\\ExitConfirm=false\r\n",new UTF8Encoding(false));
        var cmd=QB.Command(QB.Locate(null),null);
        if(!cmd.Arguments.Contains(profile))throw new Exception("Isolated profile not selected");
        cmd.WindowStyle=ProcessWindowStyle.Hidden;
        var client=Process.Start(cmd);
        QB api=null;
        try{
            WaitFor(()=>System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(t=>t.Port==port && IPAddress.IsLoopback(t.Address)),15);
            Assert(!client.HasExited,"test client is running");
            var connections=System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Where(x=>x.Port==port).ToArray();
            Assert(connections.Length==1 && IPAddress.IsLoopback(connections[0].Address),"test Web UI listens only on loopback");
            api=new QB(port);api.Login("qatest",password);
            Assert(api.List().Count==0,"real API authenticated with a clean test queue");
            if(Environment.GetCommandLineArgs().Contains("--two")){
                TwoEpisodeDownload(app,api,url,data);return;
            }
            string name="Flower-"+Guid.NewGuid().ToString("N").Substring(0,8)+".mp4";
            var manifest=SampleManifest(url,data,name);
            var query=new Entry{Title="星河",Number="3",Total=12};
            var first=WebSample(query,"01");var next=WebSample(query,"02");
            app.CacheSample(next,manifest);
            var rule=Weekly.Create(query,first,new[]{first},DateTime.UtcNow.AddDays(-1));
            query.Weekly=rule;app.db.Put(query);
            var batch=new Batch{Successful=1,Hits=new List<Hit>{first,next,next}};
            string target=Path.Combine(Intake.Folder(app.db,query),name);
            var run=app.RunWeekly(query,batch,false);
            WaitFor(()=>run.IsCompleted,15);
            Console.WriteLine(rule.State);
            Assert(run.Result==1 && rule.Pending.Single().No==2,"one automatic WEB handoff awaits verification");
            WaitFor(()=>app.ReconcileWeekly(api.List())==1 || rule.Done.Contains(2),10);
            Assert(rule.Done.Contains(2) && rule.Pending.Count==0,"the real client acknowledged the exact hash");
            WaitFor(()=>{try{return File.Exists(target) && File.ReadAllBytes(target).SequenceEqual(data);}catch(IOException){return false;}},60);
            Assert(File.Exists(target) && File.ReadAllBytes(target).SequenceEqual(data),"qBittorrent WEB test video byte-identical");
            Console.WriteLine("Verified "+data.Length+" bytes in "+target);
            string xml=Path.Combine(Path.GetDirectoryName(app.db.DownloadPath),"Data","library.xml");
            WaitFor(()=>api.List().Any(t=>t.Title==name && t.Percent.StartsWith("100")),10);
            var reopened=new App(xml);
            var noRepeat=reopened.RunWeekly(reopened.db.Items.Single(),batch,false);
            Assert(noRepeat.Result==0 && api.List().Count==1,"reopen and recheck leaves exactly one real task");
            reopened.UI<TabControl>("Tabs").SelectedIndex=App.DownloadPage;
            reopened.UI<TextBox>("Port").Text=port.ToString();reopened.UI<TextBox>("Account").Text="qatest";
            reopened.UI<PasswordBox>("Password").Password=password;
            Press(reopened,"Connect");
            WaitFor(()=>reopened.UI<Button>("Connect").IsEnabled,10);
            var transfers=reopened.UI<DataGrid>("Transfers").Items.Cast<Transfer>().ToList();
            Console.WriteLine(reopened.UI<TextBlock>("QBState").Text);
            Assert(transfers.Count==1 && transfers.Single().Title==name && transfers[0].Percent.StartsWith("100") && reopened.UI<PasswordBox>("Password").Password=="","live WPF Web UI progress and password cleared");
            Assert(!File.ReadAllText(xml).Contains(password) && !File.ReadAllText(xml).Contains("qatest"),"no API credentials written to app database");
            Press(reopened,"CheckDownloads");
            WaitFor(()=>reopened.UI<Button>("CheckDownloads").IsEnabled,10);
            Assert(reopened.db.Deliveries.Single().Imported && Weekly.Local(reopened.db.Items.Single(),2,reopened.files),
                "weekly automatic WEB transfer indexed as the correct series season and episode via Web UI");
            Press(reopened,"Disconnect");
        }finally{
            if(api!=null && !client.HasExited){try{api.EndTestClient();}catch(Exception){}}
            if(!client.WaitForExit(5500)){client.CloseMainWindow();if(!client.WaitForExit(4500))client.Kill();}
            client.WaitForExit();
            File.WriteAllText(config,baseIni+"[WebUI]\r\nEnabled=false\r\n",new UTF8Encoding(false));
        }
    }
}
