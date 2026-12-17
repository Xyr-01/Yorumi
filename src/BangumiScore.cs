using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Serialization;

// Use the aggregate attached to this exact subject. Keep an absent score blank.
public sealed class BangumiScore {
    public double score {get;set;}
    public int total {get;set;}
    public int rank {get;set;}
    [XmlIgnore] public bool Available {get{return total>0 && score>0 && score<=10;}}
    [XmlIgnore] public string Value {get{return Available?score.ToString("0.0",CultureInfo.InvariantCulture):"";}}
    [XmlIgnore] public string Stars {get{return Available?"★ "+Value:"";}}
    [XmlIgnore] public string Label {get{return Available?"Bangumi  "+Value+"   ·   "+total.ToString("N0",CultureInfo.InvariantCulture)+" 人评分":"";}}
    [XmlIgnore] public string Hint {get{return Label+(Available && rank>0?"   ·   #"+rank:"");}}
}
public partial class Airing {
    public BangumiScore Rating;
    public bool ScoreKnown;
    [XmlIgnore] public string ScoreText {get{return Rating==null?"":Rating.Stars;}}
    [XmlIgnore] public string ScoreHint {get{return Rating==null?"":Rating.Hint;}}
}
partial class App {
    readonly Dictionary<string,Airing> libraryRatings=new Dictionary<string,Airing>();
    int scoreVersion;
    internal Func<Entry,Airing> scoreRequest=FindScore;
    internal static Subject MatchScore(Entry entry,IEnumerable<Subject> options){
        var keys=entry.Names.Select(Entry.Norm).Where(x=>x.Length>0).ToArray();
        var matches=options.Where(s=>s!=null && s.id>0 && !s.nsfw && s.type==2 &&
            (entry.SubjectId>0?s.id==entry.SubjectId:s.Season.ToString()==entry.Number &&
                s.Titles().Any(t=>!String.IsNullOrEmpty(t) && keys.Contains(Entry.Norm(t))))).ToList();
        if(entry.Labels!=null && entry.Labels.Format=="剧场版")matches=matches.Where(s=>ShowLabels.From(s).Format=="剧场版").ToList();
        else if(matches.Count>1 && entry.SubjectId==0)matches=matches.Where(s=>s.platform=="TV" || s.platform=="WEB").ToList();
        return matches.Count==1?matches[0]:null;
    }
    static Airing FindScore(Entry entry){
        Subject match;
        if(entry.SubjectId>0){
            var row=new JavaScriptSerializer().Deserialize<Subject>(Source.Get("https://api.bgm.tv/v0/subjects/"+entry.SubjectId));
            match=MatchScore(entry,new[]{row});
        }else{
            if(entry.DisplayTitle.Length>64 || Regex.IsMatch(entry.DisplayTitle,@"[\\/@]|(?i)\b(?:mkv|mp4|x265|FLAC|BDRip)\b"))return null;
            match=MatchScore(entry,Subject.Find(entry.DisplayTitle,false));
        }
        return match==null?null:Airing.From(match);
    }
    void PutRating(Airing show){
        var score=show==null?null:show.Rating;
        var badge=UI<Border>("LibraryScore");
        bool valid=score!=null && score.Available;
        badge.Visibility=valid?Visibility.Visible:Visibility.Collapsed;
        Text("LibraryScoreLabel").Text=valid?score.Stars:"";
        badge.ToolTip=valid?score.Hint:null;
        if(Current==null || Current.Bookmark==null)return;
        var entry=Current.Bookmark.Series;
        var date=show==null?entry.AirDate:show.Date;
        int count=show!=null && show.Total>0?show.Total:entry.Total;
        var line=Video.Join("  ·  ",show==null?"":show.Platform,count>0?"全 "+count+" 集":"",
            String.IsNullOrEmpty(date)?"":date+" 首播",show!=null && show.BroadcastDay>0?show.DayLabel+"放送":"");
        Text("WatchLine").Text=line.Length>0?line:"本地暂无剧集";
        ShowSynopsis("Watch",Text("WatchIntro"),show,"下载完成后，可以在这里选集播放。");
        UI<ScrollViewer>("WatchNotes").ScrollToTop();
    }
    // No per-tile network calls. Reuse the open calendar and previous choices
    // first. Only an active, stable library selection can trigger a lookup.
    async void ShowRating(Entry item){
        int version=++scoreVersion;
        PutRating(null);
        if(item==null || item.Novel || Current==null)return;
        var selection=Current;
        var key=item.SubjectId>0?"#"+item.SubjectId:Entry.Norm(item.DisplayTitle)+"/"+item.Number;
        var air=calendar==null || item.SubjectId<=0?null:calendar.Shows.FirstOrDefault(s=>s.Id==item.SubjectId);
        if(air!=null && air.ScoreKnown){PutRating(air);return;}
        Airing result;
        if(libraryRatings.TryGetValue(key,out result)){PutRating(result);return;}
        if(!Works.IsVisible)return;
        var lookup=new Entry{Title=item.Title,Number=item.Number,SubjectId=item.SubjectId};
        try{
            DateTime premiere;
            if(item.SubjectId>0 && DateTime.TryParseExact(item.AirDate,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out premiere)){
                string dir=SeasonDir;
                var cached=await Task.Run(()=>AirQuarter.Load(dir,premiere.Year,1+(premiere.Month-1)/3));
                if(closing || version!=scoreVersion || selection!=Current)return;
                var saved=cached==null?null:cached.Shows.FirstOrDefault(s=>s.Id==item.SubjectId && s.ScoreKnown);
                if(saved!=null){
                    PutRating(saved);
                    if(db.OfflineCovers || db.OfflineHints){libraryRatings[key]=saved;return;}
                }
            }
            if(db.OfflineCovers || db.OfflineHints)return;
            await Task.Delay(580);
            if(closing || version!=scoreVersion || !Works.IsVisible || db.OfflineCovers || db.OfflineHints || selection!=Current)return;
            var read=scoreRequest;
            result=await Task.Run(()=>read(lookup));
            if(closing || version!=scoreVersion || selection!=Current)return;
            if(libraryRatings.Count>=300)libraryRatings.Clear();
            libraryRatings[key]=result;
            PutRating(result);
        }catch(Exception){ /* A missing optional rating must never block playback. */ }
    }
    void SetupRatings(){
        Works.IsVisibleChanged+=delegate{
            if(Works.IsVisible && Current!=null && Seasons.SelectedIndex>=0)ShowRating(Current.Sections[Seasons.SelectedIndex].Films?null:CurrentEntry());
            else scoreVersion++;
        };
    }
}
