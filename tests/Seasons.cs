using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using System.Threading;
using System.Collections.Generic;
partial class Tests {
    static ToggleButton AirChip(App app,string panel,string text){
        return app.UI<WrapPanel>(panel).Children.OfType<ToggleButton>().Single(x=>(string)x.Tag==text);
    }
    static void PickAir(App app,string panel,string text){
        var chip=AirChip(app,panel,text);
        chip.IsChecked=chip.IsChecked!=true;
        chip.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }
    static void CalendarTests(){
        CalendarFilterTests();
        if(Environment.GetCommandLineArgs().Contains("--render"))CalendarRecoveryTests();
        var season=AirQuarter.Fetch(2025,4,(url,json)=>{
            Assert(json.Contains("2025-10-01") && json.Contains("2026-01-01"),"autumn query ends exactly on next January");
            return url.EndsWith("offset=0")?
                @"{""offset"":0,""total"":5,""data"":[{""type"":2,""id"":8,""date"":""2025-10-01"",""name_cn"":""星河 第二季"",""eps"":12,""platform"":""TV""},{""type"":2,""id"":9,""date"":""2026-01-01"",""name"":""明年"",""platform"":""WEB""}]}":
                @"{""offset"":2,""total"":5,""data"":[{""type"":2,""id"":8,""date"":""2025-10-01"",""name_cn"":""星河"",""platform"":""TV""},{""type"":2,""id"":11,""date"":""2025-11-02"",""name_cn"":""星夜"",""platform"":""OVA""},{""type"":2,""id"":12,""date"":""2025-12-31"",""name"":""冬至"",""platform"":""WEB""}]}";
        });
        Assert(season.Shows.Count==3 && season.Shows[0].ToEntry().Number=="2","quarter paginated, deduplicated and bounded");
        string folder=Directory.CreateDirectory("build/cal-"+Guid.NewGuid().ToString("N")).FullName;
        var a=new App(Path.Combine(folder,"library.xml"));season.Save(a.SeasonDir);
        a.SelectQuarter(2025,4);
        a.UI<TabControl>("Tabs").SelectedIndex=App.CalendarPage;
        var grid=a.UI<ListBox>("SeasonGrid");
        Assert(grid.Items.Count==2,"TV and WEB default on cached quarter");
        PickAir(a,"AirFormats","全部");
        Assert(grid.Items.Count==3,"all platforms on quarter");
        a.UI<TextBox>("SeasonQuery").Text="星河";
        Assert(grid.Items.Count==1,"calendar title filter");
        Press(a,"ClearSeason");
        Assert(a.UI<TextBox>("SeasonQuery").Text=="" && (string)a.UI<TextBlock>("AirFacetCaption").Text=="筛选" && grid.Items.Count==3,
            "clearing the calendar title preserves platform and quarter");
        a.UI<TextBox>("SeasonQuery").Text="星河";
        Press(a,"SeasonWait");
        var saved=new App(Path.Combine(folder,"library.xml")).db.Items.Single();
        Assert(saved.SubjectId==8 && saved.Number=="2" && saved.Total==12 && saved.AirDate=="2025-10-01","BD subscription retains exact subject and counts");
        var args=Environment.GetCommandLineArgs();
        if(!args.Contains("--calendar"))return;
        Directory.CreateDirectory("build/review");
        var test=new App(Path.GetFullPath("build/season-test/Data/library.xml"));
        foreach(var key in new[]{new[]{2024,3},new[]{2026,4}}){
            int y=key[0],q=key[1];
            var sample=AirQuarter.Load(test.SeasonDir,y,q);
            if(sample==null){sample=AirQuarter.Fetch(y,q,Source.Request);sample.Save(test.SeasonDir);}
            Console.WriteLine("Public "+AirQuarter.Key(y,q)+" shows "+sample.Shows.Count);
            Assert(sample.Shows.Count>20 && sample.Shows.Select(x=>x.Id).Distinct().Count()==sample.Shows.Count,"real quarter has multiple pages");
            if(y==2024)Assert(sample.Shows.Any(x=>x.Id==464376 && x.Total==12),"real summer entry with 12 episodes");
            test.SelectQuarter(y,q);
            test.UI<TabControl>("Tabs").SelectedIndex=App.CalendarPage;
            var grid2=test.UI<ListBox>("SeasonGrid");
            Console.WriteLine("TV / WEB "+grid2.Items.Count);
            foreach(Airing item in grid2.Items.Cast<Airing>().Take(args.Contains("--season-art")?100:20)){
                try{
                    item.Cover=item.LoadArt(test.SeasonDir,false);
                    if(item.Cover==null && args.Contains("--season-art")){
                        item.Cover=item.LoadArt(test.SeasonDir,true);Thread.Sleep(340);
                    }
                }catch(Exception ex){Console.WriteLine("Cover unavailable "+item.Id+" "+ex.Message);break;}
            }
            Console.WriteLine("Art "+grid2.Items.Cast<Airing>().Count(r=>r.Cover!=null));
            Draw((FrameworkElement)test.win.Content,1490,910,"calendar"+y);
            Draw((FrameworkElement)test.win.Content,1000,620,"calendarSmall"+y);
        }
    }
    static void CalendarRecoveryTests(){
        var app=Isolated();
        app.db.OfflineCovers=app.db.OfflineHints=app.db.ReduceMotion=true;
        var root=(FrameworkElement)app.win.Content;
        var view=app.UI<StackPanel>("CalendarEmpty");
        var retry=app.UI<Button>("CalendarRetry");
        var grid=app.UI<ListBox>("SeasonGrid");
        int calls=0;
        app.calendarRequest=(url,body)=>{
            if(Interlocked.Increment(ref calls)==1)throw new IOException("test offline");
            return @"{""total"":1,""offset"":0,""data"":[{""id"":7,""type"":2,""date"":""2025-07-08"",""name_cn"":""星河"",""platform"":""TV""}]}";
        };
        try{
            app.UI<ComboBox>("ThemeMode").SelectedIndex=2;
            app.SelectQuarter(2025,3);app.UI<TabControl>("Tabs").SelectedIndex=App.CalendarPage;
            WaitFor(()=>app.UI<Button>("SyncCalendar").IsEnabled,4);
            Draw(root,1000,650,"calendar-unavailable");
            Assert(calls==1 && retry.Visibility==Visibility.Visible && view.Visibility==Visibility.Visible,"unavailable quarter offers one in-place retry");
            Press(app,"CalendarRetry");
            WaitFor(()=>app.UI<Button>("SyncCalendar").IsEnabled,4);
            Assert(calls==2 && grid.Items.Count==1 && view.Visibility==Visibility.Collapsed &&
                app.UI<TextBlock>("Status").Text=="" && (string)app.UI<Button>("SyncCalendar").ToolTip=="刷新番表",
                "retry restores the selected quarter without stale errors");
            app.UI<TextBox>("SeasonQuery").Text=new string('夜',96);
            Draw(root,1000,650,"calendar-filtered");
            Assert(view.Visibility==Visibility.Visible && app.UI<Button>("ResetCalendar").Visibility==Visibility.Visible &&
                retry.Visibility==Visibility.Collapsed,"filter mismatch offers a reset instead of a network retry");
            Press(app,"ResetCalendar");
            Assert(calls==2 && grid.Items.Count==1,"clearing an unmatched title uses the current cached quarter");
            new AirQuarter{Year=2025,Quarter=2,Shows=new List<Airing>()}.Save(app.SeasonDir);
            app.SelectQuarter(2025,2);
            Assert(calls==2 && app.UI<Button>("CalendarToday").Visibility==Visibility.Visible,"an empty historical quarter offers a return to the current season");
        }finally{app.win.Close();}
    }
}
