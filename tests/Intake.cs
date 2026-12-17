using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Collections.Generic;

partial class Tests {
    static IEnumerable<T> Descendants<T>(DependencyObject root) where T:DependencyObject{
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){
            var part=VisualTreeHelper.GetChild(root,i);
            if(part is T)yield return (T)part;
            foreach(var child in Descendants<T>(part))yield return child;
        }
    }
    static void IntakeTests(){
        var app=Isolated();
        var e=new Entry{Title="星河 | Star",Number="3",Total=12};
        var a=WebSample(e,"01");var b=WebSample(e,"02");
        var bytes=Enumerable.Range(0,270000).Select(x=>(byte)(x*17)).ToArray();
        var meta=SampleManifest("https://example.invalid/a.mp4",bytes,"Star S03E01.mp4");
        a.Magnet=meta.Magnet;
        var j=Intake.Plan(app.db,e,a,meta);
        Assert(j.Directory.EndsWith(@"星河\第 3 季") && Intake.Folder(app.db,new Entry{Title="星河",Number="1"})!=j.Directory,"separate seasons under a stable title folder");
        app.RecordJob(j);
        Assert(Intake.Folder(app.db,new Entry{Title="Star",Number="3"})==j.Directory,"Japanese or short alias reuses the exact destination");
        Directory.CreateDirectory(j.Directory);
        string path=Path.Combine(j.Directory,meta.Files.First().Name);
        File.WriteAllBytes(path,new byte[bytes.Length]);
        Assert(!meta.VerifyPayload(j.Directory,CancellationToken.None),"preallocated incomplete video is not a completed episode");
        int skipped;
        var found=Video.Scan(app.db.DownloadPath,out skipped);
        Assert(Intake.ClassifyScan(app.db,found).Count==0,"manual scan excludes pending downloads");
        File.WriteAllBytes(path,bytes);
        Assert(meta.VerifyPayload(j.Directory,CancellationToken.None),"verified piece hashes across several blocks");
        bool conflict=false;
        try{Intake.Plan(app.db,e,a,meta);}catch(IOException){conflict=true;}
        Assert(conflict && File.ReadAllBytes(path).SequenceEqual(bytes),"same filename cannot overwrite an existing file");
        var job2=Intake.Plan(app.db,e,b,null);
        Assert(j.Directory==job2.Directory && job2.Episode==2,"manual and weekly use the same episode folder");
        var legacy=new Library{DownloadPath=app.db.DownloadPath};
        var single=new Entry{Title="星光",Number="1"};
        legacy.Deliveries.Add(new Delivery{Series="星光",Season=1,Episode=1,Directory=Path.Combine(legacy.DownloadPath,"星光 - 0123456789ab")});
        var next=Intake.Plan(legacy,single,new Hit{Magnet=b.Magnet,Title="星光 [02]"},null,2);
        legacy.Deliveries.Add(next);
        Assert(next.Directory==Path.Combine(legacy.DownloadPath,"星光") && Intake.Folder(legacy,single)==next.Directory,
            "new episodes share one plain folder even with a hash-era job still in the queue");
        var fake=new QB.FileRow{name=Path.GetFileName(path),size=bytes.Length,progress=.8,priority=1};
        Assert(App.ClientFiles(j.Directory,new[]{fake}).Count==0,"an incomplete client file is excluded");
        fake.progress=1;
        Assert(App.ClientFiles(j.Directory,new[]{fake}).Single()==path,"client reports a complete local video");
        fake.name=@"..\foreign.mp4";
        Assert(App.ClientFiles(j.Directory,new[]{fake}).Count==0,"ignore paths outside the save folder");
        var alias=Isolated();
        var covered=new Entry{Title="星河 第三季 | Star S03 | Star | 星河",Number="3",SubjectId=801};
        var manual=new Entry{Title="Star",Number="3"};
        alias.db.Marks.Add(new WatchMark{Series=covered});
        var dest=Directory.CreateDirectory(Path.Combine(alias.db.DownloadPath,"星河","S03")).FullName;
        var plan=Intake.Plan(alias.db,manual,a,meta);
        Assert(plan.Directory==dest && plan.SubjectId==801 && plan.Series=="星河" && plan.Episode==1,
            "manual alias links the selected season and reuses the S03 layout of the collection");
        alias.RecordJob(plan);
        string realFile=Path.Combine(dest,meta.Files.Single().Name);
        File.WriteAllBytes(realFile,bytes);
        alias.db.Items.Add(manual);
        alias.PublishDelivery(plan,new List<Video>{plan.Identify(realFile)});
        alias=alias.ReopenSample();
        alias.Import(alias.db.DownloadPath,Video.Scan(alias.db.DownloadPath,out skipped),skipped);
        Assert(alias.works.Count==1 && alias.UI<ListBox>("Works").Items.Count==1 && Weekly.Local(manual,1,alias.files) &&
            Weekly.Local(covered,1,alias.files) && alias.db.Items.Single().Owned.Contains("01") &&
            !Weekly.Local(new Entry{Title="星河",Number="3",SubjectId=802},1,alias.files),
            "alias and catalogue identity survive restart and scan without crossing into a same-name subject");
        Assert(Intake.Folder(alias.db,covered)==dest && Intake.Folder(alias.db,new Entry{Title="星河",Number="2"})!=dest &&
            Intake.Folder(alias.db,new Entry{Title="Star S03",Number="3"})==dest,
            "known quarter, alternate title and explicit season reuse the correct folder");
        var alternate=new Entry{Title="星河 | Star",Number="3",SubjectId=802};
        alias.db.Marks.Add(new WatchMark{Series=alternate});
        bool rejected=false;
        try{Intake.Folder(alias.db,manual);}catch(InvalidOperationException){rejected=true;}
        Assert(rejected,"ambiguous catalogue titles ask for a season selection before routing");
        var mismatch=new Hit{Episode="S2 · 01",Magnet=meta.Magnet};
        rejected=false;try{Intake.Plan(app.db,e,mismatch,null);}catch(InvalidDataException){rejected=true;}
        Assert(rejected,"explicit conflicting release season is not routed into a different folder");
        var numeric=new Entry{Title="86 | 86-不存在的战区",Number="2"};
        var numbered="[Test] [86] S02 - 03 [WEBRip 1080p]";
        var release=Hit.Anime(numeric,numbered,"","ACG.RIP");
        var fileName=numbered+".mkv";
        var parsed=Video.Parse(Path.Combine(dest,fileName));
        Assert(release!=null && release.SingleNo==3 && release.SeasonLabel=="S2" && parsed.Ep==3 &&
            new Torrent.Part{Name=fileName}.EpisodeKey=="3","a number in the title and S02 - 03 are not mistaken for an episode or a season range");
        var numericMeta=SampleManifest("https://example.invalid/86.mkv",bytes,fileName);
        Weekly.Verify(numericMeta,3,"2");
        release.Magnet=numericMeta.Magnet;
        Assert(!release.Reason.Contains("跨季") && Intake.Plan(app.db,numeric,release,numericMeta).Episode==3,
            "weekly proof and manual planning agree on numbered titles and dash-separated episodes");
        var wrongFile=SampleManifest("https://example.invalid/wrong.mkv",bytes,"Star S03E09.mkv");
        var wrongHit=WebSample(e,"02");wrongHit.Magnet=wrongFile.Magnet;
        rejected=false;
        try{Intake.Plan(app.db,e,wrongHit,wrongFile);}catch(InvalidDataException){rejected=true;}
        Assert(rejected,"file manifest contradicting a selected episode is rejected before dispatch");
        var multi=new Delivery{Series="星河",Season=1,SubjectId=801,Directory=dest};
        var sequel=multi.Identify(Path.Combine(dest,@"[Group] Star S02E01.mkv"));
        Assert(sequel.Season==2 && sequel.Ep==1 && sequel.CatalogId==0 &&
            !Weekly.Local(new Entry{Title="星河",Number="1"},1,new[]{sequel}),
            "a multi-season pack preserves each explicit season and never attributes a sequel to the first subject");
        var root=Path.GetPathRoot(path);
        var sample=root+@"番剧下载\星河 - abcd01234567\[Sample] Star - 01 [WEBRip].mkv";
        var sample2=root+@"番剧下载\星河 - ffff01234567\[Sample] Star - 02 [WEBRip].mkv";
        var sample3=root+@"番剧下载\星空 - ffff01234567\[Sample] Sky - 01 [BDRip].mkv";
        var library=Work.Build(new[]{sample,sample2,sample3}.Select(f=>Video.Describe(f,root)));
        Assert(library.Count==2 && library.Single(w=>w.Title=="星河").CountText=="2 集","scanning a whole drive does not merge titles into the download root");
    }

    static void TwoEpisodeDownload(App app,QB api,string url,byte[] data){
        app.db.OfflineHints=app.db.OfflineCovers=true;
        app.db.Auto=false;app.db.ManualRoute=0;app.db.ConfirmDownload=false;
        var e=new Entry{Title="星河 | Star",Number="3",Total=2};
        var first=WebSample(e,"01");var second=WebSample(e,"02");
        var rows=new List<Hit>{first,second};
        var names=new[]{"[QA] Star - 01 [WEBRip].mp4","[QA] Star - 02 [WEBRip].mp4"};
        var folder=Intake.Folder(app.db,e);
        Assert(!Directory.Exists(folder),"no previous episodes at test destination");
        for(int i=0;i<2;i++)app.CacheSample(rows[i],SampleManifest(url,data,names[i]));
        bool mixed=Environment.GetCommandLineArgs().Contains("--mixed");
        app.SaveWeekly(e,mixed?Weekly.Create(e,first,new[]{first},DateTime.UtcNow.AddDays(-1)):
            Weekly.Create(e,second,rows,DateTime.UtcNow),false);
        var tabs=app.UI<TabControl>("Tabs");
        tabs.SelectedIndex=App.DownloadPage;Press(app,"NewDownload");
        Assert(tabs.SelectedIndex==App.SearchPage,"start a new download from download management");
        // A weekly subscription uses the full title. The download page only has the alias.
        app.ShowReleases(new Entry{Title="Star",Number="3",Total=2},rows);
        app.win.WindowState=WindowState.Normal;app.win.Width=1450;app.win.Height=900;
        app.win.ShowInTaskbar=false;app.win.ShowActivated=false;app.win.Opacity=0;
        app.win.Show();
        try{
            var grid=app.UI<DataGrid>("Results");
            WaitFor(()=>grid.IsLoaded,4);
            var batch=Environment.GetCommandLineArgs().Contains("--batch");
            foreach(var h in rows){
                if(mixed && h==second){
                    var run=app.RunWeekly(app.db.Items.Single(),new Batch{Successful=1,Hits=rows},false);
                    WaitFor(()=>run.IsCompleted,10);
                    Assert(run.Result==1 && app.db.Items.Single().Weekly.Pending.Single().No==2,
                        "the companion episode is handed off by the weekly subscription");
                    continue;
                }
                grid.SelectedItem=h;grid.ScrollIntoView(h);app.win.UpdateLayout();
                var row=(DataGridRow)grid.ItemContainerGenerator.ContainerFromItem(h);
                if(batch){
                    PickRow(row);
                    Assert(h.Marked,"checked "+h.Episode);
                    continue;
                }
                if(h==first){
                    PickRow(row);Press(app,"ReviewBatch");app.win.UpdateLayout();
                    Assert(grid.Items.Count==1 && grid.Items[0]==first,"review one checked release before clicking its download button");
                    row=(DataGridRow)grid.ItemContainerGenerator.ContainerFromItem(h);
                }
                var button=Descendants<Button>(row).First(x=>x.IsVisible && Object.Equals(x.Content,"下载"));
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                WaitFor(()=>!h.Sending,10);
                Console.WriteLine(app.UI<TextBlock>("Status").Text);
                Assert(h.Sent,"clicked download for "+h.Episode);
                if(h==first)Assert(grid.Items.Count==2 && app.UI<Border>("BatchBar").Visibility==Visibility.Collapsed,
                    "last reviewed release submitted individually returns to the full list");
            }
            if(batch){
                Assert(app.db.Deliveries.Count==0 && app.UI<Button>("BatchDownload").Content.ToString().EndsWith("2"),"two selected without dispatch before the batch click");
                Press(app,"BatchDownload");
                WaitFor(()=>app.UI<Border>("BatchBar").Visibility==Visibility.Collapsed || app.UI<Button>("BatchDownload").IsEnabled,20);
                Console.WriteLine(app.UI<TextBlock>("Status").Text);
                Assert(rows.All(h=>h.Sent && !h.Marked),"one click hands off both checked episodes");
            }
            app.UI<TabControl>("Tabs").SelectedIndex=App.DownloadPage;
            Assert(app.db.Deliveries.Count==2 && app.db.Deliveries.All(x=>x.Directory==folder && x.Series=="星河"),
                "two alias submissions share the Chinese subscription folder");
            bool clear=Environment.GetCommandLineArgs().Contains("--clear-during");
            if(clear){
                Press(app,"ClearHistory");Press(app,"RecordApply");
                Assert(app.db.History.Count==0 && app.db.Deliveries.Count==2 && app.db.Deliveries.Any(j=>!j.Imported),
                    "clear only the log before completion, keep both pending tasks");
            }
            if(mixed){
                app.win.Close();
                app=app.ReopenSample();
                Assert(app.db.Deliveries.Count==2 && app.db.Deliveries.Any(j=>!j.Imported),"both incomplete jobs are durable across an app restart");
                tabs=app.UI<TabControl>("Tabs");tabs.SelectedIndex=App.DownloadPage;
                app.win.WindowState=WindowState.Normal;app.win.Width=1450;app.win.Height=900;
                app.win.ShowInTaskbar=false;app.win.ShowActivated=false;app.win.Opacity=0;
                app.win.Show();
            }
            WaitFor(()=>api.List().Count==2,16);
            var queue=api.List();
            foreach(var task in queue)Console.WriteLine("qBittorrent "+task.Title+" "+task.Folder+" "+task.State);
            Assert(queue.Count==2 && queue.All(t=>rows.Any(h=>Hit.Digest(h.Magnet)==t.Hash)),"two real hashes dispatched to profile queue");
            WaitFor(()=>api.List().All(t=>t.Complete),80);
            foreach(var f in names)Assert(File.Exists(Path.Combine(folder,f)) && File.ReadAllBytes(Path.Combine(folder,f)).SequenceEqual(data),"received all sample bytes for "+f);
            WaitFor(()=>app.db.Deliveries.All(j=>j.Imported),25);
            foreach(var j in app.db.Deliveries)Console.WriteLine(j.Series+" S"+j.Season+" E"+j.Episode+" "+j.Note+" imported="+j.Imported);
            Assert(app.db.Deliveries.All(j=>j.Imported) && app.db.History.Count==(clear?0:2) && app.db.History.All(t=>t.State=="已入库"),"automatic import without a manual scan or manual Web UI login");
            Assert(app.works.Count==1 && app.works.Single().CountText=="2 集","one series, two episodes after download");
            var saved=app.db.Items.Single();
            if(mixed)Assert(saved.Weekly.Done.Contains(2) && !saved.Weekly.Pending.Any() &&
                app.RunWeekly(saved,new Batch{Successful=1,Hits=rows},false).Result==0 && api.List().Count==2,
                "automatic file proof resolves pending weekly work after restart without another handoff");
            Assert(Weekly.Local(saved,1,app.files) && Weekly.Local(saved,2,app.files) && saved.Progress.Contains("01–02"),"weekly recognizes both downloads and reports the episode range");
            app.UI<TabControl>("Tabs").SelectedIndex=App.LibraryPage;
            app.UI<RadioButton>("Waiting").IsChecked=true;app.win.UpdateLayout();
            Assert(app.UI<ListBox>("Works").Items.Count==1 && app.UI<ListBox>("Files").Items.Count==2,"watching library shows exactly two episodes");
            var reopened=app.ReopenSample();
            Assert(reopened.works.Count==1 && reopened.works.Single().CountText=="2 集" && reopened.db.Items.Single().Progress.Contains("01–02"),"restart keeps both episodes in the library and subscription");
            tabs.SelectedIndex=App.WatchPage;app.win.UpdateLayout();
            var watchRows=app.UI<DataGrid>("List");
            Assert(watchRows.Items.Count==1 && ((Entry)watchRows.Items[0]).Owned.Contains("01–02") &&
                Descendants<TextBlock>(watchRows).Any(t=>t.IsVisible && t.Text.Contains("01–02")),
                "rendered subscription shows the downloaded range");
            int skipped;
            reopened.UI<TabControl>("Tabs").SelectedIndex=App.LibraryPage;
            Press(reopened,"RemoveWork");Press(reopened,"RecordApply");
            var again=reopened.ReopenSample();
            again.Import(app.db.DownloadPath,Video.Scan(app.db.DownloadPath,out skipped),skipped);
            Assert(again.works.Count==0 && again.db.RemovedWorks.Single().Rows.Count==2 && api.List().Count==2 &&
                names.All(n=>File.ReadAllBytes(Path.Combine(folder,n)).SequenceEqual(data)),
                "real downloads stay on disk and in qBittorrent after removal, restart and scan");
            Press(again,"RestoreWork");
            Assert(again.works.Single().CountText=="2 集" && again.db.Items.Single().Progress.Contains("01–02"),
                "restore both client files and tracked progress without a new transfer");
            Console.WriteLine("Two-episode sample: "+folder);
        }finally{app.win.Close();}
    }
}
