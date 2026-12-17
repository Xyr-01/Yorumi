using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

// All posters in a gallery use one template and the same width. Measure an actual
// card for its height, keeping a single overscan row above and below the viewport.
public sealed class PosterWall : VirtualizingPanel,IScrollInfo {
    double offset,cellWidth,cellHeight;
    int columns=1,requested=-1,first;
    bool upward;
    public bool CanVerticallyScroll {get;set;}
    public bool CanHorizontallyScroll {get;set;}
    public ScrollViewer ScrollOwner {get;set;}
    public double ExtentWidth {get{return ViewportWidth;}}
    public double ExtentHeight {get;private set;}
    public double ViewportWidth {get;private set;}
    public double ViewportHeight {get;private set;}
    public double HorizontalOffset {get{return 0;}}
    public double VerticalOffset {get{return offset;}}
    public static void Install(ListBox list){
        ScrollViewer.SetCanContentScroll(list,true);
        ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
        list.ItemsPanel=new ItemsPanelTemplate(new FrameworkElementFactory(typeof(PosterWall)));
    }
    static PosterWall Find(DependencyObject parent){
        if(parent is PosterWall)return (PosterWall)parent;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
            var wall=Find(VisualTreeHelper.GetChild(parent,i));
            if(wall!=null)return wall;
        }
        return null;
    }
    internal static IEnumerable<T> Visible<T>(ListBox view) where T:class {
        var wall=Find(view);
        if(wall==null)yield break;
        foreach(ListBoxItem child in wall.InternalChildren){
            if(!child.IsVisible || !(child.Content is T))continue;
            double top=child.TranslatePoint(new Point(),view).Y;
            if(top+child.ActualHeight>0 && top<view.ActualHeight+90)yield return (T)child.Content;
        }
    }
    // Compute look-ahead from item indices, never by creating off-screen WPF containers.
    internal static T[] NearViewport<T>(ListBox view,out int visible) where T:class {
        var wall=Find(view);
        visible=0;
        if(wall==null || wall.cellHeight<=0 || wall.ViewportHeight<=0 || view.Items.Count==0)return new T[0];
        int count=view.Items.Count,cols=wall.columns;
        int from=Math.Min(count,(int)Math.Floor(wall.offset/wall.cellHeight)*cols);
        int to=Math.Min(count,(int)Math.Ceiling((wall.offset+wall.ViewportHeight)/wall.cellHeight)*cols);
        visible=Math.Max(0,to-from);
        int ahead=Math.Min(30,visible);
        var rows=new List<T>(visible+ahead);
        for(int i=from;i<to;i++)rows.Add((T)view.Items[i]);
        if(wall.upward && from>0){
            for(int end=from;end>0 && rows.Count-visible<ahead;end-=cols){
                for(int i=Math.Max(0,end-cols);i<end && rows.Count-visible<ahead;i++)rows.Add((T)view.Items[i]);
            }
        }else{
            for(int i=to;i<Math.Min(count,to+ahead);i++)rows.Add((T)view.Items[i]);
        }
        return rows.ToArray();
    }
    void NotifyOwner(){
        if(ScrollOwner!=null)ScrollOwner.InvalidateScrollInfo();
    }
    double Limit(double value){
        return Math.Max(0,Math.Min(value,ExtentHeight-ViewportHeight));
    }
    void Realize(int start,int end){
        var children=InternalChildren;
        var generator=ItemContainerGenerator;
        for(int i=children.Count-1;i>=0;i--){
            var pos=new GeneratorPosition(i,0);
            int index=generator.IndexFromGeneratorPosition(pos);
            if(index>=start && index<end)continue;
            generator.Remove(pos,1);
            RemoveInternalChildRange(i,1);
        }
        if(start>=end)return;
        var begin=generator.GeneratorPositionFromIndex(start);
        using(generator.StartAt(begin,GeneratorDirection.Forward,true)){
            for(int item=start;item<end;item++){
                bool added;
                var child=(UIElement)generator.GenerateNext(out added);
                if(added){
                    int i=item-start;
                    if(i==children.Count)AddInternalChild(child);else InsertInternalChild(i,child);
                    generator.PrepareItemContainer(child);
                }
                child.Measure(new Size(cellWidth,Double.PositiveInfinity));
            }
        }
    }
    protected override Size MeasureOverride(Size available){
        var owner=ItemsControl.GetItemsOwner(this);
        if(owner==null)return new Size();
        int count=owner.Items.Count;
        double width=Double.IsInfinity(available.Width)?owner.ActualWidth:available.Width;
        double height=Double.IsInfinity(available.Height)?owner.ActualHeight:available.Height;
        var oldWidth=ViewportWidth;var oldHeight=ViewportHeight;var oldExtent=ExtentHeight;var oldOffset=offset;
        ViewportWidth=width;ViewportHeight=height;
        if(count==0){
            Realize(0,0);first=0;offset=ExtentHeight=0;requested=-1;
        }else{
            var tag=owner.Tag;
            double size=tag is double?(double)tag:180;
            int across=Math.Max(1,(int)Math.Floor((width+.1)/Math.Max(1,size)));
            if(size!=cellWidth || across!=columns || cellHeight<=0){
                var list=owner as ListBox;
                if(list!=null && list.SelectedIndex>=0 && cellHeight>0 && requested<0){
                    double top=(list.SelectedIndex/columns)*cellHeight;
                    if(top+cellHeight>offset && top<offset+oldHeight)requested=list.SelectedIndex;
                }
                double anchor=cellHeight>0?offset/cellHeight*columns:0;
                columns=across;cellWidth=Math.Max(1,size);
                if(InternalChildren.Count==0)Realize(0,1);
                var sample=InternalChildren[0];
                sample.Measure(new Size(cellWidth,Double.PositiveInfinity));
                cellHeight=Math.Max(1,Math.Ceiling(sample.DesiredSize.Height));
                offset=anchor/columns*cellHeight;
            }
            ExtentHeight=((count+columns-1)/columns)*cellHeight;
            offset=Limit(offset);
            if(requested>=0 && height>0){
                if(requested<count)offset=Target(requested);
                requested=-1;
            }
            first=Math.Max(0,(int)Math.Floor(offset/cellHeight)-1)*columns;
            int end=Math.Min(count,((int)Math.Ceiling((offset+height)/cellHeight)+1)*columns);
            Realize(first,end);
        }
        if(oldWidth!=width || oldHeight!=height || oldExtent!=ExtentHeight || oldOffset!=offset)NotifyOwner();
        return new Size(width,Math.Min(height,ExtentHeight));
    }
    protected override Size ArrangeOverride(Size finalSize){
        for(int i=0;i<InternalChildren.Count;i++){
            int index=first+i;
            InternalChildren[i].Arrange(new Rect((index%columns)*cellWidth,(index/columns)*cellHeight-offset,cellWidth,cellHeight));
        }
        return finalSize;
    }
    protected override void OnItemsChanged(object sender,ItemsChangedEventArgs args){
        base.OnItemsChanged(sender,args);
        if(args.Action==NotifyCollectionChangedAction.Reset){
            first=0;offset=0;requested=-1;upward=false;
        }else if(args.ItemUICount>0 && args.Action!=NotifyCollectionChangedAction.Add){
            var pos=args.Action==NotifyCollectionChangedAction.Move?args.OldPosition:args.Position;
            if(pos.Index>=0 && pos.Index+args.ItemUICount<=InternalChildren.Count)
                RemoveInternalChildRange(pos.Index,args.ItemUICount);
        }
        InvalidateMeasure();
    }
    double Target(int index){
        double top=(index/columns)*cellHeight;
        if(top<offset || cellHeight>=ViewportHeight)return Limit(top);
        return Limit(Math.Max(offset,top+cellHeight-ViewportHeight));
    }
    protected override void BringIndexIntoView(int index){
        requested=index;InvalidateMeasure();
    }
    public Rect MakeVisible(Visual visual,Rect rectangle){
        var owner=ItemsControl.GetItemsOwner(this);
        if(owner==null || visual==null || visual==this)return Rect.Empty;
        var item=ItemsControl.ContainerFromElement(owner,visual);
        if(item==null)return Rect.Empty;
        int index=owner.ItemContainerGenerator.IndexFromContainer(item);
        if(index<0)return Rect.Empty;
        SetVerticalOffset(Target(index));
        return Rect.Intersect(new Rect(0,0,ViewportWidth,ViewportHeight),
            new Rect((index%columns)*cellWidth,(index/columns)*cellHeight-offset,cellWidth,cellHeight));
    }
    public void SetVerticalOffset(double value){
        value=Limit(value);
        if(Math.Abs(value-offset)<.01)return;
        upward=value<offset;
        offset=value;requested=-1;InvalidateMeasure();NotifyOwner();
    }
    public void LineUp(){SetVerticalOffset(offset-36);}
    public void LineDown(){SetVerticalOffset(offset+36);}
    public void PageUp(){SetVerticalOffset(offset-ViewportHeight);}
    public void PageDown(){SetVerticalOffset(offset+ViewportHeight);}
    double WheelStep {get{return SystemParameters.WheelScrollLines<0?ViewportHeight:36*SystemParameters.WheelScrollLines;}}
    public void MouseWheelUp(){SetVerticalOffset(offset-WheelStep);}
    public void MouseWheelDown(){SetVerticalOffset(offset+WheelStep);}
    public void SetHorizontalOffset(double value){}
    public void MouseWheelLeft(){}
    public void MouseWheelRight(){}
    public void LineLeft(){}
    public void LineRight(){}
    public void PageLeft(){}
    public void PageRight(){}
}
