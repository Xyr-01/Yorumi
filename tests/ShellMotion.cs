using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

partial class App {
    internal void SeekPanel(bool rail){
        var clock=rail?railClock:detailsClock;
        if(clock==null)throw new Exception("No active panel transition");
        clock.Controller.Pause();
        clock.Controller.SeekAlignedToLastTick(TimeSpan.FromMilliseconds(48),TimeSeekOrigin.BeginTime);
        win.UpdateLayout();
    }
}
partial class Tests {
    static void ShellMotionTests(){
        var app=Isolated();app.db.OfflineCovers=app.db.OfflineHints=true;
        var tabs=app.UI<TabControl>("Tabs");
        app.win.WindowState=WindowState.Normal;app.win.ShowInTaskbar=false;app.win.ShowActivated=false;app.win.Opacity=0;
        app.win.Width=1540;app.win.Height=850;app.win.Show();
        try{
            WaitFor(()=>tabs.IsLoaded,3);app.win.UpdateLayout();
            var rail=app.UI<DockPanel>("RailBrand");
            var nav=(Border)tabs.Template.FindName("RailItems",tabs);
            var view=(Grid)tabs.Template.FindName("Viewport",tabs);
            var frame=app.UI<Border>("QueryBar");
            var initial=frame.TranslatePoint(new Point(),app.UI<DockPanel>("Shell"));
            Assert(rail.Width==202 && nav.Width==202,"wide layout starts at full rail width");
            Press(app,"TogglePane");app.win.UpdateLayout();
            if(SystemParameters.ClientAreaAnimation){
                Assert(rail.Width==202 && nav.Width==rail.Width && view.RenderTransform.Value.OffsetX==65.5,
                    "rail starts at original width with a half-width offset for centered content");
                app.SeekPanel(true);
                double at=rail.Width;
                Assert(at>71 && at<202 && at==nav.Width,"branding and navigation fold in sync");
                Press(app,"TogglePane");
                Assert(Math.Abs(rail.Width-at)<.5,"reverse sidebar from the current position");
            }else Press(app,"TogglePane");
            WaitFor(()=>rail.Width==202 && view.RenderTransform.Value.IsIdentity,2);app.win.UpdateLayout();
            Assert(rail.Width==202 && (frame.TranslatePoint(new Point(),app.UI<DockPanel>("Shell"))-initial).Length<1,
                "rail round trip does not drift the query position");
            app.win.Width=1090;app.win.UpdateLayout();
            double x=view.TranslatePoint(new Point(),app.UI<DockPanel>("Shell")).X;
            Press(app,"TogglePane");app.win.UpdateLayout();
            Assert(view.TranslatePoint(new Point(),app.UI<DockPanel>("Shell")).X==x,"overlay rail does not shift narrow content");
            Press(app,"TogglePane");
            var entry=new Entry{Title="星河 | Star",Number="3",Total=12};
            var sample=WebSample(entry,"03");sample.ReadPage=true;
            app.ShowReleases(entry,new System.Collections.Generic.List<Hit>{sample});app.win.UpdateLayout();
            var area=app.UI<Grid>("CompareArea");var row=area.RowDefinitions[2];
            var body=app.UI<Grid>("PreviewBody");
            Assert(row.ActualHeight>=42 && row.ActualHeight<=44 && !body.IsVisible,"resource bar opens compact");
            Press(app,"ToggleInfo");app.win.UpdateLayout();
            if(SystemParameters.ClientAreaAnimation){
                app.SeekPanel(false);double at=row.ActualHeight;
                Assert(body.IsVisible && at>44 && at<157,"details slide up under the selected result");
                Press(app,"ToggleInfo");app.win.UpdateLayout();
                Assert(!body.IsHitTestVisible && Math.Abs(at-row.ActualHeight)<1,"reversing details keeps the displayed height and blocks hidden targets");
                Press(app,"ToggleInfo");
            }
            WaitFor(()=>body.Opacity==1 && row.ActualHeight>100 && !row.HasAnimatedProperties,2);
            Assert(row.ActualHeight>100 && body.IsVisible && body.IsHitTestVisible && !row.HasAnimatedProperties,"details settle before a manual splitter drag");
            Press(app,"ToggleInfo");WaitFor(()=>!body.IsVisible,2);app.win.UpdateLayout();
            Assert(!body.IsVisible && row.ActualHeight<=44 && app.UI<DataGrid>("Results").SelectedItem==sample,"closing details keeps the selection");
            var check=app.UI<CheckBox>("MotionEnabled");check.IsChecked=false;
            check.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Press(app,"ToggleInfo");Press(app,"TogglePane");app.win.UpdateLayout();
            Assert(!row.HasAnimatedProperties && body.IsVisible && rail.Width==202 && !rail.HasAnimatedProperties,
                "reduced motion skips both panel animations");
        }finally{app.win.Close();}
    }
}
