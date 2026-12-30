using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

partial class Tests {
    sealed class CoverReply : WebResponse {
        public bool Closed;
        public override void Close(){Closed=true;}
    }
    static void CoverFallbackTests(){
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(40,50,96,96,System.Windows.Media.PixelFormats.Bgra32,null,new byte[8000],160)));
        byte[] bytes;
        using(var output=new MemoryStream()){png.Save(output);bytes=output.ToArray();}
        foreach(int code in new[]{404,410,502,504,403,429,0}){
            int calls=0;
            const string url="https://lain.bgm.tv/r/400/pic/cover/l/ab/cd/55_mock.jpg";
            byte[] data;BitmapImage result=null;
            try{
                result=Posters.ReadCover(url,350,CancellationToken.None,(candidate,token)=>{
                    if(++calls>1)return bytes;
                    if(code==0)throw new InvalidDataException("cover too large");
                    var reply=new CoverReply();
                    var error=new WebException("mock",null,WebExceptionStatus.ProtocolError,reply);
                    Source.CloseCoverResponse(error,code);
                    Assert(reply.Closed,"error response is released: "+code);
                    throw error;
                },out data);
            }catch(WebException){if(code!=403 && code!=429)throw;}
            bool blocked=code==403 || code==429;
            Assert(blocked?calls==1 && result==null:calls==2 && result!=null,
                "disposed cover reply respects fallback, refusal and rate limit: "+code);
        }
    }
    static void PosterPathTests(){
        CoverFallbackTests();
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
        var revision=new Airing{Id=2,Image="https://lain.bgm.tv/r/400/pic/cover/l/ab/cd/2_new.jpg"};
        File.WriteAllText(Path.ChangeExtension(target,".src"),"https://lain.bgm.tv/pic/cover/l/ab/cd/2_old.jpg");
        Assert(revision.LoadArt(deep,false)!=null && revision.ReplaceArt,"a revised image can be refreshed without losing offline artwork");
        File.WriteAllText(Path.ChangeExtension(target,".src"),Posters.Original(revision.Image));
        revision.Image=revision.Image.Replace("400","800");
        Assert(revision.LoadArt(deep,false)!=null && !revision.ReplaceArt,"a size change alone reuses the cached edition");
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
        SeasonPagingTests();
        // A frozen bitmap is safe to pass between the simulated image service and the dispatcher.
        var app=Isolated();
        MakeSeasonCache(app.SeasonDir,DateTime.Today);
        var image=App.CachedShows(app.SeasonDir,DateTime.Today,0).Shows[0].Cover;
        app.win.Close();
        var disk=Enumerable.Range(1,15).Select(id=>new Airing{Id=id}).ToArray();
        int reads=0,maxReads=0;
        var diskLock=new object();
        using(var gate=new ManualResetEventSlim())
        using(var queue=new SeasonCovers((row,web,token)=>{
            if(web)return image;
            lock(diskLock){maxReads=Math.Max(maxReads,++reads);}
            try{
                if(row.Id==1)gate.Wait(4500);
                return row.Id==3?null:image;
            }finally{lock(diskLock)reads--;}
        },batch=>{})){
            try{
                queue.SetViewport(disk,disk.Length,true);
                WaitFor(()=>disk[2].Cover!=null && disk.Last().Cover!=null,3);
                Assert(disk[0].Cover==null && disk.Skip(1).All(r=>r.Cover!=null) &&
                    maxReads>1 && maxReads<=SeasonCovers.DiskConcurrency,
                    "one delayed disk read cannot hold the following cached rows or a web fallback");
            }finally{gate.Set();}
            WaitFor(()=>disk[0].Cover!=null,2);
            Assert(disk[0].Cover==image,"the delayed poster joins the existing viewport");
        }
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
        WarmCalendarTests();
        ProgressiveCalendar();
        ColdQuarterSwitch();
        ScrollingCalendar(image);
        var changed=new Airing{Id=700,Image="first"};
        int requests=0;
        using(var gate=new ManualResetEventSlim())
        using(var queue=new SeasonCovers((r,web,token)=>{
            if(!web)return null;
            if(Interlocked.Increment(ref requests)==1){gate.Wait(3000);return image;}
            return null;
        },batch=>{})){
            queue.SetViewport(new[]{changed},1,true);
            WaitFor(()=>Volatile.Read(ref requests)==1,2);
            changed.Image="updated";gate.Set();
            WaitFor(()=>changed.ArtAttempts==2,3);
            Assert(changed.Cover==null && requests==2,"a late image from an outdated URL never replaces a corrected poster");
        }
    }
    static void ScrollingCalendar(BitmapImage image){
        var app=Isolated();
        app.db.OfflineCovers=app.db.OfflineHints=app.db.ReduceMotion=true;
        app.win.WindowState=WindowState.Normal;app.win.Width=1360;app.win.Height=800;
        app.win.ShowActivated=false;app.win.ShowInTaskbar=false;app.win.Opacity=0;
        var grid=app.UI<ListBox>("SeasonGrid");
        var sync=app.UI<Button>("SyncCalendar");
        foreach(int q in new[]{1,2}){
            var page=new AirQuarter{Year=2024,Quarter=q,TagsRequested=true};
            for(int i=0;i<160;i++)page.Shows.Add(new Airing{Id=q*1000+i,Title="节目 "+q+"-"+i,Platform="TV",
                Date=q==1?"2024-01-15":"2024-04-15"});
            page.Save(app.SeasonDir);
        }
        app.calendarRequest=(u,b)=>{throw new IOException("unexpected fetch");};
        try{
            app.win.Show();app.SelectQuarter(2024,1);
            app.UI<TabControl>("Tabs").SelectedIndex=App.CalendarPage;
            WaitFor(()=>sync.IsEnabled && grid.ItemContainerGenerator.ContainerFromIndex(0)!=null,3);
            var wall=PosterWall.Find(grid);
            var first=(ListBoxItem)grid.ItemContainerGenerator.ContainerFromIndex(0);
            var art=((Grid)PosterLight(first).Parent).Children.OfType<Border>().Single(b=>Object.Equals(b.Tag,"CalendarArt"));
            art.BeginAnimation(UIElement.OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(.2,.2,TimeSpan.FromSeconds(10)));
            for(int i=0;i<12;i++){wall.SetVerticalOffset(wall.VerticalOffset+108);grid.UpdateLayout();}
            int index=grid.ItemContainerGenerator.IndexFromContainer(first);
            Assert(index>0 && first.Content==grid.Items[index] && !first.IsSelected && art.Opacity==1,
                "wheel scrolling reuses the original visual without carrying its selection or fade");
            int visible;
            var incoming=PosterWall.NearViewport<Airing>(grid,out visible,true);
            var normal=PosterWall.NearViewport<Airing>(grid,out visible);
            Assert(incoming[0].Id>normal[0].Id && incoming.Take(visible).OrderBy(r=>r.Id).SequenceEqual(normal.Take(visible)),
                "incoming rows get priority without dropping any visible artwork");
            grid.SelectedIndex=wall.TopIndex+2;
            var selected=grid.SelectedItem;
            double top=wall.VerticalOffset;
            app.SelectQuarter(2024,2);
            WaitFor(()=>sync.IsEnabled && grid.Items.Count==160,3);
            Assert(wall.VerticalOffset==0 && ((Airing)grid.Items[0]).Id==2000,"a different quarter starts at the top");
            app.SelectQuarter(2024,1);
            WaitFor(()=>sync.IsEnabled && grid.SelectedItem==selected && Math.Abs(wall.VerticalOffset-top)<1,3);
            Assert(grid.SelectedItem==selected && Math.Abs(wall.VerticalOffset-top)<1,"switching back restores selection and the partially visible row");
            // Exceed the retained artwork limit so the next visit must reload the XML.
            foreach(var row in grid.Items.Cast<Airing>().Take(97))row.Cover=image;
            app.SelectQuarter(2024,2);
            WaitFor(()=>sync.IsEnabled && grid.Items.Count==160 && ((Airing)grid.Items[0]).Id==2000,3);
            app.SelectQuarter(2024,1);
            WaitFor(()=>sync.IsEnabled && grid.Items.Count==160 && ((Airing)grid.Items[0]).Id==1000,3);
            grid.UpdateLayout();
            var restored=grid.SelectedItem as Airing;
            Assert(restored!=null && restored!=selected && restored.Id==((Airing)selected).Id && Math.Abs(wall.VerticalOffset-top)<1,
                "returning to a large quarter restores selection and partial scroll after reloading from disk");
            wall.SetVerticalOffset(wall.VerticalOffset-108);grid.UpdateLayout();
            var source=(System.Collections.ObjectModel.ObservableCollection<Airing>)grid.ItemsSource;
            source.RemoveAt(wall.TopIndex+1);
            source.Move(wall.TopIndex+2,wall.TopIndex);
            grid.UpdateLayout();
            Assert(PosterWall.Visible<Airing>(grid).All(r=>grid.Items.Contains(r) &&
                ((ListBoxItem)grid.ItemContainerGenerator.ContainerFromItem(r)).DataContext==r),
                "recycling retains correct bindings across reverse scroll, removal and move");
            app.SelectQuarter(2024,2);
            WaitFor(()=>sync.IsEnabled && grid.Items.Count==160 && ((Airing)grid.Items[0]).Id==2000,3);
            app.UI<ComboBox>("AirOrder").SelectedIndex=2;
            app.SelectQuarter(2024,1);
            WaitFor(()=>sync.IsEnabled && grid.Items.Count==160 && ((Airing)grid.Items[0]).Id==1000,3);
            grid.UpdateLayout();
            Assert(grid.SelectedIndex==0 && wall.VerticalOffset==0,"changing sort order invalidates the previous position");
            int skipped=0;
            app.calendarRequest=(url,json)=>{
                if(json.Contains("2024-10-01") && !json.Contains("2024-07-01"))Interlocked.Increment(ref skipped);
                return SeasonPage(0,12,12);
            };
            app.SelectQuarter(2024,3);
            app.SelectQuarter(2024,4);
            app.SelectQuarter(2024,3);
            WaitFor(()=>sync.IsEnabled && grid.Items.Count==12,4);
            Assert(skipped==0 && grid.Items.Count==12 && !File.Exists(AirQuarter.FileFor(app.SeasonDir,2024,4)),
                "rapid keyboard changes skip an intermediate uncached season");
        }finally{app.win.Close();}
    }
    static void ColdQuarterSwitch(){
        var app=Isolated();
        app.db.OfflineCovers=app.db.OfflineHints=app.db.ReduceMotion=true;
        app.win.WindowState=WindowState.Normal;app.win.Width=1420;app.win.Height=880;
        app.win.ShowInTaskbar=false;app.win.ShowActivated=false;app.win.Opacity=0;
        var list=app.UI<ListBox>("SeasonGrid");
        var refresh=app.UI<Button>("SyncCalendar");
        var release=new ManualResetEventSlim();
        var stale=new ManualResetEventSlim();
        bool yielded=false;
        list.LayoutUpdated+=delegate{
            if(list.Items.Count==20 && list.ItemContainerGenerator.ContainerFromIndex(0)!=null &&
                list.ItemContainerGenerator.ContainerFromIndex(5)==null)yielded=true;
        };
        app.calendarRequest=(url,json)=>{
            bool old=json.Contains("2024-04-01");
            int offset=AirOffset(url);
            if(offset!=0){
                if(old)stale.Set();
                if(!release.Wait(5000))throw new IOException("delayed page");
            }
            string date=old?"2024-04-10":offset==0?"2024-07-22":"2024-07-11";
            return SeasonPage(offset,20,40).Replace("2024-07-01",date);
        };
        try{
            app.win.Show();
            app.UI<ComboBox>("AirOrder").SelectedIndex=2;
            app.SelectQuarter(2024,2);
            app.UI<TabControl>("Tabs").SelectedIndex=App.CalendarPage;
            WaitFor(()=>stale.IsSet && list.Items.Count==20,3);
            Assert(stale.IsSet && yielded,"a new quarter yields between card layouts while all page items are available");
            app.SelectQuarter(2024,3);
            WaitFor(()=>list.Items.Count==20 && ((Airing)list.Items[0]).Date=="2024-07-22",3);
            var source=list.ItemsSource;
            var selected=list.SelectedItem;
            release.Set();
            WaitFor(()=>refresh.IsEnabled && list.Items.Count==40,4);
            Assert(selected!=null && list.ItemsSource==source && list.SelectedItem==selected &&
                list.Items.Cast<Airing>().Select(x=>x.Id).SequenceEqual(Enumerable.Range(21,20).Concat(Enumerable.Range(1,20))),
                "earlier air dates insert into the same list without replacing the selection");
            Assert(list.Items.Cast<Airing>().All(x=>x.Date.StartsWith("2024-07")) &&
                !File.Exists(AirQuarter.FileFor(app.SeasonDir,2024,2)) && AirQuarter.Load(app.SeasonDir,2024,3).Shows.Count==40,
                "a late reply from the previous quarter cannot replace or save the new selection");
            list.SelectedIndex=39;
            list.ScrollIntoView(list.SelectedItem);
            WaitFor(()=>list.ItemContainerGenerator.ContainerFromIndex(39)!=null,2);
            Assert(list.ItemContainerGenerator.ContainerFromIndex(39)!=null,"explicit navigation reaches items beyond the first layout slice");
        }finally{release.Set();app.win.Close();}
    }
    static void WarmCalendarTests(){
        var app=Isolated();
        var today=DateTime.Today;var prior=today.AddMonths(-3);
        MakeSeasonCache(app.SeasonDir,today);
        MakeSeasonCache(app.SeasonDir,prior);
        var q=(today.Month-1)/3+1;
        var current=AirQuarter.Load(app.SeasonDir,today.Year,q);
        current.TagsRequested=true;current.Save(app.SeasonDir);
        app.db.OfflineHints=app.db.OfflineCovers=app.db.ReduceMotion=true;
        int requests=0;
        app.calendarRequest=(url,body)=>{Interlocked.Increment(ref requests);throw new IOException("unexpected web request");};
        app.win.WindowState=WindowState.Normal;app.win.Width=1320;app.win.Height=800;
        app.win.ShowActivated=false;app.win.ShowInTaskbar=false;app.win.Opacity=0;
        var grid=app.UI<ListBox>("SeasonGrid");
        var sync=app.UI<Button>("SyncCalendar");
        try{
            app.win.Show();
            WaitFor(()=>grid.Items.Count>0,4);
            var prepared=grid.Items.Cast<Airing>().FirstOrDefault(r=>r.Cover!=null);
            Assert(prepared!=null && requests==0 && !grid.IsVisible,"home prepares cached calendar cards without a web request");
            app.UI<TabControl>("Tabs").SelectedIndex=App.CalendarPage;
            WaitFor(()=>grid.IsVisible && sync.IsEnabled,3);
            Assert(grid.Items.Contains(prepared) && grid.SelectedItem!=null && requests==0,
                "the first calendar layout keeps the prepared rows and a real selection");
            app.SelectQuarter(prior.Year,(prior.Month-1)/3+1);
            WaitFor(()=>sync.IsEnabled,3);
            Assert(sync.IsEnabled && !grid.Items.Contains(prepared),"a different quarter does not show the previous season's objects");
            app.SelectQuarter(today.Year,q);
            WaitFor(()=>sync.IsEnabled,3);
            Assert(grid.Items.Contains(prepared) && prepared.Cover!=null && requests==0,
                "returning to the previous complete quarter reuses the decoded covers");
        }finally{app.win.Close();}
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
            WaitFor(()=>PosterWall.Find(list)!=null,3);
            var emptyWall=PosterWall.Find(list);
            Assert(emptyWall!=null && !list.IsVisible && list.ItemsSource==null && list.SelectedIndex==-1 &&
                requests==0 && !File.Exists(file),
                "idle calendar layout prepares an empty wall without fetching or binding a quarter");
            app.SelectQuarter(2024,3);
            app.UI<TabControl>("Tabs").SelectedIndex=App.CalendarPage;
            Assert(list.ItemsSource==null && list.SelectedIndex==-1 && !refresh.IsEnabled &&
                app.UI<Border>("AirFooter").Visibility==Visibility.Collapsed &&
                app.UI<TextBlock>("CalendarCount").Text=="正在加载…",
                "first uncached open shows loading controls without binding a throwaway list");
            WaitFor(()=>list.Items.Count==20 && App.FindScroll(list)!=null && App.FindScroll(list).ScrollableHeight>0,4);
            Assert(PosterWall.Find(list)==emptyWall,"the first results reuse the prepared calendar wall");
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
            list.SelectedIndex=0;
            scroll.ScrollToEnd();
            WaitFor(()=>scroll.VerticalOffset>0 && list.ItemContainerGenerator.ContainerFromIndex(0)==null,2);
            var first=(Airing)list.SelectedItem;
            first.ClearArtAttempt();
            first.Title="被放逐的作弊赋予魔术师享受随心所欲的第二人生。";
            Press(app,"AirMore");
            var heading=app.UI<TextBlock>("DetailTitle");
            WaitFor(()=>first.CacheChecked && heading.ActualHeight>0,3);
            Assert(first.CacheChecked && list.ItemContainerGenerator.ContainerFromIndex(0)==null,
                "opening an offscreen selection also queues the detail cover");
            Assert(heading.Text==first.Title && (heading.ActualHeight<40 || heading.Padding.Right>42),
                "a long detail title stays together or balances across two lines");
            Press(app,"AirClose");
            app.calendarRequest=(url,json)=>{throw new IOException("offline");};
            app.LoadCalendar(true);
            WaitFor(()=>refresh.IsEnabled,3);
            Assert(list.Items.Count==60 && AirQuarter.Load(app.SeasonDir,2024,3).Shows.Count==60,
                "refresh failure keeps the complete offline quarter");
        }finally{gate.Set();app.win.Close();}
    }
}
