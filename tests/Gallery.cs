using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Diagnostics;
using System.Collections.Generic;

partial class Tests {
    static void GalleryTests(){
        if(!Environment.GetCommandLineArgs().Contains("--gallery"))return;
        foreach(int count in new[]{500,2000}){
            var app=Isolated();
            app.db.OfflineCovers=true;app.db.OfflineHints=true;
            var root=(FrameworkElement)app.win.Content;
            var view=app.UI<ListBox>("Works");
            var filter=app.UI<TextBox>("Filter");
            var all=Enumerable.Range(1,count).Select(n=>new Video{
                Series="回廊 "+n.ToString("D4"),Season=1,Ep=1,Version="BD",
                FileName=FixturePath(@"QA\Gallery\")+n+@"\01.mkv"
            }).ToList();
            app.Import(FixturePath(@"QA\Gallery"),all,0);
            app.UI<TabControl>("Tabs").SelectedIndex=App.LibraryPage;
            Action<int,int> layout=(width,height)=>{
                for(int i=0;i<3;i++){
                    root.Measure(new Size(width,height));root.Arrange(new Rect(0,0,width,height));root.UpdateLayout();
                    root.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
                }
            };
            Func<int> realized=()=>Enumerable.Range(0,view.Items.Count).Count(i=>view.ItemContainerGenerator.ContainerFromIndex(i)!=null);
            GC.Collect();GC.WaitForPendingFinalizers();
            long bytes=GC.GetTotalMemory(true);
            var watch=Stopwatch.StartNew();
            layout(1490,910);
            var load=watch.ElapsedMilliseconds;long delta=GC.GetTotalMemory(false)-bytes;
            int containers=realized();
            var scroll=App.FindScroll(view);
            Assert(containers<60,"viewport limits realized posters "+count);
            Assert(scroll!=null && scroll.ScrollableHeight>100 && view.Items.Count==count && containers>0,"gallery populated "+count);
            watch.Restart();
            var times=new List<long>();
            foreach(double position in new[]{.1,.15,.2,.5,.9,1.0}){
                watch.Restart();scroll.ScrollToVerticalOffset(scroll.ScrollableHeight*position);layout(1490,910);
                times.Add(watch.ElapsedMilliseconds);
            }
            var last=view.ItemContainerGenerator.ContainerFromIndex(count-1) as FrameworkElement;
            Assert(last!=null && last.TranslatePoint(new Point(),view).Y<view.ActualHeight && last.TranslatePoint(new Point(0,last.ActualHeight),view).Y>0,
                "last gallery row reachable "+count);
            int index=count/2;view.SelectedIndex=index;view.ScrollIntoView(view.SelectedItem);layout(1490,910);
            var focus=view.ItemContainerGenerator.ContainerFromIndex(index) as FrameworkElement;
            Assert(focus!=null && focus.TranslatePoint(new Point(),view).Y<view.ActualHeight &&
                focus.TranslatePoint(new Point(0,focus.ActualHeight),view).Y>0,"offscreen selection scrolls to target "+count);
            layout(1000,620);
            focus=view.ItemContainerGenerator.ContainerFromIndex(index) as FrameworkElement;
            Assert(view.SelectedIndex==index && focus!=null && focus.TranslatePoint(new Point(),view).Y<view.ActualHeight &&
                focus.TranslatePoint(new Point(0,focus.ActualHeight),view).Y>0,"selection survives narrow layout "+count);
            watch.Restart();
            filter.Text="回廊 0001";layout(1000,620);
            Assert(view.Items.Count==1 && scroll.ScrollableHeight==0 && view.SelectedIndex==0,"filter resets offset "+count);
            filter.Clear();layout(1000,620);
            var refresh=watch.ElapsedMilliseconds;
            Console.WriteLine("Gallery items={0} containers={1} layoutMs={2} managedDeltaMiB={3:F1} scrollMs={4} filterClearMs={5}",
                count,containers,load,delta/1048576.0,String.Join(",",times),refresh);
            app.win.Close();
        }
    }
}
