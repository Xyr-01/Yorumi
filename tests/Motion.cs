using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

partial class App {
    internal System.Windows.Media.Animation.AnimationClock SlideForTest{get{return slideClock;}}
}

partial class Tests {
    // Let the dispatcher actually go idle. A sequence of back-to-back RaiseEvent calls
    // can conceal clocks incorrectly tied to the previous frame of an inactive window.
    static void PumpMotion(int milliseconds){
        var frame=new DispatcherFrame();
        var timer=new DispatcherTimer(DispatcherPriority.Normal){Interval=TimeSpan.FromMilliseconds(milliseconds)};
        timer.Tick+=delegate{timer.Stop();frame.Continue=false;};
        timer.Start();Dispatcher.PushFrame(frame);
    }
    static bool AtNextDraw(Func<bool> sample){
        bool called=false,ok=false;
        EventHandler inspect=delegate{
            if(!called){called=true;ok=sample();}
        };
        CompositionTarget.Rendering+=inspect;
        try{WaitFor(()=>called,2);}
        finally{CompositionTarget.Rendering-=inspect;}
        return called && ok;
    }
    static void MotionTests(){
        var dir=Directory.CreateDirectory("build/motion-"+Guid.NewGuid().ToString("N")).FullName;
        var file=Path.Combine(dir,"library.xml");
        var app=new App(file);
        app.db.OfflineCovers=app.db.OfflineHints=true;
        var tabs=app.UI<TabControl>("Tabs");
        var check=app.UI<CheckBox>("MotionEnabled");
        Assert(!app.db.ReduceMotion && check.IsChecked==true,"older libraries inherit system animation preference");
        app.win.WindowState=WindowState.Normal;app.win.Width=1050;app.win.Height=675;
        app.win.ShowInTaskbar=false;app.win.ShowActivated=false;app.win.Opacity=0;
        app.win.Show();
        try{
            WaitFor(()=>tabs.IsLoaded,3);
            var marker=(Border)tabs.Template.FindName("NavigationHighlight",tabs);
            var position=(TranslateTransform)marker.RenderTransform;
            var fade=(Border)tabs.Template.FindName("OutgoingPage",tabs);
            var page=(Border)tabs.Template.FindName("PageSurface",tabs);
            var stage=(Grid)tabs.Template.FindName("Viewport",tabs);
            Func<double> incoming=()=>page.RenderTransform.Value.OffsetY;
            Func<double> leaving=()=>fade.RenderTransform.Value.OffsetY;
            var layer=(System.Windows.Shapes.Rectangle)tabs.Template.FindName("OutgoingView",tabs);
            var original=(FrameworkElement)((TabItem)tabs.Items[App.LibraryPage]).Content;
            var view=(FrameworkElement)((TabItem)tabs.Items[App.SearchPage]).Content;
            if(SystemParameters.ClientAreaAnimation)PumpMotion(540);
            tabs.SelectedIndex=App.SearchPage;
            Assert(view.IsHitTestVisible && app.UI<TextBox>("TitleBox").IsEnabled,"incoming page accepts input without waiting for an animation");
            if(SystemParameters.ClientAreaAnimation){
                var held=layer.Fill as VisualBrush;
                Assert(held!=null && held.Visual==original && !held.AutoLayoutContent && !fade.IsHitTestVisible && fade.Opacity==1,
                    "first frame shows previous page without blocking input or remeasuring it");
                Assert(position.HasAnimatedProperties && position.Y==0 && incoming()>=stage.ActualHeight && leaving()==0 && view.Opacity==1,
                    "next section starts beneath the undimmed current page");
                Assert(AtNextDraw(()=>incoming()>=stage.ActualHeight && layer.Fill!=null && position.Y<98),
                    "idle time does not consume the first frame of navigation");
                WaitFor(()=>incoming()>1 && leaving()<-1,2);
                Console.WriteLine("Transition sample y={0:F2} incoming={1:F2} previous={2:F2}",position.Y,incoming(),leaving());
                Assert(incoming()>0 && leaving()<0 && Math.Abs(incoming()-leaving()-stage.ActualHeight-24)<.1,
                    "old and new pages remain adjacent without overlap during a downward move");
                double anchor=leaving(),prior=incoming();
                tabs.SelectedIndex=App.LibraryPage;
                Assert(Math.Abs(incoming()-anchor)<.1 && Math.Abs(leaving()-prior)<.1,
                    "reversing direction preserves both positions on the first frame");
                WaitFor(()=>layer.Fill==null && position.Y==0,2);
                Assert(layer.Fill==null && fade.Opacity==0 && !fade.HasAnimatedProperties && incoming()==0 && leaving()==0,
                    "finished transition releases both transforms, the old page and the animation clock");
                tabs.SelectedIndex=App.SearchPage;
                WaitFor(()=>layer.Fill==null && position.Y==98,2);
                tabs.SelectedIndex=App.LibraryPage;
                Assert(incoming()<=-stage.ActualHeight && leaving()==0,"upward navigation enters from above");
                var center=layer.Fill as VisualBrush;
                Assert(center!=null && center.Visual==view && center.Viewbox.Top==0 && center.Viewbox.Size==fade.RenderSize,
                    "centered content retains layout offset exactly once on departure");
            }
            // Keep the original clock alive so a GC cannot hide continuous idle rendering.
            var interrupted=app.SlideForTest;
            bool removed=false;
            if(interrupted!=null)interrupted.RemoveRequested+=delegate{removed=true;};
            foreach(int panel in new[]{App.ShelfPage,App.SearchPage,App.SettingsPage,App.DownloadPage,App.SearchPage})
                tabs.SelectedIndex=panel;
            WaitFor(()=>position.Y==98 && layer.Fill==null && incoming()==0,2);
            Console.WriteLine("Rapid switch end tab={0} y={1:R} opacity={2:R}",tabs.SelectedIndex,position.Y,view.Opacity);
            Assert(tabs.SelectedIndex==App.SearchPage && position.Y==98 && view.Opacity==1 && layer.Fill==null,
                "rapid page switches finish on selected row without stale effects");
            if(SystemParameters.ClientAreaAnimation){
                WaitFor(()=>removed,1);
                Console.WriteLine("Pre-render cancellation removed={0} state={1}",removed,interrupted==null?"none":interrupted.CurrentState.ToString());
                Assert(interrupted!=null && removed && interrupted.CurrentState==System.Windows.Media.Animation.ClockState.Stopped,
                    "a slide superseded before its first paint releases the paused WPF clock without waiting for GC");
            }
            tabs.SelectedIndex=App.SettingsPage;
            check.IsChecked=false;
            check.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Assert(app.db.ReduceMotion && position.Y==App.SettingsPage*49.0 && !position.HasAnimatedProperties && layer.Fill==null &&
                !fade.HasAnimatedProperties,"disable motion stops current highlight and clears transition at more");
            tabs.SelectedIndex=App.SearchPage;
            Assert(position.Y==98 && !position.HasAnimatedProperties && view.Opacity==1 && !view.HasAnimatedProperties && layer.Fill==null,
                "reduced motion immediately reveals the correct page");
            tabs.SelectedIndex=App.LibraryPage;
            Assert(position.Y==0 && incoming()==0 && leaving()==0,"selected navigation background returns to first row");
            if(SystemParameters.ClientAreaAnimation){
                check.IsChecked=true;check.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                MakeSeasonCache(app.SeasonDir,DateTime.Today);
                PumpMotion(500);
                Press(app,"EmptyCalendar");
                Assert(tabs.SelectedIndex==App.CalendarPage && incoming()>=stage.ActualHeight && AtNextDraw(()=>layer.Fill!=null && incoming()>=stage.ActualHeight && Math.Abs(leaving())<.1),
                    "browse calendar on an empty library uses the same vertical motion after idle");
                app.win.Width+=40;app.win.UpdateLayout();
                Assert(layer.Fill==null && incoming()==0 && leaving()==0,"resize clears an interrupted slide");
                foreach(int index in new[]{App.SearchPage,App.ShelfPage,App.WatchPage,App.DownloadPage,App.SettingsPage,App.SearchPage}){
                    int direction=Math.Sign(index-tabs.SelectedIndex);
                    tabs.SelectedIndex=index;app.win.UpdateLayout();
                    Assert(Math.Sign(incoming())==direction && layer.Fill!=null,"page direction follows the order of section "+index);
                    WaitFor(()=>layer.Fill==null,2);
                }
                Press(app,"FromCalendar");
                Assert(tabs.SelectedIndex==App.CalendarPage && incoming()<0,"season link inside search returns upwards");
                check.IsChecked=false;check.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                tabs.SelectedIndex=App.LibraryPage;
            }
            var segment=(TranslateTransform)app.UI<Border>("ScopeMarker").RenderTransform;
            Press(app,"LocalWatch");app.UI<RadioButton>("Waiting").IsChecked=true;
            Assert(segment.X==56 && !segment.HasAnimatedProperties,"reduced motion places the segment marker on the second option");
            app.UI<RadioButton>("WishList").IsChecked=true;
            Assert(segment.X==112,"third segment has its own position");
            app.UI<RadioButton>("LibraryAll").IsChecked=true;
            Assert(segment.X==0,"the segment marker follows the active filter");
            var shell=app.UI<DockPanel>("Shell");
            var edges=app.UI<ComboBox>("TextEdges");
            Assert(!app.db.GrayText && edges.SelectedIndex==0 && TextOptions.GetTextRenderingMode(shell)==TextRenderingMode.Auto &&
                TextOptions.GetTextHintingMode(shell)==TextHintingMode.Fixed && TextOptions.GetTextFormattingMode(app.UI<TextBox>("TitleBox"))==TextFormattingMode.Ideal &&
                app.win.UseLayoutRounding && shell.SnapsToDevicePixels,"system smoothing, fixed hinting and ideal layout are used for desktop type");
            edges.SelectedIndex=1;
            Assert(app.db.GrayText && TextOptions.GetTextRenderingMode(shell)==TextRenderingMode.Grayscale &&
                TextOptions.GetTextRenderingMode(app.UI<System.Windows.Controls.Primitives.Popup>("SearchMenu").Child)==TextRenderingMode.Grayscale,
                "grayscale applies to both the main window and separate menus");
        }finally{app.win.Close();}
        Assert(Library.Read(file).ReduceMotion,"reduced motion choice survives restart");
        Assert(Library.Read(file).GrayText,"text smoothing choice survives restart");
    }
}
