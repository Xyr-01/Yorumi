using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

partial class Tests {
    static void QueryControlsTests(){
        var app=Isolated();
        app.db.ReduceMotion=app.db.OfflineCovers=app.db.OfflineHints=true;
        var tabs=app.UI<TabControl>("Tabs");
        app.win.WindowState=WindowState.Normal;app.win.ShowActivated=false;app.win.ShowInTaskbar=false;
        app.win.Width=1690;app.win.Height=960;app.win.Opacity=0;
        app.win.Show();
        try{
            WaitFor(()=>tabs.IsLoaded,3);
            app.UI<TextBox>("TitleBox").Text="夜空";
            foreach(int scale in new[]{1,3}){
                app.UI<ComboBox>("AppScale").SelectedIndex=scale;
                app.UI<ComboBox>("ThemeMode").SelectedIndex=scale==1?1:2;
                foreach(bool novel in new[]{false,true}){
                    tabs.SelectedIndex=novel?App.ShelfPage:App.SearchPage;
                    app.win.UpdateLayout();
                    var bar=app.UI<Border>(novel?"ShelfBar":"QueryBar");
                    var button=app.UI<Button>(novel?"FindBook":"Search");
                    var face=(Border)button.Template.FindName("Face",button);
                    var highlight=(Border)button.Template.FindName("Highlight",button);
                    Point p=face.TranslatePoint(new Point(face.ActualWidth,0),bar);
                    double inset=bar.ActualWidth-p.X;
                    Assert(face.ActualHeight>32 && Math.Abs(face.CornerRadius.TopLeft*2-face.ActualHeight)<.1 &&
                        Math.Abs(highlight.CornerRadius.TopLeft-face.CornerRadius.TopLeft+1)<.1 &&
                        Math.Abs(inset-p.Y)<=1 && Math.Abs(bar.CornerRadius.TopLeft-inset-face.CornerRadius.TopLeft)<=1 &&
                        button.FocusVisualStyle==null && app.win.Resources["KeyOutline"]==Brushes.Transparent,
                        button.Name+" has concentric circular ends and a single focus treatment at scale "+scale);
                }
            }
            tabs.SelectedIndex=App.SearchPage;app.win.UpdateLayout();
            var badge=app.UI<Border>("QuerySeason");
            var picker=app.UI<Button>("Picker");
            var number=app.UI<TextBox>("Number");
            var suffix=app.UI<TextBlock>("NumberLabel");
            double single=badge.ActualWidth;
            var hit=badge.InputHitTest(number.TranslatePoint(new Point(number.ActualWidth/2,number.ActualHeight/2),badge)) as DependencyObject;
            var side=badge.InputHitTest(new Point(10,badge.ActualHeight/2)) as DependencyObject;
            Assert(single>=74 && single<95 && picker.ActualWidth>=single-3 && number.FontFamily.Equals(suffix.FontFamily) &&
                number.FontSize==suffix.FontSize && number.FontWeight==suffix.FontWeight && number.MaxLength==3 &&
                (hit==number || (hit!=null && number.IsAncestorOf(hit))) && (side==picker || (side!=null && picker.IsAncestorOf(side))),
                "season reads as one compact label with an editable number and clickable caption");
            number.Text="123";app.win.UpdateLayout();
            Assert(badge.ActualWidth>single+9 && number.ActualWidth>24 && number.Text=="123" &&
                number.TranslatePoint(new Point(number.ActualWidth,0),badge).X<=suffix.TranslatePoint(new Point(),badge).X+1,
                "three-digit seasons can expand without touching the suffix");
        }finally{app.win.Close();}
    }
}
