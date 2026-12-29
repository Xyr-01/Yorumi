using System;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class Tests {
    static void MakeSeasonCache(string dir,DateTime now){
        var page=new AirQuarter{Year=now.Year,Quarter=(now.Month-1)/3+1};
        string date=AirQuarter.Begin(page.Year,page.Quarter).ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);
        var folder=Directory.CreateDirectory(Path.Combine(dir,"Art")).FullName;
        var file=new PngBitmapEncoder();
        file.Frames.Add(BitmapFrame.Create(BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{70,67,64,255},4)));
        byte[] sample;
        using(var output=new MemoryStream()){file.Save(output);sample=output.ToArray();}
        foreach(int id in new[]{1,2,3,3,4,5,6,7,8,9,10,11,12,13}){
            page.Shows.Add(new Airing{Id=id,Title="夜空 "+id+" 第二季",Native="Sky "+id+" S2",Total=12,Date=date,Platform=id==1?"OVA":"TV"});
            string path=Posters.Location(folder,new Work{Title="bgm-"+id});
            if(id!=2)File.WriteAllBytes(path,id==4?new byte[]{42}:sample);
        }
        page.Save(dir);
    }
    static void AuxiliaryControls(App app){
        var horizontal=new ScrollBar{Orientation=Orientation.Horizontal,Style=(Style)app.win.FindResource(typeof(ScrollBar))};
        horizontal.ApplyTemplate();
        var track=(Track)horizontal.Template.FindName("PART_Track",horizontal);
        Assert(double.IsNaN(horizontal.Width) && horizontal.Height==12 && track.Orientation==Orientation.Horizontal &&
            track.DecreaseRepeatButton.Command==ScrollBar.PageLeftCommand && track.IncreaseRepeatButton.Command==ScrollBar.PageRightCommand &&
            !track.IsDirectionReversed,"horizontal scrollbar spans the row and pages across");
        horizontal.Orientation=Orientation.Vertical;
        Assert(horizontal.Width==12 && track.IsDirectionReversed && track.DecreaseRepeatButton.Command==ScrollBar.PageUpCommand &&
            track.IncreaseRepeatButton.Command==ScrollBar.PageDownCommand,"vertical scrollbar retains both page actions");
        var tip=new ToolTip{Content=new string('长',110),Style=(Style)app.win.FindResource(typeof(ToolTip))};
        tip.Measure(new Size(1500,600));
        Assert(tip.DesiredSize.Width<=440 && tip.DesiredSize.Height>55 && !tip.HasDropShadow && tip.FontSize==13,"long tooltip wraps without crossing the row");
        foreach(string name in new[]{"Password","CloudKey"}){
            var field=app.UI<PasswordBox>(name);
            field.ApplyTemplate();
            Assert(field.Template.FindName("PART_ContentHost",field) is ScrollViewer && field.CaretBrush==app.win.Resources["Ink"],name+" uses a themed, editable password surface");
        }
    }
    static void PopupPaletteTests(){
        var app=Isolated();
        app.db.ReduceMotion=app.db.OfflineCovers=app.db.OfflineHints=true;
        app.win.WindowState=WindowState.Normal;app.win.Width=1180;app.win.Height=735;
        app.win.ShowInTaskbar=false;app.win.ShowActivated=false;app.win.Opacity=0;
        app.win.Show();
        try{
            AuxiliaryControls(app);
            var theme=app.UI<ComboBox>("ThemeMode");
            foreach(bool novels in new[]{false,true}){
                app.UI<TabControl>("Tabs").SelectedIndex=novels?App.ShelfPage:App.SearchPage;
                app.win.UpdateLayout();
                var pop=app.UI<Popup>(novels?"ShelfHints":"SuggestPopup");
                var list=app.UI<ListBox>(novels?"ShelfOptions":"Suggestions");
                list.ItemsSource=new[]{new Suggestion{Label=novels?"刀剑神域":"FX战士久留美",Sub="alias",Info="2026"}};
                // Popup has its own visual root. A window screenshot alone misses a white list.
                pop.Opened+=delegate{
                    var root=PresentationSource.FromVisual(pop.Child).RootVisual as UIElement;
                    if(root!=null && root!=pop.Child)root.Opacity=0;
                };
                pop.IsOpen=true;
                try{
                    WaitFor(()=>list.ItemContainerGenerator.ContainerFromIndex(0)!=null,3);
                    foreach(int value in new[]{2,1,2}){
                        theme.SelectedIndex=value;
                        var card=(SolidColorBrush)app.win.Resources["Card"];
                        var ink=(SolidColorBrush)app.win.Resources["Ink"];
                        list.SelectedIndex=0;
                        pop.Child.UpdateLayout();
                        var item=(ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0);
                        var row=(Border)item.Template.FindName("Row",item);
                        Assert(list.Background==card && ((Border)pop.Child).Background==card && list.Foreground==ink &&
                            row.Background==app.win.Resources["Selected"] && (card.Color.R<60)==(value==2) && (ink.Color.R>200)==(value==2),
                            list.Name+" matches the popup surface, selection and text when switching theme "+value);
                        list.SelectedIndex=-1;
                    }
                }finally{pop.IsOpen=false;}
            }
        }finally{app.win.Close();}
    }
    static Border PosterLight(DependencyObject root){
        var b=root as Border;
        if(b!=null && Object.Equals(b.Tag,"CoverLight"))return b;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){
            var light=PosterLight(VisualTreeHelper.GetChild(root,i));
            if(light!=null)return light;
        }
        return null;
    }
    static bool FullHeight(FrameworkElement node){
        // At fractional DPI even a fully visible element can have a width-only layout clip.
        var clip=LayoutInformation.GetLayoutClip(node);
        return clip==null || clip.Bounds.Top<=.5 && clip.Bounds.Bottom>=node.ActualHeight-.5;
    }
    static void CheckShallowWindow(App app,ItemsControl picks){
        var tabs=app.UI<TabControl>("Tabs");
        var host=(FrameworkElement)tabs.Template.FindName("PART_SelectedContentHost",tabs);
        var first=(Airing)picks.Items[0];var title=first.Title;
        first.Title="很长很长的作品名，足以在推荐区展示两行的番剧 第二季";
        picks.Items.Refresh();
        foreach(double w in new[]{1000,1280,1490,1920}){
            app.win.Width=w;app.win.Height=650;
            app.win.UpdateLayout();
            var holder=app.UI<StackPanel>("SearchDiscovery");
            var caption=Child<Button>(picks);
            var bottom=picks.TranslatePoint(new Point(0,picks.ActualHeight),host).Y;
            Assert(caption!=null && bottom<=host.ActualHeight && FullHeight(holder) && FullHeight(picks) && FullHeight(app.UI<Grid>("SearchSurface")),
                "two-line poster captions keep room for date and episode count at "+w+" x 650");
        }
        first.Title=title;picks.Items.Refresh();
        app.win.Width=1110;app.win.Height=710;app.win.UpdateLayout();
    }
    static void SearchRecoveryTests(){
        var app=Isolated();
        app.db.OfflineCovers=app.db.OfflineHints=app.db.ReduceMotion=true;
        app.db.Disabled=Source.All.Select(s=>s.Name).ToList();
        var root=(FrameworkElement)app.win.Content;
        var field=app.UI<TextBox>("TitleBox");
        var tabs=app.UI<TabControl>("Tabs");
        var recover=app.UI<Button>("RecoverSearch");
        var grid=app.UI<DataGrid>("Results");
        try{
            app.UI<ComboBox>("ThemeMode").SelectedIndex=2;
            Draw(root,1000,650,"search-home");
            var shortcut=app.UI<Button>("FromNovels");
            var bar=app.UI<Border>("QueryBar");
            var pt=shortcut.TranslatePoint(new Point(),bar);
            Assert(pt.Y>=0 && pt.Y+shortcut.ActualHeight<=bar.ActualHeight && pt.X>field.ActualWidth,
                "novel action stays inside the query bar above the suggestions popup");
            field.Text="星河 第0卷";
            Press(app,"FromNovels");
            Assert(tabs.SelectedIndex==App.SearchPage && field.Text=="星河 第0卷","invalid volume stays editable without navigating");
            field.Text="星河 第7.5卷";
            Assert(app.UI<Border>("QuerySeason").Visibility==Visibility.Collapsed && app.UI<Button>("MoreSearch").Visibility==Visibility.Collapsed &&
                app.UI<Button>("Search").Visibility==Visibility.Collapsed && shortcut.Visibility==Visibility.Visible,
                "explicit volume hides all TV controls and leaves the novel action visible");
            using(var hold=new ManualResetEventSlim()){
                int requests=0;
                app.db.Disabled.Remove(EpubIndex.Site);
                app.findLegacyBooks=(entry,source)=>new Batch{Successful=1};
                app.findOpds=(entry,token)=>{
                    Interlocked.Increment(ref requests);
                    hold.Wait(5000,token);
                    return new Batch{Successful=1};
                };
                Press(app,"Search");
                WaitFor(()=>requests==1,3);
                Assert(tabs.SelectedIndex==App.ShelfPage && app.UI<TextBox>("ShelfNumber").Text=="7.5" && app.UI<TextBox>("ShelfQuery").Text=="星河",
                    "Enter and the novel action use the same exact decimal volume");
                tabs.SelectedIndex=App.SearchPage;
                Press(app,"FromNovels");
                hold.Set();WaitFor(()=>!app.bookBusy,4);
                Assert(tabs.SelectedIndex==App.ShelfPage && !app.bookBusy && requests==1,"reopening a pending book lookup reuses the original request");
                tabs.SelectedIndex=App.SearchPage;
            }
            Assert(field.Text=="星河 第7.5卷","returning preserves the typed novel title");
            field.Text="星河";Press(app,"Search");
            Draw(root,1000,650,"search-no-sources");
            Assert((string)recover.Content=="选择来源" && grid.Visibility==Visibility.Hidden,"empty result distinguishes disabled sources without an empty table");
            Press(app,"RecoverSearch");
            Assert(tabs.SelectedIndex==App.SettingsPage && app.UI<RadioButton>("SettingsTab2").IsChecked==true,"result action opens the provider settings");
            app.db.Disabled.Clear();Press(app,"BackFromSources");
            Assert(tabs.SelectedIndex==App.SearchPage && (string)recover.Content=="重新搜索" && !app.IsSearching && field.Text=="星河" &&
                app.UI<Border>("QuerySeason").Visibility==Visibility.Visible,"returning with sources enabled keeps the query and waits for a retry");
            var e=new Entry{Title="星河",Number="3"};
            app.ShowReleases(e,new List<Hit>());
            Press(app,"RecoverSearch");
            Assert(field.SelectedText==field.Text && field.Text=="星河","empty successful query can be edited with a single click");
            var row=WebSample(e,"01");row.ReadPage=true;
            app.ShowReleases(e,new List<Hit>{row});
            var order=app.UI<ComboBox>("Order");order.SelectedIndex=4;
            app.UI<ComboBox>("Quality").SelectedIndex=2;
            app.UI<ComboBox>("ThemeMode").SelectedIndex=1;
            Draw(root,1000,650,"search-filtered");
            Assert((string)recover.Content=="清除筛选" && grid.Items.Count==0,"empty filtered view offers a local reset");
            Press(app,"RecoverSearch");
            Assert(grid.Items.Count==1 && grid.SelectedItem==row && grid.Visibility==Visibility.Visible && order.SelectedIndex==4,
                "recovering a filtered row restores selection and sort without a fresh search");
        }finally{app.win.Close();}
    }
    static void DiscoveryTests(){
        SearchRecoveryTests();
        var app=Isolated();
        app.db.OfflineCovers=app.db.OfflineHints=true;
        app.db.Disabled=Source.All.Select(x=>x.Name).ToList();
        var now=DateTime.Today;
        var bar=app.UI<Border>("QueryBar");
        var title=app.UI<TextBox>("TitleBox");
        var panel=app.UI<Border>("ResultPanel");
        var season=app.UI<Border>("QuerySeason");
        var clear=app.UI<Button>("ClearQuery");
        var picks=app.UI<ItemsControl>("SearchPicks");
        var shell=app.UI<DockPanel>("Shell");
        // An opacity-zero HWND can still receive real mouse moves, displacing the simulated hover.
        app.win.IsHitTestVisible=false;
        InvisiblePopup(app.UI<Popup>("SearchMenu"));InvisiblePopup(app.UI<Popup>("ResultMenu"));
        Assert(App.CachedShows(app.SeasonDir,now,0).Shows.Count==0,"absent cache does not create placeholder shows");
        MakeSeasonCache(app.SeasonDir,now);
        var rows=App.CachedShows(app.SeasonDir,now,0);
        Assert(rows.Shows.Select(x=>x.Id).SequenceEqual(new[]{3,5,6,7,8,9}),"cache skips broken art, duplicates, missing files and non-series");
        var next=App.CachedShows(app.SeasonDir,now.AddMonths(3),0);
        Assert(next.Year==rows.Year && next.Quarter==rows.Quarter && next.Shows.Count==6,
            "offline season fallback preserves original quarter");
        app.win.WindowState=WindowState.Normal;app.win.Width=1110;app.win.Height=710;
        app.win.ShowInTaskbar=false;app.win.ShowActivated=false;app.win.Opacity=0;
        app.win.Show();
        try{
            WaitFor(()=>picks.Items.Count==5 && picks.ActualHeight>0 && bar.IsArrangeValid,4);
            Assert(picks.Items.Count==5 && bar.ActualWidth<=801 && title.ActualWidth>490,
                "search bar stays bounded and a single cached row loads");
            Assert(!clear.IsVisible && !season.IsVisible && !app.UI<Button>("Add").IsVisible && app.UI<Button>("MoreSearch").IsVisible,
                "fresh search hides unused controls");
            CheckShallowWindow(app,picks);
            Press(app,"MoreSearch");
            var pop=app.UI<Popup>("SearchMenu");
            WaitFor(()=>pop.IsOpen,2);
            Assert(pop.IsOpen && !app.UI<Button>("Add").IsEnabled && app.UI<CheckBox>("Soft").IsVisible,"empty query can adjust settings without adding an empty show");
            Press(app,"MoreSearch");
            title.Text="星河";app.win.UpdateLayout();
            Assert(clear.IsVisible && season.IsVisible && app.UI<Button>("Picker").IsVisible && app.UI<Button>("Add").IsEnabled,"query exposes season and clear actions");
            app.UI<TextBox>("Number").Text="3";
            Assert(app.Input().Number=="3","inline season can still be edited");
            Press(app,"ClearQuery");
            Press(app,"RefreshPicks");
            WaitFor(()=>picks.Items.Count==5 && ((Airing)picks.Items[0]).Id==9,4);
            Assert(picks.Items.Count==5 && ((Airing)picks.Items[0]).Id==9 && app.UI<Button>("RefreshPicks").IsEnabled,
                "changing the row continues at the next available cached show");
            app.win.UpdateLayout();
            double start=bar.TranslatePoint(new Point(),shell).Y;
            var tile=Child<Button>(picks);
            app.UI<CheckBox>("Soft").IsChecked=true;
            tile.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));app.win.UpdateLayout();
            var entry=app.Input();
            Assert(entry.Number=="2" && entry.SubjectId==9 && entry.Total==12 && entry.Soft && entry.Names.Contains("Sky 9 S2"),
                "poster opens matching season, aliases, total and current subtitle preference");
            Assert(panel.IsVisible && !picks.IsVisible && !app.IsSearching,"a search with no enabled sources still enters results");
            var move=bar.RenderTransform as TranslateTransform;
            if(SystemParameters.ClientAreaAnimation){
                Assert(move!=null && move.HasAnimatedProperties,"search-to-results keeps and moves the original field");
                double first=bar.TranslatePoint(new Point(),shell).Y;
                Console.WriteLine("Search first frame origin={0:F1} first={1:F1} offset={2:F1}",start,first,move.Y);
                Assert(Math.Abs(first-start)<1 && move.Y>0,"first frame preserves field position before the next animation tick");
                var follow=panel.RenderTransform as TranslateTransform;
                Assert(follow!=null && Math.Abs(follow.Y-move.Y)<.1 && panel.Opacity==0 &&
                    panel.TranslatePoint(new Point(),shell).Y>=first+bar.ActualHeight,
                    "results enter below the field without covering it");
                double begin=move.Y;
                WaitFor(()=>move.Y>0 && move.Y<begin,1);
                Console.WriteLine("Search mid-frame offset={0:F1}",move.Y);
            }
            WaitFor(()=>bar.TranslatePoint(new Point(),shell).Y<40 && panel.Opacity==1 && (move==null || move.Y==0),2);
            double top=bar.TranslatePoint(new Point(),shell).Y;
            Assert(start>top+20 && top<40 && panel.Opacity==1,"results finish at top without leftover offset");
            Assert(!app.UI<ComboBox>("Quality").IsVisible && app.UI<Button>("ResultFilters").IsVisible &&
                app.UI<ComboBox>("Order").IsVisible,"primary sorting stays visible with filters tucked away");
            Press(app,"ResultFilters");
            var filters=app.UI<Popup>("ResultMenu");
            WaitFor(()=>filters.IsOpen,2);
            var quality=app.UI<ComboBox>("Quality");
            app.UI<ComboBox>("Order").SelectedIndex=4;quality.SelectedIndex=3;
            Assert(filters.IsOpen && quality.IsVisible && app.UI<TextBlock>("FilterSummary").Text=="WEB / TV" &&
                app.UI<StackPanel>("ActiveFilters").IsVisible,"current result filter is visible without reopening controls");
            Press(app,"ResetFilters");
            Assert(quality.SelectedIndex==0 && app.UI<ComboBox>("Order").SelectedIndex==4 &&
                !app.UI<StackPanel>("ActiveFilters").IsVisible,"reset filters keeps seed ordering");
            quality.SelectedIndex=2;
            quality.ApplyTemplate();InvisiblePopup((Popup)quality.Template.FindName("PART_Popup",quality));
            quality.IsDropDownOpen=true;
            Assert(!app.DismissMenu(filters) && filters.IsOpen,"nested dropdown gets first refusal on Escape");
            quality.IsDropDownOpen=false;
            Assert(app.DismissMenu(filters) && !filters.IsOpen,"second Escape dismisses filter panel");
            Press(app,"ClearFilters");
            Assert(!filters.IsOpen && quality.SelectedIndex==0,"clear result filters from the toolbar");
            Press(app,"ResultFilters");
            Press(app,"ClearQuery");app.win.UpdateLayout();
            Assert(!filters.IsOpen,"clearing a query closes its filter menu");
            if(SystemParameters.ClientAreaAnimation){
                var greeting=app.UI<TextBlock>("SearchGreeting");
                var above=greeting.RenderTransform as TranslateTransform;
                Assert(above!=null && Math.Abs(move.Y-above.Y)<.1 && move.Y<0 && greeting.Opacity==0 &&
                    greeting.TranslatePoint(new Point(0,greeting.ActualHeight),shell).Y<bar.TranslatePoint(new Point(),shell).Y,
                    "greeting returns above the field without crossing its path");
            }
            WaitFor(()=>Math.Abs(bar.TranslatePoint(new Point(),shell).Y-start)<.1 &&
                app.UI<StackPanel>("SearchDiscovery").RenderTransform.Value.OffsetY==0 && app.UI<System.Windows.Shapes.Rectangle>("PreviousPicks").Fill==null,2);
            Assert(picks.IsVisible && !panel.IsVisible && Math.Abs(bar.TranslatePoint(new Point(),shell).Y-start)<.1 &&
                title.Text=="" && !clear.IsVisible && !season.IsVisible,"clear returns field to original position and resets controls");
            var face=PosterLight(picks);
            var caption=Child<TextBlock>(Child<Button>(picks));
            Assert(face!=null && caption.FontWeight==FontWeights.Normal && caption.FontSize==16 &&
                caption.FontFamily.Source.StartsWith("Arial, Microsoft YaHei UI"),"desktop captions keep the regular 16 unit type and mixed-script font order");
            if(SystemParameters.ClientAreaAnimation){
                double width=picks.ActualWidth;
                var at=caption.TranslatePoint(new Point(),shell);
                app.LightPoster(face,new Point(face.ActualWidth*.3,face.ActualHeight*.6));
                var zoom=(ScaleTransform)((Grid)face.Parent).RenderTransform;
                var light=(RadialGradientBrush)face.Background;
                WaitFor(()=>zoom.ScaleX>1.025 && light.Opacity>.99,2);
                Console.WriteLine("Hover zoom={0:F3} shine={1:F3} layout shift={2:F4}",zoom.ScaleY,light.Opacity,(caption.TranslatePoint(new Point(),shell)-at).Length);
                Assert(picks.ActualWidth==width && zoom.ScaleY>1.025 && (light.Center-new Point(.3,.6)).Length<.001 &&
                    (caption.TranslatePoint(new Point(),shell)-at).Length<.1,"hover scales only the cover, keeping its caption stationary");
            }
            title.Text="星河";app.UI<TextBox>("Number").Text="2";app.UI<TextBox>("Total").Text="12";
            Press(app,"MoreSearch");Press(app,"Add");
            Assert(!pop.IsOpen && app.db.Items.Single().Title=="星河" && app.db.Items.Single().Number=="2" &&
                app.UI<TabControl>("Tabs").SelectedIndex==App.WatchPage,"subscription in overflow closes menu and keeps season");
            if(SystemParameters.ClientAreaAnimation){
                var scale=(ScaleTransform)((Grid)face.Parent).RenderTransform;
                Assert(scale.ScaleX==1 && scale.ScaleY==1 && ((RadialGradientBrush)face.Background).Opacity==0,
                    "leaving the poster wall clears magnification and follows recycled items safely");
            }
        }finally{app.win.Close();}
    }
}
