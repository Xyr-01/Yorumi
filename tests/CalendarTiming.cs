using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

partial class App {
    // Only the test executable replaces the I/O boundary. The queue and dispatcher stay real.
    internal void UseSyntheticCovers(){
        seasonCovers.Dispose();
        var bytes=new Lazy<byte[]>(()=>{
            var pixels=new byte[320*432*4];
            new Random(1).NextBytes(pixels);
            var jpg=new JpegBitmapEncoder();
            jpg.Frames.Add(BitmapFrame.Create(BitmapSource.Create(320,432,96,96,PixelFormats.Bgr32,null,pixels,1280)));
            using(var data=new MemoryStream()){jpg.Save(data);return data.ToArray();}
        });
        seasonCovers=new SeasonCovers((row,web,token)=>{
            if(!web)return null;
            if(token.WaitHandle.WaitOne(94))token.ThrowIfCancellationRequested();
            using(var stream=new MemoryStream(bytes.Value)){
                var image=new BitmapImage();
                image.BeginInit();image.StreamSource=stream;image.CacheOption=BitmapCacheOption.OnLoad;
                image.EndInit();image.Freeze();
                return image;
            }
        },CalendarArtReady);
    }
}

partial class Tests {
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")]
    static extern int ReadWindowStyle(IntPtr window,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongW")]
    static extern int WriteWindowStyle(IntPtr window,int index,int value);
    [DllImport("user32.dll")]
    static extern bool EnableWindow(IntPtr window,bool enable);

    static App TimingWindow(){
        var app=Isolated();
        app.db.DisableUpdateChecks=app.db.OfflineHints=true;
        app.db.OfflineCovers=true;
        app.win.WindowState=WindowState.Normal;
        app.win.Width=2130;app.win.Height=1280;
        app.win.ShowActivated=false;app.win.ShowInTaskbar=false;app.win.Opacity=0;
        app.win.IsHitTestVisible=false;
        // The search page posts a delayed focus request even when ShowActivated is false.
        app.UI<TextBox>("TitleBox").Focusable=false;
        app.win.PreviewGotKeyboardFocus+=(sender,e)=>e.Handled=true;
        app.win.SourceInitialized+=delegate{
            const int exStyle=-20,noActivate=0x08000000;
            var handle=new WindowInteropHelper(app.win).Handle;
            WriteWindowStyle(handle,exStyle,ReadWindowStyle(handle,exStyle)|noActivate);
            EnableWindow(handle,false);
            if((ReadWindowStyle(handle,exStyle)&noActivate)==0)throw new InvalidOperationException("Cannot prevent activation");
        };
        return app;
    }

    sealed class MeasureOnce : FrameworkElement {
        Action action;
        public MeasureOnce(Action run){action=run;}
        protected override Size MeasureOverride(Size size){
            var run=action;action=null;
            if(run!=null)run();
            return new Size();
        }
    }
    static void CalendarInterruptions(){
        var dispatcher=Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        foreach(bool close in new[]{true,false}){
            var app=TimingWindow();
            var grid=app.UI<ListBox>("SeasonGrid");
            var sync=app.UI<Button>("SyncCalendar");
            int requests=0,active=0;
            bool activated=false,interrupted=false,continued=false;
            app.win.Activated+=delegate{activated=true;};
            app.calendarRequest=(url,body)=>{
                Interlocked.Increment(ref active);
                try{
                    Interlocked.Increment(ref requests);
                    return SeasonPage(0,12,12);
                }finally{Interlocked.Decrement(ref active);}
            };
            // Interrupt after the first measure returns, before the next idle slice.
            app.UI<DockPanel>("CalendarTools").Children.Add(new MeasureOnce(()=>{
                dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{
                    if(close)app.win.Close();
                    else app.SelectQuarter(2024,3);
                    interrupted=true;
                }));
            }));
            app.UI<DockPanel>("CalendarDays").Children.Add(new MeasureOnce(()=>continued=true));
            try{
                app.win.Show();
                WaitFor(()=>interrupted && (close || sync.IsEnabled && grid.Items.Count==12),5);
                // Drain already queued preparation callbacks before watching for late work.
                dispatcher.Invoke(DispatcherPriority.SystemIdle,new Action(()=>{}));
                PumpMotion(250);
                Assert(interrupted && !activated && !continued && PosterWall.Find(grid)==null && active==0,
                    close?"closing stops idle calendar layout":"changing quarters stops idle calendar layout");
                if(close){
                    Assert(requests==0 && grid.Items.Count==0 && !app.win.IsVisible &&
                        (!Directory.Exists(app.SeasonDir) || !Directory.EnumerateFiles(app.SeasonDir,"*.xml").Any()),
                        "closing during preparation makes no request or late list update");
                }else{
                    Assert(requests==1 && sync.IsEnabled && grid.Items.Count==12 &&
                        grid.Items.Cast<Airing>().All(x=>x.Date=="2024-07-01") &&
                        File.Exists(AirQuarter.FileFor(app.SeasonDir,2024,3)) &&
                        Directory.EnumerateFiles(app.SeasonDir,"*.xml").Count()==1,
                        "only the requested quarter loads after interrupting preparation");
                }
            }finally{if(app.win.IsVisible)app.win.Close();}
        }
    }

    // Run one sample per process. Process CPU time is cumulative across worker threads.
    static void CalendarTiming(string[] args){
        var dispatcher=Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        bool idle=args.Contains("--idle"),select=args.Contains("--select-quarter");
        var day=select?new DateTime(2024,7,1):DateTime.Today;
        var date=AirQuarter.Begin(day.Year,(day.Month-1)/3+1).ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);
        var clock=new Stopwatch();
        using(var process=Process.GetCurrentProcess())
        using(var stop=new ManualResetEventSlim()){
            Func<int> cpu=()=>(int)process.TotalProcessorTime.TotalMilliseconds;
            int startCpu=cpu();
            var startup=Stopwatch.StartNew();
            var app=TimingWindow();
            var tabs=app.UI<TabControl>("Tabs");
            var grid=app.UI<ListBox>("SeasonGrid");
            bool activated=false;
            app.win.Activated+=delegate{activated=true;};
            app.UI<ComboBox>("AppScale").SelectedIndex=1;
            app.db.OfflineCovers=false;
            app.UseSyntheticCovers();
            int reply=-1,rows=-1,rowsCpu=-1,clickCpu=0;
            app.calendarRequest=(url,body)=>{
                Thread.Sleep(72);
                int offset=AirOffset(url);
                var page=SeasonPage(offset,20,120).Replace("2024-07-01",date);
                if(offset==0)Interlocked.Exchange(ref reply,(int)clock.ElapsedMilliseconds);
                return page;
            };
            var waits=new List<int>();
            int peak=-1,peakAt=-1,peakCpu=0,wakeGap=0;
            var probe=new Thread(()=>{
                int last=0;
                while(!stop.Wait(8)){
                    int sent=(int)clock.ElapsedMilliseconds;
                    wakeGap=Math.Max(wakeGap,sent-last);last=sent;
                    int sentCpu=cpu();
                    dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{
                        if(stop.IsSet)return;
                        int wait=(int)clock.ElapsedMilliseconds-sent;
                        waits.Add(wait);
                        if(wait>peak){peak=wait;peakAt=sent;peakCpu=cpu()-sentCpu;}
                    }));
                }
            }){IsBackground=true};
            var frame=new DispatcherFrame();
            var tick=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(10)};
            tick.Tick+=delegate{
                if(clock.ElapsedMilliseconds>=8000 || (rows>=0 && clock.ElapsedMilliseconds-rows>=150))frame.Continue=false;
            };
            grid.LayoutUpdated+=delegate{
                if(rows>=0 || grid.Items.Count==0 || !grid.IsVisible)return;
                var first=grid.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem;
                if(first==null || first.ActualHeight<=0)return;
                rows=(int)clock.ElapsedMilliseconds;rowsCpu=cpu()-clickCpu;
            };
            try{
                app.win.Show();app.win.UpdateLayout();
                long layoutMs=startup.ElapsedMilliseconds;
                int layoutCpuMs=cpu()-startCpu;
                if(idle)PumpMotion(480);
                clickCpu=cpu();
                clock.Start();probe.Start();tick.Start();
                if(select)app.SelectQuarter(2024,3);
                tabs.SelectedIndex=App.CalendarPage;
                long clickMs=clock.ElapsedMilliseconds;
                Dispatcher.PushFrame(frame);
                stop.Set();probe.Join();
                waits.Sort();
                Console.WriteLine(new JavaScriptSerializer().Serialize(new{
                    idle,select,layoutMs,layoutCpuMs,clickMs,replyMs=reply,rowsMs=rows,rowsCpuMs=rowsCpu,
                    inputPeakMs=peak,peakAtMs=peakAt,peakCpuMs=peakCpu,wakeGapMs=wakeGap,
                    samples=waits.Count,inputP95Ms=waits.Count==0?-1:waits[waits.Count*95/100],activated
                }));
                if(activated || rows<0 || reply<0 || waits.Count==0)throw new Exception("Invalid calendar timing sample");
            }finally{
                tick.Stop();stop.Set();
                if(probe.IsAlive)probe.Join();
                app.win.Close();
            }
        }
    }
}
