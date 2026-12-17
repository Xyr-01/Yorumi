using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

partial class Tests {
    static void FocusTests(){
        System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var app=Isolated();
        app.win.WindowState=WindowState.Normal;app.win.ShowActivated=false;app.win.ShowInTaskbar=false;app.win.Opacity=0;
        app.win.Show();
        try{
            var box=app.UI<CheckBox>("Frameless");
            box.IsChecked=true;box.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            app.win.UpdateLayout();
            Assert(app.db.Frameless && app.UI<DockPanel>("WindowBar").IsVisible,"borderless active");
            Press(app,"MaxWin");Press(app,"MaxWin");
            box.IsChecked=false;box.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(!app.db.Frameless && !app.UI<DockPanel>("WindowBar").IsVisible,"restore native window");
            app.UI<TabControl>("Tabs").SelectedIndex=App.ShelfPage;
            app.db.Disabled.Add("日本国会图书馆");
            foreach(string volume in new[]{"5","6"}){
                app.UI<TextBox>("ShelfQuery").Text="这里是终局停滞委员会。 第"+volume+"卷";
                Press(app,"FindBook");WaitFor(()=>!app.bookBusy,70);
                Console.WriteLine(app.UI<TextBlock>("BookSiteNotes").Text);
                var rows=app.UI<DataGrid>("BookResults").Items.Cast<Hit>().ToList();
                foreach(var h in rows)Console.WriteLine(h.Source+" "+h.Episode+" "+h.Spec);
                Assert(rows.All(h=>!h.HasBookShare && (!h.HasBookFile || !h.BookFile.IsCollection)),"no passcode or collections in direct results");
                Assert(rows.Any(h=>h.Source=="哔哩轻小说" && h.Url.EndsWith(volume=="5"?"vol_310983.html":"vol_331632.html")),"correct Chinese volume link "+volume);
            }
            app.UI<TabControl>("Tabs").SelectedIndex=App.SearchPage;
            app.UI<TextBox>("TitleBox").Text="FX战士久留美";Press(app,"Search");
            WaitFor(()=>!app.IsSearching,90);
            var grid=app.UI<DataGrid>("Results");
            var singles=grid.Items.Cast<Hit>().Where(h=>h.SingleNo>0).ToList();
            Console.WriteLine(app.UI<TextBlock>("Report").Text+" "+String.Join(",",singles.Select(h=>h.SingleNo)));
            Assert(singles.Count>1 && singles.Select(h=>h.SingleNo).SequenceEqual(singles.Select(h=>h.SingleNo).OrderBy(i=>i)),"live episode order");
            var first=singles.First(h=>h.VersionVisibility==Visibility.Visible);
            if(Environment.GetCommandLineArgs().Contains("--render"))ReviewRealReleases(app,grid,first);
            app.UI<ComboBox>("EpisodeFilter").SelectedItem=first.EpisodeChoice;
            Assert(grid.Items.Count>1 && grid.Items.Cast<Hit>().All(h=>h.SingleNo==first.SingleNo),"live expand episode");
            var choice=grid.Items.Cast<Hit>().First(h=>h.Captions.Contains("内封") || h.Captions=="硬字幕");
            app.UI<ComboBox>("SubFilter").SelectedIndex=choice.Captions=="硬字幕"?3:2;
            Assert(grid.Items.Count>0 && grid.Items.Cast<Hit>().All(h=>h.SingleNo==first.SingleNo && (choice.Captions=="硬字幕"?h.Captions=="硬字幕":h.Captions.Contains("内封"))),"live subtitle filter");
        }finally{app.win.Close();}
    }
    static void ReviewRealReleases(App app,DataGrid grid,Hit first){
        WaitFor(()=>!app.ReadingSizes,15);
        Console.WriteLine("Result sizes "+grid.Items.Cast<Hit>().Count(x=>x.SizeForSort>1)+" / "+grid.Items.Count);
        var root=(FrameworkElement)app.win.Content;
        app.db.ReduceMotion=true;
        var theme=app.UI<ComboBox>("ThemeMode");
        theme.SelectedIndex=2;
        var frame=app.UI<CheckBox>("Frameless");
        frame.IsChecked=true;frame.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        app.win.WindowState=WindowState.Normal;
        Action<int,int,string> capture=(width,height,name)=>{
            app.win.Width=width;app.win.Height=height;
            PumpMotion(160);app.win.UpdateLayout();
            var bounds=root.LayoutTransform.TransformBounds(new Rect(root.RenderSize));
            Draw(root,(int)Math.Ceiling(bounds.Width),(int)Math.Ceiling(bounds.Height),name);
            CheckReleaseWidths(grid,name);
            var last=RowButton(grid,(Hit)grid.Items[0],"download");
            var bottom=last.TransformToAncestor(root).Transform(new Point(last.ActualWidth,last.ActualHeight));
            Assert(bottom.X<=root.ActualWidth+1 && bottom.Y<=root.ActualHeight+1 && last.ActualWidth>=56,
                name+" · the row download action fits inside the window");
        };
        grid.SelectedItem=first;grid.ScrollIntoView(first);
        capture(1600,970,"fx-results");
        var row=grid.ItemContainerGenerator.ContainerFromItem(first) as DataGridRow;
        Assert(row!=null && Descendants<TextBlock>(row).Any(t=>t.Text==first.RowSize && t.IsVisible) &&
            Descendants<TextBlock>(row).All(t=>!t.Text.Contains("做种") && !t.Text.Contains(" 版 ›")),
            "real result shows size with no right-side seed or variant counts");
        RowButton(grid,first,"details").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        capture(1600,970,"fx-preview");
        Assert(app.UI<Grid>("PreviewBody").IsVisible && app.UI<ItemsControl>("SpecTags").Items.Count>0 &&
            !app.UI<TextBox>("Description").IsVisible && app.UI<ScrollViewer>("ReleaseNotes").IsVisible,"raw description starts folded and technical chips are visible");
        Press(app,"ToggleRaw");
        capture(1600,970,"fx-original");
        Assert(app.UI<TextBox>("Description").IsVisible && app.UI<TextBox>("Description").Text.Contains(first.Title),"original release still available on demand");
        Press(app,"ToggleRaw");
        app.UI<ComboBox>("AppScale").SelectedIndex=3;
        capture(2560,1440,"fx-125");
        app.UI<ComboBox>("AppScale").SelectedIndex=1;
        capture(1000,650,"fx-small");
        theme.SelectedIndex=1;
        capture(1290,810,"fx-light");
        theme.SelectedIndex=2;
        Press(app,"ToggleInfo");
        RowButton(grid,first,"versions").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        capture(1540,940,"fx-versions");
        RowButton(grid,first,"versions").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var marked=grid.Items.Cast<Hit>().First(x=>x!=first && x.Selectable);
        grid.UpdateLayout();
        PickRow((DataGridRow)grid.ItemContainerGenerator.ContainerFromItem(marked));
        capture(1600,970,"fx-batch");
        Assert(marked.Marked && !first.Marked && grid.SelectedItem==first,"checking a different release leaves the preview distinct");
        Press(app,"ClearBatch");
        var menu=app.UI<System.Windows.Controls.Primitives.Popup>("TeamMenu");InvisiblePopup(menu);
        RowButton(grid,first,"team").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        WaitFor(()=>menu.IsOpen && menu.Child.IsVisible,3);
        var panel=app.UI<Border>("TeamSurface");panel.UpdateLayout();
        Draw(panel,(int)panel.Width,(int)Math.Ceiling(panel.ActualHeight),"fx-team");
        app.DismissMenu(menu);
    }
}
