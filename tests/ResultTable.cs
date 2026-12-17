using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

partial class Tests {
    static void SortColumn(DataGrid list,DataGridColumn column){
        typeof(DataGrid).GetMethod("OnSorting",BindingFlags.Instance|BindingFlags.NonPublic)
            .Invoke(list,new object[]{new DataGridSortingEventArgs(column)});
    }
    static Button RowButton(DataGrid grid,Hit hit,string tag){
        grid.ScrollIntoView(hit);grid.UpdateLayout();
        var row=grid.ItemContainerGenerator.ContainerFromItem(hit) as DataGridRow;
        return Descendants<Button>(row).Single(b=>Object.Equals(b.Tag,tag));
    }
    static void CheckReleaseWidths(DataGrid grid,string step){
        var visible=grid.Columns.Where(c=>c.Visibility==Visibility.Visible).ToArray();
        double used=visible.Sum(c=>c.ActualWidth);
        double spare=grid.ActualWidth-used;
        Assert(spare>=-1 && spare<=SystemParameters.VerticalScrollBarWidth+5 &&
            visible.All(c=>c.ActualWidth>=c.MinWidth-1) && visible[1].ActualWidth>=100 &&
            visible[2].ActualWidth>=123 && visible.Last().ActualWidth>=133,
            step+" · usable columns "+String.Join(",",visible.Select(c=>Math.Round(c.ActualWidth)))+" in "+grid.ActualWidth);
    }
    static void ReleaseTableTests(){
        ReleaseSizeTests();
        Assert(Video.Pixels("[1920 × 1080]")=="1080p" && Video.Pixels("3840 X 2160")=="2160p" &&
            Video.Pixels("[720 MB]")=="","dimensions with spaces count as resolution and file sizes do not");
        var original=new Entry{Title="星河 | Star",Number="3",SubjectId=523};
        var db=new Library();
        db.Put(original);
        var alias=new Entry{Title="银河",Number="3",SubjectId=523};
        db.Put(alias);db.Put(new Entry{Title="星河",Number="3",SubjectId=524});
        Assert(db.Items.Count==2 && db.FindSubscription(original)==alias && alias.Names.Contains("Star"),
            "the same Bangumi season keeps its aliases and a namesake cannot overwrite it");
        bool ambiguous=false;
        try{db.FindSubscription(new Entry{Title="星河",Number="3"});}catch(InvalidOperationException){ambiguous=true;}
        Assert(ambiguous,"without a subject id an ambiguous subscription cannot replace a pin");
        var a=WebSample(original,"01","星组","WEB-DL 1080P HEVC 10bit 简繁内封");
        var b=WebSample(original,"02","星组","WEB-DL 1080P HEVC 10bit 简繁内封");
        var other=WebSample(original,"01","月光字幕组","WEB-DL 720P AVC 简中内封");
        var hard=WebSample(original,"03","例组","WEB-DL 720P 简中内嵌");
        a.Magnet=Hit.Link(new string('a',40));b.Magnet=Hit.Link(new string('b',40));other.Magnet=Hit.Link(new string('d',40));
        a.Bytes=217000000;a.Seeders=12;b.Bytes=325000000;other.Bytes=170000000;
        var mirror=new Hit{Magnet=a.Magnet};var missing=new Hit{Magnet=Hit.Link(new string('1',40))};
        Hit.MergeHealth(new[]{a,mirror,missing});
        Assert(mirror.Bytes==a.Bytes && missing.RowSize=="未标注" && missing.RowKind=="未标注" &&
            missing.RowTeam=="未标注" && missing.RowCodec=="未标注" && missing.RowSubtitle=="未标注" && !a.RowSize.Contains("做种"),
            "fill size from the same hash only and label missing facts explicitly");
        if(!Environment.GetCommandLineArgs().Contains("--render"))return;
        var app=Isolated();app.FakeClient();
        app.db.ReduceMotion=app.db.OfflineHints=app.db.OfflineCovers=true;
        int launches=0;app.launchWeekly=delegate{launches++;};
        var rows=new List<Hit>{a,b,other,hard};
        foreach(var row in rows){row.ReadPage=true;row.Description="原始说明  "+new string('f',40);}
        app.win.WindowState=WindowState.Normal;app.win.Width=1380;app.win.Height=810;
        app.win.Opacity=0;app.win.ShowActivated=false;app.win.ShowInTaskbar=false;
        var menu=app.UI<Popup>("TeamMenu");
        InvisiblePopup(menu);InvisiblePopup(app.UI<Popup>("FollowBox"));
        app.win.Show();
        try{
            app.UI<ComboBox>("ThemeMode").SelectedIndex=2;
            app.ShowReleases(original,rows);app.win.UpdateLayout();PumpMotion(70);
            var grid=app.UI<DataGrid>("Results");
            var scale=app.UI<ComboBox>("AppScale");
            foreach(int width in new[]{1600,1000,1240,1350,2100,1040,1380}){
                scale.SelectedIndex=width==2100?3:1;
                app.win.Width=width;app.win.Height=width==2100?1160:810;
                PumpMotion(60);app.win.UpdateLayout();
                CheckReleaseWidths(grid,"resize "+width);
            }
            var sizeColumn=grid.Columns.Single(c=>c.SortMemberPath=="Bytes");
            var header=Descendants<DataGridColumnHeader>(grid).Single(c=>c.Column==sizeColumn);
            Action clickHeader=()=>{
                typeof(DataGridColumnHeader).GetMethod("OnClick",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(header,null);
                app.win.UpdateLayout();
            };
            clickHeader();
            var arrow=header.Template.FindName("SortArrow",header) as FrameworkElement;
            Assert(arrow!=null && arrow.IsVisible,"sorting shows the active column and direction");
            clickHeader();Assert(grid.Items[0]==b && arrow.IsVisible,"second header click puts the largest release first");
            clickHeader();
            Assert(!arrow.IsVisible,"restoring episode order also clears the header arrow");
            Action<Hit> open=row=>{
                RowButton(grid,row,"team").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                WaitFor(()=>menu.IsOpen && menu.Child.IsVisible,2);
                app.win.UpdateLayout();menu.Child.UpdateLayout();
            };
            app.UI<ComboBox>("EpisodeFilter").SelectedItem=a.EpisodeChoice;
            other.Marked=true;
            open(a);
            var body=app.UI<Border>("TeamSurface");
            Draw(body,(int)body.Width,(int)Math.Ceiling(body.ActualHeight),"team-menu");
            Assert(app.UI<Button>("TeamFollow").IsEnabled && app.UI<TextBlock>("TeamFollowHint").Text.Contains("第 3 集") &&
                app.UI<TextBlock>("TeamTitle").Text=="星组","row menu pins the selected team and states the actual starting episode");
            Press(app,"TeamOnly");app.win.UpdateLayout();
            Assert(!menu.IsOpen && grid.Items.Cast<Hit>().SequenceEqual(new[]{a,b}) && other.Marked &&
                app.UI<ComboBox>("EpisodeFilter").SelectedIndex==0 && app.UI<TextBlock>("BatchSummary").Text.Contains("未显示"),
                "only this team shows the full season without losing another checked variant");
            open(a);Press(app,"TeamFollow");PumpMotion(55);
            var pin=app.db.Items.Single().Weekly;
            Assert(pin.Group=="星组" && pin.Start==2 && app.UI<TabControl>("Tabs").SelectedIndex==App.SearchPage &&
                !app.db.Auto && app.db.History.Count==0 && launches==0 && app.ReopenSample().db.Items.Single().Weekly.Start==2,
                "one team action persists a first subscription without backfill, navigation or enabling automation");
            open(b);
            Assert(app.UI<Button>("TeamFollow").Content.ToString().StartsWith("已订阅"),"same rule displays subscribed instead of offering another pin");
            Press(app,"TeamFollow");Press(app,"TeamFollow");
            Assert(app.db.Items.Single().Weekly==pin && app.UI<TabControl>("Tabs").SelectedIndex==App.WatchPage && launches==0,
                "repeated row actions preserve the baseline and never queue a duplicate");
            app.UI<TabControl>("Tabs").SelectedIndex=App.SearchPage;app.win.UpdateLayout();
            open(a);app.UI<ComboBox>("SwitchTeam").SelectedItem="月光字幕组";app.win.UpdateLayout();
            Assert(!menu.IsOpen && grid.Items.Count==1 && grid.SelectedItem==other,"switching via the dropdown synchronizes the regular release filters");
            Press(app,"ClearBatch");open(other);Press(app,"TeamFollow");
            Assert(app.UI<Popup>("FollowBox").IsOpen && app.db.Items.Single().Weekly==pin &&
                app.UI<TextBlock>("WebPolicy").Text.Contains("替换"),"a different team requires explicit confirmation of the replacement");
            Press(app,"CancelFollow");Press(app,"ClearFilters");app.win.UpdateLayout();
            open(hard);
            Assert(!app.UI<Button>("TeamFollow").IsEnabled && app.UI<Button>("TeamOnly").IsEnabled,
                "an ineligible release remains filterable and cannot silently start a subscription");
            app.DismissMenu(menu);
            Assert(launches==0 && app.db.Deliveries.Count==0 && app.db.Items.Single().Weekly==pin,"all menu interactions leave existing files and tasks alone");
        }finally{app.win.Close();}
    }
    static void ReleaseSizeTests(){
        var key=new string('d',40);
        var next=new string('a',40);
        Func<string,string,string> row=(id,size)=>"<tr><td><a href='/topics/view/32'>title 8GB</a></td>"+
            "<td><a href='magnet:?xt=urn:btih:"+id+"&amp;dn='>link</a></td><td align='center'>"+size+"</td><td>7</td></tr>";
        var missing=new Hit{Source=GardenSizes.Site,Magnet=Hit.Link(key),Bytes=1};
        var mirror=new Hit{Source="B",Magnet=Hit.Link(next)};
        var precise=new Hit{Source="C",Magnet=Hit.Link(key),Bytes=243105601};
        var absent=new Hit{Source=GardenSizes.Site,Magnet=Hit.Link(new string('c',40))};
        var set=new[]{missing,precise,mirror,absent,new Hit{Source=GardenSizes.Site,Magnet=Hit.Link(next)}};
        var source=new GardenSizes();
        int calls=0;string more="<a href='/topics/list/page/2?keyword=star'>2</a>";
        var work=source.Complete("star",set,url=>{
            calls++;
            return url.EndsWith("page/2?keyword=star")?row(next,"1.3 GB"):row(key,"383MB")+more;
        },()=>source.Apply(set),CancellationToken.None);
        WaitFor(()=>work.IsCompleted,3);work.GetAwaiter().GetResult();
        Assert(calls==2 && missing.RowSize=="383 MB" && missing.SizeForSort==383*1024*1024L && missing.Bytes==1 &&
            mirror.RowSize=="1.3 GB" && precise.Bytes==243105601 && precise.DirectorySize==null && absent.RowSize=="未标注",
            "fill rounded directory sizes by hash only, leaving exact bytes and unrelated rows alone");
        var cached=new Hit{Magnet=Hit.Link(key),Source=GardenSizes.Site};
        Assert(source.Apply(new[]{cached}) && cached.RowSize=="383 MB" &&
            source.Complete("star",new[]{cached},url=>{calls++;return "";},()=>{},CancellationToken.None).IsCompleted && calls==2,
            "second search reuses the size without a new request");
        cached.Bytes=813695487;
        Assert(cached.RowSize==Hit.FormatBytes(cached.Bytes) && cached.SizeForSort==cached.Bytes &&
            GardenSizes.Parse(row(key,"2.1 GB")+row(key,"3.2 GB"))[key]==null &&
            GardenSizes.Parse(row(key,"5.2 MiB text")+row("bad","2GB")).Count==0,
            "exact metadata supersedes estimates and ambiguous markup is ignored");
        var stop=new CancellationTokenSource();
        bool applied=false;
        var interrupted=source.Complete("star",new[]{absent},url=>{stop.Cancel();return row(Hit.Digest(absent.Magnet),"88MB");},
            ()=>applied=true,stop.Token);
        WaitFor(()=>interrupted.IsCompleted,3);
        Assert(!applied && interrupted.IsCanceled,"a late batch cannot change the next query after cancellation");
        stop.Dispose();
    }
}
