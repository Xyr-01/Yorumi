using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

public partial class BookSlot {
    public string Number,Label;
    public BookVolume Remote;
    public List<Video> Files=new List<Video>();
    public bool Unnumbered{get{return Remote!=null && String.IsNullOrEmpty(Remote.Number);}}
    public string Chip{get{return Label??(Unnumbered && Files.Count==0 && !Following?"首卷待核":"第 "+Number+" 卷");}}
    public bool FromCollection {get{return Number!=null && Files.Count>0 && Files.All(f=>f.Volume!=Number);}}
    public Visibility Owned{get{return Files.Count>0 || Following || Gap?Visibility.Visible:Visibility.Collapsed;}}
    public string Dot{get{return FromCollection?"#D79A33":Files.Count>0?"#39BD9F":Following?"#7C93E8":"#D79A33";}}
    public string Tip{get{return Video.Join("  ·  ",Chip,Following?"已订阅":"",Gap?"未见本地单卷":"",
        Unnumbered?"同名单行本没有标注卷号，可打开书目核对是否为第 1 卷":"",
        Files.Count==0?(Remote!=null && !Unnumbered?"在线书目":""):FromCollection?"合集目录有此卷，未核实正文完整性":String.Join(" / ",Files.Select(x=>x.Version).Distinct()));}}
    public static List<BookSlot> Build(Work work,BookCatalog series,IEnumerable<Entry> follows=null){
        var indexed=new Dictionary<string,BookSlot>();
        var special=new List<BookSlot>();
        foreach(var file in work.Rows.OrderBy(v=>v.Version=="EPUB"?0:1)){
            if(String.IsNullOrEmpty(file.Volume)){
                string tag=!String.IsNullOrWhiteSpace(file.CustomName)?file.CustomName:file.Extra??(string.IsNullOrEmpty(file.Version)?"单册":file.Version);
                int index=special.Count(v=>v.Label.StartsWith(tag))+1;
                var part=new BookSlot{Label=tag+(index>1?" "+index:"")};part.Files.Add(file);special.Add(part);
            }else{
                if(!indexed.ContainsKey(file.Volume))indexed[file.Volume]=new BookSlot{Number=file.Volume};
                if(!String.IsNullOrWhiteSpace(file.CustomName))indexed[file.Volume].Label=file.DisplaySlot;
                indexed[file.Volume].Files.Add(file);
            }
        }
        foreach(var file in work.Rows.Where(f=>!String.IsNullOrEmpty(f.VolumeHints))){
            foreach(string number in file.VolumeHints.Split(',').Distinct().Where(s=>Regex.IsMatch(s,@"^[1-9]\d{0,3}(?:\.\d{1,2})?$"))){
                if(!indexed.ContainsKey(number))indexed[number]=new BookSlot{Number=number};
                indexed[number].Files.Add(file);
            }
        }
        if(series!=null){
            var candidate=series.PossibleFirst();
            foreach(var edition in series.Volumes){
                var number=edition==candidate?"1":edition.Number;
                if(String.IsNullOrEmpty(number))continue;
                if(!indexed.ContainsKey(number))indexed[number]=new BookSlot{Number=number};
                indexed[number].Remote=edition;
            }
        }
        CompleteSlots(work,indexed,follows);
        return indexed.Values.OrderBy(x=>decimal.Parse(x.Number,CultureInfo.InvariantCulture)).Concat(special).ToList();
    }
}
partial class App {
    ListBox Shelf{get{return UI<ListBox>("Shelf");}}
    ListBox Volumes{get{return UI<ListBox>("Volumes");}}
    Work ShelfBook{get{return Shelf.SelectedItem as Work;}}
    BookSlot ShelfVolume{get{return Volumes.SelectedItem as BookSlot;}}
    string BookDir{get{return Path.Combine(Path.GetDirectoryName(path),"Books");}}
    int bookRequest;
    bool changingBook,gettingBooks;
    internal bool bookBusy;
    BookCatalog bookData;
    Entry requestedBook;
    List<Work> bookRows=new List<Work>();
    readonly HashSet<Work> bookArtTried=new HashSet<Work>();
    void SizeBookSources(){
        // The expander shares only the results pane. Keep the chosen volume and
        // actions stationary even if the sources return many lines of text.
        var space=UI<DockPanel>("BookLower").ActualHeight;
        if(space<=0)return;
        const double headerAndInsets=62,resultsHeight=158,minimumNotes=118;
        double remaining=Math.Floor(space)-headerAndInsets;
        bool compact=remaining<resultsHeight+minimumNotes;
        var view=UI<ScrollViewer>("BookSourceScroll");
        view.Height=compact?Math.Max(1,remaining):Double.NaN;
        view.MaxHeight=compact?Double.PositiveInfinity:Math.Min(168,remaining-resultsHeight);
    }
    void SetupShelf(){
        SetupShelfHints();SetupBookFilters();
        var inspector=UI<Border>("BookInspector");
        inspector.SizeChanged+=delegate{
            bool compact=inspector.ActualHeight<560;
            var art=UI<Border>("BookHero");
            art.Width=compact?76:93;art.Height=compact?108:132;
        };
        var area=UI<Grid>("BookActionsArea");
        area.SizeChanged+=delegate{
            // EpisodeChip is 38 high plus an 8-unit gutter. Reserve whole rows
            // but leave unused space to the results when the series is short.
            int rows=Math.Max(1,Math.Min(5,(int)Math.Floor((area.ActualHeight-55)*.36/46)));
            Volumes.MaxHeight=rows*46+2;
        };
        UI<DockPanel>("BookLower").SizeChanged+=delegate{SizeBookSources();};
        // Let the animated drawer cover the list gradually, then remove the
        // fully clipped controls from keyboard navigation until it reopens.
        var offers=UI<DockPanel>("ShelfOffers");
        offers.SizeChanged+=delegate{offers.Visibility=offers.ActualHeight<4?Visibility.Hidden:Visibility.Visible;};
        var tabs=UI<TabControl>("Tabs");
        tabs.SelectionChanged+=delegate(object sender,SelectionChangedEventArgs e){
            if(e.OriginalSource!=tabs)return;
            CloseShelfHints();
            if(tabs.SelectedIndex==ShelfPage && bookSubscriptions!=SubscriptionKeys())ResetShelf();
            else if(tabs.SelectedIndex==ShelfPage && !HasBookFilters && Shelf.Items.Count==0 && bookRows.Count>0 && String.IsNullOrWhiteSpace(Box("ShelfQuery").Text))RestoreShelf();
            if(tabs.SelectedIndex==SearchPage && Book)UI<RadioButton>("Anime").IsChecked=true;
        };
        Shelf.SizeChanged+=delegate{ResizeWall(Shelf,167);};
        Shelf.SelectionChanged+=delegate{if(!changingBook && ShelfBook!=null)ChooseShelf(ShelfBook,null,null,false);};
        Volumes.SelectionChanged+=delegate{
            if(changingBook || ShelfVolume==null)return;
            ClearBooks();
            changingBook=true;
            if(!String.IsNullOrEmpty(ShelfVolume.Number))Box("ShelfNumber").Text=ShelfVolume.Number;
            changingBook=false;
            UpdateBookActions();
        };
        Click("CancelEpub",()=>{if(bookDownload!=null)bookDownload.Cancel();});
        win.Closing+=delegate{if(bookDownload!=null)bookDownload.Cancel();};
        Box("ShelfNumber").TextChanged+=delegate{
            if(changingBook)return;
            RemoveInlineVolume();
            ClearBooks();
            string number=null;
            try{number=Entry.Num(Box("ShelfNumber").Text,true);}catch(Exception){}
            changingBook=true;
            Volumes.SelectedItem=number==null?null:Volumes.Items.Cast<BookSlot>().FirstOrDefault(x=>x.Number==number);
            changingBook=false;
            UpdateBookActions();
            if(ShelfVolume!=null)Volumes.ScrollIntoView(ShelfVolume);
        };
        Click("OpenBook",PlayBook);
        Click("FindBook",()=>LookupShelf());
        Click("FindEdition",()=>SearchSelectedBook(false));
        Click("TrackBook",()=>SearchSelectedBook(true));
        Click("ShelfCover",()=>{if(ShelfBook!=null)SelectSubject(ShelfBook);});
        Click("BookDetails",()=>{
            var part=ShelfVolume;
            if(part!=null && part.Remote!=null)Open(part.Remote.Url);
            else if(bookData!=null)Open("https://bgm.tv/subject/"+bookData.Id);
        });
        Click("ShelfReset",()=>{BackToShelf();Box("ShelfQuery").Focus();});
        Click("ShelfLocal",BackToShelf);
        Click("ShelfAdd",Scan);
        Box("ShelfQuery").TextChanged+=delegate{
            Text("ShelfPlaceholder").Visibility=String.IsNullOrWhiteSpace(Box("ShelfQuery").Text)?Visibility.Visible:Visibility.Collapsed;
            if(changingBook || !Box("ShelfQuery").IsKeyboardFocused)return;
            SyncInlineVolume();
            ShowLocalBooks();
            SuggestShelf();
        };
        foreach(string field in new[]{"ShelfNumber","Catalog"}){
            Box(field).PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.Key==Key.Enter){e.Handled=true;Btn("FindBook").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
            };
        }
        Click("ForumLookup",()=>BookClue("lightnovel.us"));
        Click("PostLookup",()=>BookClue("bilibili.com"));
        UI<CheckBox>("BookBundles").Click+=delegate{ShowBookRows();};
        var hits=Grid("BookResults");
        hits.AddHandler(Button.ClickEvent,new RoutedEventHandler((sender,args)=>{
            var button=args.OriginalSource as Button;var hit=button==null?null:button.DataContext as Hit;
            if(hit==null)return;args.Handled=true;
            try{if(hit.HasBookShare)OpenBookShare(hit);else if(hit.HasBookFile)SaveBook(hit);else Open(hit.Url);}catch(Exception ex){Status(ex.Message);}
        }));
        var clock=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(450)};
        clock.Tick+=delegate{LoadBookArt();};
        win.Loaded+=delegate{clock.Start();};win.Closed+=delegate{clock.Stop();bookRequest++;};
        ResetShelf();
    }
    void OpenBookShare(Hit hit){
        if(!hit.HasBookShare || !Regex.IsMatch(hit.Url??"",@"\Ahttps://wenku8\.lanzov\.com/b[a-zA-Z0-9]{8,9}\z"))
            throw new InvalidDataException("分享地址无效，请重新查询。");
        Clipboard.SetText(hit.PublicShareCode);
        Open(hit.Url);
        Status("已复制公开提取码，请在蓝奏云粘贴并核对卷号。");
    }
    internal void ResetShelf(){
        bookArtTried.Clear();
        GatherSeries();
        RestoreShelf();
    }
    void BackToShelf(){
        ChangeSection("ShelfBody",-1);
        RestoreShelf();
    }
    void RestoreShelf(){
        CloseShelfHints();changingBook=true;
        Box("ShelfQuery").Clear();Box("ShelfNumber").Text="1";Box("Catalog").Clear();
        var rows=FilterBooks(bookRows);
        Shelf.ItemsSource=rows;Shelf.SelectedIndex=rows.Count>0?0:-1;
        ShelfViewState(rows.Count,false);
        changingBook=false;
        if(ShelfBook!=null){ChooseShelf(ShelfBook,null,null,false);Shelf.ScrollIntoView(ShelfBook);}
        else{UI<Border>("BookInspector").Visibility=Visibility.Collapsed;ClearBooks();}

    }
    List<Hit> editions;
    void BookClue(string host){
        if(ShelfBook==null)return;
        string volume=Entry.Num(Box("ShelfNumber").Text,true);
        var term="site:"+host+" "+ShelfBook.Title+" 第"+volume+"卷";
        Open("https://www.bing.com/search?q="+Uri.EscapeDataString(term));
    }
    void ShowBookRows(){
        if(editions==null)return;
        var grid=Grid("BookResults");
        var selected=grid.SelectedItem as Hit;
        var rows=editions.Where(h=>!h.HasBookShare && (!h.HasBookFile || !h.BookFile.IsCollection) || UI<CheckBox>("BookBundles").IsChecked==true).ToList();
        grid.ItemsSource=rows;
        grid.Visibility=rows.Count==0?Visibility.Collapsed:Visibility.Visible;
        if(selected!=null && rows.Contains(selected))grid.SelectedItem=selected;
        Text("BookSignalHint").Visibility=rows.Count==0?Visibility.Visible:Visibility.Collapsed;
    }
    void ClearBooks(){
        UI<Expander>("BookOptions").IsExpanded=false;
        editions=null;UI<CheckBox>("BookBundles").IsChecked=false;UI<CheckBox>("BookBundles").Visibility=Visibility.Collapsed;
        UI<DockPanel>("BookAccess").Visibility=Grid("BookResults").Visibility=Visibility.Collapsed;
        bookRequest++;bookBusy=false;
        Grid("BookResults").ItemsSource=null;Text("BookSignals").Text="";Text("BookSignals").ToolTip=null;
        Text("BookSiteNotes").Text="";
        Text("BookSignalHint").Text="输入卷号，查看可用版本";
        Text("BookSignalHint").Visibility=Visibility.Visible;
        requestedBook=null;
    }
    void ShowLocalBooks(){
        string key=Entry.Norm(QueryWord(Box("ShelfQuery").Text,true));
        var list=bookRows.Where(w=>Entry.Norm(w.Title).Contains(key) ||
            w.Rows.Any(v=>v.CustomName!=null && Entry.Norm(v.CustomName).Contains(key)) ||
            (BookRef.Find(w.Title)!=null && BookRef.Find(w.Title).Names.Any(n=>Entry.Norm(n).Contains(key)))).ToList();
        list=FilterBooks(key==""?bookRows:list);
        var previous=ShelfBook;
        changingBook=true;Shelf.ItemsSource=list;
        if(previous!=null && list.Contains(previous))Shelf.SelectedItem=previous;else Shelf.SelectedIndex=list.Count>0?0:-1;
        changingBook=false;
        ShelfViewState(list.Count,key!="");
        if(list.Count>0)ChooseShelf(ShelfBook,key!="" || previous==ShelfBook?Box("ShelfNumber").Text:null,null,false);
        else{UI<Border>("BookInspector").Visibility=Visibility.Collapsed;ClearBooks();}
    }
    void ChooseShelf(Work work,string number,BookCatalog series,bool online,bool refreshing=false){
        if(!refreshing){ClearBooks();}
        UI<Border>("BookInspector").Visibility=Visibility.Visible;
        Text("ShelfTitle").Text=work.Title;Text("ShelfTitle").ToolTip=work.Title;
        Btn("EditBook").Visibility=Btn("RemoveBook").Visibility=work.Rows.Count>0 || TrackedVolumes(work).Any()?Visibility.Visible:Visibility.Collapsed;
        bookData=series??BookCatalog.Cached(BookDir,work.Title);
        Text("ShelfNative").Text=bookData==null?"":bookData.Native;
        Text("ShelfNative").ToolTip=Text("ShelfNative").Text;
        Text("ShelfNative").Visibility=String.IsNullOrWhiteSpace(Text("ShelfNative").Text)?Visibility.Collapsed:Visibility.Visible;
        var chips=BookSlot.Build(work,bookData,TrackedVolumes(work));
        changingBook=true;
        Volumes.ItemsSource=chips;
        var recent=db.ForgetPlay?null:work.Rows.Where(x=>x.LastOpen>0).OrderByDescending(x=>x.LastOpen).FirstOrDefault();
        Volumes.SelectedItem=number!=null?chips.FirstOrDefault(v=>v.Number==number):
            chips.FirstOrDefault(v=>recent!=null && v.Files.Contains(recent))??chips.FirstOrDefault(v=>v.Files.Count>0 && !v.FromCollection)??
            chips.FirstOrDefault(v=>v.Following)??chips.FirstOrDefault(v=>v.Files.Count>0)??chips.FirstOrDefault();
        if(number!=null)Box("ShelfNumber").Text=number;
        else if(ShelfVolume!=null && ShelfVolume.Number!=null)Box("ShelfNumber").Text=ShelfVolume.Number;
        else Box("ShelfNumber").Text="1";
        if(!online)Box("Catalog").Clear();
        changingBook=false;
        int gap=chips.Count(x=>x.Gap),following=chips.Count(x=>x.Following);
        Text("BookOwned").Text=Video.Join("  ·  ",work.Rows.Count>0?"本地 "+work.CountText:"",gap>0?"待补 "+gap+" 卷":"",
            following>0?"订阅 "+following+" 卷":"",bookData!=null && bookData.Volumes.Count>0?"书目 "+bookData.Volumes.Count+" 卷":"");
        Text("BookOwned").ToolTip=gap>0?"未见本地单卷  "+String.Join("、",chips.Where(x=>x.Gap).Select(x=>x.Number))+"  ·  仅检查已有整数卷之间的空缺":Text("BookOwned").Text;
        UpdateBookActions();
        if(ShelfVolume!=null)Volumes.ScrollIntoView(ShelfVolume);
    }
    void UpdateBookActions(){
        var part=ShelfVolume;
        var formats=UI<ComboBox>("BookFormat");
        formats.ItemsSource=part==null?null:part.Files.Select(x=>Video.Join(" · ",x.Version+(x.Extra=="合集"?" 合集":""),
            part.Files.Count(f=>f.Version==x.Version)>1?x.Leaf:x.CustomName)).ToArray();
        formats.SelectedIndex=part!=null && part.Files.Count>0?0:-1;
        formats.Visibility=part!=null && part.Files.Count>1?Visibility.Visible:Visibility.Collapsed;
        Btn("OpenBook").Visibility=part==null || part.Files.Count==0?Visibility.Collapsed:Visibility.Visible;
        Btn("OpenBook").Content=part!=null && part.FromCollection?"打开合集":"打开"+(part!=null && part.Files.Count==1?" "+part.Files[0].Version:"");
        Btn("OpenBook").ToolTip=part!=null && part.FromCollection?"该卷列在目录中，将打开整本 EPUB，正文完整性未核实。":null;
        Btn("BookDetails").Visibility=bookData==null?Visibility.Collapsed:Visibility.Visible;
        Btn("BookDetails").Content=part!=null && part.Unnumbered?"核对首卷":part!=null && part.Remote!=null?"单行本资料":"书目";
        Btn("BookDetails").ToolTip=part!=null && part.Unnumbered?part.Tip:null;
        if(part!=null && !db.ForgetPlay && part.Files.Any(x=>x.LastOpen>0))
            formats.SelectedIndex=part.Files.IndexOf(part.Files.OrderByDescending(x=>x.LastOpen).First());
        string number=null;
        try{number=Entry.Num(Box("ShelfNumber").Text,true);}catch(Exception){}
        Btn("TrackBook").IsEnabled=Btn("FindEdition").IsEnabled=number!=null;
        bool subscribed=part!=null && part.Following && number==part.Number;
        Btn("TrackBook").Content=subscribed?"已订阅 ↗":"＋ 订阅本卷";
        Btn("TrackBook").ToolTip=subscribed?"在追更清单查看本卷":"仅订阅当前卷号";
        Btn("FindEdition").Content=number!=null?"找第 "+number+" 卷":"请填卷号";
        if(!bookBusy && requestedBook==null)
            Text("BookSignalHint").Text=number==null?"输入卷号，查看可用版本":"点击「找第 "+number+" 卷」查看可用版本";
    }
    void PlayBook(){
        var part=ShelfVolume;if(part==null || part.Files.Count==0)return;
        var v=part.Files[Math.Max(0,UI<ComboBox>("BookFormat").SelectedIndex)];
        using(var p=Process.Start(Player.Command(v,null))){
            if(!db.ForgetPlay){v.LastOpen=DateTime.UtcNow.Ticks;Save();}
            Status("已请求打开「"+v.Series+"」");
        }
    }
    void SearchSelectedBook(bool track){
        if(ShelfBook==null)return;
        var e=new Entry{Title=ShelfBook.Title,Number=Entry.Num(Box("ShelfNumber").Text,true),Novel=true,Catalog=Bili.Clean(Box("Catalog").Text)};
        if(!track){OpenShelfSearch(e,true,ShelfBook,null);return;}
        var existing=TrackedVolumes(ShelfBook).FirstOrDefault(volume=>volume.Number==e.Number);
        if(existing!=null){SelectSubscription(existing);return;}
        e.Owned=Video.Summary(files,e);
        if(requestedBook!=null && requestedBook.Number==e.Number && !String.IsNullOrEmpty(requestedBook.Catalog))e.Catalog=requestedBook.Catalog;
        var item=db.Put(e);Save();SelectSubscription(item);
        Status("已订阅「"+item.Names[0]+"」"+item.Label);
    }
    internal static Entry BookInput(string text,string no,string catalog){
        string title;
        no=BookNumber.Split(text,true,out title)??no;
        if(Entry.Norm(title)=="")throw new Exception("请输入书名。");
        return new Entry{Novel=true,Title=title,Number=Entry.Num(no,true),Catalog=Bili.Clean(catalog)};
    }
    void LookupShelf(){
        string text=Box("ShelfQuery").Text;
        if(String.IsNullOrWhiteSpace(text) && ShelfBook!=null)text=ShelfBook.Title;
        var e=BookInput(text,Box("ShelfNumber").Text,Box("Catalog").Text);
        OpenShelfSearch(e,true,null,null);
    }
    async Task<BookCatalog> LoadCatalog(Work work,Subject chosen,bool art,List<string> states){
        var series=bookData;
        if(series==null || chosen!=null || File.GetLastWriteTimeUtc(BookCatalog.FileFor(BookDir,work.Title))<DateTime.UtcNow.AddDays(-2)){
            try{
                var result=await Task.Run(()=>BookCatalog.Fetch(work.Title,Source.Get,chosen));
                if(closing)return null;
                result.Save(BookDir,work.Title);series=result;
            }catch(Exception ex){states.Add("Bangumi · "+ex.Message);}
        }
        if(series!=null && work.Cover==null && !closing){
            try{work.Cover=await Task.Run(()=>series.Art(CoverDirectory,work,art && !db.OfflineCovers));}catch(Exception){}
        }
        return series;
    }
    async Task<Batch> CatalogBatch(Entry e,Work work,Task<BookCatalog> task,int request){
        var series=await task;var batch=new Batch();
        if(request!=bookRequest || closing)return batch;
        if(series!=null){
            bookArtTried.Remove(work);
            ChooseShelf(work,e.Number,series,true,true);
            var edition=series.FindVolume(e);
            if(edition!=null)batch.Hits.Add(edition);
            batch.Notes.Add("Bangumi · "+(edition==null?"本卷无条目":"卷号匹配"));
        }
        return batch;
    }
    async Task<Entry> JapaneseTitle(Entry entry,Task<BookCatalog> catalog,int request){
        var series=await catalog;
        if(request!=bookRequest || closing)return entry;
        if(series!=null && !String.IsNullOrWhiteSpace(series.Native))return new Entry{Title=series.Native,Novel=true,Number=entry.Number};
        if(db.OfflineHints || db.Disabled.Contains("Bangumi 书目"))return entry;
        return await Task.Run(()=>Subject.ForJapaneseBooks(entry));
    }
    internal async void OpenShelfSearch(Entry e,bool lookup,Work existing=null,Subject chosen=null){
        CloseShelfHints();
        if(existing==null)ChangeSection("ShelfBody",1);
        Tab=ShelfPage;ClearBooks();
        changingBook=true;
        Box("ShelfQuery").Text=e.Names[0];Box("ShelfNumber").Text=e.Number;Box("Catalog").Text=e.Catalog??"";
        var local=existing??bookRows.FirstOrDefault(w=>e.Names.Any(n=>BookRef.Equal(n,w.Title)));
        if(local==null)local=new Work{Title=e.Names[0],Novel=true,Rows=new List<Video>(),CountText="在线书目"};
        if(!Shelf.Items.Contains(local))Shelf.ItemsSource=new[]{local};
        Shelf.SelectedItem=local;changingBook=false;Shelf.ScrollIntoView(local);
        Text("ShelfCount").Text=Shelf.Items.Count+" 部";
        Btn("ShelfLocal").Visibility=Visibility.Visible;Text("ShelfEmpty").Visibility=Visibility.Collapsed;
        Btn("ShelfFacets").Visibility=Btn("ResetShelfFilters").Visibility=Visibility.Collapsed;
        ChooseShelf(local,e.Number,null,true);
        int request=bookRequest;requestedBook=e;bookBusy=true;
        Text("BookSignalHint").Text="正在查找书目…";
        try{
            var sites=Enabled().Where(x=>x.Novel && x.Name!="Bangumi 书目").ToArray();
            bool useCatalog=!db.Disabled.Contains("Bangumi 书目");
            var list=new List<Hit>();var states=new List<string>();
            if(!useCatalog && sites.Length==0){
                Text("BookSignalHint").Text="已关闭全部小说来源，可在设置中开启。";
                return;
            }
            var catalog=useCatalog?LoadCatalog(local,chosen,!db.OfflineCovers,states):Task.FromResult<BookCatalog>(null);
            var japan=lookup && sites.Any(x=>x.Japanese)?JapaneseTitle(e,catalog,request):Task.FromResult(e);
            // File/catalog searches proceed even when Bangumi or a store is slow.
            var pending=new List<Task<Batch>>();
            Task<Batch> index=null,singles=null;
            string problem=lookup?null:"点「查本卷」查找 EPUB";
            if(useCatalog)pending.Add(CatalogBatch(e,local,catalog,request));
            if(lookup){
                var source=sites.FirstOrDefault(src=>src.Name==EpubIndex.Site);
                if(source==null)problem="单卷 EPUB 来源已关闭";
                else{
                    index=Task.Run(()=>Source.Run(e,new[]{source},Source.Get));
                    pending.Add(index);
                }
            }
            if(lookup)pending.AddRange(sites.Where(src=>src.Name!=EpubIndex.Site).Select(async src=>{
                var target=src.Japanese?await japan:e;
                if(request!=bookRequest || closing)return new Batch();
                return await Task.Run(()=>{
                    Func<string,string> read=Source.Get;
                    if(src.Name=="哔哩轻小说")read=ReadBookPage;
                    var batch=Source.Run(target,new[]{src},read);
                    if(src.Name=="哔哩轻小说" && batch.Successful==0){
                        var page=Bili.SavedPage(target);
                        if(page!=null)batch.Hits.Add(page);
                    }
                    return batch;
                });
            }));
            while(true){
                if(request!=bookRequest || closing)return;
                var rows=list.GroupBy(h=>h.Url).Select(g=>g.First()).OrderByDescending(x=>x.HasBookFile && !x.BookFile.IsCollection)
                    .ThenByDescending(x=>x.Source=="哔哩轻小说").ThenByDescending(x=>x.HasBookShare)
                    .ThenByDescending(x=>x.HasBookFile).ThenByDescending(x=>x.Group=="繁中电子书").ThenByDescending(x=>x.Rank).ToList();
                editions=rows;ShowBookRows();
                ShowAvailability(rows,e.Number,pending.Count,problem);
                Text("BookSignals").ToolTip=String.Join("\n",states);
                Text("BookSiteNotes").Text=String.Join("\n",states);
                if(pending.Count==0)break;
                var task=await Task.WhenAny(pending);pending.Remove(task);
                var batch=await task;
                if(request!=bookRequest || closing)return;
                if(task==index){
                    // Never put an unchecked file in the grid. Independent queues
                    // let the requested volume appear even if a collection times out.
                    if(batch.Successful==0)problem="EPUB 索引暂不可用，请重试";
                    foreach(var files in batch.Hits.Where(h=>h.HasBookFile).GroupBy(h=>h.BookFile.IsCollection).OrderBy(g=>g.Key)){
                        var check=CheckBookFiles(files.GroupBy(x=>x.Url).Select(g=>g.First()).ToArray(),request,EpubSave.Probe);
                        if(!files.Key)singles=check;
                        pending.Add(check);
                    }
                    batch.Hits.RemoveAll(h=>h.HasBookFile);
                }
                if(task==singles && batch.Hits.Count==0)problem="单卷链接未通过检查，请重试";
                list.AddRange(batch.Hits);states.AddRange(batch.Notes);
            }
            var bili=list.FirstOrDefault(x=>x.Source=="哔哩轻小说");
            if(bili!=null)e.Catalog=Bili.Clean(bili.Url.Substring(0,bili.Url.LastIndexOf('/'))+"/catalog");
        }catch(Exception ex){if(request==bookRequest)Status(ex.Message);}
        finally{if(request==bookRequest)bookBusy=false;}
    }
    internal void ShowAvailability(List<Hit> rows,string volume,int pending,string problem=null){
        int bundles=rows.Count(h=>h.HasBookFile && h.BookFile.IsCollection);
        int shares=rows.Count(h=>h.HasBookShare);
        bool file=rows.Any(h=>h.HasBookFile && !h.BookFile.IsCollection);
        bool directory=rows.Any(h=>h.Source=="哔哩轻小说");
        var more=UI<CheckBox>("BookBundles");
        more.Visibility=shares+bundles>0?Visibility.Visible:Visibility.Collapsed;
        more.Content=(shares==0?"查看合集":bundles==0?"查看网盘":"合集与网盘")+"  "+(bundles+shares);
        string label=file?"可下载单卷 EPUB":problem??(pending>0?"查找单卷中…":directory?"有中文目录，未找到单卷 EPUB":"未找到单卷 EPUB");
        UI<DockPanel>("BookAccess").Visibility=rows.Count>0 || problem!=null?Visibility.Visible:Visibility.Collapsed;
        Text("BookAvailability").Text="第 "+volume+" 卷  ·  "+label;
        Text("BookSignalHint").Text=pending>0?"正在查找第 "+volume+" 卷…":shares+bundles>0?
            "可查看右上方线索，请自行核对是否包含本卷。":problem!=null?"可以展开「来源和目录」查看详情。":"没有匹配的版本，可展开来源和目录。";
        Text("BookSignals").Text=pending>0?"还有 "+pending+" 项查询中":rows.Select(h=>h.Source).Distinct().Count()+" 个来源有结果";
    }
    async void LoadBookArt(){
        if(gettingBooks || closing || !Shelf.IsVisible || win.WindowState==WindowState.Minimized)return;
        gettingBooks=true;
        try{
            var rows=PosterWall.Visible<Work>(Shelf).Where(w=>w.Cover==null && !bookArtTried.Contains(w)).Take(25).ToArray();
            foreach(var w in rows){
                if(!Shelf.IsVisible || closing)return;
                try{w.Cover=await Task.Run(()=>Posters.Get(CoverDirectory,w,false));}catch(Exception){}
            }
            if(db.OfflineCovers){
                foreach(var row in rows)bookArtTried.Add(row);
                return;
            }
            foreach(var w in rows.Where(w=>w.Rows.Count==0))bookArtTried.Add(w);
            foreach(var w in rows.Where(w=>w.Cover==null && w.Rows.Count>0).Take(1)){
                if(db.OfflineCovers || closing || !Shelf.IsVisible || bookBusy)return;
                bookArtTried.Add(w);
                try{
                    var result=await Task.Run(()=>{
                        var cached=BookCatalog.Cached(BookDir,w.Title);
                        if(cached==null){
                            if(db.Disabled.Contains("Bangumi 书目"))return null;
                            cached=BookCatalog.Fetch(w.Title,Source.Get);cached.Save(BookDir,w.Title);
                        }
                        return cached.Art(CoverDirectory,w,true);
                    });
                    if(w.Cover==null)w.Cover=result;
                    if(w==ShelfBook && bookData==null && !bookBusy)ChooseShelf(w,Box("ShelfNumber").Text,null,false);
                }catch(Exception){}
            }
        }finally{gettingBooks=false;}
    }
}
