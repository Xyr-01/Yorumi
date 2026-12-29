using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading;
using System.Windows.Threading;

partial class Tests {
    static void ImageSizeTests(){
        const string url="https://lain.bgm.tv/r/400/pic/cover/l/af/3a/625799_ycox6.jpg";
        var calls=new List<string>();
        byte[] jpeg,data;
        using(var stream=new MemoryStream())
        using(var art=new System.Drawing.Bitmap(64,90)){
            art.Save(stream,System.Drawing.Imaging.ImageFormat.Jpeg);
            jpeg=stream.ToArray();
        }
        Assert(Posters.CoverUrl(new Subject.Images{common=" ",large=url})==url &&
            Posters.CoverUrl(new Subject.Images{common=url,grid=""},true)==url,"empty image fields fall through to a usable address");
        var image=Posters.ReadCover(url,350,CancellationToken.None,(address,ct)=>{
            calls.Add(address);
            if(calls.Count==1)throw new WebException("timeout",WebExceptionStatus.Timeout);
            return jpeg;
        },out data);
        Assert(image.IsFrozen && data==jpeg && calls.SequenceEqual(new[]{url,url.Replace("/400/","/800/")}),
            "a stalled 400px image switches size without changing its subject or edition");
        calls.Clear();
        image=Posters.ReadCover(url,350,CancellationToken.None,(address,ct)=>{
            calls.Add(address);return calls.Count==4?jpeg:new byte[100];
        },out data);
        Assert(data==jpeg && image.PixelHeight>image.PixelWidth && calls.Distinct().Count()==4 &&
            calls.Last()==Posters.Original(url),"invalid image responses are never cached and the original can recover a missing poster");
        calls.Clear();
        image=Posters.ReadCover(url.Replace("/400/","/100/"),85,CancellationToken.None,(address,ct)=>{
            calls.Add(address);return calls.Count==1?null:jpeg;
        },out data);
        Assert(image.PixelWidth==85 && calls.Count==2 && calls.Last()==url.Replace("/400/","/200/"),"the cover picker also recovers broken thumbnails");
        calls.Clear();
        image=Posters.ReadCover(url.Replace("lain.bgm.tv","lain.bgm.tv.invalid"),350,CancellationToken.None,
            (address,ct)=>{calls.Add(address);return jpeg;},out data);
        Assert(image==null && data==null && calls.Count==0,"no alternate host is contacted for invalid cover addresses");
        using(var stop=new CancellationTokenSource()){
            bool canceled=false;
            try{Posters.ReadCover(url,350,stop.Token,(address,ct)=>{calls.Add(address);stop.Cancel();return jpeg;},out data);}
            catch(OperationCanceledException){canceled=true;}
            Assert(canceled && calls.Count==1 && data==null,"cancellation discards a late response before trying another size");
        }
    }
    static void CheckWelcome(App app,string display){
        var body=app.UI<Grid>("ShelfBody");
        var bar=app.UI<Border>("ShelfBar");
        var help=app.UI<TextBlock>("ShelfHelp");
        var title=app.UI<TextBlock>("ShelfEmpty");
        Assert(new FrameworkElement[]{title,bar,help}.All(e=>e.ActualWidth>0 &&
            Math.Abs(e.TranslatePoint(new Point(e.ActualWidth/2,0),body).X-body.ActualWidth/2)<2),
            "shelf centers the title, hint and query across the full page at "+display);
        Assert(help.ActualHeight<26 && title.ActualHeight<40 && help.ActualWidth>=help.Text.Length*help.FontSize-2 &&
            app.UI<TextBox>("ShelfQuery").ActualWidth>=230 && app.UI<Button>("FindBook").ActualWidth>=80,
            "the whole hint fits a single line and the query is usable at "+display);
    }
    static void ExperienceTests(){
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        ImageSizeTests();
        EmbeddedCoverTests();
        var app=Isolated();
        app.db.OfflineCovers=app.db.OfflineHints=app.db.ReduceMotion=true;
        var root=(FrameworkElement)app.win.Content;
        var tabs=app.UI<TabControl>("Tabs");
        var scale=(ScaleTransform)app.UI<DockPanel>("Shell").LayoutTransform;
        var modes=app.UI<ComboBox>("ThemeMode");
        try{
            tabs.SelectedIndex=App.ShelfPage;
            modes.SelectedIndex=2;
            Draw(root,1000,620,"ux-start-small");
            CheckWelcome(app,"1000x620");
            scale.ScaleX=scale.ScaleY=1.15;
            Draw(root,1366,768,"ux-start-medium");
            CheckWelcome(app,"1366x768 at 115%");
            scale.ScaleX=scale.ScaleY=1.4;
            Draw(root,2032,1138,"ux-start-large");
            CheckWelcome(app,"2032x1138 at 140%");
            modes.SelectedIndex=1;scale.ScaleX=scale.ScaleY=1;
            Draw(root,1440,900,"ux-start-light");
            CheckWelcome(app,"1440x900 in light mode");
            var query=app.UI<TextBox>("ShelfQuery");
            var number=app.UI<TextBox>("ShelfNumber");
            var recover=app.UI<Button>("BookRecover");
            app.db.Disabled.AddRange(Source.All.Where(s=>s.Novel).Select(s=>s.Name));
            number.Text="7";Press(app,"BookSampleOne");
            var sample=query.Text;
            Assert(recover.Visibility==Visibility.Visible && sample.Length>0 && number.Text=="7" && !app.bookBusy,
                "a sample starts the selected volume and explains disabled sources");
            Press(app,"BookRecover");
            Draw(root,1000,620,"ux-providers");
            Assert(tabs.SelectedIndex==App.SettingsPage && app.UI<Border>("NovelSources").Visibility==Visibility.Visible &&
                app.UI<Border>("AnimeSources").Visibility==Visibility.Collapsed,"source recovery opens just the relevant group");
            Press(app,"BackFromSources");
            Assert(tabs.SelectedIndex==App.ShelfPage && query.Text==sample && number.Text=="7","source settings preserve the search and volume");
            Press(app,"ShelfLocal");
            tabs.SelectedIndex=App.SettingsPage;
            var setting=app.UI<TextBox>("SettingQuery");setting.Text="不存在的选项";
            Assert(app.UI<TextBlock>("NoSettings").Visibility==Visibility.Visible,"settings search has a distinct no-match state");
            Press(app,"ResetSettingsSearch");
            Assert(setting.Text=="" && app.UI<TextBlock>("NoSettings").Visibility==Visibility.Collapsed,"one click clears the settings filter");
            tabs.SelectedIndex=App.ShelfPage;
            modes.SelectedIndex=2;
            var folder=FixturePath("本地书架");
            app.Import(folder,Enumerable.Range(0,60).Select(i=>Video.Parse(Path.Combine(folder,"星河"+(char)(0x4e00+i)+"物语","03.epub"))).ToList(),0);
            tabs.SelectedIndex=App.ShelfPage;
            Draw(root,1150,750,"ux-shelf");
            var shelf=app.UI<ListBox>("Shelf");
            shelf.SelectedIndex=42;
            shelf.ScrollIntoView(shelf.SelectedItem);
            Draw(root,1150,750,"ux-scrolled");
            var selected=(Work)shelf.SelectedItem;
            var offset=PosterWall.Find(shelf).VerticalOffset;
            var volume=number.Text;
            app.db.Disabled.Remove(EpubIndex.Site);
            app.findLegacyBooks=(e,site)=>new Batch{Successful=1};
            app.findOpds=(e,ct)=>new Batch{Successful=1};
            var novel=App.BookInput("星河来信","7","");
            app.OpenShelfSearch(novel,false);
            Assert(recover.Content as string=="找书下载","opening a subscription does not report a failed lookup before searching");
            Press(app,"BookRecover");WaitFor(()=>!app.bookBusy,5);
            Draw(root,1000,620,"ux-no-editions");
            Assert(recover.Content as string=="修改书名","a successful but empty lookup offers to edit the title");
            app.findOpds=(e,ct)=>new Batch();
            Press(app,"FindBook");WaitFor(()=>!app.bookBusy,5);
            Assert(recover.Content as string=="重试","a failed lookup offers retry instead of an empty result");
            Press(app,"ShelfLocal");
            Draw(root,1150,750,"ux-return");
            Assert(query.Text=="" && number.Text==volume && selected==shelf.SelectedItem && offset>0 &&
                Math.Abs(PosterWall.Find(shelf).VerticalOffset-offset)<2,"back restores the selected local work, volume and scroll position");
        }finally{app.win.Close();}
    }
}
