using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

partial class App {
    // Only identity survives navigation. The realized controls may be recycled or resized.
    sealed class PosterLink {
        public int Page,Id;
        public string WorkTitle;
        public bool Matches(object item){
            var series=item as Airing;
            var work=item as Work;
            return series!=null?Id>0 && series.Id==Id:work!=null && work.Title==WorkTitle;
        }
    }
    Grid viewport;
    Border pageSurface;
    Path launchPlate,launchArt;
    Rectangle previousPicks,previousGreeting,heldResults;
    Grid resultViewport;
    PosterLink posterLink;
    RectangleGeometry launchShape;
    EventHandler findReturn;
    bool connectedNavigation;

    static Border PosterFace(DependencyObject node){
        var border=node as Border;
        if(border!=null && Object.Equals(border.Tag,"CoverLight"))return border;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++){
            var found=PosterFace(VisualTreeHelper.GetChild(node,i));
            if(found!=null)return found;
        }
        return null;
    }
    void SetupConnections(TabControl tabs){
        if(viewport!=null)return;
        viewport=(Grid)tabs.Template.FindName("Viewport",tabs);
        pageSurface=(Border)tabs.Template.FindName("PageSurface",tabs);
        launchPlate=(Path)tabs.Template.FindName("LaunchPlate",tabs);
        launchArt=(Path)tabs.Template.FindName("LaunchArt",tabs);
        previousPicks=UI<Rectangle>("PreviousPicks");
        previousGreeting=UI<Rectangle>("PreviousGreeting");
        previousSection=(Rectangle)tabs.Template.FindName("PreviousSection",tabs);
        heldResults=(Rectangle)tabs.Template.FindName("HeldResults",tabs);
        resultViewport=UI<Grid>("ResultViewport");
        viewport.SizeChanged+=delegate{CancelExpansion();ClearOutgoing();EndSectionChange();};
        win.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
            if(e.Key==Key.System && e.SystemKey==Key.Left && Keyboard.Modifiers==ModifierKeys.Alt)e.Handled=BackToPoster();
        };
        win.PreviewMouseDown+=delegate(object sender,MouseButtonEventArgs e){
            if(e.ChangedButton==MouseButton.XButton1)e.Handled=BackToPoster();
        };
    }
    internal bool BackToPoster(){
        if(choosingSubject || posterLink==null || UI<TabControl>("Tabs").SelectedIndex!=SearchPage)return false;
        CloseMenus();CloseHints();
        if(posterLink.Page==SearchPage)Btn("ClearQuery").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        else Tab=posterLink.Page;
        return true;
    }
    static Rect BoundsIn(FrameworkElement node,FrameworkElement parent){
        return node.TransformToAncestor(parent).TransformBounds(new Rect(node.RenderSize));
    }
    bool LocatePoster(PosterLink link,out Rect area,out ImageSource art){
        area=Rect.Empty;art=null;
        if(link==null || viewport==null)return false;
        ItemsControl list=link.Page==SearchPage?Picks:link.Page==CalendarPage?SeasonGrid:Works;
        if(!list.IsVisible || !list.IsArrangeValid || !viewport.IsAncestorOf(list))return false;
        var item=link.Page==SearchPage?list.Items.Cast<object>().FirstOrDefault(link.Matches):((ListBox)list).SelectedItem;
        if(!link.Matches(item))return false;
        var container=list.ItemContainerGenerator.ContainerFromItem(item);
        if(container==null)return false;
        var face=PosterFace(container);
        if(face==null || !face.IsVisible || face.DataContext!=item || !viewport.IsAncestorOf(face))return false;
        area=BoundsIn(face,viewport);
        // Off-screen or mostly clipped sources get a regular page transition.
        Rect visible=Rect.Intersect(area,BoundsIn(list,viewport));
        if(area.Height<16 || area.Width<16 || visible.IsEmpty || visible.Height<area.Height*.7 || visible.Width<area.Width*.7)return false;
        art=item is Airing?((Airing)item).Cover:((Work)item).Cover;
        return true;
    }
    bool LocateOrigin(PosterLink source,out Rect area,out ImageSource art){
        if(LocatePoster(source,out area,out art))return true;
        // The selected work can remain in the footer after scrolling the grid.
        // Bind the transition to an action the user can still see, never to a recycled tile.
        if(viewport==null || source==null || source.Page==SearchPage)return false;
        bool calendar=source.Page==CalendarPage;
        if(!source.Matches(calendar?SeasonGrid.SelectedItem:Works.SelectedItem))return false;
        FrameworkElement anchor=calendar?(FrameworkElement)UI<Border>("AirFooter"):Btn("WorkSearch");
        if(!anchor.IsVisible || !viewport.IsAncestorOf(anchor))return false;
        area=Rect.Intersect(BoundsIn(anchor,viewport),new Rect(viewport.RenderSize));
        return !area.IsEmpty && area.Width>=12 && area.Height>=12;
    }
    void FromPoster(int page,object item,Action open){
        EndSectionChange();
        if(slideClock!=null)ClearOutgoing();
        var source=new PosterLink{Page=page,Id=item is Airing?((Airing)item).Id:0,WorkTitle=item is Work?((Work)item).Title:null};
        Rect start=Rect.Empty;ImageSource art=null;
        bool animate=MotionAllowed && LocateOrigin(source,out start,out art);
        if(!animate){
            open();
            if(UI<TabControl>("Tabs").SelectedIndex==SearchPage && UI<Border>("ResultPanel").Visibility==Visibility.Visible)posterLink=source;
            return;
        }
        bool local=page==SearchPage;
        var panel=UI<Border>("ResultPanel");
        CancelExpansion();
        if(local){KeepPicks();ClearPoster(false);}
        connectedNavigation=true;
        try{open();}
        finally{
            connectedNavigation=false;
            if(UI<TabControl>("Tabs").SelectedIndex==SearchPage && panel.Visibility==Visibility.Visible && MotionAllowed){
                posterLink=source;
                Rect finish=new Rect(viewport.RenderSize);
                if(local){
                    var bar=UI<Border>("QueryBar");
                    finish.Y=bar.ActualHeight+bar.Margin.Bottom;
                    finish.Height=Math.Max(1,finish.Height-finish.Y);
                }
                ExpandPoster(start,finish,art,false,local);
            }else CancelExpansion();
        }
    }
    void KeepPicks(){
        previousPicks.Width=viewport.ActualWidth;previousPicks.Height=viewport.ActualHeight;
        previousPicks.Fill=Preserve(UI<StackPanel>("SearchDiscovery"));
        previousGreeting.Width=viewport.ActualWidth;previousGreeting.Height=viewport.ActualHeight;
        previousGreeting.Fill=Preserve(Text("SearchGreeting"));
        FadeLayer(previousGreeting,1,0,105);
        FadeLayer(previousPicks,1,0,140);
    }
    static void FadeLayer(UIElement node,double from,double to,int duration,int delay=0){
        var animation=new DoubleAnimationUsingKeyFrames();
        animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(from,KeyTime.FromTimeSpan(TimeSpan.Zero)));
        animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(from,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay))));
        animation.KeyFrames.Add(new SplineDoubleKeyFrame(to,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(duration+delay)),new KeySpline(.35,.02,.46,1)));
        var clock=animation.CreateClock();
        node.ApplyAnimationClock(UIElement.OpacityProperty,clock,HandoffBehavior.SnapshotAndReplace);
        StartAtFirstFrame(clock);
    }
    // A single contour drives the page clip and the opaque card. Art moves just 20%.
    // Its width and height can change independently; the image always keeps its aspect ratio.
    static void Morph(RectangleGeometry contour,Rect from,Rect to,int duration,Action complete,bool pageTransition=false){
        var frames=new RectAnimationUsingKeyFrames{Duration=TimeSpan.FromMilliseconds(duration)};
        frames.KeyFrames.Add(new DiscreteRectKeyFrame(from,KeyTime.FromPercent(0)));
        frames.KeyFrames.Add(new SplineRectKeyFrame(to,KeyTime.FromPercent(1),pageTransition?new KeySpline(.29,.09,.18,1):new KeySpline(.22,.51,.24,1)));
        var clock=frames.CreateClock();
        clock.Completed+=delegate{complete();};
        contour.ApplyAnimationClock(RectangleGeometry.RectProperty,clock,HandoffBehavior.SnapshotAndReplace);
        StartAtFirstFrame(clock);
    }
    static void FollowContour(Animatable target,DependencyProperty property,double start,double end,int duration){
        if(Math.Abs(start-end)<.1){target.SetValue(property,end);return;}
        var frames=new DoubleAnimationUsingKeyFrames{Duration=TimeSpan.FromMilliseconds(duration)};
        frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(start,KeyTime.FromPercent(0)));
        frames.KeyFrames.Add(new SplineDoubleKeyFrame(end,KeyTime.FromPercent(1),new KeySpline(.29,.09,.18,1)));
        var clock=frames.CreateClock();
        target.ApplyAnimationClock(property,clock,HandoffBehavior.SnapshotAndReplace);
        StartAtFirstFrame(clock);
    }
    void ExpandPoster(Rect start,Rect end,ImageSource art,bool closingCard,bool local){
        int duration=closingCard?310:365;
        var shape=launchShape=new RectangleGeometry(start,18,18);
        launchPlate.Data=shape;
        if(art!=null){
            Rect compact=closingCard?end:start;
            Rect large=closingCard?start:end;
            Rect lifted=compact;lifted.Inflate(compact.Width*.10,compact.Height*.10);
            // Follow the center of the unfolding surface, without enlarging a tiny thumbnail to window size.
            lifted.Offset((large.X+large.Width*.5-compact.X-compact.Width*.5)*.29,
                (large.Y+large.Height*.5-compact.Y-compact.Height*.5)*.29);
            var face=new RectangleGeometry(compact,compact.Width*.09,compact.Width*.09);
            launchArt.Data=face;
            Morph(face,closingCard?lifted:compact,closingCard?compact:lifted,closingCard?duration:185,delegate{},true);
            launchArt.Fill=new ImageBrush(art){Stretch=Stretch.UniformToFill,AlignmentY=AlignmentY.Top};
        }
        if(!local){
            // Keep the search field centered on the moving top edge rather than uncovering
            // an immobile, half-cut text box through a growing hole.
            var content=closingCard?(FrameworkElement)outgoingView:UI<Grid>("SearchSurface");
            var travel=MotionOffset(content);
            FollowContour(travel,TranslateTransform.XProperty,start.X+(start.Width-viewport.ActualWidth)/2,
                end.X+(end.Width-viewport.ActualWidth)/2,duration);
            FollowContour(travel,TranslateTransform.YProperty,start.Y,end.Y,duration);
            if(closingCard)outgoingPage.Clip=shape;
            else{pageSurface.Clip=shape;Panel.SetZIndex(outgoingPage,-1);}
        }
        if(closingCard){
            if(local){
                heldResults.Clip=shape;
                FadeLayer(heldResults,1,0,112);
            }
            FadeLayer(launchPlate,local?1:0,1,108);
            FadeLayer(launchArt,0,1,124,130);
        }else{
            if(local){
                var clip=new GeometryGroup{Transform=new TranslateTransform(0,-end.Y)};
                clip.Children.Add(shape);resultViewport.Clip=clip;
            }
            FadeLayer(launchPlate,1,0,132,76);
            FadeLayer(launchArt,1,0,114,29);
        }
        double target=closingCard?(art==null?Math.Min(21,end.Height*.5):Math.Max(12,end.Width*.09)):local?21:0;
        // Retain soft corners until the contour nearly fills the page.
        if(!closingCard && !local){
            var soften=new DoubleAnimation(21,0,TimeSpan.FromMilliseconds(132)){
                BeginTime=TimeSpan.FromMilliseconds(duration-132),EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseIn}
            };
            shape.RadiusX=shape.RadiusY=21;
            var corners=soften.CreateClock();
            shape.ApplyAnimationClock(RectangleGeometry.RadiusXProperty,corners);
            shape.ApplyAnimationClock(RectangleGeometry.RadiusYProperty,corners);
            StartAtFirstFrame(corners);
        }else{
            FollowContour(shape,RectangleGeometry.RadiusXProperty,18,target,duration);
            FollowContour(shape,RectangleGeometry.RadiusYProperty,18,target,duration);
        }
        Morph(shape,start,end,duration,delegate{if(launchShape==shape)CancelExpansion();},true);
    }
    void ReturnToPoster(int page,Rect from){
        var link=posterLink;posterLink=null;
        if(link==null || link.Page!=page || !MotionAllowed || viewport==null)return;
        if(page==SearchPage){
            heldResults.Width=viewport.ActualWidth;heldResults.Height=viewport.ActualHeight;
            heldResults.Fill=Preserve(UI<Border>("ResultPanel"));
        }
        // Wait until the destination has realized its current item. Never ScrollIntoView on return.
        viewport.LayoutUpdated+=findReturn=delegate{
            viewport.LayoutUpdated-=findReturn;findReturn=null;
            Rect target;ImageSource art;
            if(LocateOrigin(link,out target,out art))ExpandPoster(from,target,art,true,page==SearchPage);
            else CancelExpansion();
        };
    }
    void CancelExpansion(){
        if(viewport==null)return;
        if(findReturn!=null){viewport.LayoutUpdated-=findReturn;findReturn=null;}
        if(previousPicks.Fill!=null){
            previousPicks.Fill=null;previousPicks.BeginAnimation(UIElement.OpacityProperty,null);
            previousGreeting.Fill=null;previousGreeting.BeginAnimation(UIElement.OpacityProperty,null);
            previousGreeting.RenderTransform=Transform.Identity;
        }
        if(heldResults.Fill!=null){
            heldResults.Fill=null;heldResults.Clip=null;heldResults.BeginAnimation(UIElement.OpacityProperty,null);
        }
        if(launchShape==null)return;
        launchShape.BeginAnimation(RectangleGeometry.RectProperty,null);
        launchShape=null;
        resultViewport.Clip=null;
        pageSurface.Clip=null;outgoingPage.Clip=null;
        UI<Grid>("SearchSurface").RenderTransform=Transform.Identity;
        outgoingView.RenderTransform=Transform.Identity;
        Panel.SetZIndex(outgoingPage,0);
        launchArt.Data=null;launchPlate.Data=null;launchArt.Fill=null;
        launchArt.BeginAnimation(UIElement.OpacityProperty,null);
        launchPlate.BeginAnimation(UIElement.OpacityProperty,null);
        ClearOutgoing();
    }
}
