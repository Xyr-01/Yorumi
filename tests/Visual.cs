using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

partial class Tests {
    static partial void VisualTests(){
        var args=Environment.GetCommandLineArgs();
        var subject=new Subject{name_cn="星河 第二季",platform="TV",id=1,images=new Subject.Images()};
        Assert(Posters.Match("星河",new[]{subject})==null && Posters.Match("星河 第二季",new[]{subject})==subject,"avoid cover for another season");
        var db=Path.Combine(Directory.CreateDirectory("build/hints-"+Guid.NewGuid().ToString("N")).FullName,"test.xml");
        var test=new App(db);
        test.Import(FixturePath(@"番剧"),new[]{Video.Parse(FixturePath(@"番剧\星河\星河 S2E01 [WEB].mkv"))}.ToList(),0);
        var row=test.LocalHints("星",false).Single();
        test.UseHint(row);
        Assert(test.Input().Number=="2" && test.Input().Title=="星河","local suggestions fill season and title");
        test.UseHint(new Suggestion{Names="星河 | Star",Number="2",Count=12});
        Assert(test.UI<TextBox>("TitleBox").Text=="星河" && test.Input().Names.Length==2 && test.Input().Total==12,"clean title retains hidden aliases");
        test.UI<TextBox>("Number").Text="3";
        Assert(test.Input().Total==0 && test.Input().Names.Length==1,"editing season clears stale title metadata");
        test.UI<RadioButton>("Book").IsChecked=true;
        test.UI<TextBox>("TitleBox").Text="星河 第7.5卷";
        test.UseHint(new Suggestion{Names="星河 | Star"});
        Assert(test.Input().Number=="7.5" && test.Input().Novel,"volume remains exact when picking suggestion");
        test.UI<TextBox>("Total").Text="99";
        test.UI<CheckBox>("Soft").IsChecked=true;
        test.UI<Button>("AddWatch").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(test.UI<TextBox>("TitleBox").Text=="" && test.UI<TextBox>("Number").Text=="1" && test.UI<TextBox>("Total").Text=="" && test.UI<CheckBox>("Soft").IsChecked==false,"new subscription clears previous search");
        Func<System.Collections.Generic.List<Video>> library=()=>new[]{
            Video.Parse(FixturePath(@"番剧\星河\星河 S01E01 BDRip.mkv")),
            Video.Parse(FixturePath(@"番剧\星河\星河 S02E01 WEB-DL.mkv")),
            Video.Parse(FixturePath(@"番剧\星河\星河 S02E03 WEB-DL.mkv")),
            Video.Parse(FixturePath(@"番剧\星河\星河 S02E01 BDRip.mkv")),
            Video.Parse(FixturePath(@"番剧\微光\微光 S01E01.mkv"))
        }.ToList();
        var demo=library();demo[0].LastOpen=3;
        test.Import(FixturePath(@"番剧"),demo,0);
        test.UI<TextBox>("Filter").Text="星河";
        var kind=test.UI<ComboBox>("Kinds");
        Func<Video> current=()=>(Video)test.UI<ListBox>("Files").SelectedItem;
        kind.SelectedIndex=2;
        Assert(current().Season==2 && current().SourceMark=="WEB" && test.UI<TextBox>("Summary").Text.StartsWith("WEB"),"WEB filter selects matching season even with recent BD");
        kind.SelectedIndex=5;
        Assert(current().Ep==3 && current().SourceMark=="WEB","upgrade selects episode missing a BD equivalent");
        kind.SelectedIndex=1;
        Assert(current().Season==1 && current().SourceMark=="BD","BD filter updates active episode");
        kind.SelectedIndex=6;
        Assert(current().Season==2 && test.UI<TextBlock>("Inventory").Text.Contains("2"),"missing episode filter selects correct season");
        test.Import(FixturePath(@"番剧"),library(),0);
        kind.SelectedIndex=7;
        Assert(current().LastOpen==3 && test.UI<ListBox>("Works").Items.Count==1,"recent playback survives rescan");
        kind.SelectedIndex=4;
        Assert(current().Series=="微光" && current().SourceMark=="未知","unknown source recognized without a guess");
        test.UI<TextBox>("Filter").Text="微光";
        Press(test,"ClearFilter");
        Assert(test.UI<TextBox>("Filter").Text=="" && kind.SelectedIndex==4 &&
            test.UI<ListBox>("Works").Items.Count==1,"clear text retains the selected source");
        test.UI<TextBox>("Filter").Text="没有匹配";
        Press(test,"ResetLibrary");
        Assert(test.UI<TextBox>("Filter").Text=="" && kind.SelectedIndex==0 &&
            test.UI<ListBox>("Works").Items.Count==2,"clear all filters also resets source and scope");
        var firstIcon=test.win.Icon;
        test.UI<ComboBox>("MarkChoice").SelectedIndex=1;
        Assert(firstIcon!=null && test.win.Icon!=firstIcon && new App(db).db.Murasame,"alternate character icon persists");
        var option=test.UI<TextBox>("SettingQuery");
        option.Text="播放器";
        Assert(test.UI<Border>("PlaybackOptions").Visibility==Visibility.Visible && test.UI<Border>("ViewOptions").Visibility==Visibility.Collapsed,"search isolates player options across tabs");
        option.Clear();
        Assert(test.UI<StackPanel>("SettingGroups").Children.OfType<Border>().Count(x=>x.Visibility==Visibility.Visible)==2,"clear settings query restores the two general groups");
        test.UI<RadioButton>("SettingsTab2").IsChecked=true;
        option.Text="哔哩轻小说";
        Assert(test.UI<Border>("AnimeSources").Visibility==Visibility.Collapsed &&
            test.UI<System.Windows.Controls.Primitives.UniformGrid>("BookProviders").Children.OfType<CheckBox>().Count(c=>c.Visibility==Visibility.Visible)==1,
            "site names show just the matching source");
        Press(test,"ClearSettings");
        Assert(option.Text=="" && test.UI<Border>("AnimeSources").Visibility==Visibility.Visible && test.UI<Border>("PlaybackOptions").Visibility==Visibility.Collapsed,
            "clearing a settings search restores the previous tab");
        test.UI<RadioButton>("SettingsTab0").IsChecked=true;
        test.UI<ComboBox>("ThemeMode").SelectedIndex=2;
        Assert(App.Dark && new App(db).UI<ComboBox>("ThemeMode").SelectedIndex==2,"night theme saved across restart");
        Press(test,"ThemeFlip");Assert(!App.Dark,"switch to light mode");
        test.UI<ComboBox>("Density").SelectedIndex=1;
        Assert(new App(db).UI<ComboBox>("Density").SelectedIndex==1,"cover size preference persisted");
        if(!args.Contains("--covers") && !args.Contains("--render"))return;
        var dir=Directory.CreateDirectory("build/review/Data").FullName;
        var copy=ReviewSample(dir);
        var app=new App(copy);
        string covers=Path.Combine(dir,"Covers");
        var candidates=app.works.Where(x=>!x.Novel).Take(args.Contains("--full-art")?500:16).ToList();
        foreach(var w in candidates){
            try{w.Cover=Posters.Get(covers,w,args.Contains("--covers"));}
            catch(Exception ex){Console.WriteLine(w.Title+" "+ex.Message);}
            if(w.Cover==null)Console.WriteLine("no poster "+w.Title);
            if(args.Contains("--covers"))System.Threading.Thread.Sleep(550);
        }
        int total=app.works.Count(x=>x.Cover!=null);
        Console.WriteLine(total+" / "+candidates.Count+" posters");
        if(args.Contains("--covers"))Assert(total>=6,"Bangumi poster lookup and decoding");
        if(!args.Contains("--render"))return;
        System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        QueryControlsTests();MotionTests();SectionMotionTests();ConnectedTests();AuxiliaryMotionTests();ShellMotionTests();PickerTests();DiscoveryTests();PopupPaletteTests();SeasonCoverTests();
        var pane=(FrameworkElement)app.win.Content;
        var warm=app.LoadSeasonSamples();
        WaitFor(()=>warm.IsCompleted,6);warm.GetAwaiter().GetResult();
        app.UI<ListBox>("Works").SelectedIndex=6;
        foreach(int tab in new[]{0,App.SearchPage,App.WatchPage,App.DownloadPage,App.SettingsPage,0}){
            app.UI<TabControl>("Tabs").SelectedIndex=tab;
            Draw(pane,1490,910,"tab"+tab);
        }
        var gallery=app.UI<ListBox>("Works");
        var card=gallery.ItemContainerGenerator.ContainerFromItem(gallery.SelectedItem) as ListBoxItem;
        Assert(card!=null && App.HitSelectedItem(gallery,Child<TextBlock>(card),System.Windows.Input.MouseButton.Left) &&
            !App.HitSelectedItem(gallery,gallery,System.Windows.Input.MouseButton.Left) &&
            !App.HitSelectedItem(gallery,card,System.Windows.Input.MouseButton.Right),"only a left double-click on the selected card activates it");
        Draw(pane,1000,620,"compact");
        app.UI<Expander>("MoreInfo").IsExpanded=true;
        Draw(pane,1000,620,"detailsSmall");
        app.UI<TabControl>("Tabs").SelectedIndex=App.SettingsPage;
        app.UI<TextBox>("SettingQuery").Text="播放";
        Draw(pane,1000,620,"settingsSmall");
        app.UI<TextBox>("SettingQuery").Text="深色";
        app.UI<ComboBox>("ThemeMode").SelectedIndex=2;
        foreach(var w in app.works.Where(w=>w.Novel))w.Cover=Posters.Get(Path.GetFullPath("build/novel-test/Data/Covers"),w,false);
        foreach(var page in new[]{App.SettingsPage,App.ShelfPage,App.DownloadPage,App.SearchPage,App.LibraryPage}){
            app.UI<TabControl>("Tabs").SelectedIndex=page;
            Draw(pane,1000,620,"dark"+page);
        }
        Draw(pane,1490,910,"night");
        Assert((double)app.win.Resources["NavWidth"]>180,"large screen uses full sidebar");
        Press(app,"TogglePane");
        Assert((double)app.win.Resources["NavWidth"]<80,"sidebar toggle collapses labels");
        Press(app,"TogglePane");
        app.UI<Expander>("MoreInfo").IsExpanded=false;
        Draw(pane,2048,1120,"desktop");
        app.UI<TabControl>("Tabs").SelectedIndex=App.SearchPage;
        Draw(pane,1490,910,"welcome");
        Draw(pane,2048,1100,"discoverWide");
        var scale=(ScaleTransform)app.UI<DockPanel>("Shell").LayoutTransform;
        double before=scale.ScaleX;
        try{
            scale.ScaleX=scale.ScaleY=1.25;
            Draw(pane,2560,1400,"desktopSearch");
            var query=app.UI<Border>("QueryBar");
            Assert(Math.Abs(query.ActualWidth*scale.ScaleX-1000)<2 && app.UI<ItemsControl>("SearchPicks").ActualWidth<=1161,
                "125 percent desktop search keeps a bounded field and poster row");
        }finally{scale.ScaleX=scale.ScaleY=before;}
        app.UI<TextBox>("TitleBox").Text="药屋少女的呢喃";
        app.UI<TextBox>("Number").Text="3";
        Draw(pane,1000,620,"typedSearch");
        app.UI<TextBox>("TitleBox").Clear();app.UI<TextBox>("Number").Text="1";
        Assert(app.UI<Border>("ResultPanel").Visibility==Visibility.Collapsed,"no empty comparison table before first query");
        var emptyPath=Path.Combine(Directory.CreateDirectory("build/empty/Data").FullName,"test-"+Guid.NewGuid().ToString("N")+".xml");
        var empty=new App(emptyPath);
        empty.UI<ComboBox>("ThemeMode").SelectedIndex=1;
        var samples=empty.LoadSeasonSamples();
        WaitFor(()=>samples.IsCompleted,4);
        samples.GetAwaiter().GetResult();
        var emptyPanel=(FrameworkElement)empty.win.Content;
        Draw(emptyPanel,1490,910,"empty");
        Assert(empty.UI<StackPanel>("LibraryEmpty").Visibility==Visibility.Visible && empty.UI<Button>("EmptyCalendar").IsEnabled,"blank library accepts folders with or without poster cache");
        app=Isolated();
        app.win.WindowState=WindowState.Normal;app.win.Opacity=0;app.win.ShowActivated=false;app.win.ShowInTaskbar=false;
        app.win.Show();
        WaitFor(()=>app.UI<Button>("MoreSearch").IsLoaded,3);
        Press(app,"MoreSearch");Assert(app.UI<System.Windows.Controls.Primitives.Popup>("SearchMenu").IsOpen,"open filter menu");
        Press(app,"MoreSearch");Assert(!app.UI<System.Windows.Controls.Primitives.Popup>("SearchMenu").IsOpen,"repeat click closes menu");
        Press(app,"MoreSearch");Press(app,"FromLibrary");
        Assert(!app.UI<System.Windows.Controls.Primitives.Popup>("SearchMenu").IsOpen && app.UI<TabControl>("Tabs").SelectedIndex==App.LibraryPage,"switching pages closes menu");
        Press(app,"MoreNav");
        Assert(app.UI<System.Windows.Controls.Primitives.Popup>("NavigationMenu").IsOpen,"sidebar extra menu opens");
        var nav=app.UI<System.Windows.Controls.Primitives.Popup>("NavigationMenu");
        Assert(nav.Child.Focusable && System.Windows.Input.KeyboardNavigation.GetTabNavigation(nav.Child)==System.Windows.Input.KeyboardNavigationMode.Cycle,
            "navigation menu accepts keyboard focus and cycles through commands");
        Press(app,"JumpDownload");
        Assert(app.UI<TabControl>("Tabs").SelectedIndex==App.DownloadPage && !app.UI<System.Windows.Controls.Primitives.Popup>("NavigationMenu").IsOpen,
            "download management remains accessible from more menu");
        app.UI<TabControl>("Tabs").SelectedIndex=App.LibraryPage;
        app.win.Close();
    }
    static void Draw(FrameworkElement root,int width,int height,string label){
        for(int i=0;i<3;i++){
            root.Measure(new Size(width,height));root.Arrange(new Rect(0,0,width,height));root.UpdateLayout();
            root.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
        }
        var img=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);img.Render(root);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(img));
        using(var output=File.Create("build/review/"+label+".png"))enc.Save(output);
    }
}
