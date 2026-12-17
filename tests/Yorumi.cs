using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

partial class Tests {
    static void YorumiTests(){
        var root=FixturePath(@"番剧下载");
        Func<string,Video> parse=name=>Video.Describe(Path.Combine(root,name),root);
        var crc=parse(@"星空\[Team][Star][11][x265_ma10p_aac][1080p][BDrip](1A74E477).mkv");
        Assert(crc.Ep==11 && parse(@"星空\Star [AB12E477].mkv").Ep==0,"an E in a checksum cannot supply an episode number");
        crc.Ep=477;
        var legacyCrc=new Library{Inventory=new List<Video>{crc}};
        Assert(MediaRecognition.Repair(legacyCrc) && crc.Ep==11 && !MediaRecognition.Repair(legacyCrc),"repair legacy checksum numbers only once");
        var external=Enumerable.Range(1,10).Reverse().Select(n=>parse(@"星空 2\[Team] Star Sky 2 - "+n.ToString("00")+" [WebRip 1080p HEVC-10bit AAC].mkv")).ToList();
        var work=Work.Build(external).Single();
        Assert(work.Rows.Select(x=>x.Ep).SequenceEqual(Enumerable.Range(1,10)) && work.Rows.All(v=>v.Version=="WEB / TV"),"title numeral followed by a separated episode is not a range");
        var complete=Enumerable.Range(1,25).Select(n=>parse(@"星空\Star S01E"+n.ToString("00")+"-[1080p][BDRIP][x265.OPUS].mkv")).ToList();
        Assert(complete.Select(v=>v.Ep).SequenceEqual(Enumerable.Range(1,25)) && complete.All(v=>v.Version=="BD"),"hyphens before technical tags do not swallow SxxExx");
        Assert(Video.MarkedEpisode("Star - 01-12 [1080p]").Groups[2].Success,"real ranges remain ranges");
        Assert(Video.LocalMedium("[Team&VCB-Studio] Star [01].mkv","")=="BD" && Video.Medium("[VCB] Star")=="BD" &&
            Video.LocalMedium("Star [Ma10p_1080p][x265_flac]","")=="BD" && Video.LocalMedium("Star [1080p][x265]","")=="未知" &&
            Video.LocalMedium("Star WEB-DL 1080p HEVC 10bit FLAC","")=="WEB / TV","trusted team and corroborating disc evidence without guessing from resolution");
        var old=new Library{Inventory=complete.Concat(external).ToList()};
        foreach(var row in old.Inventory)row.Ep=0;
        old.Edits.Add(new FileEdit{FileName=complete[5].FileName,Episode=66});
        MediaRecognition.Repair(old);old.Inventory=old.ApplyLibraryRules(old.Inventory);
        Assert(complete[5].Ep==66 && complete.Last().Ep==25 && external.First().Ep==10 &&
            !MediaRecognition.Repair(old),"repair old index once while preserving edited episode numbers");
        var order=Enumerable.Range(1,14).Select(n=>new Video{Series="Star",Season=n==11?1:0,Ep=n,FileName="x"+n+".mkv"}).Reverse();
        Assert(Work.Build(order).Single().Rows.Select(v=>v.Ep).SequenceEqual(Enumerable.Range(1,14)) &&
            NaturalOrder.Instance.Compare("Title 2","Title 10")<0,"mixed implicit and explicit first season sorts naturally");
        var db=new Library();
        for(int n=1;n<=26;n++)db.Inventory.Add(new Video{Series="鬼灭之刃",FileName="a"+n,Season=1,Ep=n});
        for(int n=1;n<=11;n++){
            db.Inventory.Add(new Video{Series="鬼灭之刃",FileName="b"+n,Season=2,Ep=33+n});
            db.Inventory.Add(new Video{Series="鬼灭之刃",FileName="c"+n,Season=3,Ep=n});
        }
        var watch=new Entry{Title="鬼灭之刃",Number="2"};
        Assert(MediaRecognition.Normalize(db) && !MediaRecognition.Normalize(db) && db.Inventory.Where(v=>v.Season==2).Select(v=>v.Ep).SequenceEqual(Enumerable.Range(1,11)) &&
            Weekly.Local(watch,34,db.Inventory) && Weekly.Local(watch,1,db.Inventory),"per-season display preserves release numbers for duplicate detection");
        var partial=new Library{Inventory=new List<Video>{parse(@"乙\B S02E09.mkv"),parse(@"乙\B S02E10.mkv")}};
        Assert(!MediaRecognition.Normalize(partial) && partial.Inventory[0].Ep==9,"partial library retains missing premiere");
        var mixed=parse(@"星空\Star S1-S2 + Movie\Season 2\Star - 02 [1080p].mkv");
        Assert(!mixed.IsFilm && mixed.Season==2 && mixed.Ep==2,"a mixed season and movie pack does not turn episodes into movies");
        var film=parse(@"星空\剧场版 星空：远方\[Team][Star][BDRip].mkv");
        Assert(film.IsFilm && film.MovieName=="远方" && !parse(@"星空\剧场版\NCED.mp4").IsFilm,"specific film folder supplies the subtitle, not disc extras");
        var longFilm=new Video{Series="海岸",FileName="Shore.mkv",DurationSeconds=5760};
        LibraryTitles.Identify(longFilm,null);
        var shortFilm=new Video{Series="花火",FileName="Sky.mkv",Ep=0};
        var catalog=new Entry{Title="花火。 | 花火",SubjectId=83,Number="1",Labels=new ShowLabels{Format="剧场版"}};
        db.Inventory.Add(shortFilm);
        Assert(longFilm.MovieName=="海岸" && LibraryMovies.Sync(db,new[]{catalog}) && shortFilm.MovieName=="花火。" && !LibraryMovies.Sync(db,new[]{catalog}),"duration or matching film subject selects the correct title");
        var delivery=new Delivery{Series="海岸",Film="海岸",Season=1,Directory=root};
        Assert(Work.Build(new[]{shortFilm})[0].PosterTitle=="花火。" && shortFilm.Series=="花火","catalogue movie title on poster without changing the grouping key");
        Assert(Video.LocalMedium("[VCB-Studio] Star [WEB].mkv","")=="BD","local VCB releases use the group rule");
        Assert(delivery.Identify(Path.Combine(root,"Shore [01].mkv")).MovieName=="海岸","known film survives a download labelled episode one");
        var bytes=new byte[]{0x1a,0x45,0xdf,0xa3,0x80,0x18,0x53,0x80,0x67,0xff,0x15,0x49,0xa9,0x66,0x8e,0x44,0x89,0x84}
            .Concat(BitConverter.GetBytes(3600000f).Reverse()).Concat(new byte[]{0x2a,0xd7,0xb1,0x83,0x1e,0x84,0x80}).ToArray();
        int seconds;Tracks.SegmentInfo(new MemoryStream(bytes),out seconds);
        var mp4=new byte[]{0,0,0,36,109,111,111,118,0,0,0,28,109,118,104,100}.Concat(new byte[12])
            .Concat(new byte[]{0,0,3,232,0,54,238,128}).ToArray();
        Assert(seconds==7200 && Tracks.MovieSeconds(new MemoryStream(mp4))==3600,"MKV timecode scale and MP4 movie headers yield seconds");
        catalog.TagUpdatedUtc=DateTime.UtcNow.Ticks;
        Assert(!App.TagsDue(catalog,catalog.TagUpdatedUtc+6*TimeSpan.TicksPerDay) && App.TagsDue(catalog,catalog.TagUpdatedUtc+7*TimeSpan.TicksPerDay),"refresh on day seven, including previously tagged subjects");
        Assert(Posters.Original("https://lain.bgm.tv/r/400/pic/cover/l/a.jpg")=="https://lain.bgm.tv/pic/cover/l/a.jpg" &&
            Posters.Original("https://example.com/pic/cover/l/a.jpg")==null,"high resolution lookup stays on the approved image host");
        string folder=Directory.CreateDirectory(Path.Combine("build","incoming-"+Guid.NewGuid().ToString("N"))).FullName;
        string path=Path.Combine(folder,"Star S01E02-[1080p].mkv");
        File.WriteAllText(path,"unmodified");File.SetLastWriteTimeUtc(path,DateTime.UtcNow.AddMinutes(-1));
        var first=new Dictionary<string,string>();var second=new Dictionary<string,string>();
        Func<Dictionary<string,string>,Dictionary<string,string>,List<Video>> scan=(from,to)=>ExternalFiles.Ready(folder,new HashSet<string>(),from,to,CancellationToken.None);
        Assert(scan(first,second).Count==0 && scan(second,first).Single().Ep==2 && File.ReadAllText(path)=="unmodified","external arrivals must be stable and read-only");
        if(Environment.GetCommandLineArgs().Contains("--frame"))YorumiViewport();
    }
    static void YorumiViewport(){
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var app=Isolated();
        app.db.OfflineCovers=app.db.OfflineHints=true;app.db.ReduceMotion=true;
        var root=FixturePath("Wall");
        var rows=Enumerable.Range(1,120).Select(i=>new Video{FileName=Path.Combine(root,"Star"+i+" S01E01.mkv"),Series="Star"+i,Ep=1,Season=1,Version="BD"}).ToList();
        app.Import(root,rows,0);
        app.UI<TabControl>("Tabs").SelectedIndex=App.LibraryPage;
        app.win.WindowState=WindowState.Normal;app.win.Width=1190;app.win.Height=740;app.win.ShowInTaskbar=false;
        app.win.ShowActivated=false;app.win.Left=-22000;app.win.Show();
        try{
            var list=app.UI<ListBox>("Works");app.win.UpdateLayout();PumpMotion(350);
            list.SelectedIndex=82;list.ScrollIntoView(list.SelectedItem);
            PumpMotion(180);
            var scroll=App.FindScroll(list);
            scroll.ScrollToVerticalOffset(scroll.ScrollableHeight*.69);
            PumpMotion(300);
            double start=App.FindScroll(list).VerticalOffset;
            var title=((Work)list.SelectedItem).Title;
            Console.WriteLine("WALL rows={0} height={1} scroll={2} title={3}",list.Items.Count,scroll.ViewportHeight,scroll.ScrollableHeight,title);
            Press(app,"EditWork");
            app.UI<ComboBox>("RecordScope").SelectedIndex=2;
            app.UI<TextBox>("EpisodeName").Text="序章";
            Press(app,"RecordApply");PumpMotion(400);
            Assert(start>0 && Math.Abs(App.FindScroll(list).VerticalOffset-start)<1 && ((Work)list.SelectedItem).Title==title &&
                ((Video)app.UI<ListBox>("Files").SelectedItem).CustomName=="序章","confirming an edit keeps the virtual poster wall and selection in place ("+start+" -> "+App.FindScroll(list).VerticalOffset+")");
        }finally{app.win.Close();}
    }
}
