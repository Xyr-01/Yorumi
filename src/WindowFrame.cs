using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Shell;
using System.Windows.Interop;
using System.Windows.Threading;

partial class App {
    void ButtonFeedback(Button button){
        Action animate=()=>{
            if(button.Template==null)return;
            var glow=button.Template.FindName("ButtonGlow",button) as Border;
            if(glow==null)return;
            double target=button.IsEnabled && (button.IsMouseOver || button.IsKeyboardFocused && keyboardHints)?1:0;
            if(glow.Opacity==target && !glow.HasAnimatedProperties)return;
            double old=glow.Opacity;
            glow.BeginAnimation(UIElement.OpacityProperty,null);glow.Opacity=target;
            if(!MotionAllowed || Math.Abs(old-target)<.01)return;
            var clock=Curve(old,target,target==1?94:138).CreateClock();
            glow.ApplyAnimationClock(UIElement.OpacityProperty,clock);
            StartAtFirstFrame(clock);
        };
        button.MouseEnter+=delegate{animate();};
        button.MouseLeave+=delegate{animate();};
        button.IsKeyboardFocusedChanged+=delegate{animate();};
        button.Unloaded+=delegate{
            var glow=button.Template==null?null:button.Template.FindName("ButtonGlow",button) as Border;
            if(glow!=null){glow.BeginAnimation(UIElement.OpacityProperty,null);glow.Opacity=0;}
        };
    }
    void SetupFrame(){
        var scope=NameScope.GetNameScope(win) as IDictionary<string,object>;
        if(scope!=null)foreach(var item in scope.Values.OfType<Button>()){
            if(item.Style==win.Resources["WindowAction"] || item.Style==win.Resources["MenuItemButton"])
                ButtonFeedback(item);
        }
        win.StateChanged+=delegate{UpdateFrame();};
        win.SizeChanged+=delegate{ConstrainFrame();};
        win.LocationChanged+=delegate{ConstrainFrame();};
        win.Loaded+=delegate{UpdateFrame();};
        screenScale.Changed+=delegate{UpdateFrame();};
    }
    void UpdateFrame(){
        bool restore=win.WindowState==WindowState.Maximized;
        var button=Btn("MaxWin");
        button.Content=restore?"\uE923":"\uE922";
        button.ToolTip=restore?"还原":"最大化";
        AutomationProperties.SetName(button,(string)button.ToolTip);
        var chrome=WindowChrome.GetWindowChrome(win);
        if(chrome!=null)chrome.CaptionHeight=34*screenScale.ScaleY;
        ConstrainFrame();
    }
    bool layoutQueued;
    void ConstrainFrame(){
        if(layoutQueued)return;
        layoutQueued=true;
        win.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
            layoutQueued=false;
            if(!win.IsVisible || closing)return;
            var shell=UI<DockPanel>("Shell");
            Thickness inset=new Thickness(0);
            var source=PresentationSource.FromVisual(win);
            // The invisible resize border of a maximized HWND extends past the
            // work area on Windows. Measure it in device pixels on this monitor.
            if(db.Frameless && win.WindowState==WindowState.Maximized && source!=null){
                var dpi=source.CompositionTarget.TransformToDevice;
                var monitor=System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(win).Handle);
                var area=monitor.WorkingArea;
                var origin=win.PointToScreen(new Point(0,0));
                var far=win.PointToScreen(new Point(win.ActualWidth,win.ActualHeight));
                Func<double,double,double> pad=(pixels,ratio)=>Math.Min(24,Math.Max(0,pixels/ratio));
                inset=new Thickness(pad(area.Left-origin.X,dpi.M11),pad(area.Top-origin.Y,dpi.M22),
                    pad(far.X-area.Right,dpi.M11),pad(far.Y-area.Bottom,dpi.M22));
            }
            if(!shell.Margin.Equals(inset))shell.Margin=inset;
        }));
    }
}
