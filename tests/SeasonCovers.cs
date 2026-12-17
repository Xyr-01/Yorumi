using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

partial class Tests {
    static void PosterPathTests(){
        var root=Directory.CreateDirectory("build/art-"+Guid.NewGuid().ToString("N").Substring(0,12)).FullName;
        var deep=Path.Combine(root,new string('深',Math.Max(1,198-root.Length)));
        MakeSeasonCache(deep,DateTime.Today);
        var folder=Path.Combine(deep,"Art");
        var key=new Work{Title="bgm-3"};
        var file=Posters.Location(folder,key);
        var sample=File.ReadAllBytes(file);
        Assert(file.Length<260 && Path.GetFileNameWithoutExtension(file).Length==32 &&
            new Airing{Id=3}.LoadArt(deep,false)!=null,"long portable path can still display a cached season poster");
        var target=Posters.Location(folder,new Work{Title="bgm-2"});
        CacheFile.Write(target,output=>output.WriteByte(42));
        CacheFile.Write(target,output=>output.Write(sample,0,sample.Length));
        Assert(target!=file && new Airing{Id=2}.LoadArt(deep,false)!=null,"long paths support both writing and replacing a cache entry");
        bool cancelled=false;
        try{CacheFile.Write(target,output=>output.WriteByte(43),new CancellationToken(true));}catch(OperationCanceledException){cancelled=true;}
        Assert(cancelled && File.ReadAllBytes(target).SequenceEqual(sample) && !Directory.EnumerateFiles(folder,"*.tmp").Any(),
            "discarded replacement leaves the previous poster intact with no staging file");
        var normal=Posters.Location(root,key);
        if(Path.GetFileNameWithoutExtension(normal).Length==64){
            var moved=Path.Combine(root,Path.GetFileName(file));
            File.Copy(file,moved);
            Assert(Posters.Get(root,key,false)!=null && Posters.Location(root,key)==moved,
                "moving a compact cache to a shorter path preserves the offline image");
            CacheFile.Write(normal,output=>output.Write(sample,0,sample.Length));
            Assert(Posters.Location(root,key)==normal && Posters.Get(root,key,false)!=null,
                "the original full-length key wins in an ordinary install");
        }
        var catalogue=new BookCatalog{Id=317,Title="星河",Native="星河"};
        catalogue.Save(deep,catalogue.Title);
        Assert(BookCatalog.Cached(deep,catalogue.Title).Id==317 && AirQuarter.Load(deep,DateTime.Today.Year,(DateTime.Today.Month-1)/3+1)!=null,
            "both book and season catalogues remain readable under a deep install path");
    }
    static void SeasonCoverTests(){
        // A frozen bitmap is safe to pass between the simulated image service and the dispatcher.
        var app=Isolated();
        MakeSeasonCache(app.SeasonDir,DateTime.Today);
        var image=App.CachedShows(app.SeasonDir,DateTime.Today,0).Shows[0].Cover;
        app.win.Close();
        var rows=Enumerable.Range(1,22).Select(id=>new Airing{Id=id}).ToArray();
        var hits=new int[rows.Length+1];
        int busy=0,peak=0,canceled=0,published=0;
        var sync=new object();
        Func<Airing,bool,CancellationToken,BitmapImage> load=(row,web,stop)=>{
            if(!web)return row.Id==10?image:null;
            lock(sync){
                hits[row.Id]++;
                peak=Math.Max(peak,++busy);
            }
            try{
                if(row.Id<=8){
                    if(stop.WaitHandle.WaitOne(5000))Interlocked.Increment(ref canceled);
                    return image; // Simulate a late response, even after cancellation.
                }
                if(row.Id==15)return null;
                Thread.Sleep(26);
                return image;
            }finally{lock(sync)busy--;}
        };
        using(var queue=new SeasonCovers(load,batch=>published+=batch.Length)){
            queue.SetViewport(rows.Take(8).ToArray(),6,true);
            WaitFor(()=>Volatile.Read(ref peak)==SeasonCovers.Concurrency,4);
            Assert(peak==SeasonCovers.Concurrency,"concurrent calendar loads stay within the CDN limit");
            queue.SetViewport(rows.Skip(8).Take(8).ToArray(),5,true);
            WaitFor(()=>rows[12].Cover!=null && rows[14].ArtAttempts==2 && rows[15].Cover!=null,4);
            Assert(canceled==SeasonCovers.Concurrency && rows.Take(8).All(s=>s.Cover==null),
                "jump cancels stale requests and ignores their late results");
            Assert(hits[10]==0 && rows[9].Cover!=null && rows[14].Cover==null && rows[15].Cover!=null,
                "cached and absent artwork do not block other visible or prefetched posters");
            Assert(peak==SeasonCovers.Concurrency && hits.Skip(9).Max()==1 && published==6,
                "no duplicate requests when new posters finish together");
            queue.SetViewport(rows.Skip(16).ToArray(),3,false);
            WaitFor(()=>rows.Last().CacheChecked,3);
            Assert(rows.Last().CacheChecked && hits.Skip(17).Sum()==0,"offline mode reads only local cache");
            queue.SetViewport(rows.Skip(16).ToArray(),3,true);
            WaitFor(()=>rows[18].Cover!=null,2);
            Assert(rows[18].Cover!=null,"returning online resumes cache misses");
        }

        var first=rows[0];first.ClearArtAttempt();
        int attempts=0;
        using(var queue=new SeasonCovers((row,web,stop)=>{
            if(!web)return null;
            if(Interlocked.Increment(ref attempts)==1)throw new IOException("temporary");
            return image;
        },batch=>{})){
            queue.SetViewport(new[]{first},1,true);
            WaitFor(()=>first.ArtAttempts==1,2);
            Assert(first.Cover==null && first.RetryArtAt>DateTime.UtcNow,"transient image failure backs off instead of spinning");
            first.RetryArtAt=DateTime.MinValue;
            queue.SetViewport(new[]{first},1,true);
            WaitFor(()=>first.Cover!=null,2);
            Assert(first.Cover!=null && attempts==2,"one retry recovers the poster");
        }
        ProgressiveCalendar();
    }
    static string SeasonPage(int offset,int count,int total){
        var data=Enumerable.Range(offset+1,count).Select(id=>new{
            id=id,type=2,name_cn="七月作品 "+id,date="2024-07-01",platform="TV",eps=12
        });
        return new JavaScriptSerializer().Serialize(new{offset=offset,total=total,data=data});
    }
    static void ProgressiveCalendar(){
        var app=Isolated();
        app.db.OfflineCovers=app.db.OfflineHints=app.db.ReduceMotion=true;
        app.win.WindowState=WindowState.Normal;app.win.Width=1110;app.win.Height=710;
        app.win.ShowInTaskbar=false;app.win.ShowActivated=false;app.win.Opacity=0;
        var file=AirQuarter.FileFor(app.SeasonDir,2024,3);
        var gate=new ManualResetEventSlim();
        var list=app.UI<ListBox>("SeasonGrid");
        var refresh=app.UI<Button>("SyncCalendar");
        int requests=0;
        app.calendarRequest=(url,json)=>{
            Interlocked.Increment(ref requests);
            if(url.EndsWith("offset=0"))return SeasonPage(0,20,60);
            if(!gate.Wait(5000))throw new IOException("delayed");
            return url.EndsWith("offset=20")?SeasonPage(20,20,60):SeasonPage(40,20,60);
        };
        try{
            app.win.Show();
            app.SelectQuarter(2024,3);
            app.UI<TabControl>("Tabs").SelectedIndex=App.CalendarPage;
            WaitFor(()=>list.Items.Count==20 && App.FindScroll(list)!=null && App.FindScroll(list).ScrollableHeight>0,4);
            Assert(list.Items.Count==20 && !refresh.IsEnabled && !File.Exists(file),"first page is usable before the last page and is never the saved quarter");
            var source=list.ItemsSource;
            var scroll=App.FindScroll(list);
            list.SelectedIndex=12;
            scroll.ScrollToVerticalOffset(200);
            WaitFor(()=>scroll.VerticalOffset>0,2);
            double before=scroll.VerticalOffset;
            gate.Set();
            WaitFor(()=>list.Items.Count==60 && refresh.IsEnabled,5);
            Assert(requests==3 && list.ItemsSource==source && list.SelectedIndex==12 && before>0 &&
                Math.Abs(scroll.VerticalOffset-before)<1,"later pages append without moving the selection or scrolling to the top");
            Assert(AirQuarter.Load(app.SeasonDir,2024,3).Shows.Count==60,"only a complete quarter is committed to disk");
            scroll.ScrollToEnd();
            WaitFor(()=>Math.Abs(scroll.VerticalOffset-scroll.ScrollableHeight)<1,2);
            scroll.ScrollToVerticalOffset(scroll.ScrollableHeight-120);
            WaitFor(()=>scroll.VerticalOffset<scroll.ScrollableHeight-50,2);
            int visible;
            var up=PosterWall.NearViewport<Airing>(list,out visible);
            Assert(visible>0 && up.Length>visible && up[visible].Id<up[0].Id && up.Length-visible<=30,
                "look-ahead changes direction when scrolling up and stays bounded");
            scroll.ScrollToTop();
            WaitFor(()=>scroll.VerticalOffset==0,2);
            var down=PosterWall.NearViewport<Airing>(list,out visible);
            Assert(visible>0 && down.Length>visible && down[visible].Id>down[visible-1].Id &&
                list.ItemContainerGenerator.ContainerFromIndex(59)==null,"downward prefetch keeps offscreen items virtualized");
            app.calendarRequest=(url,json)=>{throw new IOException("offline");};
            app.LoadCalendar(true);
            WaitFor(()=>refresh.IsEnabled,3);
            Assert(list.Items.Count==60 && AirQuarter.Load(app.SeasonDir,2024,3).Shows.Count==60,
                "refresh failure keeps the complete offline quarter");
        }finally{gate.Set();app.win.Close();}
    }
}
