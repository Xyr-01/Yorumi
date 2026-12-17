using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

partial class Tests {
    static void ConnectedTests(){
        var app=Isolated();
        app.db.OfflineCovers=app.db.OfflineHints=true;
        app.db.Disabled=Source.All.Select(x=>x.Name).ToList();
        MakeSeasonCache(app.SeasonDir,DateTime.Today);
        var tabs=app.UI<TabControl>("Tabs");
        var picks=app.UI<ItemsControl>("SearchPicks");
        var panel=app.UI<Border>("ResultPanel");
        app.win.ShowInTaskbar=false;app.win.ShowActivated=false;app.win.Opacity=0;
        app.win.WindowState=WindowState.Normal;app.win.Width=1460;app.win.Height=870;
        app.win.Show();
        try{
            WaitFor(()=>picks.Items.Count==5 && picks.IsArrangeValid,4);
            app.win.UpdateLayout();
            var stage=(Grid)tabs.Template.FindName("Viewport",tabs);
            var plate=(Path)tabs.Template.FindName("LaunchPlate",tabs);
            var art=(Path)tabs.Template.FindName("LaunchArt",tabs);
            var old=(Rectangle)tabs.Template.FindName("HeldResults",tabs);
            var page=(Border)tabs.Template.FindName("PageSurface",tabs);
            var previous=(Border)tabs.Template.FindName("OutgoingPage",tabs);
            var back=app.UI<Rectangle>("PreviousPicks");
            var greeting=app.UI<Rectangle>("PreviousGreeting");
            var field=app.UI<Border>("QueryBar");
            Func<bool> clean=()=>plate.Data==null && art.Fill==null && art.Data==null && old.Fill==null && old.Clip==null &&
                back.Fill==null && greeting.Fill==null && page.Clip==null && previous.Clip==null &&
                app.UI<Grid>("ResultViewport").Clip==null && Panel.GetZIndex(previous)==0;
            Action<int> open=i=>{
                app.win.UpdateLayout();
                var tile=Child<Button>(picks.ItemContainerGenerator.ContainerFromIndex(i));
                tile.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));app.win.UpdateLayout();
            };
            if(SystemParameters.ClientAreaAnimation){
                var face=PosterLight(picks.ItemContainerGenerator.ContainerFromIndex(4));
                Rect start=face.TransformToAncestor(stage).TransformBounds(new Rect(face.RenderSize));
                open(4);
                var shape=plate.Data as RectangleGeometry;
                Assert(shape!=null && (shape.Rect.Location-start.Location).Length<1 && Math.Abs(shape.Rect.Width-start.Width)<1 &&
                    back.Fill!=null && art.Fill!=null && !art.IsHitTestVisible && field.IsEnabled && !app.UI<GridSplitter>("ResizeInfo").IsVisible,
                    "result reveal starts at the clicked artwork, leaves input live and hides an empty splitter");
                WaitFor(()=>shape.Rect.Width>start.Width+2 && shape.Rect.Width<stage.ActualWidth-1,1);
                Assert(shape.Rect.Width>start.Width && art.Data!=null && art.Data.Bounds.Width<start.Width*1.21,
                    "opening expands a rounded surface without blowing up the cover");
                Rect halfway=shape.Rect;
                Assert(app.BackToPoster(),"back works during the first opening");
                app.win.UpdateLayout();
                var reverse=plate.Data as RectangleGeometry;
                Assert(reverse!=null && reverse!=shape && Math.Abs(reverse.Rect.Width-halfway.Width)<1 &&
                    !panel.IsVisible && picks.IsVisible && old.Fill!=null,"reverse starts at the interrupted contour with a retained result drawing");
                open(2);
                Assert(panel.IsVisible && old.Fill==null && app.Input().SubjectId==((Airing)picks.Items[2]).Id,"a new card replaces the old return without stale data");
                WaitFor(clean,2);
                Assert(clean() && panel.IsVisible,"finished card motion releases all brushes and clip geometries");
                app.win.Width=1105;app.win.UpdateLayout();
                Assert(app.BackToPoster(),"resized search still finds the selected show");
                app.win.UpdateLayout();
                WaitFor(clean,2);
                Assert(clean() && !app.BackToPoster() && picks.IsVisible,"back after resize stops at the shelf, with no duplicate navigation");
                open(0);app.win.Width=1420;app.win.UpdateLayout();
                Assert(clean() && panel.IsVisible,"resizing releases a running clip without hiding results");
                var more=app.LoadSeasonSamples(true);WaitFor(()=>more.IsCompleted,3);app.win.UpdateLayout();
                app.BackToPoster();app.win.UpdateLayout();
                Assert(clean() && picks.IsVisible,"a changed recommendation row cannot redirect to a recycled tile");
                tabs.SelectedIndex=App.CalendarPage;
                var calendar=app.UI<ListBox>("SeasonGrid");
                WaitFor(()=>calendar.Items.Count>3 && calendar.IsArrangeValid,4);
                calendar.SelectedIndex=1;app.win.UpdateLayout();
                var chosen=(Airing)calendar.SelectedItem;
                PumpMotion(850); // as when the viewer pauses to read before pressing Find
                var active=(FrameworkElement)app.UI<Grid>("SearchSurface");
                Press(app,"SeasonFind");app.win.UpdateLayout();
                Assert(page.Clip==plate.Data && page.Clip!=null && Panel.GetZIndex(previous)==-1 && tabs.SelectedIndex==App.SearchPage,
                    "calendar search grows over the original wall from its selected poster");
                var reveal=plate.Data as RectangleGeometry;
                Assert(AtNextDraw(()=>reveal==plate.Data && reveal.Rect.Width<stage.ActualWidth && page.Clip!=null),
                    "a visible poster still expands on the first real frame after idle");
                WaitFor(()=>reveal.Rect.Width>stage.ActualWidth*.22,1);
                Assert(plate.Data!=null && Math.Abs(active.RenderTransform.Value.OffsetY-reveal.Rect.Top)<1 &&
                    Math.Abs(active.RenderTransform.Value.OffsetX+(stage.ActualWidth-reveal.Rect.Width)/2-reveal.Rect.X)<1,
                    "heading follows the moving top edge of the result surface");
                WaitFor(clean,2);
                Assert(active.RenderTransform.Value.IsIdentity && app.BackToPoster(),"calendar return is available");
                app.win.UpdateLayout();
                Assert(tabs.SelectedIndex==App.CalendarPage && calendar.SelectedItem==chosen && previous.Clip==plate.Data && previous.Clip!=null,
                    "calendar return clips only the departing results and retains selection");
                WaitFor(clean,2);
                Assert(clean(),"calendar closes without retaining artwork");
                app.win.Width=1030;app.win.Height=660;app.win.UpdateLayout();
                var scroller=Child<ScrollViewer>(calendar);
                scroller.ScrollToEnd();app.win.UpdateLayout();
                var footer=app.UI<Border>("AirFooter");
                var area=footer.TransformToAncestor(stage).TransformBounds(new Rect(footer.RenderSize));
                double offset=scroller.VerticalOffset;
                Press(app,"SeasonFind");app.win.UpdateLayout();
                var dock=plate.Data as RectangleGeometry;
                Assert(offset>200 && dock!=null && Math.Abs(dock.Rect.Top-area.Top)<1 &&
                    Math.Abs(dock.Rect.Width-area.Width)<1 && art.Fill==null,
                    "when the poster has scrolled out, Find grows from the visible selected-work footer");
                WaitFor(clean,2);
                Assert(app.BackToPoster(),"scrolled calendar still has a return target");
                app.win.UpdateLayout();WaitFor(clean,2);
                Assert(calendar.SelectedItem==chosen && Math.Abs(scroller.VerticalOffset-offset)<1 && clean(),
                    "return retains the exact scroll position and the original selection");
                tabs.SelectedIndex=App.SearchPage;Press(app,"ClearQuery");app.win.UpdateLayout();
            }
            app.db.ReduceMotion=true;
            open(1);
            Assert(clean() && panel.IsVisible && app.BackToPoster() && picks.IsVisible && clean(),
                "reduced motion keeps the same navigation and skips all transitional drawings");
        }finally{app.win.Close();}
    }
}
