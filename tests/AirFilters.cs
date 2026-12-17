using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

partial class Tests {
    static void CalendarFilterTests(){
        RefreshLegacyCalendarTest();
        var app=Isolated();
        app.db.OfflineHints=app.db.OfflineCovers=app.db.ReduceMotion=true;
        int requests=0;
        app.calendarRequest=(url,body)=>{requests++;throw new InvalidOperationException("expected cached quarter");};
        var season=new AirQuarter{Year=2025,Quarter=3,Shows=new List<Airing>{
            Airing.From(new Subject{id=901,name_cn="夏日星河",name="星の夏",platform="TV",date="2025-07-01",meta_tags=new[]{"轻改","推理","冒险"}}),
            Airing.From(new Subject{id=902,name_cn="另一片天空",platform="ONA",date="2025-07-01",meta_tags=new[]{"漫画改","校園","喜剧"}}),
            Airing.From(new Subject{id=903,name_cn="雨夜",platform="剧场版",date="2025-07-02",meta_tags=new[]{"原创","悬疑","战斗"}}),
            new Airing{Id=904,Title="旧番",Platform="TV",Date="2025-07-08"},
            new Airing{Id=905,Title="旧作",Platform="其他",Date="2025-07-08"}
        }};
        season.Save(app.SeasonDir);
        new AirQuarter{Year=2025,Quarter=4,Shows=new List<Airing>{new Airing{Id=906,Title="秋天",Platform="TV",Date="2025-10-02"}}}.Save(app.SeasonDir);
        new AirQuarter{Year=2024,Quarter=4,Shows=new List<Airing>{new Airing{Id=907,Title="去年",Platform="TV",Date="2024-10-02"}}}.Save(app.SeasonDir);
        app.SelectQuarter(2025,3);app.UI<TabControl>("Tabs").SelectedIndex=App.CalendarPage;
        var grid=app.UI<ListBox>("SeasonGrid");
        Func<int[]> ids=()=>grid.Items.Cast<Airing>().Select(x=>x.Id).ToArray();
        Assert(ids().SequenceEqual(new[]{901,902,904}),"calendar preserves the series default with canonical WEB and legacy platform data");
        app.UI<TextBox>("SeasonQuery").Text="校园";
        Assert(ids().SequenceEqual(new[]{902}),"search includes normalized topics from the quarterly cache");
        app.UI<TextBox>("SeasonQuery").Clear();
        PickAir(app,"AirOrigins","小说改");PickAir(app,"AirThemes","推理");
        Assert(ids().SequenceEqual(new[]{901}) && app.UI<TextBlock>("AirFilterCount").Text=="1 部","origin, theme and release type must belong to one show");
        PickAir(app,"AirOrigins","漫画改");PickAir(app,"AirThemes","校园");
        Assert(ids().SequenceEqual(new[]{901,902}),"origins and themes each permit multiple alternatives");
        app.UI<TextBox>("SeasonQuery").Text="星の";
        Assert(ids().SequenceEqual(new[]{901}),"metadata meets the Japanese title query");
        app.UI<RadioButton>("AirDay3").IsChecked=true;
        Assert(grid.Items.Count==0 && app.UI<Button>("ResetCalendar").Visibility==Visibility.Visible &&
            app.UI<Border>("AirFooter").Visibility==Visibility.Collapsed,"empty filter has a recovery action and no stale download target");
        Press(app,"ResetCalendar");
        Assert(grid.Items.Count==5 && app.UI<TextBox>("SeasonQuery").Text=="" && app.UI<RadioButton>("AirDay0").IsChecked==true &&
            app.UI<RadioButton>("Quarter3").IsChecked==true && (int)app.UI<ComboBox>("Years").SelectedItem==2025,"clear keeps the chosen quarter and covers every platform");
        PickAir(app,"AirFormats","剧场版");PickAir(app,"AirThemes","动作");
        Assert(ids().SequenceEqual(new[]{903}),"movie replaces series selection and normalizes combat tags");
        Press(app,"AirFilterClear");PickAir(app,"AirOrigins","未标注");
        Assert(ids().SequenceEqual(new[]{904,905}),"legacy untagged data remains reachable without guessing");
        PickAir(app,"AirFormats","其他");
        Assert(ids().SequenceEqual(new[]{905}),"other formats have a visible category");
        Assert(requests==0 && app.db.Marks.Count==0 && app.db.Items.Count==0,"selecting a filter is offline and changes no bookmarks or rules");
        if(Environment.GetCommandLineArgs().Contains("--render"))RenderCalendarFilters(app,ids,()=>requests);
    }
    static void RefreshLegacyCalendarTest(){
        int requests=0;
        var old=Isolated();
        var legacy=new AirQuarter{Year=2026,Quarter=4,Shows=new List<Airing>{
            new Airing{Title="秋空",Platform="TV",Id=33,Date="2026-10-03",HasMetadata=true,ScoreKnown=true}}};
        legacy.Save(old.SeasonDir);
        old.db.OfflineHints=false;old.db.OfflineCovers=true;
        old.calendarRequest=(url,body)=>{requests++;return @"{""total"":1,""offset"":0,""data"":[{""id"":33,""name"":""秋空"",""type"":2,""date"":""2026-10-03"",""platform"":""TV"",""meta_tags"":[""轻改"",""奇幻""]}]}";};
        old.SelectQuarter(2026,4);
        WaitFor(()=>old.UI<Button>("SyncCalendar").IsEnabled,4);
        old.SelectQuarter(2026,4);
        PickAir(old,"AirOrigins","小说改");PickAir(old,"AirThemes","奇幻");
        Assert(requests==1 && AirQuarter.Load(old.SeasonDir,2026,4).HasTagData && old.UI<ListBox>("SeasonGrid").Items.Count==1,
            "fresh pre-tag quarters fetch once and immediately support origin and theme filters");
    }
    static void RenderCalendarFilters(App app,Func<int[]> ids,Func<int> requests){
        Press(app,"AirFilterClear");
        app.win.WindowState=WindowState.Normal;app.win.Width=1000;app.win.Height=650;app.win.Opacity=0;
        app.win.ShowActivated=false;app.win.ShowInTaskbar=false;app.win.Show();
        try{
            var popup=app.UI<Popup>("AirFilterMenu");
            InvisiblePopup(popup);
            var panel=app.UI<Border>("AirFilterSurface");
            app.UI<ComboBox>("ThemeMode").SelectedIndex=2;
            app.win.UpdateLayout();Press(app,"AirFacets");
            WaitFor(()=>popup.IsOpen && panel.IsVisible,3);
            Assert((int)app.UI<ComboBox>("AirFilterYears").SelectedItem==2025 && app.UI<RadioButton>("FilterQuarter3").IsChecked==true,
                "calendar flyout reflects the current year and quarter");
            PickAir(app,"AirOrigins","小说改");PickAir(app,"AirThemes","推理");
            Assert(AirChip(app,"AirFormats","全部").IsChecked==true && AirChip(app,"AirThemes","校园").ToolTip.ToString().Contains("0 部") &&
                AirChip(app,"AirThemes","冒险").ToolTip.ToString().Contains("1 部"),"chip counts consider the other filters without hiding available alternatives");
            panel.UpdateLayout();
            Draw(panel,(int)panel.Width,(int)Math.Ceiling(panel.ActualHeight),"calendar-filters-dark");
            Press(app,"AirFilterClear");
            app.UI<RadioButton>("FilterQuarter4").IsChecked=true;PumpMotion(50);
            Assert(ids().SequenceEqual(new[]{906}) && app.UI<RadioButton>("Quarter4").IsChecked==true,"changing season in the panel drives the calendar");
            app.UI<ComboBox>("AirFilterYears").SelectedItem=2024;PumpMotion(50);
            Assert(ids().SequenceEqual(new[]{907}) && (int)app.UI<ComboBox>("Years").SelectedItem==2024 && requests()==0,"cross-year switch respects the cached quarter");
            Press(app,"AirFilterDone");
            Assert(!popup.IsOpen,"done returns to filtered posters");
            app.SelectQuarter(2025,3);app.UI<ComboBox>("ThemeMode").SelectedIndex=1;
            app.win.UpdateLayout();Press(app,"AirFacets");WaitFor(()=>popup.IsOpen && panel.IsVisible,3);
            PickAir(app,"AirFormats","剧场版");panel.UpdateLayout();
            Draw(panel,(int)panel.Width,(int)Math.Ceiling(panel.ActualHeight),"calendar-filters-light");
            Assert(panel.ActualWidth<app.win.ActualWidth && panel.ActualHeight<app.win.ActualHeight-85 &&
                app.UI<RadioButton>("FilterQuarter3").IsChecked==true && app.DismissMenu(popup),"calendar flyout fits a small window and restores time and focus");
        }finally{app.win.Close();}
    }
}
