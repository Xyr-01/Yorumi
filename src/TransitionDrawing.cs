using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

partial class App {
    // Preserve only the drawings at the instant the list is cleared. A live VisualBrush would
    // follow ItemsSource to null. No second DataGrid, screen grab, layout or bitmap scaling.
    void PaintContent(Visual visual,DrawingContext dc,bool root){
        var element=visual as UIElement;
        if(element!=null && element.Visibility!=Visibility.Visible)return;
        // WrapPanel can realize the entire catalog. Do not duplicate drawings for offscreen covers.
        var tile=visual as ListBoxItem;
        if(tile!=null && (!tile.IsVisible || !BoundsIn(tile,viewport).IntersectsWith(new Rect(viewport.RenderSize))))return;
        var opacity=VisualTreeHelper.GetOpacity(visual);
        if(opacity<=0)return;
        int pushed=0;
        if(!root){
            var offset=VisualTreeHelper.GetOffset(visual);
            var transform=VisualTreeHelper.GetTransform(visual);
            if(offset.X!=0 || offset.Y!=0 || transform!=null){
                Matrix matrix=transform==null?Matrix.Identity:transform.Value;
                matrix.Translate(offset.X,offset.Y);dc.PushTransform(new MatrixTransform(matrix));pushed++;
            }
        }
        var clip=VisualTreeHelper.GetClip(visual);
        if(clip!=null){dc.PushClip(clip);pushed++;}
        if(opacity<1){dc.PushOpacity(opacity);pushed++;}
        var drawing=VisualTreeHelper.GetDrawing(visual);
        if(drawing!=null)dc.DrawDrawing(drawing);
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(visual);i++){
            var child=VisualTreeHelper.GetChild(visual,i) as Visual;
            if(child!=null)PaintContent(child,dc,false);
        }
        for(int i=0;i<pushed;i++)dc.Pop();
    }
    DrawingBrush Preserve(params FrameworkElement[] sections){
        var contents=new DrawingGroup();
        using(var dc=contents.Open()){
            foreach(var section in sections){
                if(!section.IsVisible || !viewport.IsAncestorOf(section))continue;
                var offset=section.TranslatePoint(new Point(),viewport);
                dc.PushTransform(new TranslateTransform(offset.X,offset.Y));
                PaintContent(section,dc,true);
                dc.Pop();
            }
        }
        return new DrawingBrush(contents){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(viewport.RenderSize),Stretch=Stretch.Fill};
    }
}
