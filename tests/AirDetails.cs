using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Web.Script.Serialization;

partial class Tests {
    static void AirDetailTests(){
        var item=Airing.From(new Subject{id=48,type=2,name_cn="雨の日",name="雨の日",date="2024-07-01",platform="TV",summary="只在星期四放送",
            rating=new BangumiScore{score=7.6,total=35,rank=45},
            infobox=new[]{new Subject.Info{key="放送星期",value="星期四"},new Subject.Info{key="导演",value="夏"}}});
        var other=new Airing{Id=98,Date="2024-07-02",Title="星河",Platform="WEB"};
        Assert(item.Weekday==4 && item.DayLabel=="周四" && other.Weekday==2 && other.DayLabel=="周二首播",
            "broadcast weekday outranks premiere and the fallback is labeled");
        var second=new Subject{id=51,type=2,name_cn="星河 第二季",platform="TV",rating=new BangumiScore{total=1680,score=8.1}};
        var first=new Subject{id=50,type=2,name_cn="星河",platform="TV",rating=new BangumiScore{total=2020,score=7.4}};
        var ambiguous=new Subject{id=52,type=2,name_cn="星河",platform="TV",rating=new BangumiScore{total=2,score=9}};
        var picks=new[]{second,first,ambiguous};
        Assert(App.MatchScore(new Entry{Title="星河",Number="1"},picks)==null &&
            App.MatchScore(new Entry{Title="星河",Number="1",SubjectId=50},picks)==first &&
            App.MatchScore(new Entry{Title="星河 第二季",Number="2"},picks)==second,
            "scores require a unique matching title and season or the exact subject id");
        Assert(other.ScoreText=="" && new BangumiScore{total=0,score=8}.Stars=="" && new BangumiScore{total=55,score=10.5}.Stars=="" &&
            first.rating.Label.Contains("2,020") && second.ScoreText=="8.1","blank invalid ratings, format the score and participant count");
        var app=Isolated();app.db.OfflineCovers=app.db.ReduceMotion=true;app.db.OfflineHints=true;
        var quarter=new AirQuarter{Year=2024,Quarter=3,Shows=new System.Collections.Generic.List<Airing>{item,other}};
        quarter.Save(app.SeasonDir);app.SelectQuarter(2024,3);
        var tabs=app.UI<TabControl>("Tabs");tabs.SelectedIndex=App.CalendarPage;
        var list=app.UI<ListBox>("SeasonGrid");app.UI<RadioButton>("AirDay4").IsChecked=true;
        Assert(list.Items.Count==1 && ((Airing)list.SelectedItem).Id==item.Id,"weekday filters the loaded season without a request");
        Press(app,"AirMore");
        Assert(app.UI<Grid>("AirLayer").Visibility==Visibility.Visible && app.UI<TextBlock>("DetailStory").Text==item.Synopsis &&
            app.UI<TextBlock>("DetailStaff").Text.Contains("夏"),"offline quarter restores cached detail and staff");
        var disclosure=app.UI<Expander>("DetailFurther");
        Assert(app.UI<TextBlock>("DetailScore").Text=="Bangumi  ★ 7.6" && !disclosure.IsExpanded &&
            app.UI<TextBlock>("DetailFurtherText").Text.Contains("35 人") && ((Airing)list.SelectedItem).ScoreText=="★ 7.6",
            "rating stays prominent and the exact cached vote count is available on demand");
        const string translation="只在星期四放送",sourceText="第１話\n木曜日に放送します。";
        var cached=(Airing)list.SelectedItem;
        var raw=translation+"\n\n[简介原文]\n"+sourceText;
        Press(app,"AirClose");cached.Synopsis=raw;Press(app,"AirMore");
        Assert(cached.Synopsis==raw && app.UI<TextBlock>("DetailStory").Text==translation && !disclosure.IsExpanded &&
            app.UI<TextBlock>("DetailFurtherText").Text.EndsWith(sourceText) && !app.UI<TextBlock>("DetailFurtherText").Text.Contains("[简介原文]"),
            "the sheet keeps the translation first and a clean original in the collapsed section without editing the cached summary");
        cached.Synopsis=item.Synopsis;
        disclosure.IsExpanded=true;
        Func<string,string,bool> hasMarks=(watch,want)=>new[]{"Air","Detail"}.All(prefix=>
            (string)app.UI<Button>(prefix+"Watch").Content==watch && (string)app.UI<Button>(prefix+"Want").Content==want);
        Assert(hasMarks("＋ 追番","＋ 想看") && (string)app.UI<Button>("SeasonWait").Content=="＋ 等 BD",
            "all three unused actions have a plus on the poster sheet and the footer matches");
        Press(app,"DetailWant");
        Assert(hasMarks("＋ 追番","✓ 想看"),"wish changes both action rows to a tick");
        Press(app,"DetailWant");
        Assert(hasMarks("＋ 追番","＋ 想看") && app.db.Marks.Count==0,"cancelling a wish restores the plus");
        Press(app,"DetailWatch");
        Assert(hasMarks("✓ 在追","＋ 想看"),"following leaves the other action available with a plus");
        Press(app,"DetailWant");Press(app,"AirClose");
        Assert(((Airing)list.SelectedItem).WatchLabel=="想看" && app.ReopenSample().db.Marks.Single().Want,"calendar bookmark is live and persistent");
        app.UI<RadioButton>("AirDay2").IsChecked=true;Press(app,"AirMore");
        Assert(app.UI<TextBlock>("DetailTitle").Text=="星河" && !app.UI<TextBlock>("DetailStory").Text.Contains("星期四"),"legacy cached item never displays previous details");
        Assert(app.UI<TextBlock>("DetailScore").Visibility==Visibility.Collapsed && !disclosure.IsExpanded &&
            disclosure.Visibility==Visibility.Collapsed && app.UI<TextBlock>("DetailFurtherText").Text=="","opening an unrated entry removes the previous rating and disclosure");
        Press(app,"AirClose");
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var gate=new ManualResetEventSlim();var finished=new ManualResetEventSlim();
        app.db.OfflineHints=false;
        app.detailsRequest=url=>{
            if(!gate.Wait(4000))throw new IOException();
            finished.Set();
            return new JavaScriptSerializer().Serialize(new Subject{id=98,type=2,summary="旧回复",name="星河"});
        };
        Press(app,"AirMore");Press(app,"AirClose");
        app.UI<RadioButton>("AirDay4").IsChecked=true;Press(app,"AirMore");
        gate.Set();WaitFor(()=>finished.IsSet,2);PumpMotion(60);
        Assert(finished.IsSet && app.UI<TextBlock>("DetailStory").Text==item.Synopsis,"late response cannot change the next open poster");
        Press(app,"AirClose");
        app.UI<RadioButton>("AirDay2").IsChecked=true;Press(app,"AirMore");
        WaitFor(()=>app.UI<TextBlock>("DetailStory").Text=="旧回复",3);
        Assert(AirQuarter.Load(app.SeasonDir,2024,3).Shows.Single(x=>x.Id==98).Synopsis=="旧回复","older cache can fill the selected synopsis by exact subject");
        Press(app,"AirClose");
        var args=Environment.GetCommandLineArgs();
        if(!args.Contains("--broadcast"))return;
        var client=Isolated();
        client.db.OfflineHints=client.db.OfflineCovers=true;client.db.ReduceMotion=true;
        var fresh=AirQuarter.Fetch(2026,4,Source.Request);
        Console.WriteLine("Bangumi 2026 Q4 "+fresh.Shows.Count+" broadcasts="+fresh.Shows.Count(x=>x.BroadcastDay>0)+" summaries="+fresh.Shows.Count(x=>!String.IsNullOrEmpty(x.Synopsis)));
        Assert(fresh.Shows.Count>20 && fresh.Shows.Any(x=>x.Title.Contains("FX战士久留美")),"live quarter contains the requested title");
        fresh.Save(client.SeasonDir);
        client.SelectQuarter(2026,4);
        tabs=client.UI<TabControl>("Tabs");tabs.SelectedIndex=App.CalendarPage;
        list=client.UI<ListBox>("SeasonGrid");
        foreach(var entry in list.Items.Cast<Airing>().Take(65)){
            try{entry.Cover=entry.LoadArt(Path.GetFullPath("build/season-test/Data/Seasons"),false);}catch(IOException){}
        }
        var root=(FrameworkElement)client.win.Content;
        var frame=client.UI<CheckBox>("Frameless");
        frame.IsChecked=true;frame.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        client.win.WindowState=WindowState.Normal;client.win.Width=1460;client.win.Height=918;
        // This render-only window must never intercept clicks on the desktop.
        client.win.IsHitTestVisible=false;
        client.win.Opacity=0;client.win.ShowInTaskbar=false;client.win.ShowActivated=false;client.win.Show();
        try{
            Action<string> capture=name=>{
                client.win.UpdateLayout();PumpMotion(120);
                Draw(root,(int)Math.Ceiling(root.ActualWidth),(int)Math.Ceiling(root.ActualHeight),name);
            };
            capture("quarter-wall");
            if(args.Contains("--render")){
                if(!App.Dark)Press(client,"ThemeFlip");
                var filters=client.UI<System.Windows.Controls.Primitives.Popup>("AirFilterMenu");
                var panel=client.UI<Border>("AirFilterSurface");
                InvisiblePopup(filters);
                Press(client,"AirFacets");WaitFor(()=>filters.IsOpen && panel.IsVisible,3);
                if(args.Contains("--covers"))client.db.OfflineCovers=false;
                PickAir(client,"AirOrigins","小说改");PickAir(client,"AirThemes","奇幻");
                panel.UpdateLayout();
                var matches=list.Items.Cast<Airing>().ToList();
                Assert(matches.Count>0 && matches.All(x=>x.CalendarLabels.Origin=="小说改" && x.CalendarLabels.Themes.Split('|').Contains("奇幻")),
                    "live origin and topic intersection agrees with the visible posters");
                Draw(panel,(int)panel.Width,(int)Math.Ceiling(panel.ActualHeight),"calendar-filters-live");
                Press(client,"AirFilterDone");
                if(args.Contains("--covers")){
                    WaitFor(()=>matches.Take(14).All(x=>x.Cover!=null),15);
                    Console.WriteLine("Filtered viewport covers "+matches.Take(14).Count(x=>x.Cover!=null)+" / "+Math.Min(14,matches.Count));
                    client.db.OfflineCovers=true;
                }
                capture("quarter-filtered");
                Press(client,"AirFilterClear");PickAir(client,"AirFormats","TV / WEB");
            }
            var order=client.UI<ComboBox>("AirOrder");
            order.SelectedIndex=1;
            var scores=list.Items.Cast<Airing>().Select(x=>x.Rating!=null && x.Rating.Available?x.Rating.score:0).ToArray();
            Assert(scores.Count(x=>x>0)>10 && scores.SequenceEqual(scores.OrderByDescending(x=>x)),"real Bangumi ratings sort descending with unrated results last");
            order.SelectedIndex=2;
            var dates=list.Items.Cast<Airing>().Select(x=>x.Date).ToArray();
            Assert(dates.SequenceEqual(dates.OrderBy(x=>x)),"premiere sort is chronological");
            order.SelectedIndex=0;
            client.UI<RadioButton>("AirDay4").IsChecked=true;
            PickAir(client,"AirFormats","TV");
            client.UI<TextBox>("SeasonQuery").Text="FX战士";client.win.UpdateLayout();
            var chosen=list.Items.Cast<Airing>().Single();
            Assert(chosen.Title.Contains("FX战士久留美") && chosen.Total==12 && chosen.BroadcastDay==4,"live intersection of TV + Thursday + query returns the correct twelve-episode season");
            var container=(ListBoxItem)list.ItemContainerGenerator.ContainerFromItem(chosen);
            var tile=Descendants<Button>(container).Single(b=>b.DataContext==chosen);
            tile.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));client.win.UpdateLayout();
            var sheet=client.UI<Grid>("AirLayer");
            Assert(sheet.IsVisible && client.UI<TextBlock>("DetailStory").Text.Length>70 && client.UI<TextBlock>("DetailLine").Text.Contains("周四"),
                "click a real poster to read metadata and the weekly broadcast day");
            var parts=chosen.Synopsis.Split(new[]{"[简介原文]"},2,StringSplitOptions.None);
            if(parts.Length==2)Assert(client.UI<TextBlock>("DetailStory").Text==parts[0].Trim() &&
                client.UI<TextBlock>("DetailFurtherText").Text.EndsWith(parts[1].Trim()),
                "live Bangumi translation and full original land in distinct fields");
            var scored=client.UI<TextBlock>("DetailScore");
            Console.WriteLine("Live subject "+chosen.Id+" "+chosen.Title+" "+chosen.ScoreHint);
            Assert(chosen.Rating!=null && chosen.Rating.Available && scored.IsVisible && scored.Text=="Bangumi  "+chosen.ScoreText &&
                client.UI<TextBlock>("DetailFurtherText").Text.Contains(chosen.Rating.Label) && !client.UI<Expander>("DetailFurther").IsExpanded &&
                Descendants<TextBlock>(tile).Any(t=>t.Text==chosen.ScoreText && t.IsVisible),
                "real public score and count from the same subject appear on poster and sheet");
            if(!App.Dark)Press(client,"ThemeFlip");
            capture("quarter-actions-dark");
            Press(client,"DetailWant");capture("quarter-actions-wish");
            Press(client,"DetailWatch");capture("quarter-detail");
            client.win.Width=1000;client.win.Height=650;PumpMotion(150);
            capture("quarter-detail-small");
            var action=client.UI<Button>("DetailFind");
            var bottomRight=action.TransformToAncestor(root).Transform(new Point(action.ActualWidth,action.ActualHeight));
            Assert(root.ActualWidth<=1001 && root.ActualHeight<=651 && bottomRight.X<root.ActualWidth && bottomRight.Y<root.ActualHeight && action.ActualWidth>70,
                "detail actions fit in a 1000 x 650 native window");
            Assert(client.UI<Button>("DetailWatch").Content.ToString().Contains("在追") && chosen.WatchLabel=="在追" && !client.db.Auto && client.db.Deliveries.Count==0,
                "one-click follow is separate from automatic downloads");
            Press(client,"AirClose");Press(client,"ClearSeason");
            Assert(!sheet.IsVisible && tabs.SelectedIndex==App.CalendarPage && client.UI<RadioButton>("AirDay4").IsChecked==true && list.Items.Count>0 && list.Items.Cast<Airing>().All(v=>v.Weekday==4),
                "close keeps date and type selection");
            if(App.Dark)Press(client,"ThemeFlip");
            capture("quarter-thursday");
            var sunday=client.UI<RadioButton>("AirDay7");
            Assert(tabs.SelectedIndex==App.CalendarPage && sunday.IsVisible && root.IsAncestorOf(sunday),
                "clearing the season query and switching theme keep the calendar open");
            Assert(!App.Dark && sunday.TransformToAncestor(root).Transform(new Point(sunday.ActualWidth+32,0)).X<root.ActualWidth,
                "all weekday controls visible at minimum width in light theme");
            Press(client,"ThemeFlip");
            tabs.SelectedIndex=App.LibraryPage;
            client.UI<RadioButton>("Waiting").IsChecked=true;
            Assert(client.UI<ListBox>("Works").Items.Cast<Work>().Single().Title==chosen.Title,"live title appears once on the library watching tab");
            client.win.UpdateLayout();PumpMotion(90);
            string original;
            Assert(client.UI<Border>("LibraryScore").IsVisible && client.UI<TextBlock>("LibraryScoreLabel").Text==chosen.ScoreText &&
                client.UI<TextBlock>("WatchIntro").Text==Airing.MainStory(chosen.Synopsis,out original) &&
                client.UI<TextBlock>("WatchFurtherText").Text.Contains(chosen.Rating.Label) && !client.UI<Expander>("WatchFurther").IsExpanded &&
                client.UI<TextBlock>("WatchLine").Text.Contains("周四"),
                "library watching card reuses the exact cached score while offline");
            capture("quarter-library");
            if(parts.Length==2)Assert(client.UI<TextBlock>("WatchIntro").Text==parts[0].Trim() &&
                client.UI<TextBlock>("WatchFurtherText").Text.EndsWith(parts[1].Trim()),
                "watching view uses the same original and no visible separator");
            tabs.SelectedIndex=App.CalendarPage;
            list.SelectedItem=chosen;Press(client,"AirMore");Press(client,"SeasonWait");
            Assert(!sheet.IsVisible && client.db.Items.Single().SubjectId==chosen.Id && client.db.Items.Single().Total==12 &&
                tabs.SelectedIndex==App.WatchPage,"BD from detail opens tracking with the exact broadcast identity");
        }finally{client.win.Close();}
    }
}
