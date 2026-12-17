using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Threading;
using Microsoft.Win32.SafeHandles;

// mpv renders into our child HWND. Only the media path and control messages cross processes.
sealed class VideoSurface : HwndHost {
    [DllImport("user32",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr CreateWindowEx(int style,string type,string title,int flags,int x,int y,int w,int h,
        IntPtr owner,IntPtr menu,IntPtr module,IntPtr data);
    [DllImport("user32")] static extern bool DestroyWindow(IntPtr hwnd);
    protected override HandleRef BuildWindowCore(HandleRef parent){
        var child=CreateWindowEx(0,"STATIC","",0x52000000,0,0,1,1,parent.Handle,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        if(child==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
        return new HandleRef(this,child);
    }
    protected override void DestroyWindowCore(HandleRef hwnd){DestroyWindow(hwnd.Handle);}
}
sealed class Playback : Window {
    [DllImport("kernel32",SetLastError=true)]
    static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out uint pid);
    readonly VideoSurface screen=new VideoSurface();
    readonly DockPanel root;
    readonly Slider seek,level;
    readonly ComboBox tracks,subs;
    readonly TextBlock clock,hint;
    readonly Button pause,wide;
    readonly DispatcherTimer hide=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(240)};
    Process engine;
    NamedPipeClientStream pipe;
    StreamWriter writer;
    bool closed,loading=true,fullscreen,ended;
    WindowState previous;
    Point mouse;
    DateTime idle;
    double elapsed,length;
    internal bool Ready{get;private set;}
    internal bool Paused{get;private set;}
    internal double Time{get{return elapsed;}}
    internal double Duration{get{return length;}}
    internal T Control<T>(string name) where T:class{return (T)root.FindName(name);}
    internal Playback(Window main,ProcessStartInfo command,string title){
        Owner=main;Title=title+"  ·  Yorumi";Icon=main.Icon;
        FontFamily=main.FontFamily;FontSize=14;
        Resources.MergedDictionaries.Add(main.Resources);
        SetResourceReference(ForegroundProperty,"Ink");
        Width=Math.Min(1152,SystemParameters.WorkArea.Width*.9);Height=Math.Min(758,SystemParameters.WorkArea.Height*.9);
        MinWidth=Math.Min(728,Width);MinHeight=Math.Min(360,Height);
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Playback.xaml"))root=(DockPanel)XamlReader.Load(s);
        Content=root;
        Control<Grid>("Canvas").Children.Add(screen);
        seek=Control<Slider>("Seek");level=Control<Slider>("Level");
        tracks=Control<ComboBox>("Tracks");subs=Control<ComboBox>("Subs");
        clock=Control<TextBlock>("Clock");hint=Control<TextBlock>("Hint");
        pause=Control<Button>("Pause");wide=Control<Button>("Wide");
        hint.Text="正在打开…";
        pause.Click+=delegate{PlayPause();};
        wide.Click+=delegate{Expand();};
        seek.ValueChanged+=delegate{if(!loading && Ready)Send("seek",seek.Value,"absolute+exact");};
        level.ValueChanged+=delegate{if(!loading)Send("set_property","volume",level.Value);};
        tracks.SelectionChanged+=delegate{SelectTrack(tracks,"aid");};
        subs.SelectionChanged+=delegate{SelectTrack(subs,"sid");};
        PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
            if(tracks.IsDropDownOpen || subs.IsDropDownOpen)return;
            switch(e.Key){
                case Key.Space: PlayPause();break;
                case Key.F11: case Key.F: Expand();break;
                case Key.Escape: if(fullscreen)Expand();else Close();break;
                case Key.Left: Send("seek",-5,"relative+exact");break;
                case Key.Right: Send("seek",5,"relative+exact");break;
                default:return;
            }
            e.Handled=true;Reveal();
        };
        hide.Tick+=delegate{
            // The child HWND consumes mouse messages over the picture.
            var point=Mouse.GetPosition(this);
            if(point!=mouse){mouse=point;Reveal();return;}
            if(fullscreen && !Paused && DateTime.UtcNow-idle>TimeSpan.FromSeconds(3) && !tracks.IsDropDownOpen && !subs.IsDropDownOpen && !Control<StackPanel>("Bar").IsMouseOver){
                Control<StackPanel>("Bar").Visibility=Visibility.Collapsed;
            }
        };
        MouseMove+=delegate{if(fullscreen)Reveal();};
        Loaded+=delegate{StartPlayer(command);};
        Closing+=delegate{Stop();};
        Closed+=delegate{Stop();};
    }
    void Reveal(){
        Control<StackPanel>("Bar").Visibility=Visibility.Visible;
        idle=DateTime.UtcNow;
        if(fullscreen)hide.Start();else hide.Stop();
    }
    void Expand(){
        fullscreen=!fullscreen;
        if(fullscreen){previous=WindowState;WindowState=WindowState.Normal;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;WindowState=WindowState.Maximized;}
        else {WindowState=WindowState.Normal;WindowStyle=WindowStyle.SingleBorderWindow;ResizeMode=ResizeMode.CanResize;WindowState=previous;}
        wide.Content=fullscreen?"退出全屏":"全屏";Reveal();
    }
    void PlayPause(){
        if(ended){Send("seek",0,"absolute+exact");Send("set_property","pause",false);}
        else Send("cycle","pause");
    }
    void SelectTrack(ComboBox list,string property){
        var item=list.SelectedItem as ComboBoxItem;
        if(!loading && item!=null)Send("set_property",property,item.Tag);
    }
    void Send(params object[] command){
        if(writer==null)return;
        try{writer.WriteLine(new JavaScriptSerializer().Serialize(new{command=command}));}
        catch(IOException){if(!closed)hint.Text="播放连接已关闭";}
        catch(ObjectDisposedException){}
    }
    async void StartPlayer(ProcessStartInfo command){
        if(closed || engine!=null)return;
        try{
            var id="Yorumi-"+Guid.NewGuid().ToString("N");
            command.Arguments="--no-config --load-scripts=no --no-terminal --no-osc --no-input-default-bindings "+
                "--force-window=yes --keep-open=yes --volume=70 --sub-auto=exact --audio-file-auto=exact "+
                "--wid="+screen.Handle.ToInt64()+@" --input-ipc-server=\\.\pipe\"+id+" "+command.Arguments;
            if(screen.Handle==IntPtr.Zero)throw new InvalidOperationException();
            command.CreateNoWindow=true;
            engine=Process.Start(command);
            var running=engine;
            var link=pipe=new NamedPipeClientStream(".",id,PipeDirection.InOut,PipeOptions.Asynchronous,TokenImpersonationLevel.Identification);
            await Task.Run(()=>link.Connect(8000));
            if(closed)return;
            uint pid;
            if(!GetNamedPipeServerProcessId(link.SafePipeHandle,out pid) || pid!=running.Id)throw new IOException();
            writer=new StreamWriter(link,new UTF8Encoding(false),4096,true){NewLine="\n",AutoFlush=true};
            int index=0;
            foreach(string prop in new[]{"time-pos","duration","pause","track-list","eof-reached"})Send("observe_property",++index,prop);
            var json=new JavaScriptSerializer();
            using(var reader=new StreamReader(link,Encoding.UTF8,false,4096,true)){
                while(!closed){
                    string line=await reader.ReadLineAsync();
                    if(closed || line==null)break;
                    var msg=json.Deserialize<Dictionary<string,object>>(line);
                    if(msg==null || !msg.ContainsKey("event"))continue;
                    if((string)msg["event"]=="property-change" && msg.ContainsKey("data") && msg["data"]!=null)
                        Changed((string)msg["name"],msg["data"]);
                }
            }
        }catch(Exception ex){if(!closed){System.Diagnostics.Debug.WriteLine(ex.GetType().Name);hint.ToolTip="请确认文件可读，或在设置中选择外部播放器。";}}
        if(!closed){Ready=false;hint.Text="无法继续播放";pause.IsEnabled=false;Reveal();}
    }
    static string At(double seconds){
        var t=TimeSpan.FromSeconds(Math.Max(0,seconds));
        return (t.TotalHours>=1?(int)t.TotalHours+":":"")+t.Minutes.ToString("00")+":"+t.Seconds.ToString("00");
    }
    void Changed(string prop,object value){
        loading=true;
        try{
            switch(prop){
                case "time-pos": elapsed=Convert.ToDouble(value);Ready=true;hint.Text="";break;
                case "duration": length=Convert.ToDouble(value);seek.Maximum=Math.Max(.01,length);break;
                case "pause": Paused=(bool)value;if(Paused)Reveal();break;
                case "eof-reached": ended=(bool)value;break;
                case "track-list":
                    tracks.Items.Clear();subs.Items.Clear();
                    subs.Items.Add(new ComboBoxItem{Content="关闭字幕",Tag="no",IsSelected=true});
                    foreach(Dictionary<string,object> row in (System.Collections.IEnumerable)value){
                        string type=(string)row["type"];
                        if(type!="audio" && type!="sub")continue;
                        var list=type=="audio"?tracks:subs;
                        var label=(type=="audio"?"音轨 ":"字幕 ")+row["id"];
                        foreach(string key in new[]{"lang","title","codec"})if(row.ContainsKey(key))label+=" · "+row[key];
                        list.Items.Add(new ComboBoxItem{Content=label,ToolTip=label,Tag=row["id"],IsSelected=Convert.ToBoolean(row["selected"])});
                    }
                    if(tracks.Items.Count==0)tracks.Items.Add(new ComboBoxItem{Content="无音轨",IsSelected=true});
                    tracks.IsEnabled=tracks.Items.Count>1;subs.IsEnabled=subs.Items.Count>1;
                    break;
            }
            clock.Text=At(elapsed)+"  /  "+At(length);
            seek.Value=elapsed;
            pause.Content=ended?"重播":Paused?"播放":"暂停";
        }finally{loading=false;}
    }
    void Stop(){
        if(closed)return;
        closed=true;hide.Stop();Send("quit");
        if(pipe!=null)pipe.Dispose();
        var proc=engine;
        if(proc!=null)Task.Run(()=>{
            try{if(!proc.WaitForExit(2000))proc.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
            finally{proc.Dispose();}
        });
    }
}
