using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Security.Cryptography;

partial class App {
    internal void PresentForTest(Entry e,Hit h,Torrent t){
        Tab=SearchPage;query=e;results=new Batch{Successful=1};
        previews[h.CacheKey]=t;results.Hits.Add(h);LayoutColumns(false);Display();
    }
    internal bool IsSearching{get{return busy || bookBusy;}}
}
partial class Tests {
    static void WaitFor(Func<bool> done,int seconds){
        var start=DateTime.UtcNow;
        while(!done() && DateTime.UtcNow-start<TimeSpan.FromSeconds(seconds)){
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
            System.Threading.Thread.Sleep(40);
        }
    }
    static T Child<T>(DependencyObject parent) where T:DependencyObject {
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
            var v=VisualTreeHelper.GetChild(parent,i);
            if(v is T)return (T)v;
            var match=Child<T>(v);if(match!=null)return match;
        }
        return null;
    }
    static void Press(App app,string key){
        var b=app.UI<Button>(key);Assert(b.IsEnabled,"enabled "+key);
        b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    static App Isolated(){
        Directory.CreateDirectory("build/review");
        var folder=Directory.CreateDirectory("build/task-"+Guid.NewGuid().ToString("N")).FullName;
        var app=new App(Path.Combine(folder,"Data","library.xml"));
        app.db.DownloadPath=Path.Combine(folder,"Saved");
        app.UI<TabControl>("Tabs").SelectedIndex=App.SearchPage;
        return app;
    }
    static void Delivery(){
        var app=Isolated();
        if(!Directory.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"QBProfile")))throw new Exception("A separate QA profile is required.");
        const string url="https://raw.githubusercontent.com/qbittorrent/qBittorrent/master/COPYING";
        var bytes=Source.Bytes(url);
        Assert(bytes.Length>256 && bytes.Length<65536 && Encoding.UTF8.GetString(bytes).Contains("qBittorrent"),"public test license");
        string name="COPYING-"+Guid.NewGuid().ToString("N").Substring(0,8)+".txt";
        byte[] sha;
        using(var hash=SHA1.Create())sha=hash.ComputeHash(bytes);
        var start=Encoding.ASCII.GetBytes("d4:infod6:lengthi"+bytes.Length+"e4:name"+name.Length+":"+name+"12:piece lengthi65536e6:pieces20:");
        var end=Encoding.ASCII.GetBytes("7:privatei1ee8:url-list"+url.Length+":"+url+"e");
        var t=Torrent.Parse(start.Concat(sha).Concat(end).ToArray());
        var e=new Entry{Title="qBittorrent license",Number="1"};
        var h=new Hit{Title=e.Title,Episode="未知",Source="QA",Group="qBittorrent",Spec="Web seed",Magnet=t.Magnet,Url=url,Torrent=url+".torrent"};
        var destination=Path.Combine(App.Destination(app.db,h),name);
        Console.WriteLine("QA output "+destination);
        Assert(!File.Exists(destination),"fresh destination");
        app.PresentForTest(e,h,t);
        Draw((FrameworkElement)app.win.Content,1460,900,"license-test");
        var results=app.UI<DataGrid>("Results");
        var row=(DataGridRow)results.ItemContainerGenerator.ContainerFromIndex(0);
        var download=Child<Button>(row);
        Assert(download!=null && (string)download.Content=="下载","download action in result row");
        download.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        WaitFor(()=>h.Sent || !h.Sending,20);
        Console.WriteLine(app.UI<TextBlock>("Status").Text);
        Assert(h.Sent && app.db.History.Count==1,"GUI to qBittorrent dispatch");
        WaitFor(()=>{try{return File.Exists(destination) && File.ReadAllBytes(destination).SequenceEqual(bytes);}catch(IOException){return false;}},65);
        Assert(File.Exists(destination) && File.ReadAllBytes(destination).SequenceEqual(bytes),"real client downloaded original license byte-for-byte");
    }
    static void Journey(){
        var args=Environment.GetCommandLineArgs();
        if(args.Contains("--deliver"))Delivery();
        if(!args.Contains("--journey"))return;
        System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var app=Isolated();
        var pane=(FrameworkElement)app.win.Content;
        Draw(pane,1490,910,"start");
        var grid=app.UI<DataGrid>("Results");
        foreach(bool book in new[]{false,true}){
            app.UI<TextBox>("TitleBox").Text=book?"刀剑神域 第7卷":"败犬女主太多了";
            Press(app,"Search");
            WaitFor(()=>!app.IsSearching,85);
            WaitFor(()=>!grid.Items.Cast<Hit>().Any(x=>x.Reading),25);
            Console.WriteLine(app.UI<TextBlock>("Status").Text);
            Console.WriteLine(app.UI<TextBlock>("Report").Text);
            Console.WriteLine(app.UI<TextBlock>("Notes").Text);
            Draw(pane,1490,910,book?"book":"anime");
            Draw(pane,1000,620,book?"bookSmall":"animeSmall");
            var list=(book?app.UI<DataGrid>("BookResults"):grid).Items.Cast<Hit>().ToList();
            foreach(var r in list.Take(5))Console.WriteLine(String.Join("   ",r.Group,r.Episode,r.MediaKind,r.Pixels,r.Encoding,r.Sound,r.Captions,r.Source,r.ActionLabel));
            if(book){
                Assert(list.Count>0 && list.All(x=>ValidSeventhVolume(x) && !x.CanDownload) && list.Any(x=>x.Title.Contains("マザーズ")),"Chinese typing resolves exact JP book and volume");
            }else{
                WaitFor(()=>app.UI<TextBox>("Total").Text=="12",10);
                Assert(app.Input().Total==12 && app.Input().SubjectId==464376,"live exact 12 episode season for typed name");
                Assert(list.Count>0 && list[0].Passed && list.Any(x=>x.CanDownload && x.Medium=="BDRip" && x.External && x.Audio.Contains("FLAC") && x.Resolution=="1080p") && list.Any(x=>x.Medium!=null && x.Medium.StartsWith("WEB")),"real comparison data and ranked results");
                var choice=list.First(x=>x.Torrent!=null && x.Group=="DBD-Raws" && x.Episode.Contains("01–12"));
                grid.SelectedItem=choice;Press(app,"Preview");
                WaitFor(()=>app.UI<DataGrid>("Parts").Items.Count>0,25);
                var parts=app.UI<DataGrid>("Parts").Items.Cast<Torrent.Part>().ToList();
                Assert(parts.Count>0 && parts.Any(x=>x.Kind=="字幕"),"preview real file list without downloading media");
                Assert(parts.Count==67 && choice.Captions=="简繁外挂 ASS","live file evidence in comparison row");
                var kind=app.UI<ComboBox>("PartsFilter");
                kind.SelectedIndex=1;Assert(app.UI<DataGrid>("Parts").Items.Count==12,"live main episodes only");
                kind.SelectedIndex=2;Assert(app.UI<DataGrid>("Parts").Items.Count==24,"live 24 ASS sidecars only");
                Draw(pane,1490,910,"parts");
                Draw(pane,1000,620,"partsSmall");
                Assert(app.UI<Grid>("PreviewBody").Visibility==Visibility.Visible,"preview remains open at compact size");
                Press(app,"Preview");
                Assert(app.UI<ScrollViewer>("ReleaseNotes").Visibility==Visibility.Visible && app.UI<TextBox>("Description").Visibility==Visibility.Collapsed,
                    "restore the short version overview from the file list and keep the raw release folded");
                app.UI<ComboBox>("Quality").SelectedIndex=1;
                Assert(grid.Items.Count>0 && grid.Items.Cast<Hit>().All(x=>x.Passed),"strict result filter");
                app.UI<ComboBox>("Quality").SelectedIndex=3;
                Assert(grid.Items.Count>0 && grid.Items.Cast<Hit>().All(x=>x.Medium.StartsWith("WEB") || x.Medium=="TV"),"WEB-only result filter");
                Press(app,"ClearQuery");
            }
        }
    }
}
