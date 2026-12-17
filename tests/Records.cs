using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

partial class Tests {
    static void RecordTests(){
        var app=Isolated();
        var root=app.db.DownloadPath;
        var sub=Directory.CreateDirectory(Path.Combine(root,"星河")).FullName;
        var file=Path.Combine(sub,"[Team] Star - 01 [1080p].mp4");
        File.WriteAllText(file,"video without modification");
        var stamp=File.GetLastWriteTimeUtc(file);
        int skipped;
        app.Import(root,Video.Scan(root,out skipped),skipped);
        app.UI<TabControl>("Tabs").SelectedIndex=App.LibraryPage;
        Press(app,"LocalWatch");
        app.db.Items.Add(new Entry{Title="星河 | Star",Number="1"});
        Press(app,"EditWork");
        app.UI<TextBox>("EditTitle").Text="夏夜星河";
        app.UI<TextBox>("EditEpisode").Text="0";
        Press(app,"RecordApply");
        Assert(app.db.Inventory.Single().Series=="星河" && app.UI<TextBlock>("RecordError").Visibility==Visibility.Visible,"invalid edit does not change library");
        app.UI<TextBox>("EditEpisode").Text="2";
        Press(app,"RecordApply");
        var renamed=app.ReopenSample();
        renamed.Import(sub,Video.Scan(sub,out skipped),skipped);
        Assert(renamed.db.Inventory.Single().Ep==2 && renamed.works.Single().Title=="夏夜星河" &&
            renamed.UI<ListBox>("Works").Items.Count==1 && Weekly.Local(renamed.db.Items.Single(),2,renamed.files),"edited title and selected episode persist through restart, alias tracking and child rescan");
        Assert(Intake.Folder(renamed.db,new Entry{Title="夏夜星河",Number="1"})==sub,"library rename still reuses the original directory");
        Press(renamed,"RemoveWork");Press(renamed,"RecordCancel");
        Assert(renamed.files.Count==1 && renamed.db.RemovedWorks.Count==0,"cancel remove keeps the work");
        Press(renamed,"RemoveWork");Press(renamed,"RecordApply");
        Assert(renamed.files.Count==0 && renamed.UI<ListBox>("Works").Items.Count==0 && renamed.db.Items.Count==1 &&
            renamed.db.RemovedWorks.Single().Rows.Count==1,"remove suppresses both local and watch cards, not subscriptions");
        var hidden=renamed.ReopenSample();
        var next=Path.Combine(sub,"[Team] Star - 03 [1080p].mp4");
        File.WriteAllText(next,"episode3");
        hidden.Import(root,Video.Scan(root,out skipped),skipped);
        hidden.Import(sub,Video.Scan(sub,out skipped),skipped);
        Assert(!hidden.files.Any() && hidden.db.RemovedWorks.Single().Rows.Count==2 && hidden.UI<ListBox>("Works").Items.Count==0,"removed series cannot return on full or partial scan, even with a new episode");
        var later=new Delivery{Series="夏夜星河",Season=1,Episode=4,Directory=sub,Hash=new string('c',40)};
        hidden.RecordJob(later);
        hidden.db.History.Add(new Transfer{Title="ep4",Hash=later.Hash,State="已发送"});
        hidden.Import(root,Video.Scan(root,out skipped),skipped);
        hidden=hidden.ReopenSample();
        hidden.UI<TabControl>("Tabs").SelectedIndex=App.DownloadPage;
        Press(hidden,"ClearHistory");Press(hidden,"RecordApply");
        hidden=hidden.ReopenSample();
        Assert(hidden.db.History.Count==0 && hidden.db.Deliveries.Single().Episode==4 && !hidden.db.Deliveries.Single().Imported,
            "clear download log persists without losing pending intake");
        var final=Path.Combine(sub,"[Team] Star - 04.mp4");File.WriteAllText(final,"episode4");
        later=hidden.db.Deliveries.Single();
        var count=hidden.PublishDelivery(later,new List<Video>{later.Identify(final)});
        Assert(count==0 && !hidden.files.Any() && hidden.db.RemovedWorks.Single().Rows.Count==3,"delivery during exclusion remains hidden");
        var restore=hidden.ReopenSample();
        Press(restore,"RestoreWork");
        Assert(restore.db.Inventory.Count==3 && restore.works.Single().Title=="夏夜星河" && restore.db.RemovedWorks.Count==0 &&
            restore.db.Marks.Count==1 && restore.UI<ListBox>("Works").Items.Count==1,"explicit restore reunites videos, pending deliveries and watch marks");
        Assert(File.ReadAllText(file)=="video without modification" && File.GetLastWriteTimeUtc(file)==stamp &&
            File.ReadAllText(next)=="episode3" && File.ReadAllText(final)=="episode4" && Directory.GetFiles(sub).Length==3,
            "edit, clear, remove, rescan and restore never change files or write sidecars");
        var mark=Isolated();
        mark.UI<TextBox>("TitleBox").Text="仅标记";Press(mark,"QueryWatch");
        mark.UI<TabControl>("Tabs").SelectedIndex=App.LibraryPage;
        Press(mark,"RemoveWork");Press(mark,"RecordApply");
        Assert(mark.ReopenSample().UI<ListBox>("Works").Items.Count==0,"a watch-only card can also be removed");
        ScopedRecords();
    }
    static void ScopedRecords(){
        var app=Isolated();app.db.OfflineHints=app.db.OfflineCovers=true;
        var folder=app.db.DownloadPath;
        string series=Directory.CreateDirectory(Path.Combine(folder,"夜空")).FullName;
        var paths=new[]{"夜空 S01E01.mkv","夜空 S01E02.mkv","夜空 S02E01.mkv","夜空 第1卷.epub","夜空 第2卷.epub"}
            .Select(name=>Path.Combine(series,name)).ToList();
        foreach(var p in paths)File.WriteAllText(p,"original");
        int skipped;
        Action scan=()=>app.Import(folder,Video.Scan(folder,out skipped),skipped);
        Action<string,int> start=(button,idx)=>{Press(app,button);app.UI<ComboBox>("RecordScope").SelectedIndex=idx;};
        Action save=()=>Press(app,"RecordApply");
        scan();app.UI<TabControl>("Tabs").SelectedIndex=App.LibraryPage;
        start("EditWork",2);
        Assert(app.UI<Grid>("SpecFields").Visibility==Visibility.Visible && app.UI<ComboBox>("RecordScope").Items.Count==3,"file, season and whole series can each be targeted");
        app.UI<TextBox>("EditEpisode").Text="4";
        app.UI<TextBox>("EpisodeName").Text="归途";
        app.UI<TextBox>("EditAudio").Text="FLAC";save();
        app=app.ReopenSample();scan();
        var edited=app.files.Single(x=>x.FileName==paths[0]);
        Assert(edited.Ep==4 && edited.DisplaySlot.Contains("归途") && edited.CompactQuality=="FLAC" && app.files.Count==5,
            "per-file episode and compact labels survive a restart and rescan");
        app.UI<TabControl>("Tabs").SelectedIndex=App.LibraryPage;
        start("EditWork",1);app.UI<TextBox>("BatchSeason").Text="3";app.UI<TextBox>("SeasonName").Text="新篇";
        app.UI<TextBox>("EditPicture").Text="1080p HEVC 10bit";app.UI<ComboBox>("EditSource").SelectedIndex=1;save();
        Assert(app.files.Count(v=>v.Season==3 && v.SourceMark=="BD" && v.SeasonName=="新篇")==2 &&
            app.files.Single(v=>v.FileName==paths[2]).Season==2 && edited.CompactQuality=="1080p HEVC 10bit  ·  FLAC",
            "season changes preserve individual audio and keep the other season intact");
        start("RemoveWork",2);save();scan();
        Assert(app.files.Count==4 && app.db.RemovedWorks.Single().Rows.Count==1,"removing a file survives rescan without hiding siblings");
        Press(app,"RestoreWork");
        start("RemoveWork",1);save();scan();
        Assert(app.files.Count==3 && app.files.Count(v=>v.IsBook)==2,"season exclusion does not affect a same-name novel");
        Press(app,"RestoreWork");
        app.UI<TabControl>("Tabs").SelectedIndex=App.ShelfPage;
        start("EditBook",1);app.UI<TextBox>("EditVolume").Text="4.5";app.UI<TextBox>("VolumeName").Text="小夜曲";save();scan();
        Assert(app.files.Any(v=>v.Volume=="4.5" && v.CustomName=="小夜曲"),"book volume title and decimal number persist");
        start("RemoveBook",1);save();scan();
        Assert(app.files.Count(v=>v.IsBook)==1,"book file removal keeps its sibling");
        Press(app,"RestoreWork");
        start("EditBook",0);app.UI<TextBox>("EditTitle").Text="夜空文库";save();scan();
        start("RemoveBook",0);save();scan();
        Assert(app.files.Count==3 && app.files.All(v=>!v.IsBook && v.Series=="夜空"),"book series edit and removal stay separate from animation");
        Press(app,"RestoreWork");
        Assert(app.files.Count(v=>v.Series=="夜空文库")==2 && paths.All(p=>File.ReadAllText(p)=="original"),"restore retains original files for all scopes");
    }
}
