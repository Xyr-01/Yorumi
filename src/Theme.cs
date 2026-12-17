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
        color("Rail","#F0F1F4","#18191F");
        color("Scrim","#540F1020","#9206070D");
        color("RailEdge","#E6E7EB","#24252D");
        color("NavText","#41414E","#D1D1DB");
        color("NavSelection","#FFFFFF","#35353F");
        color("Page","#F9F9FB","#101116");
        color("Card","#FFFFFF","#1C1D24");
        color("Field","#EDEDF2","#24252D");
        color("Placeholder","#E7E8EE","#23242D");
        color("Segment","#FFFFFF","#41424B");
        color("Hover","#E9EAF0","#282932");
        color("Line","#E9E9EE","#2A2B34");
        color("Edge","#D8D9E0","#3C3C46");
        color("Ink","#18191C","#EFEFF3");
        color("Body","#464752","#DEDEE7");
        color("Muted","#656672","#A3A4B1");
        color("AccentInk","#BD1748","#FF87A4");
        UpdateKeyOutline(keyboardHints);
        color("Active","#CE214E","#CD2956");
        color("Pill","#EEEFF3","#30313A");
        color("PillText","#383C48","#F1F4F8");
        color("Pick","#FDE1E8","#553748");
        color("Selected","#FCE5EB","#402934");
        color("QueryFill","#FFFFFF","#202127");
        color("QueryEdge","#E1E1E8","#37383F");
        color("QueryFocus","#C6C7D0","#565760");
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
