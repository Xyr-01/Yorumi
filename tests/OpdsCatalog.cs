using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

partial class Tests {
    const string AtomHeader="<feed xmlns='http://www.w3.org/2005/Atom'>";
    const string PostOffice="<entry><id>urn:wenku8articleid:42</id><title>邮局来信</title><author><name>林云</name></author>"+
        "<updated>2026-01-02T12:00:00Z</updated><link rel='http://opds-spec.org/acquisition' type='application/epub+zip' href='https://opds.wol.moe/zh_CN/epub/42.epub'/></entry>";
    const string OfficeFeed=AtomHeader+PostOffice+"</feed>";
    static void OpdsCatalogTests(){
        var query=App.BookInput("邮局来信 2.5","1","");
        var result=OpdsCatalog.Lookup(query,CancellationToken.None,(url,ct)=>{
            Assert(url==OpdsCatalog.Search+Uri.EscapeDataString("邮局来信"),"OPDS metadata search omits the volume, starts no acquisition");
            return OfficeFeed;
        });
        var offer=result.Hits.Single();
        Assert(result.Successful==1 && offer.HasOpds && offer.BookFile.Volume=="2.5" && offer.BookFile.SourceDate=="2026-01-02" &&
            offer.BookCredit=="林云" && offer.ActionLabel=="下载本卷" && offer.BundleAction=="下载合集" &&
            !offer.Passed && !offer.CanDownload && !offer.Eligible,"a metadata result offers two explicit actions, never subscription or ownership evidence");
        var volume=offer.BookFile.SelectOpds(false,false);
        var bundle=offer.BookFile.SelectOpds(true,true);
        Assert(volume.OpdsScript=="zh_CN" && volume.Volume=="2.5" && bundle.OpdsScript=="zh_TW" && bundle.IsCollection &&
            offer.BookFile.Volume=="2.5" && EpubSave.Name(bundle)!=EpubSave.Name(volume),"script, scope and file names are bound to the click");
        foreach(var wrong in new[]{PostOffice.Replace("/42.epub","/41.epub"),PostOffice.Replace("wol.moe/","wol.moe.invalid/"),
            PostOffice.Replace("epub+zip","html"),PostOffice.Replace("articleid:42","articleid:0"),PostOffice.Replace("42.epub","42.epub?next")})
            Assert(OpdsCatalog.ParseFeed(AtomHeader+wrong+PostOffice+PostOffice+"</feed>").Length==1 &&
                OpdsCatalog.ParseFeed(AtomHeader+wrong+PostOffice.Replace("42","43")+"</feed>").Single().Id=="43","OPDS ignores unsafe, mismatched and duplicate entries");
        foreach(var wrong in new[]{"<!DOCTYPE feed>"+OfficeFeed,OfficeFeed.Replace("2005/Atom","1999"),OfficeFeed.Replace("</feed>","")}){
            bool refused=false;
            try{OpdsCatalog.ParseFeed(wrong);}catch(Exception){refused=true;}
            Assert(refused,"catalog XML must be complete Atom without a DTD");
        }
        string fallback="{\"pages\":{\"1\":[{\"aid\":42,\"title\":\"邮局来信\",\"author\":\"林云\",\"update\":\"2026-01-02\"},"+
            "{\"aid\":7,\"title\":\"邮局来信外传\",\"author\":\"林云\",\"blocked\":true,\"update\":\"2026-01-01\"},"+
            "{\"aid\":8,\"title\":\"邮局来信漫画\",\"author\":\"林云\"}]}}";
        foreach(bool failure in new[]{false,true}){
            var batch=OpdsCatalog.Lookup(query,CancellationToken.None,(url,ct)=>{
                if(url==OpdsCatalog.Snapshot)return fallback;
                if(failure)throw new IOException();
                return AtomHeader+"</feed>";
            });
            Assert(batch.Hits.Single().BookFile.OpdsId=="42" && batch.Notes.Single().Contains("备用"),"empty or offline catalog falls back without blocked or unlisted titles");
        }
        var names=OpdsCatalog.Lookup(query,CancellationToken.None,(url,ct)=>AtomHeader+PostOffice+
            PostOffice.Replace("42","49").Replace("林云","顾云")+PostOffice.Replace("42","61").Replace("邮局来信","邮局来信（外传）")+"</feed>");
        Assert(names.Hits.Count==3 && names.Hits.Select(h=>h.BookFile.Series).Distinct().Count()==3 &&
            names.Hits.Last().BookFile.Series=="邮局来信（外传）" && names.Hits.First().BookFile.Series.Contains("林云"),
            "same-name books and related series stay distinct");
        var keyword=OpdsCatalog.Lookup(App.BookInput("林云","1",""),CancellationToken.None,(url,ct)=>OfficeFeed);
        Assert(keyword.Hits.Single().BookFile.Series=="邮局来信" && !keyword.Hits.Single().BookFile.OpdsExact && offer.BookFile.OpdsExact,
            "an author search never replaces the saved series title or becomes an exact title match");
        var alias=OpdsCatalog.Lookup(App.BookInput("敗北女角太多了！","7",""),CancellationToken.None,
            (url,ct)=>OfficeFeed.Replace("邮局来信","败北女角太多了！(败犬女主太多了！)"));
        Assert(alias.Hits.Single().BookFile.Series==BookNumber.Normalize("敗北女角太多了！") && alias.Hits.Single().BookFile.Title.Contains("败犬女主"),"the local alias and the original OPDS title are both retained");
        var canceled=new CancellationTokenSource();int count=0;
        var aborted=OpdsCatalog.Lookup(query,canceled.Token,(url,ct)=>{count++;canceled.Cancel();throw new IOException();});
        Assert(count==1 && aborted.Hits.Count==0 && aborted.Notes.Count==0,"canceled catalog does not retry or publish stale errors");
        canceled.Dispose();
    }
    static IEnumerable<Button> OfferButtons(DependencyObject obj){
        var button=obj as Button;
        if(button!=null && button.DataContext is Hit)yield return button;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(obj);i++)
            foreach(var child in OfferButtons(VisualTreeHelper.GetChild(obj,i)))yield return child;
    }
    static void OpdsShelfTests(bool live){
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var app=Isolated();
        app.db.OfflineCovers=app.db.OfflineHints=app.db.ReduceMotion=true;
        app.db.Disabled.AddRange(Source.All.Where(s=>s.Novel && s.Name!=EpubIndex.Site).Select(s=>s.Name));
        var root=(FrameworkElement)app.win.Content;
        var tabs=app.UI<TabControl>("Tabs");var grid=app.UI<DataGrid>("BookResults");
        var language=app.UI<CheckBox>("OpdsTraditional");
        var progress=app.UI<Border>("EpubProgress");
        var query=app.UI<TextBox>("ShelfQuery");
        var number=app.UI<TextBox>("ShelfNumber");
        var status=app.UI<TextBlock>("Status");
        app.findLegacyBooks=(e,s)=>new Batch{Successful=1};
        int requests=0,downloads=0;
        app.findOpds=(e,token)=>{
            Interlocked.Increment(ref requests);
            return OpdsCatalog.Lookup(e,token,(url,ct)=>OfficeFeed);
        };
        try{
            app.UI<TextBox>("TitleBox").Text="";
            Press(app,"FromNovels");
            Assert(tabs.SelectedIndex==App.ShelfPage && requests==0 && downloads==0,"empty shortcut opens the shelf without a network request");
            Draw(root,1000,650,"opds-empty");
            tabs.SelectedIndex=App.SearchPage;
            app.UI<TextBox>("TitleBox").Text="邮局来信 第2卷";
            Draw(root,1000,650,"opds-search");
            Assert(app.UI<Button>("FromNovels").ActualWidth>80,"the resource search page exposes the novel download shortcut");
            Press(app,"FromNovels");
            WaitFor(()=>!app.bookBusy,5);
            Assert(tabs.SelectedIndex==App.ShelfPage && query.Text=="邮局来信" && number.Text=="2" && requests==1 && downloads==0,
                "novel shortcut performs one lookup with the entered volume, without starting a download");
            Draw(root,1000,650,"opds-shelf");
            var buttons=OfferButtons(grid).Where(b=>b.Visibility==Visibility.Visible).ToList();
            var single=buttons.Single(b=>b.Content.ToString()=="下载本卷");
            var bundle=buttons.Single(b=>b.Content.ToString()=="下载合集");
            Assert(requests==1 && downloads==0 && app.files.Count==0 && grid.Items.Count==1 &&
                language.Visibility==Visibility.Visible && app.UI<CheckBox>("BookBundles").IsChecked!=true &&
                single.ActualWidth>=56 && bundle.ActualWidth>=54 && !app.UI<Expander>("BookOptions").IsExpanded,
                "both download buttons fit in the compact shelf before opening extra sources");
            Draw(root,1490,910,"opds-shelf-wide");
            var chosen=new List<EpubFile>();
            Directory.CreateDirectory(app.db.DownloadPath);
            app.chooseBookPath=file=>{chosen.Add(file);return Path.Combine(app.db.DownloadPath,EpubSave.Name(file));};
            app.downloadBook=(file,dest,ct,report,message)=>{
                if(Interlocked.Increment(ref downloads)==1){
                    message("书库正在打包，完成后自动下载。");
                    ct.WaitHandle.WaitOne(10000);ct.ThrowIfCancellationRequested();
                    throw new Exception("cancellation timed out");
                }
                byte[] bytes=OpdsSample(file.OpdsScript,file.IsCollection?"plates":"");
                OpdsTransfer.Transfer(file,dest,ct,report,message,(url,offset,etag,cancel)=>
                    url.StartsWith("https://opds.wol.moe/")?
                    new OpdsTransfer.Reply{Code=302,Location="https://opds-epub.wol.moe/42_"+file.OpdsScript+"_abc123.epub"}:
                    new OpdsTransfer.Reply{Code=200,Mime="application/epub+zip",Size=bytes.Length,Body=new MemoryStream(bytes)},
                    (ms,cancel)=>{},new SourceCooldown());
            };
            single.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitFor(()=>app.UI<TextBlock>("EpubStatus").Text.Contains("打包"),4);
            Draw(root,1000,650,"opds-preparing");
            Assert(progress.Visibility==Visibility.Visible && !language.IsEnabled && app.UI<TextBlock>("EpubStatus").Text.Contains("打包"),"packaging status and cancellation are visible on the bookshelf");
            Press(app,"ShelfLocal");
            Assert(progress.Visibility==Visibility.Visible,"returning to the empty shelf keeps cancellation available");
            Press(app,"CancelEpub");WaitFor(()=>progress.Visibility==Visibility.Collapsed,5);
            Assert(status.Text.Contains("已取消") && app.files.Count==0 && app.db.History.Count==0,"cancel from an empty shelf never writes a record");
            app.OpenShelfSearch(App.BookInput("邮局来信","2",""),true);
            WaitFor(()=>!app.bookBusy,5);Draw(root,1000,650,"opds-retry");
            single=OfferButtons(grid).Single(b=>b.Content.ToString()=="下载本卷");
            single.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitFor(()=>progress.Visibility==Visibility.Collapsed,5);
            Assert(chosen.Last().Volume=="2" && app.files.Count==1 && app.files[0].Volume=="2" &&
                EpubSave.Validate(app.files[0].FileName)=="2" && app.db.History.Count==1,
                "clicking a volume validates, exports and indexes only the requested volume");
            Assert(app.UI<Button>("FindBook").Visibility==Visibility.Visible && app.UI<Button>("FindEdition").Visibility==Visibility.Collapsed,
                "online view keeps a single primary lookup action");
            Press(app,"FindBook");WaitFor(()=>!app.bookBusy,5);
            language.IsChecked=true;Draw(root,1000,650,"opds-traditional");
            bundle=OfferButtons(grid).Single(b=>b.Content.ToString()=="下载合集");
            bundle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));WaitFor(()=>progress.Visibility==Visibility.Collapsed,5);
            Assert(chosen.Last().IsCollection && chosen.Last().OpdsScript=="zh_TW" && app.files.Count==2 &&
                app.files.Single(f=>f.Extra=="合集").VolumeHints=="1,2,2.5" && app.db.History.Count==2 && !Directory.EnumerateFiles(app.db.DownloadPath,"*.part").Any(),
                "the independent traditional collection action does not overwrite a single volume");
            Assert(chosen.Last().MissingImages>0 && status.Text.Contains("外链插图"),"collections disclose offline image limitations after saving");
            Draw(root,1000,650,"opds-indexed");
            int skipped;
            var rescanned=Video.Scan(app.db.DownloadPath,out skipped);
            Assert(skipped==0 && rescanned.Count==2 && rescanned.All(v=>v.Series=="邮局来信") &&
                rescanned.Single(v=>v.Extra=="合集").VolumeHints=="1,2,2.5",
                "rescan keeps a traditional collection and a simplified volume together");
            language.IsChecked=false;
            number.Text="2.5";Press(app,"FindBook");WaitFor(()=>!app.bookBusy,5);
            Draw(root,1000,650,"opds-decimal");
            var transfer=app.downloadBook;
            using(var hold=new ManualResetEventSlim()){
                app.downloadBook=(file,dest,ct,report,message)=>{
                    if(!hold.Wait(6000,ct))throw new TimeoutException();
                    transfer(file,dest,ct,report,message);
                };
                OfferButtons(grid).Single(b=>b.Content.ToString()=="下载本卷").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                number.Text="1";Press(app,"FindBook");WaitFor(()=>!app.bookBusy,5);
                hold.Set();WaitFor(()=>progress.Visibility==Visibility.Collapsed,5);
                Assert(app.files.Any(f=>f.Volume=="2.5") && number.Text=="1" && grid.Items.Cast<Hit>().Single().BookFile.Volume=="1",
                    "a completed download updates the shelf without stealing a newer volume or its results");
            }
            app.downloadBook=transfer;
            var old=app.findOpds;bool staleCanceled=false;
            app.findOpds=(e,token)=>{
                token.WaitHandle.WaitOne(4000);
                staleCanceled=token.IsCancellationRequested;
                return old(e,CancellationToken.None);
            };
            Press(app,"FindBook");number.Text="3";
            WaitFor(()=>staleCanceled,5);
            Assert(staleCanceled && grid.Items.Count==0 && !app.bookBusy,"changing volumes aborts the old catalog and clears its offers");
            app.db.Disabled.Add(EpubIndex.Site);
            int before=requests;Press(app,"FindBook");
            Assert(!app.bookBusy && requests==before && grid.Items.Count==0,"disabled EPUB setting prevents all catalog requests");
            if(live){
                language.IsChecked=false;
                app.db.Disabled.Remove(EpubIndex.Site);
                var aliasRoot=Directory.CreateDirectory(Path.Combine(app.db.DownloadPath,"败犬女主太多了")).FullName;
                string aliasPath=Path.Combine(aliasRoot,"败犬女主太多了 第1卷.epub");
                app.Import(aliasRoot,new List<Video>{Video.Parse(aliasPath)},0);
                app.findOpds=OpdsCatalog.Lookup;
                app.OpenShelfSearch(App.BookInput("敗北女角太多了！","7",""),true);
                WaitFor(()=>!app.bookBusy,30);
                Console.WriteLine("OPDS metadata · "+app.UI<TextBlock>("BookSiteNotes").Text+" / "+app.UI<TextBlock>("ShelfTitle").Text);
                foreach(var row in grid.Items.Cast<Hit>().Where(h=>h.HasOpds))Console.WriteLine(row.BookFile.OpdsId+" / "+row.BookFile.Series+" / "+row.BookFile.Volume);
                Assert(grid.Items.Cast<Hit>().Any(h=>h.HasOpds && h.BookFile.OpdsId=="3057" && h.BookFile.Volume=="7" && h.BookFile.Series=="败犬女主太多了") &&
                    downloads==4,"live OPDS catalog returns a verified acquisition link without downloading any book");
                Draw(root,1250,780,"opds-public-catalog");
                Assert(OpdsCatalog.BackupCatalog(CancellationToken.None).Any(b=>b.Id=="3057" && b.Title.Contains("女")),
                    "live backup catalog includes the same public identifier without acquiring a book");
            }
        }finally{app.win.Close();}
    }
}
