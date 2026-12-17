using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Threading;
using System.Windows.Threading;

partial class Tests {
    static void BuiltinTests(){
        var root=BuildInfo.Root;
        if(!BuildInfo.Full || !root.StartsWith(Path.GetFullPath("build")+Path.DirectorySeparatorChar+"full-qa-",StringComparison.OrdinalIgnoreCase))
            throw new Exception("Run only the Full test binary in an isolated build/full-qa-* folder");
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        const string url="https://interactive-examples.mdn.mozilla.net/media/cc0-videos/flower.mp4";
        var sample=Path.Combine(root,"星河 [01].mp4");
        var data=File.Exists(sample)?File.ReadAllBytes(sample):Source.Bytes(url);
        File.WriteAllBytes(sample,data);
        File.WriteAllText(Path.ChangeExtension(sample,"srt"),"1\r\n00:00:00,000 --> 00:00:04,000\r\n星河\r\n");
        var app=Isolated();
        var main=app.win;
        main.ShowInTaskbar=false;main.ShowActivated=false;main.Opacity=0;main.WindowState=WindowState.Normal;
        main.Show();
        Assert(Player.Locate(null)==BuildInfo.Mpv && app.UI<TextBlock>("SelectedPlayer").Text=="内置 mpv","Full chooses bundled player");
        var trackFile=Path.Combine(root,"双音轨 [01].mkv");
        if(File.Exists(trackFile))File.Copy(Path.ChangeExtension(sample,"srt"),Path.ChangeExtension(trackFile,"zh-Hans.srt"));
        var command=Player.Command(Video.Parse(File.Exists(trackFile)?trackFile:sample),BuildInfo.Mpv,true);
        var player=new global::Playback(main,command,"星河"){ShowInTaskbar=false,ShowActivated=false,Left=-4000,Top=0,WindowStartupLocation=WindowStartupLocation.Manual};
        try{
            player.Show();
            WaitFor(()=>player.Ready && player.Duration>0 && player.Time>.05,12);
            Console.WriteLine("mpv {0} of {1} seconds, {2}",player.Time,player.Duration,player.Control<TextBlock>("Hint").Text);
            Assert(player.Ready && player.Time>.05 && player.Duration>1,"real mpv plays original in WPF");
            Assert(player.Control<ComboBox>("Subs").Items.Count==2,"real mpv finds same-name SRT");
            if(File.Exists(trackFile)){
                var tracks=player.Control<ComboBox>("Tracks");
                var selected=(ComboBoxItem)tracks.SelectedItem;
                Console.WriteLine(selected==null?"No selected track":selected.Content);
                Assert(tracks.Items.Count==2 && selected!=null && selected.Content.ToString().Contains("flac"),"Japanese original audio preferred with both tracks available");
                tracks.SelectedIndex=0;
                WaitFor(()=>((ComboBoxItem)tracks.SelectedItem).Content.ToString().Contains("aac"),3);
                Assert(((ComboBoxItem)tracks.SelectedItem).Content.ToString().Contains("aac"),"alternate track selectable");
            }
            player.Control<Button>("Pause").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitFor(()=>player.Paused,3);
            Assert(player.Paused,"IPC pause");
            player.Control<Slider>("Seek").Value=player.Duration/2;
            WaitFor(()=>Math.Abs(player.Time-player.Duration/2)<.12,3);
            Assert(Math.Abs(player.Time-player.Duration/2)<.12,"IPC seek");
            Assert(data.SequenceEqual(File.ReadAllBytes(sample)),"media bytes are unmodified");
        }finally{player.Close();main.Close();}
        if(!Environment.GetCommandLineArgs().Contains("--with-qb"))return;
        Assert(QB.Locate(null)==BuildInfo.ClientExe && !Directory.Exists(BundledClient.Profile),"fresh isolated Full download profile");
        var engine=new BundledClient();
        Assert(File.ReadAllText(BundledClient.Ini).Contains("Address=127.0.0.1") && !File.ReadAllText(BundledClient.Ini).Contains("Accepted=true"),"new profile keeps native first-run notice");
        // For this isolated test only, verify that the tester has acknowledged the same notice.
        var approved=File.ReadAllText("build/QBProfile/qBittorrent/config/qBittorrent.ini");
        if(!approved.Contains("[LegalNotice]") || !approved.Contains("Accepted=true"))throw new Exception("Missing local test acknowledgement");
        File.AppendAllText(BundledClient.Ini,"[LegalNotice]\r\nAccepted=true\r\n[BitTorrent]\r\nSession\\DHTEnabled=false\r\nSession\\PeXEnabled=false\r\nSession\\LSDEnabled=false\r\n");
        var qa=Isolated();
        var connection=qa.ConnectSample();
        WaitFor(()=>connection.IsCompleted,20);
        Assert(connection.IsCompleted && !connection.IsFaulted,"Full auto-connects to included qBittorrent");
        var api=engine.Connect();
        try{
            var addresses=System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Where(t=>t.Port==engine.Port).ToList();
            Assert(addresses.Count==1 && System.Net.IPAddress.IsLoopback(addresses.Single().Address) && api.List().Count==0,"embedded queue is private and bound only to loopback");
            TwoEpisodeDownload(qa,api,url,data);
            var item=api.List().First();
            if(item.Stopped)api.StopOrStart(item.Hash,true);
            WaitFor(()=>!api.List().Single(t=>t.Hash==item.Hash).Stopped,4);
            api.StopOrStart(item.Hash,false);
            WaitFor(()=>api.List().Single(t=>t.Hash==item.Hash).Stopped,5);
            Assert(api.List().Single(t=>t.Hash==item.Hash).Stopped,"only the selected task stops");
            api.StopOrStart(item.Hash,true);
            WaitFor(()=>!api.List().Single(t=>t.Hash==item.Hash).Stopped,5);
            Assert(!api.List().Single(t=>t.Hash==item.Hash).Stopped,"selected task resumes");
        }finally{
            try{api.EndTestClient();}catch(Exception){}
            WaitFor(()=>!BundledClient.Running(),8);
            Assert(!BundledClient.Running(),"clean shutdown of the QA download engine");
        }
    }
}

partial class App {
    internal async System.Threading.Tasks.Task<QB> ConnectSample(){await EnsureClient();return remote;}
}
