using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

partial class App {
    Rectangle returningMenu;
    readonly HashSet<FrameworkElement> openingMenus=new HashSet<FrameworkElement>();
    void SetupAuxiliaryMotion(){
        returningMenu=UI<Rectangle>("ReturningMenu");
        foreach(var key in flyouts.Concat(hintMenus)){
            var popup=UI<Popup>(key);
            if(key=="WorkMenu" || key=="DownloadMenu" || key=="CloudMenu" || key=="FacetMenu" || key=="AirFilterMenu" || key=="BookFilterMenu" || key=="PreferenceMenu"){
                bool above=popup.Placement==PlacementMode.Top;
                double gap=Math.Abs(popup.VerticalOffset);
                popup.Placement=PlacementMode.Custom;popup.VerticalOffset=0;
                popup.CustomPopupPlacementCallback=(size,target,offset)=>{
                    var top=new CustomPopupPlacement(new Point(target.Width-size.Width,-size.Height-gap),PopupPrimaryAxis.Horizontal);
                    var bottom=new CustomPopupPlacement(new Point(target.Width-size.Width,target.Height+gap),PopupPrimaryAxis.Horizontal);
                    return above?new[]{top,bottom}:new[]{bottom,top};
                };
            }
            if(hintMenus.Contains(key))
                popup.Opened+=delegate{OpenMenuMotion(popup,popup.PlacementTarget as FrameworkElement,true);};
            popup.Closed+=delegate{EndMenuMotion(popup.Child as FrameworkElement);};
        }
        var names=NameScope.GetNameScope(win) as IDictionary<string,object>;
        if(names!=null)foreach(var box in names.Values.OfType<ComboBox>()){
            box.Loaded+=delegate{
                var menu=box.Template.FindName("PART_Popup",box) as Popup;
                if(menu==null)return;
                menu.Opened-=ChoiceOpened;menu.Opened+=ChoiceOpened;
                menu.Closed-=ChoiceClosed;menu.Closed+=ChoiceClosed;
            };
        }
        win.AddHandler(ButtonBase.ClickEvent,new RoutedEventHandler(FoldClicked),true);
        win.SizeChanged+=delegate{ResetAuxiliaryMotion();};
        win.Deactivated+=delegate{ClearReturningMenu();};
    }
    void ChoiceOpened(object sender,EventArgs args){
        var menu=(Popup)sender;
        OpenMenuMotion(menu,menu.TemplatedParent as ComboBox,true);
    }
    void ChoiceClosed(object sender,EventArgs args){
        EndMenuMotion(((Popup)sender).Child as FrameworkElement);
    }
    void ResetAuxiliaryMotion(){
        foreach(var element in openingMenus.ToArray())EndMenuMotion(element);
        ClearReturningMenu();
        EndFold();
    }
    static bool OnScreen(FrameworkElement node){
        return node!=null && node.ActualWidth>1 && node.ActualHeight>1 && PresentationSource.FromVisual(node)!=null;
    }
    // A popup may be flipped at a monitor edge. Translate its actual anchor across the two HWNDs.
    static Rect NearTrigger(FrameworkElement body,FrameworkElement anchor,bool rows){
        Point p=body.PointFromScreen(anchor.PointToScreen(new Point(anchor.ActualWidth/2,anchor.ActualHeight/2)));
        double w=body.ActualWidth,h=body.ActualHeight;
        bool side=!rows && (p.X<0 || p.X>w) && p.Y>=0 && p.Y<=h;
        double rw=rows?w:w*(side?.32:.58),rh=h*(rows?.44:side?.58:.32);
        double x=side?(p.X<0?0:w-rw):Math.Max(0,Math.Min(w-rw,p.X-rw*.5));
        double y=side?Math.Max(0,Math.Min(h-rh,p.Y-rh*.5)):(p.Y<h*.5?0:h-rh);
        return new Rect(x,y,rw,rh);
    }
    void OpenMenuMotion(Popup pop,FrameworkElement anchor,bool rows){
        ClearReturningMenu();
        var body=pop.Child as FrameworkElement;
        EndMenuMotion(body);
        if(!MotionAllowed || !OnScreen(body) || !OnScreen(anchor))return;
        var start=NearTrigger(body,anchor,rows);
        var shape=new RectangleGeometry(start,14,14);
        openingMenus.Add(body);
        body.Clip=shape;
        FadeLayer(body,rows?.44:.22,1,rows?85:105);
        Morph(shape,start,new Rect(body.RenderSize),rows?126:176,delegate{
            if(body.Clip==shape)EndMenuMotion(body);
        });
    }
    void EndMenuMotion(FrameworkElement body){
        if(body==null || !openingMenus.Remove(body))return;
        body.Clip=null;body.BeginAnimation(UIElement.OpacityProperty,null);
    }
    void ClearReturningMenu(){
        if(returningMenu==null || returningMenu.Fill==null)return;
        returningMenu.Fill=null;returningMenu.Clip=null;
        returningMenu.BeginAnimation(UIElement.OpacityProperty,null);
    }
    void RetractMenu(Popup menu){
        var body=menu.Child as FrameworkElement;
        var trigger=menu.PlacementTarget as FrameworkElement;
        if(menu.IsOpen && MotionAllowed && OnScreen(trigger) && OnScreen(body)){
            var root=UI<DockPanel>("Shell");
            Point origin=root.PointFromScreen(body.PointToScreen(new Point()));
            Point far=root.PointFromScreen(body.PointToScreen(new Point(body.ActualWidth,body.ActualHeight)));
            var r=new Rect(origin,far);
            if(new Rect(root.RenderSize).Contains(r)){
                ClearReturningMenu();
                var end=NearTrigger(body,trigger,false);
                var opening=body.Clip as RectangleGeometry;
                var start=opening!=null?opening.Rect:new Rect(body.RenderSize);
                var transform=new ScaleTransform(r.Width/body.ActualWidth,r.Height/body.ActualHeight);
                start=transform.TransformBounds(start);end=transform.TransformBounds(end);
                var shape=new RectangleGeometry(start,14,14);
                returningMenu.Width=r.Width;returningMenu.Height=r.Height;
                Canvas.SetLeft(returningMenu,r.X);Canvas.SetTop(returningMenu,r.Y);
                returningMenu.Clip=shape;
                returningMenu.Fill=new VisualBrush(body){AutoLayoutContent=false,Stretch=Stretch.Fill,
                    ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(body.RenderSize)};
                FadeLayer(returningMenu,body.Opacity,0,111);
                Morph(shape,start,end,122,delegate{if(returningMenu.Clip==shape)ClearReturningMenu();});
            }
        }
        // The real popup gives up focus immediately. The departing shape never catches a click.
        menu.IsOpen=false;
    }

    Border folding;
    FrameworkElement chevron;
    AnimationClock foldClock;
    void EndFold(){
        if(folding==null)return;
        folding.BeginAnimation(FrameworkElement.MaxHeightProperty,null);
        folding.ClearValue(UIElement.VisibilityProperty);
        folding.ClearValue(UIElement.IsHitTestVisibleProperty);
        if(chevron!=null)chevron.ClearValue(UIElement.RenderTransformProperty);
        folding=null;chevron=null;foldClock=null;
    }
    void FoldClicked(object sender,RoutedEventArgs e){
        var header=e.OriginalSource as ToggleButton;
        var group=header==null?null:header.TemplatedParent as Expander;
        if(group==null || !group.IsVisible || !MotionAllowed)return;
        var frame=group.Template.FindName("FoldViewport",group) as Border;
        var inner=group.Template.FindName("FoldContent",group) as StackPanel;
        if(frame==null || inner==null)return;
        bool open=group.IsExpanded;
        double from=folding==frame?frame.MaxHeight:open?0:frame.ActualHeight;
        var arrow=header.Template.FindName("Caret",header) as FrameworkElement;
        var rotation=arrow==null?null:arrow.RenderTransform as RotateTransform;
        double angle=folding==frame && rotation!=null?rotation.Angle:open?0:180;
        EndFold();
        folding=frame;chevron=arrow;
        frame.Visibility=Visibility.Visible;frame.IsHitTestVisible=open;
        inner.Measure(new Size(Math.Max(1,group.ActualWidth-group.BorderThickness.Left-group.BorderThickness.Right),double.PositiveInfinity));
        double to=open?inner.DesiredSize.Height:0;
        if(Double.IsInfinity(from) || Math.Abs(to-from)<1){EndFold();return;}
        int duration=open?205:155;
        if(arrow!=null){
            var turn=new RotateTransform();
            arrow.RenderTransform=turn;
            Tween(turn,RotateTransform.AngleProperty,angle,open?180:0,duration);
        }
        var clock=foldClock=Curve(from,to,duration).CreateClock();
        clock.Completed+=delegate{if(foldClock==clock)EndFold();};
        frame.ApplyAnimationClock(FrameworkElement.MaxHeightProperty,clock,HandoffBehavior.SnapshotAndReplace);
        StartAtFirstFrame(clock);
    }
}
