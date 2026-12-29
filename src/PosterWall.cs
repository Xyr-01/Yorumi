using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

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
    // Draw empty slots in one pass while receiving the first pages. They are
    // not selectable items and never enter the search, count or accessibility tree.
    static readonly DependencyProperty FillPending=DependencyProperty.RegisterAttached(
        "FillPending",typeof(bool),typeof(PosterWall),new PropertyMetadata(false,(obj,args)=>{
            var panel=Find(obj);
            if(panel!=null){panel.InvalidateMeasure();panel.InvalidateVisual();}
        }));
    internal static void Loading(ListBox view,bool value){view.SetValue(FillPending,value);}
    // Stage new cards even when a second page arrives during a wheel gesture.
    const int CardsPerTurn=4;
    readonly System.Diagnostics.Stopwatch lastScroll=new System.Diagnostics.Stopwatch();
    internal bool Scrolling {get{return lastScroll.IsRunning && lastScroll.ElapsedMilliseconds<150;}}
    DispatcherOperation continuation;
    int limit;
    bool streaming;
    // A very fast response can arrive before the tab has created its panel.
    static readonly DependencyProperty StageRequested=DependencyProperty.RegisterAttached(
        "StageRequested",typeof(bool),typeof(PosterWall),new PropertyMetadata(false));
    internal static void StagePage(ListBox view,bool value){
        view.SetValue(StageRequested,value);
    }
    int PageEnd(ItemsControl owner,int end,int previousEnd){
        if(!streaming)return end;
        var list=owner as ListBox;
        if(list!=null && (!list.IsKeyboardFocusWithin || list.SelectedIndex<=0)){
            if(continuation==null || limit<=first)
                limit=Math.Max(first,previousEnd)+(Scrolling?2:CardsPerTurn);
            if(end>limit){
                if(continuation==null)continuation=Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
                    continuation=null;
                    InvalidateMeasure();InvalidateVisual();
                }));
                return limit;
            }
        }
        StopStaging();
        return end;
    }
    void StopStaging(){
        streaming=false;
        if(continuation!=null){continuation.Abort();continuation=null;InvalidateVisual();}
    }
    protected override void OnRender(DrawingContext dc){
        base.OnRender(dc);
        var owner=ItemsControl.GetItemsOwner(this);
        if(owner==null || ViewportWidth<100 || ViewportHeight<=0)return;
        bool pending=(bool)owner.GetValue(FillPending);
        if(!pending && !streaming)return;
        var brush=TryFindResource("Placeholder") as Brush;
        if(brush==null)return;
        double width=owner.Tag is double?(double)owner.Tag:185;
        if(width<50)return;
        int cols=Math.Max(1,(int)Math.Floor((ViewportWidth+.1)/width));
        double art=width-19,poster=art*232/170;
        double step=cellHeight>0 && cellWidth==width?cellHeight:Math.Ceiling(poster+72);
        int end=((int)Math.Ceiling((offset+ViewportHeight)/step))*cols;
        if(!pending)end=Math.Min(end,owner.Items.Count);
        dc.PushOpacity(.64);
        for(int i=first+InternalChildren.Count;i<end;i++){
            double x=i%cols*width+8,y=i/cols*step-offset+8;
            if(y+step<0)continue;
            dc.DrawRoundedRectangle(brush,null,new Rect(x,y,art,poster),14,14);
            dc.DrawRoundedRectangle(brush,null,new Rect(x+2,y+poster+13,art*.71,11),5,5);
            dc.DrawRoundedRectangle(brush,null,new Rect(x+2,y+poster+36,art*.43,8),4,4);
        }
        dc.Pop();
    }
    public static void Install(ListBox list){
        ScrollViewer.SetCanContentScroll(list,true);
        ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
        list.ItemsPanel=new ItemsPanelTemplate(new FrameworkElementFactory(typeof(PosterWall)));
    }
    internal static PosterWall Find(DependencyObject parent){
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
    internal static T[] NearViewport<T>(ListBox view,out int visible,bool prioritizeIncoming=false) where T:class {
        var wall=Find(view);
        visible=0;
        if(wall==null || wall.cellHeight<=0 || wall.ViewportHeight<=0 || view.Items.Count==0)return new T[0];
        int count=view.Items.Count,cols=wall.columns;
        int from=Math.Min(count,(int)Math.Floor(wall.offset/wall.cellHeight)*cols);
        int to=Math.Min(count,(int)Math.Ceiling((wall.offset+wall.ViewportHeight)/wall.cellHeight)*cols);
        visible=Math.Max(0,to-from);
        int ahead=Math.Min(30,visible);
        var rows=new List<T>(visible+ahead);
        // Keep left-to-right order within each row. During downward scroll
        // the bottom rows stay on screen longer than the row about to leave.
        if(prioritizeIncoming && !wall.upward && from>0){
            for(int end=to;end>from;){
                int start=(end-1)/cols*cols;
                for(int i=start;i<end;i++)rows.Add((T)view.Items[i]);
                end=start;
            }
        }else for(int i=from;i<to;i++)rows.Add((T)view.Items[i]);
        if(wall.upward && from>0){
            for(int end=from;end>0 && rows.Count-visible<ahead;end-=cols){
                for(int i=Math.Max(0,end-cols);i<end && rows.Count-visible<ahead;i++)rows.Add((T)view.Items[i]);
            }
        }else{
            for(int i=to;i<Math.Min(count,to+ahead);i++)rows.Add((T)view.Items[i]);
        }
        return rows.ToArray();
    }
    // Keep an item and its fractional row, so a resize doesn't turn the
    // previous pixel offset into a different location.
    int anchor=-1;
    double fraction;
    internal int TopIndex {get{return cellHeight<=0?0:(int)Math.Floor(offset/cellHeight)*columns;}}
    internal double TopFraction {get{return cellHeight<=0?0:offset/cellHeight%1;}}
    internal void RestoreTop(int index,double part){
        anchor=index;fraction=part;
        InvalidateMeasure();
    }
    void NotifyOwner(){
        if(ScrollOwner!=null)ScrollOwner.InvalidateScrollInfo();
    }
    double Limit(double value){
        return Math.Max(0,Math.Min(value,ExtentHeight-ViewportHeight));
    }
    // Only the calendar has a reset hook for its transient hover and fade
    // states. Its recycled visuals can stay attached across a row boundary.
    static readonly DependencyProperty ResetCard=DependencyProperty.RegisterAttached(
        "ResetCard",typeof(Action<UIElement>),typeof(PosterWall));
    internal static void RecycleCards(ListBox list,Action<UIElement> reset){
        list.SetValue(ResetCard,reset);
    }
    Action<UIElement> resetCard;
    readonly List<UIElement> realized=new List<UIElement>();
    readonly HashSet<UIElement> retired=new HashSet<UIElement>();
    void Realize(int start,int end){
        var children=InternalChildren;
        var generator=ItemContainerGenerator;
        var pool=resetCard==null?null:generator as IRecyclingItemContainerGenerator;
        for(int i=children.Count-1;i>=0;i--){
            var pos=new GeneratorPosition(i,0);
            int index=generator.IndexFromGeneratorPosition(pos);
            if(index>=start && index<end)continue;
            if(pool!=null){
                var child=realized[i];
                resetCard(child);
                retired.Add(child);
                pool.Recycle(pos,1);
            }else{
                generator.Remove(pos,1);
                RemoveInternalChildRange(i,1);
            }
        }
        // The generator's item order can now differ from the visual order.
        realized.Clear();
        var begin=generator.GeneratorPositionFromIndex(start);
        if(start<end)using(generator.StartAt(begin,GeneratorDirection.Forward,true)){
            for(int item=start;item<end;item++){
                bool added;
                var child=(UIElement)generator.GenerateNext(out added);
                if(retired.Remove(child)){
                    generator.PrepareItemContainer(child);
                }else if(added || pool!=null && VisualTreeHelper.GetParent(child)!=this){
                    int i=item-start;
                    if(i==children.Count)AddInternalChild(child);else InsertInternalChild(i,child);
                    generator.PrepareItemContainer(child);
                }
                realized.Add(child);
                child.Measure(new Size(cellWidth,Double.PositiveInfinity));
            }
        }
        foreach(var child in retired)RemoveInternalChildRange(children.IndexOf(child),1);
        retired.Clear();
    }
    protected override Size MeasureOverride(Size available){
        var owner=ItemsControl.GetItemsOwner(this);
        if(owner==null)return new Size();
        resetCard=(Action<UIElement>)owner.GetValue(ResetCard);
        if((bool)owner.GetValue(StageRequested)){
            streaming=true;
            owner.ClearValue(StageRequested);
        }
        int count=owner.Items.Count;
        double width=Double.IsInfinity(available.Width)?owner.ActualWidth:available.Width;
        double height=Double.IsInfinity(available.Height)?owner.ActualHeight:available.Height;
        var oldWidth=ViewportWidth;var oldHeight=ViewportHeight;var oldExtent=ExtentHeight;var oldOffset=offset;
        ViewportWidth=width;ViewportHeight=height;
        if(count==0){
            StopStaging();
            Realize(0,0);first=0;offset=ExtentHeight=0;requested=-1;
        }else{
            int previousEnd=first+InternalChildren.Count;
            var tag=owner.Tag;
            double size=tag is double?(double)tag:180;
            int across=Math.Max(1,(int)Math.Floor((width+.1)/Math.Max(1,size)));
            if(size!=cellWidth || across!=columns || cellHeight<=0){
                var list=owner as ListBox;
                if(list!=null && list.SelectedIndex>=0 && cellHeight>0 && requested<0){
                    double top=(list.SelectedIndex/columns)*cellHeight;
                    if(top+cellHeight>offset && top<offset+oldHeight)requested=list.SelectedIndex;
                }
                double oldPosition=cellHeight>0?offset/cellHeight*columns:0;
                columns=across;cellWidth=Math.Max(1,size);
                if(InternalChildren.Count==0)Realize(0,1);
                var sample=InternalChildren[0];
                sample.Measure(new Size(cellWidth,Double.PositiveInfinity));
                cellHeight=Math.Max(1,Math.Ceiling(sample.DesiredSize.Height));
                offset=oldPosition/columns*cellHeight;
            }
            ExtentHeight=((count+columns-1)/columns)*cellHeight;
            offset=Limit(offset);
            if(requested>=0 && height>0){
                if(requested>0)StopStaging();
                if(requested<count)offset=Target(requested);
                requested=-1;
            }
            if(anchor>=0 && height>0){
                if(anchor<count)offset=Limit((anchor/columns+fraction)*cellHeight);
                anchor=-1;
            }
            first=Math.Max(0,(int)Math.Floor(offset/cellHeight)-1)*columns;
            int end=Math.Min(count,((int)Math.Ceiling((offset+height)/cellHeight)+1)*columns);
            // Advance the two edges together so the previous row can be
            // rebound to the next one in the same measure pass.
            if(resetCard!=null)end=Math.Min(count,first+((int)Math.Ceiling(height/cellHeight)+2)*columns);
            Realize(first,PageEnd(owner,end,previousEnd));
        }
        if(oldWidth!=width || oldHeight!=height || oldExtent!=ExtentHeight || oldOffset!=offset)NotifyOwner();
        return new Size(width,(bool)owner.GetValue(FillPending)?height:Math.Min(height,ExtentHeight));
    }
    protected override Size ArrangeOverride(Size finalSize){
        for(int i=0;i<realized.Count;i++){
            int index=first+i;
            realized[i].Arrange(new Rect((index%columns)*cellWidth,(index/columns)*cellHeight-offset,cellWidth,cellHeight));
        }
        return finalSize;
    }
    protected override void OnItemsChanged(object sender,ItemsChangedEventArgs args){
        base.OnItemsChanged(sender,args);
        var owner=ItemsControl.GetItemsOwner(this);
        if(owner!=null && (bool)owner.GetValue(FillPending))InvalidateVisual();
        if(args.Action==NotifyCollectionChangedAction.Reset){
            StopStaging();
            realized.Clear();retired.Clear();
            lastScroll.Reset();
            first=0;offset=0;requested=anchor=-1;upward=false;
        }else if(args.ItemUICount>0 && args.Action!=NotifyCollectionChangedAction.Add){
            var pos=args.Action==NotifyCollectionChangedAction.Move?args.OldPosition:args.Position;
            if(pos.Index>=0 && pos.Index+args.ItemUICount<=realized.Count){
                for(int i=0;i<args.ItemUICount;i++){
                    var removed=realized[pos.Index];
                    RemoveInternalChildRange(InternalChildren.IndexOf(removed),1);
                    realized.RemoveAt(pos.Index);
                }
            }
        }
        InvalidateMeasure();
    }
    double Target(int index){
        double top=(index/columns)*cellHeight;
        if(top<offset || cellHeight>=ViewportHeight)return Limit(top);
        return Limit(Math.Max(offset,top+cellHeight-ViewportHeight));
    }
    protected override void BringIndexIntoView(int index){
        anchor=-1;requested=index;InvalidateMeasure();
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
        if(resetCard!=null)lastScroll.Restart();
        upward=value<offset;
        offset=value;requested=anchor=-1;InvalidateMeasure();NotifyOwner();
        var owner=ItemsControl.GetItemsOwner(this);
        if(owner!=null && (bool)owner.GetValue(FillPending))InvalidateVisual();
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
