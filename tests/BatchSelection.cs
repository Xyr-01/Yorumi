using System;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

partial class Tests {
    static void PickRow(DataGridRow row){
        var pick=Descendants<CheckBox>(row).Single(x=>Object.Equals(x.Tag,"pick"));
        if(!pick.IsEnabled)throw new Exception("row not selectable");
        typeof(ToggleButton).GetMethod("OnClick",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(pick,null);
    }
    static void BatchSelectionTests(){
        ReleaseTableTests();
        var app=Isolated();app.db.OfflineHints=true;app.db.OfflineCovers=true;
        var e=new Entry{Title="星河 | Star",Number="3",Total=12};
        var a=WebSample(e,"01");a.Magnet=Hit.Link(new string('a',40));a.Seeders=82;a.Bytes=205000000;
        var alt=WebSample(e,"01","月光字幕组","WEBRip 720P 简中内嵌");alt.Magnet=Hit.Link(new string('b',40));alt.Seeders=19;
        var mirror=WebSample(e,"01","月光字幕组","WEBRip 720P 简中内嵌");mirror.Magnet=alt.Magnet;mirror.Date=alt.Date.AddHours(-1);
        var b=WebSample(e,"02");b.Seeders=5;b.Bytes=349000000;
        var rows=new List<Hit>{b,alt,a,mirror};
        for(int i=3;i<12;i++){
            var h=WebSample(e,i.ToString("00"),i%2==0?"星组":"白砂字幕组");
            h.Magnet=Hit.Link(new string("0123456789d"[i-1],40));h.Seeders=i%4==0?(int?)null:i*8;rows.Add(h);
        }
        var otherSeason=new Hit{Episode="S2 · 01",Title="another season"};
        Assert(Hit.ByEpisode(new List<Hit>{a,otherSeason},null).Count==2 && new Hit{Episode="季未知 · 集未知",Medium="未知"}.Technical=="" &&
            new Hit().SeedLabel=="","season separation and empty unknown fields");
        foreach(var h in rows){h.Url="https://example.invalid/"+h.HashKey.Substring(h.HashKey.Length-4);h.ReadPage=true;}
        app.ShowReleases(e,rows);
        var list=app.UI<DataGrid>("Results");
        Assert(list.Items.Count==11 && list.Items[0]==a && list.Columns.Any(c=>c.SortMemberPath=="Bytes") && !list.CanUserResizeColumns &&
            !list.CanUserReorderColumns && list.CanUserSortColumns && list.HeadersVisibility==DataGridHeadersVisibility.Column,
            "one row per episode with aligned, sortable headers and a file size column");
        var root=(FrameworkElement)app.win.Content;
        Action layout=()=>{
            root.Measure(new Size(1320,820));root.Arrange(new Rect(0,0,1320,820));root.UpdateLayout();
        };
        layout();
        Func<Hit,DataGridRow> row=h=>(DataGridRow)list.ItemContainerGenerator.ContainerFromItem(h);
        Action expand=()=>{
            Descendants<Button>(row(a)).Single(x=>Object.Equals(x.Tag,"versions")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            layout();
        };
        expand();
        Assert(list.Items.Count==12 && list.Items[1]==alt && list.Items[2]==b && !list.Items.Contains(mirror),"inline unfold, mirrored hash only once, following episodes stay visible");
        var size=list.Columns.Single(c=>c.SortMemberPath=="Bytes");
        SortColumn(list,size);SortColumn(list,size);layout();
        Assert(list.Items[0]==b && list.Items[1]==a && list.Items[2]==alt && size.SortDirection==System.ComponentModel.ListSortDirection.Descending,
            "size sorts numerically with unknowns last and expanded siblings still attached");
        SortColumn(list,size);layout();
        Assert(list.Items[0]==a && list.Items[1]==alt && size.SortDirection==null,"third header click restores the base episode order");
        PickRow(row(alt));PickRow(row(b));layout();
        Assert(alt.Marked && b.Marked && !a.Marked && !mirror.Marked,"independent checkboxes keep exact variants");
        expand();
        Assert(list.Items.Count==11 && a.CheckedDot==Visibility.Visible && app.UI<Border>("BatchBar").Visibility==Visibility.Visible,
            "fold keeps checked child and indicates hidden selection");
        app.UI<ComboBox>("EpisodeFilter").SelectedItem=b.EpisodeChoice;
        Press(app,"ReviewBatch");
        Assert(list.Items.Cast<Hit>().SequenceEqual(new[]{alt,b}),"review shows exact selection across filters");
        Press(app,"ReviewBatch");Press(app,"ResetFilters");layout();
        if(Environment.GetCommandLineArgs().Contains("--render")){
            Draw(root,1320,820,"checked");
            expand();Draw(root,1000,706,"checked-small");
            layout();
        }
        Press(app,"ClearBatch");
        Assert(!rows.Any(x=>x.Marked) && app.UI<Border>("BatchBar").Visibility==Visibility.Collapsed,"cancel selection doesn't hand anything off");
        layout();
        PickRow(row(a));
        Press(app,"ClearQuery");
        Assert(!a.Marked && app.UI<Border>("BatchBar").Visibility==Visibility.Collapsed,"changing work resets checked releases");
        if(Environment.GetCommandLineArgs().Contains("--render")){
            app.db.History.Add(new Transfer{Series=e.Title,Team="星组",Kind="WEB",Episode=a.Episode,Title=a.Title,Seeds="— / 82",State="已入库",Percent="100%",Speed="2026-12-15 03:18"});
            app.db.History.Add(new Transfer{Series=e.Title,Team="白砂字幕组",Kind="BD",Episode=b.Episode,Title=b.Title,State="等待下载完成",Speed="2026-12-15 03:20"});
            Press(app,"History");
            app.UI<TabControl>("Tabs").SelectedIndex=App.DownloadPage;
            Draw(root,1200,760,"tasks");
            Press(app,"ClearHistory");Draw(root,1040,720,"clear-log");Press(app,"RecordCancel");
        }
    }
}
