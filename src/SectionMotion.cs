using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;

partial class App {
    FrameworkElement changingSection;
    Rectangle previousSection;

    void EndSectionChange(){
        if(changingSection==null)return;
        changingSection.RenderTransform=Transform.Identity;
        previousSection.RenderTransform=Transform.Identity;
        previousSection.Fill=null;
        changingSection=null;
    }

    // The year, query field and segment marker stay anchored. Only an explicit change
    // of collection gets a hand-off. Typing, individual covers and streamed rows don't.
    void ChangeSection(string name,int direction){
        if(direction==0 || !MotionAllowed || viewport==null || slideClock!=null || launchShape!=null)return;
        var body=UI<FrameworkElement>(name);
        if(!body.IsVisible || !viewport.IsAncestorOf(body) || body.ActualWidth<1 || body.ActualHeight<1)return;
        double stride=Math.Sign(direction)*(viewport.ActualWidth+20);
        double start=stride;
        if(changingSection==body && Math.Sign(body.RenderTransform.Value.OffsetX)!=Math.Sign(stride))
            start=previousSection.RenderTransform.Value.OffsetX;
        EndSectionChange();
        if(Math.Abs(start)<.5)return;
        var drawing=Preserve(body);
        changingSection=body;
        previousSection.Fill=drawing;
        // A shared track keeps titles and artwork from two collections from bleeding together.
        var clock=SlidePair(body,previousSection,true,stride,start);
        clock.Completed+=delegate{if(previousSection.Fill==drawing)EndSectionChange();};
    }
}
