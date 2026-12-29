using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

partial class App {
    void MoveSegment(string key,bool animate){
        var group=UI<StackPanel>(key+"Tabs");
        var marker=UI<Border>(key+"Marker");
        double left=0;
        foreach(RadioButton button in group.Children){
            if(button.IsChecked==true){
                var offset=MotionOffset(marker);
                Tween(offset,TranslateTransform.XProperty,offset.X,left,animate && group.IsVisible && MotionAllowed?175:0);
                return;
            }
            left+=button.Width;
        }
    }

    // The caption and hit target stay put. Already cached covers appear immediately.
    void CalendarArtReady(Airing[] batch){
        samplesChanged=true;
        if(!SeasonGrid.IsVisible || !MotionAllowed)return;
        var wall=PosterWall.Find(SeasonGrid);
        if(wall==null || wall.Scrolling)return;
        foreach(var row in batch){
            var item=SeasonGrid.ItemContainerGenerator.ContainerFromItem(row) as ListBoxItem;
            // One extra row is measured for scrolling. Its artwork should be
            // ready when it enters the viewport, without an offscreen animation.
            if(item==null || !item.IsVisible || !item.IsArrangeValid || !wall.IsAncestorOf(item))continue;
            double top=item.TranslatePoint(new Point(),wall).Y;
            if(top<wall.ViewportHeight && top+item.ActualHeight>0)EnterView(ArtLayer(item),0,135,.16);
        }
    }
    static Border ArtLayer(DependencyObject node){
        var border=node as Border;
        if(border!=null && Object.Equals(border.Tag,"CalendarArt"))return border;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++){
            var found=ArtLayer(VisualTreeHelper.GetChild(node,i));
            if(found!=null)return found;
        }
        return null;
    }

    // Only the hovered cover receives a light. The captions, hit targets and other tiles stay still.
    Border litPoster;
    void SetupPosterMotion(){
        PosterWall.RecycleCards(SeasonGrid,card=>{
            if(litPoster!=null && card.IsAncestorOf(litPoster))ClearPoster(false);
            ResetView(ArtLayer(card));
        });
        foreach(var gallery in new[]{"Works","SeasonGrid","Shelf","SearchPicks"}){
            var list=UI<ItemsControl>(gallery);
            list.PreviewMouseMove+=delegate(object sender,MouseEventArgs e){
                var face=e.OriginalSource as Border;
                if(face==null || !Object.Equals(face.Tag,"CoverLight") || !MotionAllowed)return;
                var p=e.GetPosition(face);
                LightPoster(face,p);
            };
            list.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler((s,e)=>{
                if(e.VerticalChange!=0)ClearPoster(false);
            }));
        }
        win.Deactivated+=delegate{ClearPoster(false);};
    }
    internal void LightPoster(Border face,Point p){
        if(face.ActualWidth<1 || face.ActualHeight<1 || !MotionAllowed)return;
        if(litPoster!=face){
            ClearPoster(true);
            litPoster=face;
            face.MouseLeave+=LeavePoster;
            face.Unloaded+=RecyclePoster;
            var brush=face.Background as RadialGradientBrush;
            if(brush==null){
                brush=new RadialGradientBrush(Color.FromArgb(53,255,255,255),Color.FromArgb(0,255,255,255)){
                    RadiusX=.84,RadiusY=.60,Opacity=0
                };
                face.Background=brush;
            }
            AnimatePoster(face,1.026,1,170);
        }
        var light=(RadialGradientBrush)face.Background;
        var center=new Point(p.X/face.ActualWidth,p.Y/face.ActualHeight);
        if((center-light.Center).LengthSquared>.0001)
            light.Center=light.GradientOrigin=center;
    }
    void LeavePoster(object sender,MouseEventArgs e){ClearPoster(true);}
    void RecyclePoster(object sender,RoutedEventArgs e){ClearPoster(false);}
    void ClearPoster(bool animate){
        var face=litPoster;
        if(face==null)return;
        litPoster=null;
        face.MouseLeave-=LeavePoster;
        face.Unloaded-=RecyclePoster;
        AnimatePoster(face,1,0,animate && MotionAllowed?155:0);
    }
    static void AnimatePoster(Border face,double scale,double shine,int ms){
        var plane=face.Parent as Grid;
        if(plane==null)return;
        var zoom=plane.RenderTransform as ScaleTransform;
        if(zoom==null || zoom.IsFrozen)plane.RenderTransform=zoom=new ScaleTransform();
        Tween(zoom,ScaleTransform.ScaleXProperty,zoom.ScaleX,scale,ms);
        Tween(zoom,ScaleTransform.ScaleYProperty,zoom.ScaleY,scale,ms);
        var light=face.Background as RadialGradientBrush;
        if(light!=null)Tween(light,Brush.OpacityProperty,light.Opacity,shine,ms);
    }
}
