using System;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Xml.Serialization;
using System.Web.Script.Serialization;
using System.Text.RegularExpressions;

public partial class Airing {
    public string Synopsis,Staff;
    static bool OriginalHeading(string line){
        string label=line.Trim().TrimEnd('：',':').TrimEnd();
        if(label.Length>=2 && (label[0]=='[' && label.Last()==']' || label[0]=='［' && label.Last()=='］' ||
            label[0]=='【' && label.Last()=='】'))label=label.Substring(1,label.Length-2).Trim();
        return Regex.IsMatch(label,@"^(?:日文(?:简介|簡介|原文)?|(?:简介|簡介)?原文|あらすじ)$");
    }
    // Keep the source intact. Only fold a separate Japanese suffix following a
    // Chinese introduction. One translated name in a paragraph isn't a suffix.
    public static string MainStory(string story,out string original){
        original="";
        if(String.IsNullOrWhiteSpace(story))return "";
        var lines=story.Replace("\r\n","\n").Replace('\r','\n').Trim().Split('\n');
        // Bangumi's [简介原文] is a delimiter, not part of either paragraph.
        // With a heading, assess the whole block so dialogue and short lines survive.
        int marker=Array.FindIndex(lines,OriginalHeading);
        int first=marker>=0?marker:lines.Length;
        if(marker<0){
            while(first>0 && (String.IsNullOrWhiteSpace(lines[first-1]) ||
                Regex.Matches(lines[first-1],@"[\u3041-\u3096]").Count>=3))first--;
        }
        if(first==0 || first==lines.Length)return story;
        string intro=String.Join("\n",lines.Take(first)).Trim();
        string suffix=String.Join("\n",lines.Skip(marker>=0?marker+1:first)).Trim();
        if(Regex.Matches(intro,@"[\u3400-\u9fff]").Count<3 || Regex.Matches(suffix,@"[\u3041-\u3096\u30a1-\u30fa]").Count<3 ||
            Regex.Matches(intro,@"[\u3041-\u3096]").Count>=3)return story;
        original=suffix;return intro;
    }
    public int BroadcastDay;
    public bool HasMetadata;
    [XmlIgnore] public int Weekday {
        get{
            if(BroadcastDay>=1 && BroadcastDay<=7)return BroadcastDay;
            DateTime value;
            if(!DateTime.TryParseExact(Date,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out value))return 0;
            return ((int)value.DayOfWeek+6)%7+1;
        }
    }
    [XmlIgnore] public string DayLabel {get{
        var day=Weekday;
        return day==0?"":"周"+"一二三四五六日"[day-1]+(BroadcastDay==0?"首播":"");
    }}
    [XmlIgnore] public string ShortDate {get{return Date==null || Date.Length!=10?"":Date.Substring(5).Replace("-","/");}}
    string watchLabel="";
    [XmlIgnore] public string WatchLabel {
        get{return watchLabel;}
        set{if(value==watchLabel)return;watchLabel=value;
            if(PropertyChanged!=null)PropertyChanged(this,new PropertyChangedEventArgs("WatchLabel"));}
    }
    static string Fact(Subject s,params string[] keys){
        foreach(var f in s.infobox??new Subject.Info[0]){
            if(f==null || !keys.Contains(f.key))continue;
            string value=f.value as string;
            if(!String.IsNullOrWhiteSpace(value))return value.Trim();
            var list=f.value as System.Collections.IEnumerable;
            if(list==null)continue;
            var names=list.OfType<IDictionary<string,object>>().Where(x=>x.ContainsKey("v")).Select(x=>x["v"] as string)
                .Where(x=>!String.IsNullOrWhiteSpace(x)).Distinct().Take(4);
            value=String.Join("、",names);
            if(value.Length>0)return value;
        }
        return "";
    }
    internal void SetMetadata(Subject s){
        HasMetadata=true;ScoreKnown=true;Rating=s.rating;Labels=ShowLabels.From(s);
        string when=Fact(s,"放送星期","放送曜日","播出星期");
        var day=Regex.Match(when,@"^(?:星期|周|週|礼拜)\s*([一二三四五六日天])(?:$|\s|晚|深夜)");
        BroadcastDay=day.Success?"一二三四五六日".IndexOf(day.Groups[1].Value.Replace("天","日"))+1:0;
        string director=Fact(s,"导演","監督");
        string studio=Fact(s,"动画制作","动画製作","动画制作公司","アニメーション制作");
        Staff=Video.Join("     ·     ",director==""?"":"导演  "+director,studio==""?"":"动画  "+studio);
        var story=Regex.Replace((s.summary??"").Replace("\r","").Trim(),@"\n\s*\n+","\n\n");
        Synopsis=story.Length>5000?story.Substring(0,5000)+"…":story;
    }
    internal void CopyMetadata(Airing from){
        Synopsis=from.Synopsis;Staff=from.Staff;BroadcastDay=from.BroadcastDay;HasMetadata=from.HasMetadata;
        if(from.Labels!=null)from.Labels.KeepMissing(Labels);
        ScoreKnown=from.ScoreKnown;Rating=from.Rating;Labels=from.Labels??Labels;
        if(PropertyChanged!=null)foreach(var property in new[]{"Caption","ScoreText","ScoreHint"})
            PropertyChanged(this,new PropertyChangedEventArgs(property));
    }
}
partial class App {
    Airing airDetail;
    int airDay,airGeneration;
    internal Func<string,string> detailsRequest=Source.Get;
    void SetupAirDetails(){
        for(int i=0;i<=7;i++){
            int day=i;
            UI<RadioButton>("AirDay"+i).Checked+=delegate{
                if(airDay==day)return;
                if(clearingCalendar){airDay=day;return;}
                ChangeSection("SeasonWall",day-airDay);
                airDay=day;ShowCalendar();
            };
        }
        SeasonGrid.AddHandler(Button.ClickEvent,new RoutedEventHandler((o,e)=>{
            var button=e.OriginalSource as Button;
            var item=button==null?null:button.DataContext as Airing;
            if(item==null || !SeasonGrid.Items.Contains(item))return;
            e.Handled=true;
            SeasonGrid.SelectedItem=item;ShowAirDetails();
        }));
        SeasonGrid.PreviewKeyDown+=delegate(object o,KeyEventArgs e){
            if(e.Key==Key.Enter || e.Key==Key.Space){e.Handled=true;if(!e.IsRepeat)ShowAirDetails();}
        };
        Click("AirMore",ShowAirDetails);
        Click("AirClose",()=>CloseAirDetails());
        Click("DetailWatch",()=>ToggleMark("Air",false));
        Click("DetailWant",()=>ToggleMark("Air",true));
        Click("DetailFind",()=>CalendarAction(false));
        UI<Border>("AirBackdrop").MouseLeftButtonDown+=delegate(object o,MouseButtonEventArgs e){CloseAirDetails();e.Handled=true;};
    }
    void CalendarMarks(int first=0){
        if(calendar!=null){
            var identified=db.Marks.Where(m=>m.Series.SubjectId>0).GroupBy(m=>m.Series.SubjectId).ToDictionary(g=>g.Key,g=>g.First());
            var others=db.Marks.Where(m=>m.Series.SubjectId<=0).ToArray();
            foreach(var item in calendar.Shows.Skip(first)){
                WatchMark mark;
                if(!identified.TryGetValue(item.Id,out mark) && others.Length>0){
                    var target=item.ToEntry();mark=others.FirstOrDefault(m=>m.Matches(target));
                }
                item.WatchLabel=mark==null?"":mark.Want?"想看":"在追";
            }
        }
        if(airDetail!=null)MarkLabels("Detail",airDetail.ToEntry());
    }
    void ShowSynopsis(string prefix,TextBlock text,Airing item,string fallback){
        string original;
        string intro=Airing.MainStory(item==null?null:item.Synopsis,out original);
        string votes=item==null?"":item.ScoreHint;
        text.Text=intro.Length>0?intro:fallback;
        var details=UI<Expander>(prefix+"Further");
        details.IsExpanded=false;
        details.Header=original.Length>0?(votes.Length>0?"日文原文与评分详情":"日文原文"):"评分详情";
        details.Visibility=original.Length>0 || votes.Length>0?Visibility.Visible:Visibility.Collapsed;
        Text(prefix+"FurtherText").Text=Video.Join("\n\n",votes,original);
    }
    void ShowAirText(Airing item){
        var e=item.ToEntry();
        SetHeading("DetailTitle",item.Title);
        Text("DetailOriginal").Text=item.Native==item.Title?"":item.Native;
        Text("DetailOriginal").Visibility=String.IsNullOrWhiteSpace(Text("DetailOriginal").Text)?Visibility.Collapsed:Visibility.Visible;
        Text("DetailLine").Text=Video.Join("   ·   ",item.Platform,item.Total>0?"全 "+item.Total+" 集":"",
            String.IsNullOrWhiteSpace(item.Date)?"":item.Date+" 首播",item.BroadcastDay>0?item.DayLabel+"放送":"",item.CalendarLabels.Summary);
        var rating=Text("DetailScore");
        rating.Text=String.IsNullOrEmpty(item.ScoreText)?"":"Bangumi  "+item.ScoreText;
        rating.ToolTip=item.ScoreHint;
        rating.Visibility=rating.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
        Text("DetailStaff").Text=item.Staff??"";
        Text("DetailStaff").Visibility=String.IsNullOrWhiteSpace(item.Staff)?Visibility.Collapsed:Visibility.Visible;
        ShowSynopsis("Detail",Text("DetailStory"),item,!item.HasMetadata?"正在读取简介…":"这部作品还没有公开简介。");
        MarkLabels("Detail",e);
    }
    async void ShowAirDetails(){
        var item=SeasonGrid.SelectedItem as Airing;
        if(item==null || airDetail!=null || choosingSubject || recordAction!=null)return;
        int request=++airGeneration;
        airDetail=item;CloseMenus();CloseHints();QueueCalendarArt();
        var layer=UI<Grid>("AirLayer");
        layer.DataContext=item;
        UI<Grid>("Workspace").IsHitTestVisible=false;
        layer.Visibility=Visibility.Visible;
        ShowAirText(item);
        UI<ScrollViewer>("DetailScroll").ScrollToTop();
        EnterView(UI<Border>("AirSheet"),10,164,.68);
        if(win.IsActive)Btn("AirClose").Focus();
        if(item.HasMetadata && item.ScoreKnown || item.Id<=0 || db.OfflineHints){
            if(!item.HasMetadata)Text("DetailStory").Text="本地番表暂无简介，刷新番表后可查看。";
            return;
        }
        // Older quarter snapshots have covers but no descriptions. Fetch only
        // this explicitly opened subject, and never let a stale reply replace it.
        try{
            var load=detailsRequest;
            var metadata=await Task.Run(()=>{
                var value=new JavaScriptSerializer().Deserialize<Subject>(load("https://api.bgm.tv/v0/subjects/"+item.Id));
                if(value==null || value.id!=item.Id || value.type!=2 || value.nsfw)throw new InvalidOperationException();
                return Airing.From(value);
            });
            if(closing || request!=airGeneration || airDetail!=item)return;
            if(item.Cover==null && !String.IsNullOrWhiteSpace(metadata.Image) && metadata.Image!=item.Image){
                item.Image=metadata.Image;item.ClearArtAttempt();item.NotifyCoverState();QueueCalendarArt();
            }
            item.CopyMetadata(metadata);ShowAirText(item);
            if(calendar!=null && loadingQuarter==0 && calendar.Shows.Contains(item)){
                var cache=AirQuarter.FileFor(SeasonDir,calendar.Year,calendar.Quarter);
                if(System.IO.File.Exists(cache))try{
                    var stamp=System.IO.File.GetLastWriteTimeUtc(cache);
                    calendar.Save(SeasonDir);System.IO.File.SetLastWriteTimeUtc(cache,stamp);
                }catch(System.IO.IOException){}catch(UnauthorizedAccessException){}
            }
        }catch(Exception){
            if(!closing && request==airGeneration && airDetail==item && !item.HasMetadata)Text("DetailStory").Text="简介暂时不可用，可打开 Bangumi 条目查看。";
        }
    }
    void CloseAirDetails(bool focus=true){
        if(airDetail==null)return;
        airDetail=null;airGeneration++;QueueCalendarArt();
        var layer=UI<Grid>("AirLayer");
        layer.Visibility=Visibility.Collapsed;layer.DataContext=null;
        UI<Grid>("Workspace").IsHitTestVisible=true;
        if(focus && win.IsActive){
            var row=SeasonGrid.ItemContainerGenerator.ContainerFromItem(SeasonGrid.SelectedItem) as ListBoxItem;
            if(row!=null)row.Focus();else SeasonGrid.Focus();
        }
    }
}
