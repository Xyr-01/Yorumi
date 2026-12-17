using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Rectangle=System.Windows.Shapes.Rectangle;

partial class Tests {
    static void SectionMotionTests(){
        if(!SystemParameters.ClientAreaAnimation)return;
        var dir=Directory.CreateDirectory("build/switch-"+Guid.NewGuid().ToString("N")).FullName;
        var app=new App(ReviewSample(dir));
        app.db.OfflineCovers=app.db.OfflineHints=true;
        app.db.Disabled=Source.All.Select(x=>x.Name).ToList();
        var today=DateTime.Today;
        MakeSeasonCache(app.SeasonDir,today);
        var other=today.AddMonths(today.Month<=9?3:-3);
        MakeSeasonCache(app.SeasonDir,other);
        var tabs=app.UI<TabControl>("Tabs");
        app.win.WindowState=WindowState.Normal;app.win.ShowActivated=false;app.win.ShowInTaskbar=false;
        app.win.Width=1460;app.win.Height=880;app.win.Opacity=0;app.win.IsHitTestVisible=false;
        app.win.Show();
        try{
            WaitFor(()=>tabs.IsLoaded,4);app.win.UpdateLayout();
            var former=(Rectangle)tabs.Template.FindName("PreviousSection",tabs);
            var page=(Border)tabs.Template.FindName("PageSurface",tabs);
            Func<bool> settled=()=>former.Fill==null && page.RenderTransform.Value.IsIdentity;
            var library=app.UI<Grid>("LibraryBody");
            var wall=app.UI<Grid>("SeasonWall");
            var shelf=app.UI<Grid>("ShelfBody");
            Press(app,"LocalWant");app.UI<RadioButton>("WishList").IsChecked=true;
            Assert(former.Fill!=null && !former.IsHitTestVisible && library.RenderTransform.Value.OffsetX>0 &&
                app.UI<ListBox>("Works").Items.Count==1,"library scope changes move just the results to the left");
            WaitFor(settled,2);
            app.UI<RadioButton>("LibraryAll").IsChecked=true;
            Assert(library.RenderTransform.Value.OffsetX<0 && library.IsEnabled,"returning to All keeps live controls enabled");
            tabs.SelectedIndex=App.CalendarPage;app.win.UpdateLayout();
            Assert(former.Fill==null && library.Opacity==1 && library.RenderTransform.Value.IsIdentity,
                "leaving the library clears a running section transition");
            WaitFor(settled,2);
            app.SelectQuarter(other.Year,(other.Month-1)/3+1);
            var years=app.UI<ComboBox>("Years");
            Assert(former.Fill!=null && Math.Sign(wall.RenderTransform.Value.OffsetX)==Math.Sign((other-today).Days) &&
                years.RenderTransform.Value.IsIdentity,"quarter direction follows the year and season and keeps filters stationary");
            WaitFor(settled,2);
            app.UI<TextBox>("SeasonQuery").Text="夜空";
            Assert(settled() && wall.Opacity==1,"typing in a collection does not replay a page transition");
            tabs.SelectedIndex=App.ShelfPage;app.win.UpdateLayout();WaitFor(settled,2);
            app.UI<TextBox>("ShelfQuery").Text="星河";
            Press(app,"FindBook");app.win.UpdateLayout();
            Assert(former.Fill!=null && shelf.RenderTransform.Value.OffsetX>0 && app.UI<Border>("ShelfBar").RenderTransform.Value.IsIdentity,
                "online lookup replaces just the shelf underneath the stable search field");
            PumpMotion(90);
            double left=former.RenderTransform.Value.OffsetX,right=shelf.RenderTransform.Value.OffsetX;
            Assert(left<0 && right>0 && right-left>=shelf.ActualWidth && shelf.Opacity==1 && former.Opacity==1,
                "moving collections never superimpose their titles or art");
            Press(app,"ShelfLocal");app.win.UpdateLayout();
            Assert(former.Fill!=null && Math.Abs(shelf.RenderTransform.Value.OffsetX-left)<.1 && app.UI<ListBox>("Shelf").Items.Count==2,
                "rapid return to the local shelf cancels the outgoing search");
            WaitFor(settled,2);
            Assert(settled() && shelf.Opacity==1 && shelf.RenderTransform.Value.IsIdentity && former.RenderTransform.Value.IsIdentity,
                "finished collection transitions release retained drawings and transforms");
        }finally{app.win.Close();}
    }
}
