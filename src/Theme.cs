using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using System.Windows.Controls;

partial class App {
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
    internal static bool Dark;
    static bool SystemDark(){
        try{return (int)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1)==0;}
        catch(Exception){return false;}
    }
    void SetupTheme(){
        var mode=UI<ComboBox>("ThemeMode");
        mode.SelectedIndex=Math.Max(0,Math.Min(2,db.Theme));
        mode.SelectionChanged+=delegate{
            db.Theme=mode.SelectedIndex;ApplyPalette();SaveOptions();
        };
        Click("ThemeFlip",()=>mode.SelectedIndex=Dark?1:2);
        win.SourceInitialized+=delegate{TitlePalette(win);};
        win.Activated+=delegate{if(db.Theme==0 && Dark!=SystemDark())ApplyPalette();};
        ApplyPalette();
    }
    void TitlePalette(Window w){
        try{int value=Dark?1:0;var handle=new WindowInteropHelper(w).Handle;if(handle!=IntPtr.Zero)DwmSetWindowAttribute(handle,20,ref value,4);}catch(Exception){}
    }
    void ApplyPalette(){
        Dark=db.Theme==2 || db.Theme==0 && SystemDark();
        Action<string,string,string> color=(key,light,night)=>{
            var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(Dark?night:light));b.Freeze();win.Resources[key]=b;
        };
        color("Rail","#F3F0E9","#191A21");
        color("Scrim","#540F1020","#9206070D");
        color("RailEdge","#E6E2DA","#292A33");
        color("NavText","#4B4543","#D1D1DB");
        color("NavSelection","#FFFEFA","#353540");
        color("Page","#FCFAF5","#111218");
        color("Card","#FFFEFA","#1D1E26");
        color("Field","#F1EEE8","#272832");
        color("Placeholder","#ECE7DF","#292A34");
        color("Segment","#FFFFFF","#41424B");
        color("Hover","#EEEAE3","#2C2D37");
        color("Line","#EAE5DE","#31323C");
        color("Edge","#DBD5CE","#41424E");
        color("Ink","#242124","#F5F4F7");
        color("Body","#484343","#DEDEE7");
        color("Muted","#69615E","#AFADBC");
        color("AccentInk","#A03956","#F5A3B9");
        color("FocusRing","#336CB3","#96C0FB");
        UpdateKeyOutline(keyboardHints);
        color("Active","#AC3456","#BD345C");
        color("Pill","#EEEAE4","#32333D");
        color("PillText","#383C48","#F1F4F8");
        color("Pick","#FDE1E8","#553748");
        color("Selected","#FCE5EB","#402934");
        color("QueryFill","#FFFFFF","#202127");
        color("QueryEdge","#DCD5CB","#444550");
        color("QueryFocus","#A03956","#E1A0B6");
        color("ActionFill","#1D1D22","#F5F5F9");
        color("ActionInk","#FFFFFF","#16161B");
        color("Outline","#1A000000","#26FFFFFF");
        color("Signal","#935006","#FFCF8A");
        color("Positive","#067666","#66DEC8");
        color("Danger","#B8283D","#FF9C9F");
        color("Blush","#FFF0EE","#4F303F");
        color("ResultHover","#F5F5F8","#23242C");
        color("ResultPreview","#EFF0F5","#2B2C36");
        color("ResultChecked","#F0F1F8","#252733");
        color("ResultRule","#EFEFF3","#272831");
        color("ResultInset","#F7F7FA","#17181F");
        Text("ThemeText").Text=Dark?"浅色模式":"深色模式";
        Text("ThemeGlyph").Text=Dark?"\uE706":"\uE708";
        Btn("ThemeFlip").ToolTip=Dark?"切换浅色模式":"切换深色模式";
        TitlePalette(win);
        if(Grid("Results").ItemsSource!=null)foreach(Hit row in Grid("Results").Items)row.Notify();
    }
}
