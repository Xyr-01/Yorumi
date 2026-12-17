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
    internal int ArtAttempts;
    internal DateTime RetryArtAt;
    internal void ClearArtAttempt(){CacheChecked=false;ArtAttempts=0;RetryArtAt=DateTime.MinValue;}
    public event PropertyChangedEventHandler PropertyChanged;
    BitmapImage cover;
    [XmlIgnore] public BitmapImage Cover{get{return cover;}set{cover=value;if(PropertyChanged!=null)PropertyChanged(this,new PropertyChangedEventArgs("Cover"));}}
    public BitmapImage LoadArt(string dir,bool online,CancellationToken cancel=default(CancellationToken)){
        return Posters.Get(Path.Combine(dir,"Art"),new Work{Title="bgm-"+Id},online,
            new Subject{id=Id,images=new Subject.Images{common=Image}},true,cancel);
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
            Native=s.name,Date=s.date,Platform=s.platform,Image=s.images==null?null:(s.images.common??s.images.large)};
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
    public static AirQuarter Fetch(int year,int quarter,Func<string,string,string> post,Func<bool> stop=null,Action<AirQuarter> preview=null){
        var first=Begin(year,quarter);
        var json=new JavaScriptSerializer{MaxJsonLength=6500000};
        string body=json.Serialize(new {keyword="",sort="heat",filter=new {type=new[]{2},tag=new[]{"日本"},
            air_date=new[]{">="+first.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),"<"+first.AddMonths(3).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)}}});
        var series=new AirQuarter{Year=year,Quarter=quarter};
        var ids=new HashSet<int>();
        int offset=0;
        do{
            if(stop!=null && stop())throw new OperationCanceledException();
            var reply=post("https://api.bgm.tv/v0/search/subjects?limit=20&offset="+offset,body);
            var page=json.Deserialize<Subject.Page>(reply);
            if(page==null || page.data==null || page.offset!=offset || page.data.Count==0 && offset<page.total)throw new Exception("番表未返回完整分页");
            foreach(var subject in page.data){
                if(subject==null || subject.nsfw || subject.type!=2)continue;
                var item=Airing.From(subject);
                if(Valid(item,first) && ids.Add(item.Id))series.Shows.Add(item);
            }
            offset+=page.data.Count;
            if(offset>=page.total || page.data.Count==0)break;
            if(offset>=1000)throw new Exception("条目超过公开分页上限");
            // Never expose the growing List to another thread or serialize a partial quarter.
            if(preview!=null && series.Shows.Count>0)
                preview(new AirQuarter{Year=year,Quarter=quarter,Shows=series.Shows.ToList()});
            System.Threading.Thread.Sleep(280);
        }while(true);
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
    public void Save(string dir){
        CacheFile.Write(FileFor(dir,Year,Quarter),f=>new XmlSerializer(typeof(AirQuarter)).Serialize(f,this));
    }
}
partial class App {
    internal string SeasonDir {get{return Path.Combine(Path.GetDirectoryName(path),"Seasons");}}
    ListBox SeasonGrid {get{return UI<ListBox>("SeasonGrid");}}
    ComboBox Years{get{return UI<ComboBox>("Years");}}
    int quarter=1;
    int seasonYear;
    volatile int calendarId;
    AirQuarter calendar;
    SeasonCovers seasonCovers;
    bool artQueued;
    bool switchingQuarter;
    int loadingQuarter;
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
        SetupLocalClear("SeasonQuery","ClearSeason");
        Box("SeasonQuery").TextChanged+=delegate{if(!clearingCalendar)ShowCalendar();};
        SetupAirFilters();
        UI<ComboBox>("AirOrder").SelectionChanged+=delegate{
            ShowCalendar();
            if(SeasonGrid.Items.Count>0){SeasonGrid.SelectedIndex=0;SeasonGrid.ScrollIntoView(SeasonGrid.SelectedItem);}
        };
        SeasonGrid.SizeChanged+=delegate{ResizeWall(SeasonGrid,183);};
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
        win.Closed+=delegate{calendarId++;seasonCovers.Dispose();};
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
        int id=++calendarId;
        seasonYear=year;loadingQuarter=q;Btn("SyncCalendar").IsEnabled=false;
        bool same=calendar!=null && calendar.Year==year && calendar.Quarter==q;
        if(!same){
            CloseAirDetails(false);
            if(calendar!=null)ChangeSection("SeasonWall",4*(year-calendar.Year)+q-calendar.Quarter);
            calendar=AirQuarter.Load(SeasonDir,year,q);
        }
        bool cold=calendar==null;
        Text("CalendarHint").Text=calendar==null?"正在读取番表…":"";
        if(!same)ShowCalendar();
        try{
            var file=AirQuarter.FileFor(SeasonDir,year,q);
            if(!force && calendar!=null && (calendar.Shows.Count==0 || calendar.HasTagData && calendar.Shows.Any(s=>s.HasMetadata && s.ScoreKnown) || db.OfflineHints) &&
                (DateTime.UtcNow-File.GetLastWriteTimeUtc(file)).TotalDays<(year<DateTime.Today.Year?30:1))return;
            if(calendar!=null)Text("CalendarCount").Text="更新中…";
            Action<AirQuarter> preview=null;
            if(cold)preview=page=>win.Dispatcher.BeginInvoke(new Action(()=>{
                if(closing || id!=calendarId || loadingQuarter==0)return;
                calendar=page;ShowCalendar(true);
                Text("CalendarCount").Text=SeasonGrid.Items.Count+" 部…";
                if(SeasonGrid.Items.Count==0)Text("CalendarHint").Text="正在读取番表…";
            }));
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
                    if(row.Image==old.Image && row.Title==old.Title &&
                        row.Native==old.Native && row.Total==old.Total && row.Platform==old.Platform && row.Date==old.Date){
                        old.CopyMetadata(row);
                        if(old.Cover==null)old.ClearArtAttempt();
                        fresh.Shows[i]=old;
                    }
                }
            }
            fresh.Save(SeasonDir);
            if(loadedLabels){
                var ids=new HashSet<int>(fresh.Shows.Select(s=>s.Id));
                cachedLabels.RemoveAll(e=>ids.Contains(e.SubjectId));
                cachedLabels.AddRange(fresh.Shows.Select(s=>s.ToEntry()));
            }
            calendar=fresh;ShowCalendar(true);samplesChanged=true;
            if(SeasonGrid.SelectedItem is Airing)AirSelection((Airing)SeasonGrid.SelectedItem);
            if(airDetail!=null){
                var updated=fresh.Shows.FirstOrDefault(item=>item.Id==airDetail.Id);
                if(updated!=null){
                    airGeneration++;airDetail=updated;UI<Grid>("AirLayer").DataContext=updated;
                    ShowAirText(updated);
                }
            }
        }catch(OperationCanceledException){}catch(Exception ex){
            if(id!=calendarId || closing)return;
            if(calendar!=null)Text("CalendarCount").Text=cold?"部分番表":"离线番表";
            else Text("CalendarHint").Text="番表暂时不可用，请稍后刷新";
            Status((calendar==null?"未能读取番表。":cold?"仅显示已读取的条目，可刷新重试。":"已保留上次番表。")+ex.Message);
        }finally{
            if(id==calendarId){
                loadingQuarter=0;Btn("SyncCalendar").IsEnabled=true;
                if(calendar==null)UpdateAirFilters(AirCandidates(),0);
            }
        }
    }
    static void ResizeWall(ListBox list,double size){
        double width=Math.Max(280,list.ActualWidth-SystemParameters.VerticalScrollBarWidth-3);
        list.Tag=Math.Floor(width/Math.Max(2,Math.Round(width/size)));
    }
    void ShowCalendar(bool updating=false){
        Text("SeasonPlaceholder").Visibility=Box("SeasonQuery").Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        var old=SeasonGrid.SelectedItem as Airing;
        var candidates=AirCandidates();
        var rows=candidates.Where(r=>airFacets.Accept(r.CalendarLabels,r.Date)).ToList();
        switch(UI<ComboBox>("AirOrder").SelectedIndex){
            case 1:rows=rows.OrderByDescending(r=>r.Rating!=null && r.Rating.Available?r.Rating.score:0)
                .ThenByDescending(r=>r.Rating==null?0:r.Rating.total).ToList();break;
            case 2:rows=rows.OrderBy(r=>r.Date,StringComparer.Ordinal).ToList();break;
        }
        CalendarMarks();
        var existing=SeasonGrid.ItemsSource as ObservableCollection<Airing>;
        bool append=updating && existing!=null && existing.Count>0 && existing.Count<=rows.Count &&
            rows.Take(existing.Count).SequenceEqual(existing);
        var scroll=updating && !append?FindScroll(SeasonGrid):null;
        double top=scroll==null?0:scroll.VerticalOffset;
        if(updating && !append && SeasonGrid.Items.Count==0 && rows.Count>0)
            ChangeSection("SeasonWall",1);
        if(append){
            for(int i=existing.Count;i<rows.Count;i++)existing.Add(rows[i]);
        }else SeasonGrid.ItemsSource=new ObservableCollection<Airing>(rows);
        QueueCalendarArt();
        UI<Border>("AirFooter").Visibility=rows.Count>0?Visibility.Visible:Visibility.Collapsed;
        Text("CalendarCount").Text=calendar==null?"":rows.Count+" 部";
        Text("AirSeasonTitle").ToolTip=seasonYear+" 年 · "+"冬春夏秋"[quarter-1]+"季";
        Text("CalendarHint").Visibility=rows.Count>0?Visibility.Collapsed:Visibility.Visible;
        if(calendar!=null && rows.Count==0)Text("CalendarHint").Text=calendar.Shows.Count==0?"这个季度暂无公开条目":"没有符合当前条件的作品";
        UpdateAirFilters(candidates,rows.Count);
        if(rows.Count>0 && !append){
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
        win.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
            artQueued=false;
            if(closing || !SeasonGrid.IsVisible || win.WindowState==WindowState.Minimized)return;
            int visible;
            var rows=PosterWall.NearViewport<Airing>(SeasonGrid,out visible);
            seasonCovers.SetViewport(rows,visible,!db.OfflineCovers);
        }));
    }
}
