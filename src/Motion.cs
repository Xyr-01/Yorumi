using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;

partial class App {
    // Keep the page live and hit-testable. No bitmap snapshots or layout animations.
    bool MotionAllowed { get {
        return !db.ReduceMotion && SystemParameters.ClientAreaAnimation &&
            win.IsVisible && win.WindowState!=WindowState.Minimized;
    }}
    static void Tween(Animatable target,DependencyProperty property,double from,double to,int ms){
        target.BeginAnimation(property,null);
        target.SetValue(property,to);
        if(ms<=0 || Math.Abs(from-to)<.01)return;
        var clock=Curve(from,to,ms).CreateClock();
        target.ApplyAnimationClock(property,clock,HandoffBehavior.SnapshotAndReplace);
        StartAtFirstFrame(clock);
    }
    static void StartAtFirstFrame(AnimationClock clock){
        // Set the initial value synchronously, then start time at the next render tick.
        // A quiet window may not have drawn for seconds. The last tick predates the click.
        clock.Controller.SeekAlignedToLastTick(TimeSpan.Zero,TimeSeekOrigin.BeginTime);
        clock.Controller.Begin();
    }
    static DoubleAnimation Curve(double from,double to,int ms){
        return new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(ms)){
            EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop
        };
    }
    static TranslateTransform MotionOffset(FrameworkElement element){
        var offset=element.RenderTransform as TranslateTransform;
        if(offset==null || offset.IsFrozen)element.RenderTransform=offset=new TranslateTransform();
        return offset;
    }
    static void ResetView(FrameworkElement element){
        if(element==null)return;
        element.BeginAnimation(UIElement.OpacityProperty,null);
        var offset=element.RenderTransform as TranslateTransform;
        if(offset!=null && !offset.IsFrozen)offset.BeginAnimation(TranslateTransform.YProperty,null);
    }
    void EnterView(FrameworkElement element,double y,int ms,double opacity,bool gradual=false){
        if(element==null)return;
        if(!MotionAllowed){ResetView(element);return;}
        Tween(MotionOffset(element),TranslateTransform.YProperty,y,0,ms);
        var fade=Curve(opacity,1,ms);
        if(gradual)fade.EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseInOut};
        var clock=fade.CreateClock();
        element.ApplyAnimationClock(UIElement.OpacityProperty,clock,HandoffBehavior.SnapshotAndReplace);
        StartAtFirstFrame(clock);
    }
    void HighlightTab(TabControl tabs,bool animate){
        var marker=tabs.Template.FindName("NavigationHighlight",tabs) as Border;
        if(marker==null || tabs.SelectedIndex<0)return;
        var offset=MotionOffset(marker);
        // Six destinations followed by the settings and actions menu.
        double target=tabs.SelectedIndex*49.0;
        Tween(offset,TranslateTransform.YProperty,offset.Y,target,animate && MotionAllowed?265:0);
    }
    Border outgoingPage;
    System.Windows.Shapes.Rectangle outgoingView;
    AnimationClock slideClock;
    int slideFrom=-1;
    void ClearOutgoing(){
        if(outgoingPage==null)return;
        if(slideClock!=null){
            slideClock=null;slideFrom=-1;
            pageSurface.RenderTransform=Transform.Identity;
            outgoingPage.RenderTransform=Transform.Identity;
        }
        outgoingPage.BeginAnimation(UIElement.OpacityProperty,null);
        outgoingPage.Opacity=0;
        outgoingView.Fill=null;
    }
    void LeavePage(FrameworkElement old,int from,int to,bool connected){
        if(old==null || !MotionAllowed || viewport==null || viewport.ActualWidth<1 || viewport.ActualHeight<1){
            ClearOutgoing();return;
        }
        double stride=(to>from?1:-1)*(viewport.ActualHeight+24);
        double start=stride;
        Brush previous=null;
        if(slideClock!=null && !connected){
            double current=pageSurface.RenderTransform.Value.OffsetY;
            if(to==slideFrom){
                // Reverse from the exact on-screen position of the returning page.
                start=outgoingPage.RenderTransform.Value.OffsetY;
            }else if(Math.Abs(current)>.5*Math.Abs(stride)){
                // Redirect a second click before an intermediate page takes over the viewport.
                // Keep one detached page at most, even when the user holds an arrow key.
                previous=outgoingView.Fill;
                from=slideFrom;
                if(Math.Sign(current)==Math.Sign(stride))start=current;
            }
        }
        ClearOutgoing();
        if(previous==null){
            if(old.ActualWidth<1 || old.ActualHeight<1)return;
            previous=new VisualBrush{AutoLayoutContent=false,Visual=old,ViewboxUnits=BrushMappingMode.Absolute,
                Viewbox=new Rect(viewport.RenderSize)};
        }
        outgoingView.Fill=previous;
        if(connected){
            var fade=Curve(1,0,380);
            fade.EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseInOut};
            var release=fade.CreateClock();
            release.Completed+=delegate{if(outgoingView.Fill==previous)ClearOutgoing();};
            outgoingPage.ApplyAnimationClock(UIElement.OpacityProperty,release,HandoffBehavior.SnapshotAndReplace);
            StartAtFirstFrame(release);
            return;
        }
        if(Math.Abs(start)<.5){ClearOutgoing();return;}
        // Two adjacent, opaque pages share a single position. Move only the transform,
        // never the layout, text scale, scroll position or sidebar hit targets.
        slideFrom=from;
        outgoingPage.Opacity=1;
        slideClock=SlidePair(pageSurface,outgoingPage,false,stride,start);
        slideClock.Completed+=ReleaseSlide;
    }
    void ReleaseSlide(object sender,EventArgs e){
        if(slideClock==sender)ClearOutgoing();
    }
    static AnimationClock SlidePair(FrameworkElement next,FrameworkElement old,bool horizontal,double stride,double start){
        var track=new TranslateTransform();
        var origin=new TransformGroup();
        origin.Children.Add(horizontal?new TranslateTransform(-stride,0):new TranslateTransform(0,-stride));
        origin.Children.Add(track);
        next.RenderTransform=track;
        old.RenderTransform=origin;
        double fraction=Math.Min(1,Math.Abs(start/stride));
        int ms=(int)Math.Round(115+(horizontal?220:255)*Math.Sqrt(fraction));
        var frames=new DoubleAnimationUsingKeyFrames{Duration=TimeSpan.FromMilliseconds(ms),FillBehavior=FillBehavior.Stop};
        frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(start,KeyTime.FromPercent(0)));
        frames.KeyFrames.Add(new SplineDoubleKeyFrame(0,KeyTime.FromPercent(1),new KeySpline(.32,.09,.20,1)));
        var clock=frames.CreateClock();
        track.ApplyAnimationClock(horizontal?TranslateTransform.XProperty:TranslateTransform.YProperty,clock,HandoffBehavior.SnapshotAndReplace);
        StartAtFirstFrame(clock);
        // A cold layout can take several frames on a large poster wall. Hold the starting
        // position until the first layout/render pass finishes. A paused clock on a detached
        // transform keeps WPF requesting frames until GC. Remove it if the view changed.
        clock.Controller.Pause();
        next.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(()=>{
            if(next.RenderTransform==track)clock.Controller.Resume();
            else clock.Controller.Remove();
        }));
        return clock;
    }
    readonly string[] hintMenus={"SuggestPopup","ShelfHints"};
    void SyncMotion(){
        var tabs=UI<TabControl>("Tabs");
        HighlightTab(tabs,false);
        CancelExpansion();
        ClearOutgoing();
        ClearPoster(false);StopRail();SettleDetails();EndSectionChange();
        MoveSegment("Scope",false);MoveSegment("Season",false);
        StopSearchMotion();
        foreach(TabItem tab in tabs.Items)ResetView(tab.Content as FrameworkElement);
        ResetAuxiliaryMotion();
        foreach(string key in new[]{"Inspector","BookInspector","SearchPicks"})ResetView(UI<FrameworkElement>(key));
    }
    void SetupMotion(TabControl tabs){
        SetupPosterMotion();
        foreach(var key in new[]{"Scope","Season"}){
            var strip=UI<StackPanel>(key+"Tabs");
            strip.AddHandler(ToggleButton.CheckedEvent,new RoutedEventHandler((o,e)=>MoveSegment(key,true)));
            MoveSegment(key,false);
        }
        tabs.ApplyTemplate();
        tabs.Loaded+=delegate{
            outgoingPage=tabs.Template.FindName("OutgoingPage",tabs) as Border;
            outgoingView=tabs.Template.FindName("OutgoingView",tabs) as System.Windows.Shapes.Rectangle;
            SetupConnections(tabs);
            HighlightTab(tabs,false);
        };
        SetupAuxiliaryMotion();
        win.Closed+=delegate{CancelExpansion();ClearOutgoing();EndSectionChange();ResetAuxiliaryMotion();StopRail();};
        int previous=tabs.SelectedIndex;
        tabs.SelectionChanged+=delegate(object sender,SelectionChangedEventArgs e){
            if(e.OriginalSource!=tabs || tabs.SelectedIndex<0)return;
            bool returning=previous==SearchPage && posterLink!=null && tabs.SelectedIndex==posterLink.Page && MotionAllowed && viewport!=null;
            Rect origin=returning?(launchShape!=null?launchShape.Rect:new Rect(viewport.RenderSize)):Rect.Empty;
            if(previous==SearchPage)StopSearchMotion();
            StopRail();SettleDetails();EndSectionChange();
            ResetAuxiliaryMotion();
            CancelExpansion();
            ClearPoster(false);
            HighlightTab(tabs,true);
            var old=e.RemovedItems.Count==0?null:((TabItem)e.RemovedItems[0]).Content as FrameworkElement;
            ResetView(old);
            LeavePage(old,previous,tabs.SelectedIndex,connectedNavigation || returning);
            if(returning)ReturnToPoster(tabs.SelectedIndex,origin);
            if(previous==SearchPage)posterLink=null;
            previous=tabs.SelectedIndex;
        };
        // Change only the detail view when the selection changes, never the whole poster wall.
        foreach(var pair in new[]{new[]{"Works","Inspector"},new[]{"Shelf","BookInspector"}}){
            var list=UI<ListBox>(pair[0]);
            var details=UI<Border>(pair[1]);
            list.SelectionChanged+=delegate(object sender,SelectionChangedEventArgs e){
                if(e.OriginalSource==list && list.IsVisible && e.AddedItems.Count>0 && e.RemovedItems.Count>0)
                    EnterView(details,5,150,.55);
            };
        }
    }
}
