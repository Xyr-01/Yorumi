using System;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.RegularExpressions;
using System.Xml.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Input;

public partial class Airing : INotifyPropertyChanged {
    public int Id,Total;
    public string Title {get;set;}
    public string Native,Platform,Date,Image;
    [XmlIgnore] public string Initial {get{return String.IsNullOrEmpty(Title)?"":StringInfo.GetNextTextElement(Title);}}
    [XmlIgnore] public string Caption {get{return Video.Join("  ·  ",ShortDate,DayLabel,Total>0?Total+" 集":Platform);}}
    [XmlIgnore] public string Hint {get{return Video.Join("\n",Title,Native==Title?"":Native,Date+" 首播",CalendarLabels.Summary);}}
    internal bool CacheChecked;
    int artAttempts;
    bool artOffline;
    internal int ArtAttempts {get{return artAttempts;}set{if(artAttempts!=value){artAttempts=value;NotifyCoverState();}}}
    internal bool ArtOffline {set{if(artOffline!=value){artOffline=value;NotifyCoverState();}}}
    [XmlIgnore] public string CoverNote {get{
        return artOffline?"离线 · 暂无缓存":String.IsNullOrWhiteSpace(Image)?"暂无封面":
            ArtAttempts>=2?"封面加载失败":ArtAttempts>0?"正在重试…":"正在加载封面…";
    }}
    [XmlIgnore] public string PosterNote {get{
        return Cover==null && (artOffline || ArtAttempts>0 || String.IsNullOrWhiteSpace(Image))?CoverNote:"";
    }}
    [XmlIgnore] public Visibility CanRetryCover {get{
        return !artOffline && ArtAttempts>=2 && !String.IsNullOrWhiteSpace(Image)?Visibility.Visible:Visibility.Collapsed;
    }}
    internal void NotifyCoverState(){
        if(PropertyChanged==null)return;
        PropertyChanged(this,new PropertyChangedEventArgs("CoverNote"));
        PropertyChanged(this,new PropertyChangedEventArgs("PosterNote"));
        PropertyChanged(this,new PropertyChangedEventArgs("CanRetryCover"));
    }
    internal DateTime RetryArtAt;
    internal void ClearArtAttempt(){CacheChecked=Cover!=null;ArtAttempts=0;RetryArtAt=DateTime.MinValue;}
    public event PropertyChangedEventHandler PropertyChanged;
    BitmapImage cover;
    [XmlIgnore] public BitmapImage Cover{get{return cover;}set{
        if(cover==value)return;
        cover=value;
        if(PropertyChanged==null)return;
        PropertyChanged(this,new PropertyChangedEventArgs("Cover"));
        PropertyChanged(this,new PropertyChangedEventArgs("PosterNote"));
    }}
    internal bool ReplaceArt;
    internal string PreviousArt;
    // Keep the ID-based poster usable by the watch list and by older portable
    // installs. A new edition may supersede it, but only after a successful decode.
    public BitmapImage LoadArt(string dir,bool online,CancellationToken cancel=default(CancellationToken)){
        var folder=Path.Combine(dir,"Art");
        var key=new Work{Title="bgm-"+Id};
        string url=Posters.Original(Image);
        var file=Posters.Location(folder,key);
        var marker=Path.ChangeExtension(file,".src");
        if(!online || !CacheChecked && !ReplaceArt){
            var local=Posters.CachedCover(file);
            if(local!=null){
                string previous=PreviousArt;
                try{
                    if(File.Exists(marker) && new FileInfo(marker).Length<2048)previous=Posters.Original(File.ReadAllText(marker));
                }catch(IOException){}catch(UnauthorizedAccessException){}
                ReplaceArt=url!=null && previous!=null && url!=previous;
                if(!online || !ReplaceArt)return local;
            }
        }
        if(!online || url==null)return null;
        byte[] data;
        var picture=Posters.DownloadCover(file,Image,cancel,out data);
        if(picture!=null){
            var bytes=System.Text.Encoding.UTF8.GetBytes(url);
            try{CacheFile.Write(marker,s=>s.Write(bytes,0,bytes.Length),cancel);}
            catch(IOException){}catch(UnauthorizedAccessException){}
            PreviousArt=url;
        }
        return picture;
    }
    public Entry ToEntry(){
        var terms=new[]{Title,Native}.Where(n=>!String.IsNullOrWhiteSpace(n)).Distinct().ToArray();
        int season=Math.Max(1,Video.GetSeason(String.Join(" ",terms)));
        var names=terms.Concat(terms.Select(n=>Regex.Replace(n,@"(?i)\s*(?:第\s*[一二三四五六七八九十\d]+\s*[季期]|\s+S(?:eason\s*)?\d+)$","").Trim()))
            .Where(s=>Entry.Norm(s)!="").Distinct().Take(4);
        return new Entry{Title=String.Join(" | ",names),Total=Total,Number=season.ToString(),SubjectId=Id,AirDate=Date,Labels=Labels??ShowLabels.From(new Subject{platform=Platform})};
    }
    public static Airing From(Subject s){
        var item=new Airing{Id=s.id,Total=s.eps>0 && s.eps<=9999?s.eps:0,Title=String.IsNullOrWhiteSpace(s.name_cn)?s.name:s.name_cn,
            Native=s.name,Date=s.date,Platform=s.platform,Image=Posters.CoverUrl(s.images)};
        item.SetMetadata(s);return item;
    }
}
public class AirQuarter {
    public int Year,Quarter;
    public bool TagsRequested;
    internal bool HasTagData {get{return TagsRequested || Shows.All(s=>s.Labels!=null) && Shows.Any(s=>s.Labels.Summary.Length>0);}}
    public List<Airing> Shows=new List<Airing>();
    public static string Key(int year,int quarter){return year+"-Q"+quarter;}
    public static DateTime Begin(int year,int quarter){return new DateTime(year,1+3*(quarter-1),1);}
    static bool Valid(Airing item,DateTime first){
        DateTime date;
        return item.Id>0 && !String.IsNullOrWhiteSpace(item.Title) && !String.IsNullOrEmpty(item.Platform) &&
            DateTime.TryParseExact(item.Date,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out date) &&
            date>=first && date<first.AddMonths(3);
    }
    // Explicit nullable fields distinguish missing pagination metadata from a valid empty quarter.
    sealed class Page {
        public int? offset {get;set;}
        public int? total {get;set;}
        public int? limit {get;set;}
        public List<Subject> data {get;set;}
    }
    sealed class PageReader {
        readonly Func<string,string,string> post;
        readonly string body;
        readonly CancellationToken token;
        readonly System.Diagnostics.Stopwatch sinceStart=new System.Diagnostics.Stopwatch();
        const int Interval=175;
        int started=-1;
        internal PageReader(Func<string,string,string> post,string body,CancellationToken token){
            this.post=post;this.body=body;this.token=token;
        }
        string Read(int offset){
            string url="https://api.bgm.tv/v0/search/subjects?limit=20&offset="+offset;
            for(int attempt=0;;attempt++){
                // One shared start interval covers both the lookahead and a transient retry.
                lock(sinceStart){
                    int delay=sinceStart.IsRunning?Interval-(int)sinceStart.ElapsedMilliseconds:0;
                    if(delay>0)token.WaitHandle.WaitOne(delay);
                    token.ThrowIfCancellationRequested();
                    started=offset;
                    sinceStart.Restart();
                }
                try{
                    if(post==Source.Request)return System.Text.Encoding.UTF8.GetString(Source.Bytes(url,body,token)).TrimStart('\uFEFF');
                    return post(url,body);
                }catch(System.Net.WebException ex){
                    token.ThrowIfCancellationRequested();
                    if(attempt!=0 || ex.Response!=null || ex.Status!=System.Net.WebExceptionStatus.Timeout &&
                        ex.Status!=System.Net.WebExceptionStatus.ReceiveFailure)throw;
                }
            }
        }
        internal Task<string> Start(int offset){
            var task=Task.Run(()=>Read(offset),token);
            // A changed total, short page or cancelled navigation can discard a pending result.
            task.ContinueWith(t=>{var observed=t.Exception;},TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
            return task;
        }
        internal bool CanOverlap(int offset){
            if(!Monitor.TryEnter(sinceStart))return false;
            try{return started==offset && sinceStart.ElapsedMilliseconds>=Interval;}
            finally{Monitor.Exit(sinceStart);}
        }
    }
    public static AirQuarter Fetch(int year,int quarter,Func<string,string,string> post,Func<bool> stop=null,Action<AirQuarter> preview=null){
        var first=Begin(year,quarter);
        var json=new JavaScriptSerializer{MaxJsonLength=6500000};
        string body=json.Serialize(new {keyword="",sort="heat",filter=new {type=new[]{2},tag=new[]{"日本"},
            air_date=new[]{">="+first.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),"<"+first.AddMonths(3).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)}}});
        var series=new AirQuarter{Year=year,Quarter=quarter};
        var ids=new HashSet<int>();
        int offset=0,total=0;
        bool predictable=false;
        Task<string> next=null,discarded=null;
        using(var cancel=new CancellationTokenSource()){
            var reader=new PageReader(post,body,cancel.Token);
            try{
                while(true){
                    if(stop!=null && stop())throw new OperationCanceledException();
                    var current=next??reader.Start(offset);next=null;
                    // A fast reply is shown at once. Only overlap a slow page after the
                    // previous response established the actual page size.
                    var waiting=new[]{current};
                    while(!current.IsCompleted){
                        if(stop!=null && stop())throw new OperationCanceledException();
                        if(predictable && next==null && (discarded==null || discarded.IsCompleted) &&
                            offset+20<Math.Min(total,1000) && reader.CanOverlap(offset) && !current.IsCompleted)
                            next=reader.Start(offset+20);
                        Task.WaitAny(waiting,35);
                    }
                    if(stop!=null && stop())throw new OperationCanceledException();
                    var page=json.Deserialize<Page>(current.GetAwaiter().GetResult());
                    if(page==null || page.data==null || page.offset!=offset || !page.total.HasValue || page.total<0 ||
                        page.data.Count>20 || page.limit<1 || page.data.Count>page.limit || page.data.Count==0 && offset<page.total)
                        throw new InvalidDataException("番表未返回完整分页");
                    total=page.total.Value;
                    foreach(var subject in page.data){
                        if(subject==null || subject.nsfw || subject.type!=2)continue;
                        var item=Airing.From(subject);
                        if(Valid(item,first) && ids.Add(item.Id))series.Shows.Add(item);
                    }
                    offset+=page.data.Count;
                    if(offset>=total)break;
                    if(offset>=1000)throw new InvalidDataException("条目超过公开分页上限");
                    // A short page changes the cursor. Its speculative successor cannot be used.
                    if(page.data.Count!=20 && next!=null){discarded=next;next=null;}
                    predictable=page.limit==20 && page.data.Count==20;
                    if(preview!=null && series.Shows.Count>0)
                        preview(new AirQuarter{Year=year,Quarter=quarter,Shows=series.Shows.ToList()});
                }
            }finally{cancel.Cancel();}
        }
        series.TagsRequested=true;
        return series;
    }
    public static string FileFor(string dir,int y,int q){return Path.Combine(dir,Key(y,q)+".xml");}
    public static AirQuarter Load(string dir,int y,int q){
        string file=FileFor(dir,y,q);if(!File.Exists(file))return null;
        try{
            using(var f=File.OpenRead(file)){
                var from=(AirQuarter)new XmlSerializer(typeof(AirQuarter)).Deserialize(f);
                if(from.Year!=y || from.Quarter!=q || !from.Shows.All(x=>Valid(x,Begin(y,q))))return null;
                return from;
            }
        }catch(Exception){return null;}
    }
    public void Save(string dir,CancellationToken cancel=default(CancellationToken)){
        CacheFile.Write(FileFor(dir,Year,Quarter),f=>new XmlSerializer(typeof(AirQuarter)).Serialize(f,this),cancel);
    }
}
partial class App {
    internal string SeasonDir {get{return Path.Combine(Path.GetDirectoryName(path),"Seasons");}}
    ListBox SeasonGrid {get{return UI<ListBox>("SeasonGrid");}}
    ComboBox Years{get{return UI<ComboBox>("Years");}}
    int quarter=1;
    int seasonYear;
    volatile int calendarId;
    AirQuarter calendar,preparedQuarter;
    sealed class SeasonPosition {
        public int Year,Quarter,TopId;
        public int? SelectedId;
        public double Fraction;
        public int Sort,Day;
        public string Query;
        public string[] Facets;
    }
    SeasonPosition previousPosition;
    SeasonPosition CapturePosition(){
        var wall=PosterWall.Find(SeasonGrid);
        if(wall==null || wall.TopIndex>=SeasonGrid.Items.Count)return null;
        var selected=SeasonGrid.SelectedItem as Airing;
        return new SeasonPosition{
            Year=calendar.Year,Quarter=calendar.Quarter,
            TopId=((Airing)SeasonGrid.Items[wall.TopIndex]).Id,Fraction=wall.TopFraction,
            SelectedId=selected==null?(int?)null:selected.Id,Sort=UI<ComboBox>("AirOrder").SelectedIndex,
            Day=airDay,Query=Box("SeasonQuery").Text,Facets=airFacets.Values.ToArray()
        };
    }
    DateTime preparedStamp;
    CancellationTokenSource savingCalendar;
    // Search already reads the local quarter for its recommendations. Reuse the
    // same rows and decode at most one screen while the user is on the home page.
    void PrepareCalendar(AirQuarter page,DateTime stamp){
        if(preparedQuarter!=null || calendar!=null || loadingQuarter!=0 || closing ||
            win.WindowState==WindowState.Minimized || SeasonGrid.IsVisible)return;
        double scale=UI<DockPanel>("Shell").LayoutTransform.Value.M11;
        double width=Math.Max(800,win.ActualWidth/scale-172);
        double height=Math.Max(400,win.ActualHeight/scale-175);
        if(page==null){
            if(calendarId==0)PrepareCalendarControls(new Size(width,height));
            return;
        }
        preparedQuarter=page;preparedStamp=stamp;
        int count=Math.Min(48,(int)Math.Round(width/183)*(int)Math.Ceiling(height/285));
        var rows=page.Shows.Where(r=>r.CalendarLabels.Format=="TV" || r.CalendarLabels.Format=="WEB").ToList();
        var first=rows.Take(count).ToArray();
        seasonCovers.SetViewport(first,first.Length,false);
        if(page.Year==seasonYear && page.Quarter==quarter && first.Length>0)
            PrepareCalendarCards(page,first,rows,width,height);
    }
    // With no cached season, build just the control templates between input events.
    async void PrepareCalendarControls(Size size){
        foreach(var control in new FrameworkElement[]{UI<DockPanel>("CalendarTools"),UI<DockPanel>("CalendarDays"),SeasonGrid}){
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if(closing || calendarId!=0 || preparedQuarter!=null || win.WindowState==WindowState.Minimized ||
                SeasonGrid.IsVisible || SeasonGrid.ItemsSource!=null)return;
            control.Measure(size);
        }
    }
    // Create only the first screen's WPF templates, in small idle slices. The
    // real list reuses the containers and appends the rest when the tab opens.
    async void PrepareCalendarCards(AirQuarter page,Airing[] first,List<Airing> rows,double width,double height){
        for(int attempt=0;attempt<20 && first.Any(row=>!row.CacheChecked && row.Cover==null);attempt++){
            await Task.Delay(35);
            if(closing || calendarId!=0 || preparedQuarter!=page)return;
        }
        if(closing || calendarId!=0 || preparedQuarter!=page || SeasonGrid.IsVisible || SeasonGrid.Items.Count!=0)return;
        var initial=new ObservableCollection<Airing>();
        SeasonGrid.ItemsSource=initial;
        int limit=Math.Min(rows.Count,first.Length+Math.Min(12,(int)(width/183)));
        while(initial.Count<limit){
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if(closing || calendarId!=0 || preparedQuarter!=page || SeasonGrid.IsVisible ||
                win.WindowState==WindowState.Minimized || SeasonGrid.ItemsSource!=initial)return;
            int end=Math.Min(initial.Count+4,limit);
            while(initial.Count<end)initial.Add(rows[initial.Count]);
            SeasonGrid.Measure(new Size(width,height));
        }
    }
    SeasonCovers seasonCovers;
    bool artQueued;
    bool switchingQuarter;
    bool streamingQuarter;
    Point? seasonPointer;
    int loadingQuarter;
    readonly System.Diagnostics.Stopwatch lastSeasonStart=new System.Diagnostics.Stopwatch();
    string calendarError;
    internal Func<string,string,string> calendarRequest=Source.Request;
    void SetupCalendar(){
        var today=DateTime.Today;
        seasonYear=today.Year;quarter=(today.Month-1)/3+1;
        Years.ItemsSource=Enumerable.Range(1960,seasonYear-1960+2).Reverse().ToArray();
        Years.SelectedItem=seasonYear;UI<RadioButton>("Quarter"+quarter).IsChecked=true;
        Years.SelectionChanged+=delegate{if(!switchingQuarter)LoadCalendar(false);};
        for(int i=1;i<=4;i++){
            int q=i;UI<RadioButton>("Quarter"+i).Checked+=delegate{quarter=q;if(!switchingQuarter)LoadCalendar(false);};
        }
        Click("CurrentQuarter",()=>SelectQuarter(DateTime.Today.Year,(DateTime.Today.Month-1)/3+1));
        Click("SyncCalendar",()=>LoadCalendar(true));
        Click("RetryCover",()=>{
            if(airDetail==null || db.OfflineCovers || airDetail.Cover!=null || airDetail.CanRetryCover!=Visibility.Visible)return;
            airDetail.ClearArtAttempt();QueueCalendarArt();
        });
        Click("CalendarToday",()=>Btn("CurrentQuarter").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
        Click("CalendarRetry",()=>LoadCalendar(true));
        SetupLocalClear("SeasonQuery","ClearSeason");
        Box("SeasonQuery").TextChanged+=delegate{if(!clearingCalendar)ShowCalendar();};
        SetupAirFilters();
        UI<ComboBox>("AirOrder").SelectionChanged+=delegate{
            ShowCalendar();
            if(SeasonGrid.Items.Count>0){SeasonGrid.SelectedIndex=0;SeasonGrid.ScrollIntoView(SeasonGrid.SelectedItem);}
        };
        SeasonGrid.SizeChanged+=delegate{ResizeWall(SeasonGrid,183);};
        // Layout can put a new poster under a stationary pointer. Wait for
        // actual movement before letting the tooltip open over the new page.
        SeasonGrid.Resources["CalendarTips"]=true;
        win.PreviewMouseMove+=delegate(object sender,MouseEventArgs e){
            if(!seasonPointer.HasValue || (e.GetPosition(win)-seasonPointer.Value).LengthSquared<1)return;
            seasonPointer=null;
            SeasonGrid.Resources["CalendarTips"]=true;
        };
        SeasonGrid.SelectionChanged+=delegate{
            var selected=SeasonGrid.SelectedItem as Airing;
            if(selected==null)return;
            AirSelection(selected);
        };
        SetupAirDetails();
        Click("SeasonFind",()=>CalendarAction(false));
        Click("SeasonWait",()=>CalendarAction(true));
        Click("SeasonOpen",()=>{var r=airDetail??(SeasonGrid.SelectedItem as Airing);if(r!=null)Open("https://bgm.tv/subject/"+r.Id);});
        var tabs=UI<TabControl>("Tabs");
        tabs.SelectionChanged+=delegate(object sender,SelectionChangedEventArgs e){
            if(e.OriginalSource!=tabs)return;
            if(tabs.SelectedIndex!=CalendarPage && airDetail!=null)CloseAirDetails(false);
            if(tabs.SelectedIndex==CalendarPage && calendar==null)LoadCalendar(false);
            else if(tabs.SelectedIndex==CalendarPage)CalendarMarks();
            if(tabs.SelectedIndex==LibraryPage || tabs.SelectedIndex==SearchPage)ShowSeasonSamples();
        };
        string directory=SeasonDir;
        seasonCovers=new SeasonCovers((row,web,cancel)=>row.LoadArt(directory,web,cancel),CalendarArtReady);
        SeasonGrid.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler((o,e)=>QueueCalendarArt()));
        SeasonGrid.IsVisibleChanged+=delegate{QueueCalendarArt();};
        win.StateChanged+=delegate{QueueCalendarArt();};
        win.Closed+=delegate{calendarId++;if(savingCalendar!=null)savingCalendar.Cancel();seasonCovers.Dispose();};
    }
    void AirSelection(Airing selected){
        MarkLabels("Air",selected.ToEntry());Text("AirName").Text=selected.Title;Text("AirName").ToolTip=selected.Hint;
        Text("AirWhen").Text=Video.Join("   ·   ",selected.Date+" 首播",selected.Platform,selected.Total>0?"全 "+selected.Total+" 集":"",selected.CalendarLabels.Summary);
        Text("AirWhen").ToolTip=selected.Hint;
    }
    void CalendarAction(bool wait){
        var selected=airDetail??(SeasonGrid.SelectedItem as Airing);
        if(selected==null)return;
        CloseAirDetails(false);
        var item=selected.ToEntry();
        if(wait){Fill(item);Add();return;}
        FromPoster(CalendarPage,selected,delegate{Fill(item);Search(item);});
    }
    internal void SelectQuarter(int year,int q){
        switchingQuarter=true;Years.SelectedItem=year;UI<RadioButton>("Quarter"+q).IsChecked=true;switchingQuarter=false;
        LoadCalendar(false);
    }
    internal async void LoadCalendar(bool force){
        if(Years.SelectedItem==null)return;
        int year=(int)Years.SelectedItem,q=quarter;
        if(!force && seasonYear==year && loadingQuarter==q)return;
        bool switchingDuringLoad=!force && loadingQuarter!=0;
        int id=++calendarId;
        if(savingCalendar!=null)savingCalendar.Cancel();
        bool complete=loadingQuarter==0 && calendar!=null && calendar.TagsRequested;
        if(calendarError!=null && Text("Status").Text==calendarError)Status("");
        calendarError=null;Btn("SyncCalendar").ToolTip="刷新番表";
        seasonYear=year;loadingQuarter=q;Btn("SyncCalendar").IsEnabled=false;
        bool same=calendar!=null && calendar.Year==year && calendar.Quarter==q;
        streamingQuarter=!same;
        bool cold=false;
        string dir=SeasonDir;
        try{
            var file=AirQuarter.FileFor(dir,year,q);
            if(!same){
                CloseAirDetails(false);
                if(win.IsLoaded){
                    seasonPointer=Mouse.GetPosition(win);
                    SeasonGrid.Resources["CalendarTips"]=false;
                }
                if(calendar!=null)ChangeSection("SeasonWall",4*(year-calendar.Year)+q-calendar.Quarter);
                var prepared=preparedQuarter;
                bool reuse=prepared!=null && prepared.Year==year && prepared.Quarter==q &&
                    File.Exists(file) && preparedStamp==File.GetLastWriteTimeUtc(file);
                var restore=previousPosition!=null && previousPosition.Year==year && previousPosition.Quarter==q
                    ?previousPosition:null;
                // Keep a lightweight position even when the artwork must be discarded.
                if(complete){
                    previousPosition=CapturePosition();
                    preparedQuarter=calendar.Shows.Count(r=>r.Cover!=null)<=96?calendar:null;
                    if(preparedQuarter!=null)
                        preparedStamp=File.GetLastWriteTimeUtc(AirQuarter.FileFor(dir,calendar.Year,calendar.Quarter));
                }else if(reuse){preparedQuarter=null;previousPosition=null;}
                calendar=null;
                if(reuse)calendar=prepared;
                else if(win.IsLoaded && File.Exists(file)){
                    ShowCalendar();
                    var saved=await Task.Run(()=>AirQuarter.Load(dir,year,q));
                    if(id!=calendarId || closing)return;
                    calendar=saved;
                }else if(!win.IsLoaded)calendar=AirQuarter.Load(dir,year,q);
                streamingQuarter=calendar==null;
                // On the first cache miss there is no previous list to clear.
                if(calendar==null && SeasonGrid.ItemsSource==null)ShowCalendarStatus(new List<Airing>(),0);
                else ShowCalendar(restore:restore);
            }else ShowCalendarEmpty();
            cold=calendar==null;
            // When arrow keys fly across several uncached quarters, coalesce
            // the intervening requests without delaying the first click.
            if(cold && switchingDuringLoad && lastSeasonStart.IsRunning && lastSeasonStart.ElapsedMilliseconds<150){
                await Task.Delay(Math.Max(1,150-(int)lastSeasonStart.ElapsedMilliseconds));
                if(closing || id!=calendarId)return;
            }
            if(!force && calendar!=null && (calendar.Shows.Count==0 || calendar.HasTagData && calendar.Shows.Any(s=>s.HasMetadata && s.ScoreKnown) || db.OfflineHints) &&
                (DateTime.UtcNow-File.GetLastWriteTimeUtc(file)).TotalDays<(year<DateTime.Today.Year?30:1))return;
            if(calendar!=null)Text("CalendarCount").Text="更新中…";
            Action<AirQuarter> preview=null;
            if(cold)preview=page=>win.Dispatcher.BeginInvoke(new Action(()=>{
                if(closing || id!=calendarId || loadingQuarter==0)return;
                ShowCalendar(page,true);
                Text("CalendarCount").Text=SeasonGrid.Items.Count+" 部…";
            }));
            lastSeasonStart.Restart();
            var fresh=await Task.Run(()=>AirQuarter.Fetch(year,q,calendarRequest,()=>calendarId!=id,preview));
            if(id!=calendarId || closing)return;
            if(fresh.Shows.Count==0 && calendar!=null)throw new Exception("暂无新数据");
            if(!cold){
                // Keep unchanged objects (including already decoded covers) across a refresh.
                var previous=calendar.Shows.GroupBy(x=>x.Id).ToDictionary(g=>g.Key,g=>g.First());
                for(int i=0;i<fresh.Shows.Count;i++){
                    var row=fresh.Shows[i];Airing old;
                    if(!previous.TryGetValue(row.Id,out old))continue;
                    row.Labels.KeepMissing(old.Labels);
                    row.PreviousArt=Posters.Original(old.Image);
                    if(row.Image==null)row.Image=old.Image;
                    if(row.Image==old.Image && row.Title==old.Title &&
                        row.Native==old.Native && row.Total==old.Total && row.Platform==old.Platform && row.Date==old.Date){
                        old.CopyMetadata(row);
                        if(old.Cover==null)old.ClearArtAttempt();
                        fresh.Shows[i]=old;
                    }
                }
            }
            streamingQuarter=false;
            ShowCalendar(fresh,cold);samplesChanged=true;
            if(!cold && SeasonGrid.SelectedItem is Airing)AirSelection((Airing)SeasonGrid.SelectedItem);
            if(airDetail!=null){
                var updated=fresh.Shows.FirstOrDefault(item=>item.Id==airDetail.Id);
                if(updated!=null){
                    airGeneration++;airDetail=updated;UI<Grid>("AirLayer").DataContext=updated;
                    ShowAirText(updated);
                }
            }
            using(var save=new CancellationTokenSource()){
                savingCalendar=save;
                try{
                    var labels=await Task.Run(()=>{
                        fresh.Save(dir,save.Token);
                        return fresh.Shows.Select(s=>s.ToEntry()).ToList();
                    });
                    if(id!=calendarId || closing)return;
                    if(loadedLabels){
                        var ids=new HashSet<int>(fresh.Shows.Select(s=>s.Id));
                        cachedLabels.RemoveAll(e=>ids.Contains(e.SubjectId));
                        cachedLabels.AddRange(labels);
                    }
                }catch(Exception ex){
                    if(!(ex is IOException || ex is UnauthorizedAccessException))throw;
                    if(id==calendarId && !closing)Status("本季已加载，未能保存离线番表。");
                }finally{if(savingCalendar==save)savingCalendar=null;}
            }
        }catch(OperationCanceledException){}catch(Exception ex){
            if(id!=calendarId || closing)return;
            if(calendar!=null)Text("CalendarCount").Text=cold?"部分番表":"离线番表";
            Btn("SyncCalendar").ToolTip="刷新番表 · "+ex.Message;
            if(calendar!=null && UI<TabControl>("Tabs").SelectedIndex==CalendarPage){
                calendarError=cold?"只加载了部分作品，可以刷新重试。":"更新失败，已保留上次番表。";
                Status(calendarError);
            }
        }finally{
            if(id==calendarId){
                loadingQuarter=0;Btn("SyncCalendar").IsEnabled=true;
                if(SeasonGrid.Items.Count==0)UpdateAirFilters(AirCandidates(),0);
                ShowCalendarEmpty();
            }
        }
    }
    void ShowCalendarEmpty(){
        bool empty=SeasonGrid.Items.Count==0;
        bool waiting=loadingQuarter!=0,filtered=calendar!=null && calendar.Shows.Count>0;
        UI<StackPanel>("CalendarEmpty").Visibility=empty && !waiting?Visibility.Visible:Visibility.Collapsed;
        PosterWall.Loading(SeasonGrid,waiting && streamingQuarter);
        if(!empty)return;
        Text("CalendarCount").Text=waiting?"正在加载…":calendar==null?"":"0 部";
        bool current=seasonYear==DateTime.Today.Year && quarter==(DateTime.Today.Month-1)/3+1;
        Btn("CalendarRetry").Visibility=!waiting && (calendar==null || !filtered && current)?Visibility.Visible:Visibility.Collapsed;
        Btn("CalendarToday").Visibility=!waiting && calendar!=null && !filtered && !current?Visibility.Visible:Visibility.Collapsed;
        if(waiting)Btn("ResetCalendar").Visibility=Visibility.Collapsed;
        Text("CalendarHint").Text=waiting?"正在加载番表…":calendar==null?"番表暂时无法加载":filtered?"没有符合条件的作品":"这个季度暂无作品";
        Text("CalendarDetail").Text=waiting || calendar==null || !filtered?
            seasonYear+" 年"+"冬春夏秋"[quarter-1]+"季"+(waiting?"":calendar==null?"  ·  请检查网络后重试":"  ·  可以切换其他季度"):
            "清除搜索词和筛选条件，查看本季全部 "+calendar.Shows.Count+" 部作品";
    }
    static void ResizeWall(ListBox list,double size){
        double width=Math.Max(280,list.ActualWidth-SystemParameters.VerticalScrollBarWidth-3);
        list.Tag=Math.Floor(width/Math.Max(2,Math.Round(width/size)));
    }
    void ShowCalendarStatus(List<Airing> candidates,int count){
        UI<Border>("AirFooter").Visibility=count>0?Visibility.Visible:Visibility.Collapsed;
        Text("CalendarCount").Text=calendar==null?"":count+" 部";
        Text("AirSeasonTitle").ToolTip=seasonYear+" 年 · "+"冬春夏秋"[quarter-1]+"季";
        UpdateAirFilters(candidates,count);
        ShowCalendarEmpty();
    }
    void ShowCalendar(AirQuarter page=null,bool stagePage=false,SeasonPosition restore=null){
        int firstNew=stagePage && calendar!=null?calendar.Shows.Count:0;
        if(page!=null)calendar=page;
        Text("SeasonPlaceholder").Visibility=Box("SeasonQuery").Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        var old=SeasonGrid.SelectedItem as Airing;
        var candidates=AirCandidates();
        var rows=candidates.Where(r=>airFacets.Accept(r.CalendarLabels,r.Date)).ToList();
        switch(UI<ComboBox>("AirOrder").SelectedIndex){
            case 1:rows=rows.OrderByDescending(r=>r.Rating!=null && r.Rating.Available?r.Rating.score:0)
                .ThenByDescending(r=>r.Rating==null?0:r.Rating.total).ToList();break;
            case 2:rows=rows.OrderBy(r=>r.Date,StringComparer.Ordinal).ToList();break;
        }
        CalendarMarks(firstNew);
        var existing=SeasonGrid.ItemsSource as ObservableCollection<Airing>;
        bool append=existing!=null && existing.Count>0 && existing.Count<=rows.Count &&
            rows.Take(existing.Count).SequenceEqual(existing);
        // Score and date order can interleave later pages with the first.
        // Keep existing containers and selection if their relative order holds.
        bool insert=false;
        if(stagePage && !append && existing!=null && existing.Count>0){
            var kept=new HashSet<Airing>(existing);
            insert=rows.Where(kept.Contains).SequenceEqual(existing);
        }
        var scroll=page!=null && !append && !insert?FindScroll(SeasonGrid):null;
        double top=scroll==null?0:scroll.VerticalOffset;
        // The page or quarter transition is already in progress on a cold start.
        // Incoming rows belong in that same surface, without another slide.
        if(append){
            for(int i=existing.Count;i<rows.Count;i++)existing.Add(rows[i]);
        }else if(insert){
            var wall=PosterWall.Find(SeasonGrid);
            int index=wall==null?0:wall.TopIndex;
            if(index>0 && index<existing.Count)wall.RestoreTop(rows.IndexOf(existing[index]),wall.TopFraction);
            for(int i=0;i<rows.Count;i++)
                if(i>=existing.Count || existing[i]!=rows[i])existing.Insert(i,rows[i]);
        }else SeasonGrid.ItemsSource=new ObservableCollection<Airing>(rows);
        PosterWall.StagePage(SeasonGrid,stagePage && rows.Count>0);
        QueueCalendarArt();
        ShowCalendarStatus(candidates,rows.Count);
        if(rows.Count>0 && (!append && !insert || old==null)){
            if(restore!=null && restore.Sort==UI<ComboBox>("AirOrder").SelectedIndex &&
                restore.Day==airDay && restore.Query==Box("SeasonQuery").Text && restore.Facets.SequenceEqual(airFacets.Values)){
                var wall=PosterWall.Find(SeasonGrid);
                int topIndex=rows.FindIndex(r=>r.Id==restore.TopId);
                if(wall!=null && topIndex>=0){
                    SeasonGrid.SelectedItem=rows.FirstOrDefault(r=>r.Id==restore.SelectedId)??rows[topIndex];
                    wall.RestoreTop(topIndex,restore.Fraction);
                    return;
                }
            }
            SeasonGrid.SelectedItem=old==null?rows[0]:rows.FirstOrDefault(x=>x.Id==old.Id)??rows[0];
            if(scroll!=null && top>0)scroll.ScrollToVerticalOffset(top);
            else SeasonGrid.ScrollIntoView(SeasonGrid.SelectedItem);
        }
    }
    void QueueCalendarArt(){
        if(seasonCovers==null || closing)return;
        if(!SeasonGrid.IsVisible || win.WindowState==WindowState.Minimized){
            seasonCovers.SetViewport(new Airing[0],0,false);
            return;
        }
        if(artQueued)return;
        artQueued=true;
        // Layout, filtering and scrolling can all change the viewport in the same frame.
        // Layout has the viewport now. Queue visible art before the next
        // background slice of card templates, without waiting for every row.
        win.Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{
            artQueued=false;
            if(closing || !SeasonGrid.IsVisible || win.WindowState==WindowState.Minimized)return;
            int visible;
            var rows=PosterWall.NearViewport<Airing>(SeasonGrid,out visible,true);
            // The bottom bar can open a selection that was scrolled offscreen.
            if(airDetail!=null){
                if(!rows.Take(visible).Contains(airDetail))visible++;
                rows=new[]{airDetail}.Concat(rows.Where(row=>row!=airDetail)).ToArray();
            }
            seasonCovers.SetViewport(rows,visible,!db.OfflineCovers);
        }));
    }
}
