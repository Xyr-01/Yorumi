using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

partial class Tests {
    // Keep each scene offline and independent of the machine's download paths and catalog.
    static void LibraryScenes(){
        var app=Isolated();
        app.db.ReduceMotion=app.db.OfflineCovers=app.db.OfflineHints=true;
        var tabs=app.UI<TabControl>("Tabs");
        var root=(FrameworkElement)app.win.Content;
        var title=app.UI<TextBox>("TitleBox");
        var filter=app.UI<TextBox>("Filter");
        var kind=app.UI<ComboBox>("Kinds");
        var transfers=app.UI<DataGrid>("Transfers");
        var setup=app.UI<Expander>("TransferOptions");
        var login=app.UI<Expander>("WebOptions");
        Func<string,bool> visible=key=>{
            var item=app.UI<FrameworkElement>(key);
            if(!root.IsAncestorOf(item) || item.ActualWidth<=1 || item.ActualHeight<=1)return false;
            for(DependencyObject next=item;next!=root;next=VisualTreeHelper.GetParent(next)){
                var node=next as UIElement;
                if(node!=null && node.Visibility!=Visibility.Visible)return false;
            }
            var bounds=item.TransformToAncestor(root).TransformBounds(new Rect(item.RenderSize));
            return bounds.Left>=0 && bounds.Top>=0 && bounds.Right<=root.ActualWidth+1 && bounds.Bottom<=root.ActualHeight+1;
        };
        Action<string> draw=name=>Draw(root,1000,620,"flow-"+name);
        app.UI<TextBox>("Destination").Text=@"D:\动画\收藏";
        try{
            app.UI<ComboBox>("ThemeMode").SelectedIndex=2;
            tabs.SelectedIndex=App.LibraryPage;draw("library");
            Assert(visible("ImportFolder") && visible("EmptyCalendar") && app.UI<Button>("ResetLibrary").Visibility==Visibility.Collapsed,
                "empty library offers folder and calendar actions together");
            string folder=FixturePath("媒体库示例");
            app.Import(folder,new[]{Video.Parse(Path.Combine(folder,@"雪之城\雪之城 S01E01 BDRip.mkv"))}.ToList(),0);
            kind.SelectedIndex=1;filter.Text="没有这部作品";draw("library-search");
            Assert(visible("ClearLibraryQuery") && visible("LookupLibraryQuery"),"no matches offers both clearing and carrying the query to resource search");
            Press(app,"LookupLibraryQuery");
            Assert(tabs.SelectedIndex==App.SearchPage && title.Text==filter.Text && app.UI<Border>("ResultPanel").Visibility==Visibility.Collapsed,
                "local search can transfer the query without running a remote search");
            tabs.SelectedIndex=App.LibraryPage;
            Press(app,"ClearLibraryQuery");
            Assert(filter.Text=="" && kind.SelectedIndex==1 && app.UI<ListBox>("Works").Items.Count==1,"clear only the library query while preserving active filters");
            kind.SelectedIndex=0;
            app.UI<RadioButton>("WishList").IsChecked=true;draw("wish");
            Assert(visible("ResetLibrary") && visible("EmptyCalendar") && app.UI<TextBlock>("LibraryHint").Text.Contains("想看"),
                "blank wishlist has a direct return to the unfiltered shelf");
            Press(app,"ResetLibrary");
            tabs.SelectedIndex=App.WatchPage;draw("watch");
            Assert(app.UI<DataGrid>("List").Visibility==Visibility.Collapsed && visible("WatchAnime") && visible("WatchNovel"),
                "empty subscriptions have two reachable actions without a dead table");
            Press(app,"WatchNovel");Assert(tabs.SelectedIndex==App.ShelfPage,"novel subscription goes to the shelf");
            tabs.SelectedIndex=App.WatchPage;Press(app,"WatchAnime");
            Assert(tabs.SelectedIndex==App.SearchPage && title.Text=="","anime subscription opens a clean query");
            title.Text=String.Concat(Enumerable.Repeat("穿过星河的漫长旅途",8));app.Add();
            tabs.SelectedIndex=App.WatchPage;draw("watch-selected");
            Assert(visible("Find") && app.UI<DataGrid>("List").Items.Count==1 && app.UI<StackPanel>("Empty").Visibility==Visibility.Collapsed,
                "subscription actions appear when a row is selected");
            app.UI<Button>("Update").IsEnabled=false;
            Assert(visible("CheckWatch") && !app.UI<Button>("CheckWatch").IsEnabled && !visible("Notice"),
                "in-page check respects the shared busy state and hides unavailable discovery links");
            app.UI<Button>("Update").IsEnabled=true;
            app.SelectTestTag("分类","轻小说",true);draw("watch-no-results");
            Assert(visible("ClearWatchFilter") && !visible("Find"),"empty filters do not show stale subscription actions");
            Press(app,"ClearWatchFilter");
            tabs.SelectedIndex=App.DownloadPage;draw("downloads");
            Assert(visible("DownloadAnime") && visible("DownloadNovel") && app.UI<DockPanel>("TransferHeader").Visibility==Visibility.Collapsed &&
                app.UI<Button>("NewDownload").Visibility==Visibility.Collapsed,"empty history shows new downloads once and no stale actions");
            Press(app,"DownloadNovel");Assert(tabs.SelectedIndex==App.ShelfPage,"novel download goes to the shelf");
            tabs.SelectedIndex=App.DownloadPage;
            app.UI<TextBox>("Destination").Text=@"D:\动画\"+String.Concat(Enumerable.Repeat(@"很长的文件夹名称\",22));
            setup.IsExpanded=true;draw("download-settings");
            var hint=app.UI<TextBlock>("DestinationHint");
            Assert(!login.IsExpanded && (string)hint.ToolTip==hint.Text && visible("PickDest"),"long download path stays available without obscuring the directory chooser");
            login.Visibility=Visibility.Visible;
            login.IsExpanded=true;draw("download-connect");
            Assert(!setup.IsExpanded && visible("Connect") && visible("DownloadAnime"),"bottom connection panel replaces the top one on a short window");
            setup.IsExpanded=true;
            Assert(!login.IsExpanded,"opening the download settings returns space to the task list");
            app.UI<ComboBox>("ThemeMode").SelectedIndex=1;
            Draw(root,1480,900,"flow-download-light");
            login.IsExpanded=true;
            Draw(root,1480,900,"flow-download-both");
            Assert(setup.IsExpanded && login.IsExpanded,"both download sections stay available on tall windows");
            draw("download-resize");
            Assert(setup.IsExpanded!=login.IsExpanded && visible("DownloadAnime"),"resizing a tall download page keeps the main action reachable");
            setup.IsExpanded=login.IsExpanded=false;
            app.db.History.Add(new Transfer{Title=String.Concat(Enumerable.Repeat("星河",60)),State="EPUB 已保存",Percent="100%"});
            Press(app,"History");draw("history");
            Assert(transfers.Items.Count==1 && visible("NewDownload") && visible("ClearHistory") && app.UI<Button>("RetrySearch").Visibility==Visibility.Collapsed,
                "saved volumes show history with no irrelevant release-switch action");
            var scale=(ScaleTransform)app.UI<DockPanel>("Shell").LayoutTransform;
            scale.ScaleX=scale.ScaleY=1.4;
            Draw(root,2032,1138,"flow-history-140");
            Assert(visible("NewDownload") && visible("ClearHistory"),"download actions are in bounds at 140 percent");
        }finally{app.win.Close();}
        ScanScenes();
    }
    static void ScanScenes(){
        var before=SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var app=Isolated();
        app.db.OfflineHints=app.db.OfflineCovers=app.db.ReduceMotion=true;
        var tabs=app.UI<TabControl>("Tabs");
        var scan=app.UI<Button>("Scan");var shelfAdd=app.UI<Button>("ShelfAdd");
        try{
            tabs.SelectedIndex=App.ShelfPage;
            var root=Directory.CreateDirectory(Path.Combine(app.db.DownloadPath,"空文件夹")).FullName;
            app.ScanPaths(new[]{root});
            WaitFor(()=>scan.IsEnabled,4);
            Assert(tabs.SelectedIndex==App.ShelfPage && shelfAdd.IsEnabled,"scanning an empty directory keeps the active bookshelf");
            root=Directory.CreateDirectory(Path.Combine(app.db.DownloadPath,"书籍")).FullName;
            File.WriteAllBytes(Path.Combine(root,"邮局来信 第2卷.epub"),OpdsSample());
            tabs.SelectedIndex=App.LibraryPage;app.ScanPaths(new[]{root});
            WaitFor(()=>scan.IsEnabled,4);
            Assert(tabs.SelectedIndex==App.ShelfPage && app.files.Count==1 && app.files[0].IsBook,
                "a completed books-only import goes straight to the bookshelf");
            root=Directory.CreateDirectory(Path.Combine(app.db.DownloadPath,"星河")).FullName;
            for(int i=1;i<=32;i++)File.WriteAllText(Path.Combine(root,"星河 S01E"+i.ToString("00")+" BDRip.mkv"),"fixture");
            app.ScanPaths(new[]{root});
            Assert(!scan.IsEnabled && !shelfAdd.IsEnabled && !app.UI<Button>("Rescan").IsEnabled,
                "library and shelf import commands share one busy state");
            tabs.SelectedIndex=App.DownloadPage;
            WaitFor(()=>scan.IsEnabled,6);
            Assert(tabs.SelectedIndex==App.DownloadPage && shelfAdd.IsEnabled && app.files.Any(f=>!f.IsBook),
                "completed scan updates the index without taking the user away from downloads");
            tabs.SelectedIndex=App.LibraryPage;
            app.UI<TextBox>("Filter").Text="星河";app.UI<ComboBox>("Kinds").SelectedIndex=1;
            Press(app,"Rescan");WaitFor(()=>scan.IsEnabled,6);
            Assert(app.UI<TextBox>("Filter").Text=="星河" && app.UI<ComboBox>("Kinds").SelectedIndex==1 && app.UI<ListBox>("Works").Items.Count==1,
                "explicit rescan preserves search and release filters");
        }finally{app.win.Close();SynchronizationContext.SetSynchronizationContext(before);}
    }
}
