using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

partial class App {
    FrameworkElement[] railParts;
    AnimationClock railClock,detailsClock;
    void StopRail(){
        if(railClock==null)return;
        railClock=null;
        foreach(var part in railParts)part.BeginAnimation(FrameworkElement.WidthProperty,null);
        win.Resources["NavLabels"]=lastPane>100?Visibility.Visible:Visibility.Collapsed;
        viewport.RenderTransform=Transform.Identity;
    }
    void MoveRail(double width){
        if(!MotionAllowed || viewport==null){ArrangeShell(width);return;}
        if(railParts==null){
            var tabs=UI<TabControl>("Tabs");
            railParts=new FrameworkElement[]{(Border)tabs.Template.FindName("RailItems",tabs),UI<DockPanel>("RailBrand"),UI<StackPanel>("RailMore")};
        }
        double from=railParts[0].Width;
        double old=lastPane,shift=viewport.RenderTransform.Value.OffsetX;
        CancelExpansion();ClearOutgoing();
        ArrangeShell(width);
        if(Math.Abs(from-lastPane)<1)return;
        win.Resources["NavLabels"]=Visibility.Visible;
        int ms=lastPane>from?215:185;
        var clock=railClock=Curve(from,lastPane,ms).CreateClock();
        clock.Completed+=delegate{if(railClock==clock)StopRail();};
        foreach(var part in railParts)
            part.ApplyAnimationClock(FrameworkElement.WidthProperty,clock,HandoffBehavior.SnapshotAndReplace);
        StartAtFirstFrame(clock);
        // Commit the new content width once. In a narrow window the rail floats above a stationary page.
        if(!narrow)Tween(MotionOffset(viewport),TranslateTransform.XProperty,shift+(old-lastPane)*.5,0,ms);
    }

    void SettleDetails(){
        if(detailsClock!=null)FitInfo(null);
    }
    void SizeDetails(RowDefinition row,bool show,bool animate,double target,double minimum,double maximum){
        double start=row.ActualHeight;
        var body=UI<Grid>("PreviewBody");
        bool move=animate && MotionAllowed && body.IsLoaded && start>=40 && Math.Abs(start-target)>1;
        double opacity=detailsClock!=null?body.Opacity:show?0:1;
        if(detailsClock!=null){
            detailsClock=null;
            row.BeginAnimation(RowDefinition.MaxHeightProperty,null);
            row.BeginAnimation(RowDefinition.MinHeightProperty,null);
            ResetView(body);
        }
        row.MinHeight=move?Math.Min(start,minimum):minimum;
        row.MaxHeight=move?Math.Max(start,maximum):maximum;
        row.Height=new GridLength(target);
        body.Visibility=show || move?Visibility.Visible:Visibility.Collapsed;
        body.IsHitTestVisible=show;
        if(!move)return;
        int ms=show?192:145;
        var clock=detailsClock=Curve(start,target,ms).CreateClock();
        clock.Completed+=delegate{if(detailsClock==clock)SettleDetails();};
        row.ApplyAnimationClock(show?RowDefinition.MaxHeightProperty:RowDefinition.MinHeightProperty,clock,HandoffBehavior.SnapshotAndReplace);
        StartAtFirstFrame(clock);
        FadeLayer(body,opacity,show?1:0,ms-15);
    }
}
