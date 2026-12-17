using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Shell;

partial class Tests {
    static void RightClickPart(App app,string name,int index,string action,int expectedScope){
        var list=app.UI<Selector>(name);
        app.win.UpdateLayout();
        var target=index<0?(UIElement)list:(UIElement)list.ItemContainerGenerator.ContainerFromIndex(index);
        var args=new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Right){
            RoutedEvent=UIElement.PreviewMouseRightButtonDownEvent,Source=target};
        list.RaiseEvent(args);
        var menu=app.UI<Popup>("RecordMenu");
        Assert(args.Handled && menu.IsOpen && (index<0 || list.SelectedIndex==index),"right click targets "+name+" without opening the file");
        Press(app,action);
        Assert(!menu.IsOpen && app.UI<Grid>("RecordLayer").IsVisible && app.UI<ComboBox>("RecordScope").SelectedIndex==expectedScope,
            action+" opens only the requested scope for "+name);
        Press(app,"RecordCancel");
    }
    static void FrameTests(){
        if(!Environment.GetCommandLineArgs().Contains("--frame"))return;
        System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var app=Isolated();app.db.OfflineHints=app.db.OfflineCovers=true;
        var win=app.win;
        var tabs=app.UI<TabControl>("Tabs");tabs.SelectedIndex=App.LibraryPage;
        app.Import(FixturePath(@"QA\番剧"),new[]{Video.Parse(FixturePath(@"QA\番剧\星河\星河 S01E01 WEB-DL.mkv"))}.ToList(),0);
        var toggle=app.UI<CheckBox>("Frameless");
        toggle.IsChecked=true;toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        win.WindowState=WindowState.Normal;win.ShowInTaskbar=false;win.ShowActivated=false;win.Opacity=0;
        win.Width=1260;win.Height=760;
        win.Show();
        try{
            var bar=app.UI<DockPanel>("WindowBar");
            var shell=(FrameworkElement)win.Content;
            WaitFor(()=>bar.IsVisible,4);
            Assert(WindowChrome.GetIsHitTestVisibleInChrome(app.UI<Button>("MaxWin")) && WindowChrome.GetWindowChrome(win).CaptionHeight>=30,
                "frameless title strip keeps caption actions interactive");
            Assert(((TabItem)tabs.Items[App.DownloadPage]).Visibility==Visibility.Visible && ((TabItem)tabs.Items[App.WatchPage]).Visibility==Visibility.Visible,
                "download and tracking have independent navigation");
            Press(app,"MaxWin");PumpMotion(360);win.UpdateLayout();
            var bounds=System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(win).Handle).WorkingArea;
            var topLeft=shell.PointToScreen(new Point(0,0));
            var bottom=shell.PointToScreen(new Point(shell.ActualWidth,shell.ActualHeight));
            Console.WriteLine("Maximized shell pixels {0} -> {1}, work area {2}",topLeft,bottom,bounds);
            Assert(Math.Abs(topLeft.X-bounds.Left)<2 && Math.Abs(topLeft.Y-bounds.Top)<2 &&
                Math.Abs(bottom.X-bounds.Right)<2 && Math.Abs(bottom.Y-bounds.Bottom)<2,"maximized shell stays in the monitor work area");
            Assert(win.WindowState==WindowState.Maximized && (string)app.UI<Button>("MaxWin").ToolTip=="还原","maximize switches to restore");
            var close=app.UI<Button>("CloseWin");
            var max=app.UI<Button>("MaxWin");
            var corner=bar.InputHitTest(new Point(bar.ActualWidth-0.5,0.5)) as DependencyObject;
            var glow=close.Template.FindName("ButtonGlow",close) as Border;
            Assert(corner!=null && (corner==close || close.IsAncestorOf(corner)) &&
                Math.Abs(close.TranslatePoint(new Point(0,0),bar).X-max.TranslatePoint(new Point(max.ActualWidth,0),bar).X)<1 &&
                glow!=null && glow.ActualWidth<close.ActualWidth && glow.ActualHeight<close.ActualHeight,
                "caption buttons touch without gaps and the close target extends to the top-right pixel beyond the hover surface");
            Press(app,"MaxWin");PumpMotion(180);
            Assert(win.WindowState==WindowState.Normal && shell.Margin==new Thickness(0) && (string)app.UI<Button>("MaxWin").ToolTip=="最大化","restore switches to maximize");
            Press(app,"MoreNav");var nav=app.UI<Popup>("NavigationMenu");PumpMotion(225);
            var panel=(FrameworkElement)nav.Child;
            Assert(nav.IsOpen && app.UI<Button>("JumpSettings").IsVisible,"secondary navigation opens at its trigger");
            Draw(panel,(int)Math.Ceiling(panel.ActualWidth),(int)Math.Ceiling(panel.ActualHeight),"nav-menu");
            Press(app,"MoreWork");var menu=app.UI<Popup>("WorkMenu");PumpMotion(230);
            Assert(!nav.IsOpen && menu.IsOpen,"only one flyout is open after switching menus");
            Assert(menu.IsOpen && app.UI<Button>("EditWork").IsVisible && app.UI<Button>("RemoveWork").IsVisible,"work menu shows edit and non-destructive removal");
            var pane=(FrameworkElement)menu.Child;
            Draw(pane,(int)Math.Ceiling(pane.ActualWidth),(int)Math.Ceiling(pane.ActualHeight),"work-menu");
            Press(app,"EditWork");PumpMotion(110);win.UpdateLayout();
            Assert(!menu.IsOpen && app.UI<Grid>("RecordLayer").IsVisible,"work menu closes when editing");
            Draw(shell,(int)shell.ActualWidth,(int)shell.ActualHeight,"edit-work");
            Press(app,"RecordCancel");
            RightClickPart(app,"Files",0,"EditPart",2);
            app.Import(FixturePath(@"QA\番剧"),new[]{"星河 S01E01 WEB-DL.mkv","星河 S01E02.mkv","星河 S02E01.mkv","新月 第1卷.epub","新月 第2卷.epub"}
                .Select(name=>Video.Parse(FixturePath(@"QA\番剧\"+(name.StartsWith("星河")?"星河":"新月")+@"\"+name))).ToList(),0);
            tabs.SelectedIndex=App.LibraryPage;PumpMotion(150);
            RightClickPart(app,"Files",1,"RemovePart",2);
            RightClickPart(app,"SeasonList",-1,"EditPart",1);
            tabs.SelectedIndex=App.ShelfPage;PumpMotion(160);
            RightClickPart(app,"Volumes",1,"EditPart",1);
            RightClickPart(app,"Volumes",0,"RemovePart",1);
            Assert(app.files.Count==5 && !app.db.RemovedWorks.Any(),"cancel from every context menu leaves all records intact");
            Press(app,"MinWin");PumpMotion(120);
            Assert(win.WindowState==WindowState.Minimized,"minimize button");
            win.WindowState=WindowState.Normal;PumpMotion(120);
            Press(app,"CloseWin");
            Assert(!win.IsVisible,"close button");
        }finally{if(win.IsVisible)win.Close();}
    }
}
