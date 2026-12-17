using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

partial class App {
    internal void SeekFold(){
        foldClock.Controller.Pause();
        foldClock.Controller.SeekAlignedToLastTick(TimeSpan.FromMilliseconds(55),System.Windows.Media.Animation.TimeSeekOrigin.BeginTime);
    }
}
partial class Tests {
    static void InvisiblePopup(Popup pop){
        pop.Opened+=delegate{
            var source=PresentationSource.FromVisual(pop.Child);
            var root=source==null?null:source.RootVisual as UIElement;
            if(root!=null && root!=pop.Child)root.Opacity=0;
        };
    }
    static void AuxiliaryMotionTests(){
        var app=Isolated();
        app.db.OfflineCovers=app.db.OfflineHints=true;
        var tabs=app.UI<TabControl>("Tabs");
        foreach(var name in new[]{"NavigationMenu","WorkMenu","SearchMenu","ResultMenu","DownloadMenu","CloudMenu","FollowBox","ShelfHints","SuggestPopup"})
            InvisiblePopup(app.UI<Popup>(name));
        app.win.WindowState=WindowState.Normal;app.win.ShowActivated=false;app.win.ShowInTaskbar=false;app.win.Opacity=0;
        app.win.Width=1050;app.win.Height=710;app.win.Show();
        try{
            WaitFor(()=>tabs.IsLoaded,3);
            var ghost=app.UI<Rectangle>("ReturningMenu");
            var nav=app.UI<Popup>("NavigationMenu");
            Press(app,"MoreNav");
            if(SystemParameters.ClientAreaAnimation){
                var shape=nav.Child.Clip as RectangleGeometry;
                Assert(shape!=null && shape.Rect.Width<nav.Child.RenderSize.Width && !ghost.IsHitTestVisible,
                    "navigation menu unfolds sideways without introducing another click target");
                Press(app,"MoreNav");Press(app,"MoreNav");
                Assert(nav.IsOpen && ghost.Fill==null,"an immediate reopen replaces the old departing drawing");
            }
            app.DismissMenu(nav);
            WaitFor(()=>ghost.Fill==null,2);
            Assert(!nav.IsOpen && nav.Child.Clip==null && ghost.Fill==null && ghost.Clip==null,
                "closing a popup frees visual references and releases keyboard navigation");
            var entry=new Entry{Title="星河 | Star",Number="3",Total=12};
            var sample=WebSample(entry,"02");sample.ReadPage=true;
            app.ShowReleases(entry,new System.Collections.Generic.List<Hit>{sample});app.win.UpdateLayout();
            foreach(string name in new[]{"SearchMenu","ResultMenu","DownloadMenu","CloudMenu","FollowBox"}){
                var popup=app.UI<Popup>(name);
                var owner=(FrameworkElement)popup.PlacementTarget;
                popup.IsOpen=true;popup.Child.UpdateLayout();
                var content=(FrameworkElement)popup.Child;
                var clip=content.Clip as RectangleGeometry;
                var card=(Border)content;
                Assert(card.Background==app.win.Resources["Card"] && card.CornerRadius.TopLeft>=15 &&
                    (clip!=null || !SystemParameters.ClientAreaAnimation),name+" uses themed surface and anchored entrance");
                if(clip!=null){
                    var origin=content.PointFromScreen(owner.PointToScreen(new Point(owner.ActualWidth/2,owner.ActualHeight/2)));
                    if(origin.Y<0 || origin.Y>content.ActualHeight)
                        Assert(origin.Y<0?clip.Rect.Top<1:clip.Rect.Bottom>content.ActualHeight-1,name+" expands from its actual screen edge");
                }
                app.DismissMenu(popup);
            }
            tabs.SelectedIndex=App.DownloadPage;app.win.UpdateLayout();
            Assert(app.UI<TextBlock>("TransferEmpty").IsVisible && !app.UI<Button>("History").IsVisible && ghost.Fill==null,
                "empty transfer history has a clear message and no duplicate navigation");
            var shelfTab=(TabItem)tabs.Items[App.ShelfPage];shelfTab.ApplyTemplate();
            var ring=(Border)shelfTab.Template.FindName("NavFocus",shelfTab);
            Assert(ring.BorderBrush==null,"secondary navigation never leaves a ring on another tab");
            tabs.SelectedIndex=App.DownloadPage;app.win.UpdateLayout();
            var exp=app.UI<Expander>("TransferOptions");
            var toggle=(ToggleButton)exp.Template.FindName("FoldHeader",exp);
            var frame=(Border)exp.Template.FindName("FoldViewport",exp);
            Action tap=delegate{
                toggle.IsChecked=toggle.IsChecked!=true;
                toggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                app.win.UpdateLayout();
            };
            tap();
            if(SystemParameters.ClientAreaAnimation){
                Assert(exp.IsExpanded && frame.MaxHeight==0 && frame.IsVisible,"transfer options start opening at the header without a full-size frame");
                app.SeekFold();app.win.UpdateLayout();
                double at=frame.ActualHeight;
                Assert(at>8 && Math.Abs(frame.MaxHeight-at)<1.5,"intermediate fold geometry reaches the displayed content");
                tap();
                Console.WriteLine("Fold sample actual={0:R} reversed={1:R}",at,frame.MaxHeight);
                Assert(!exp.IsExpanded && !frame.IsHitTestVisible && Math.Abs(frame.MaxHeight-at)<1.5,
                    "mid-fold reversal continues at the current visible height");
                tap();
            }
            WaitFor(()=>Double.IsInfinity(frame.MaxHeight),2);
            Assert(frame.IsVisible && exp.IsExpanded && double.IsInfinity(frame.MaxHeight),"an expanded group releases its height for resizing");
            tap();tabs.SelectedIndex=App.SettingsPage;app.win.UpdateLayout();
            var combo=app.UI<ComboBox>("AppScale");combo.ApplyTemplate();
            var drop=(Popup)combo.Template.FindName("PART_Popup",combo);InvisiblePopup(drop);
            combo.IsDropDownOpen=true;WaitFor(()=>drop.IsOpen && drop.Child.IsVisible,2);
            Assert(drop.IsOpen && (drop.Child.Clip!=null || !SystemParameters.ClientAreaAnimation),"drop-down is animated in its own WPF window");
            combo.IsDropDownOpen=false;
            var check=app.UI<CheckBox>("MotionEnabled");check.IsChecked=false;
            check.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));app.win.UpdateLayout();
            Assert(!exp.IsExpanded && !frame.IsVisible && drop.Child.Clip==null,"turning motion off settles both drop-down and fold state");
            Press(app,"MoreNav");
            Assert(nav.Child.Clip==null && nav.Child.Opacity==1 && ghost.Fill==null,"reduced motion opens menus at the final frame");
            app.DismissMenu(nav);
        }finally{app.win.Close();}
    }
}
