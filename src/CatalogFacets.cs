using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

// Optional on older XML. Only keep useful, normalized tags, never the full
// provider response. A disc or a WEB-DL is not a broadcast platform.
public sealed class ShowLabels {
    public string Format,Origin,Themes;
    internal string Summary {get{return Video.Join("  ·  ",Origin,(Themes??"").Replace("|","、"));}}
    internal void KeepMissing(ShowLabels prior){
        if(prior==null)return;
        if(String.IsNullOrWhiteSpace(Origin))Origin=prior.Origin;
        if(String.IsNullOrWhiteSpace(Themes))Themes=prior.Themes;
    }
    internal static readonly string[] Topics={"科幻","奇幻","校园","音乐","日常","恋爱","喜剧","治愈","冒险","动作","悬疑","推理",
        "运动","青春","历史","战争","机战","偶像","美食","旅行","职场","剧情","恐怖","惊悚","异世界","魔法","萌系","百合","家庭","群像",
        "同人","后宫","穿越","玄幻","乙女","武侠","短片集"};
    internal static readonly string[] Formats={"TV","WEB","OVA","剧场版","动态漫画","特别篇","其他","轻小说"};
    internal static readonly string[] Origins={"原创","漫画改","游戏改","小说改","动画改","影视改"};
    static string Normalize(string value){
        switch((value??"").Trim().ToUpperInvariant()){
            case "TV":case "TV动画":return "TV";
            case "WEB":case "ONA":case "网络动画":return "WEB";
            case "OVA":case "OAD":return "OVA";
            case "剧场版":case "劇場版":case "映画":case "MOVIE":return "剧场版";
            case "动态漫画":case "動態漫畫":case "动态漫":return "动态漫画";
            case "特别篇":case "特別篇":case "TV SPECIAL":case "SP":return "特别篇";
            case "原创":case "原創":case "原创动画":return "原创";
            case "漫改":case "漫畫改":case "漫画改编":return "漫画改";
            case "游改":case "遊戲改":case "游戏改编":case "GAL改":case "GALGAME改":case "手游改":return "游戏改";
            case "轻改":case "輕改":case "轻小说改":case "輕小說改":case "小说改编":case "小説改":case "小說改":case "轻小说改编":return "小说改";
            case "动画改编":case "動畫改":return "动画改";
            case "真人改":case "电影改":case "电视剧改":case "影视改编":return "影视改";
            case "搞笑":return "喜剧";
            case "战斗":case "戰鬥":case "動作":return "动作";
            case "後宮":return "后宫";
            case "武俠":return "武侠";
            case "機戰":return "机战";
            case "懸疑":return "悬疑";
            case "冒險":return "冒险";
            case "異世界":return "异世界";
            case "輕小說改編":return "小说改";
            case "校園":return "校园";
            case "音樂":return "音乐";
            case "戀愛":return "恋爱";
            default:return (value??"").Trim();
        }
    }
    static string Unique(IEnumerable<string> tags,string[] options){
        var inSet=tags.Intersect(options).Take(2).ToArray();
        return inSet.Length==1?inSet[0]:null;
    }
    internal static ShowLabels From(Subject item){
        var meta=(item.meta_tags??new string[0]).Select(Normalize).Distinct().ToArray();
        var top=(item.tags??new Subject.Tag[0]).Where(t=>t!=null).Select(t=>Normalize(t.name)).Distinct().ToArray();
        string form=Normalize(item.platform);
        if(meta.Contains("动态漫画") || top.Contains("动态漫画"))form="动态漫画";
        else if(!Formats.Contains(form) || form=="其他")form=Unique(meta,Formats)??(form=="其他"?"其他":null);
        string origin=meta.Intersect(Origins).Any()?Unique(meta,Origins):Unique(top,Origins);
        var themes=Topics.Intersect(meta.Concat(top)).ToArray();
        return new ShowLabels{Format=form,Origin=origin,Themes=themes.Length==0?null:String.Join("|",themes)};
    }
    internal int Detail {get{return (Format==null?0:1)+(Origin==null?0:1)+(Themes==null?0:1);}}
}
public partial class Airing {
    public ShowLabels Labels;
    // A 4.0 quarter can have a platform and no tags. Never infer its origin or genre from the title.
    internal ShowLabels CalendarLabels {
        get {
            if(Labels!=null && !String.IsNullOrWhiteSpace(Labels.Format))return Labels;
            var fallback=ShowLabels.From(new Subject{platform=Platform});
            if(fallback.Format==null && !String.IsNullOrWhiteSpace(Platform))fallback.Format="其他";
            if(Labels!=null){fallback.Origin=Labels.Origin;fallback.Themes=Labels.Themes;}
            return fallback;
        }
    }
}
public partial class Entry {
    public ShowLabels Labels;
}

// Evaluate all groups against the same season. Multi-select within a group is OR.
internal sealed class FacetSelection {
    internal const string Form="分类",Origin="来源",Theme="题材",Year="年份",Unknown="未标注";
    internal static readonly string[] Groups={Form,Origin,Theme,Year};
    internal readonly Dictionary<string,HashSet<string>> Selected=Groups.ToDictionary(k=>k,k=>new HashSet<string>());
    internal IEnumerable<string> Values {get{return Groups.SelectMany(k=>Selected[k].OrderBy(x=>x).Select(x=>x==Unknown?k+"未标":x));}}
    internal bool Active {get{return Selected.Values.Any(group=>group.Count!=0);}}
    internal void Clear(){foreach(var group in Selected.Values)group.Clear();}
    internal void Choose(string group,string value,bool use){
        if(use)Selected[group].Add(value);else Selected[group].Remove(value);
    }
    static string YearOf(string date){
        return Regex.IsMatch(date??"",@"^[12]\d{3}(?:-|$)")?date.Substring(0,4):Unknown;
    }
    internal static IEnumerable<string> Options(string key,ShowLabels labels,string date){
        string value=key==Year?YearOf(date):labels==null?null:key==Form?labels.Format:key==Origin?labels.Origin:labels.Themes;
        return String.IsNullOrWhiteSpace(value)?new[]{Unknown}:value.Split('|');
    }
    internal bool Accept(ShowLabels labels,string date,string except=null){
        foreach(var key in Groups){
            var group=Selected[key];if(group.Count==0 || key==except)continue;
            if(group.Overlaps(Options(key,labels,date)))continue;
            int year;
            if(key==Year && Int32.TryParse(YearOf(date),out year) &&
                (year<DateTime.Today.Year && group.Contains("往年") || year>DateTime.Today.Year && group.Contains("未来")))continue;
            return false;
        }
        return true;
    }
    internal IEnumerable<string> Choices(string group,IEnumerable<Entry> items,bool watch){
        IEnumerable<string> values;
        if(group==Form)values=ShowLabels.Formats.Where(x=>watch || x!="轻小说");
        else if(group==Origin)values=ShowLabels.Origins;
        else{
            var seen=items.SelectMany(e=>Options(group,e.Labels,e.AirDate)).Where(x=>x!=Unknown).Distinct();
            values=group==Year?new[]{"往年","未来"}.Concat(seen.Concat(new[]{DateTime.Today.Year.ToString()}).OrderByDescending(y=>y)):
                new[]{"科幻","校园","音乐","日常"}.Concat(seen);
        }
        return values.Concat(Selected[group]).Concat(new[]{Unknown}).Distinct();
    }
}

internal sealed class FacetIndex {
    readonly Dictionary<int,Entry> subjects;
    readonly ILookup<string,Entry> titles;
    readonly FacetSelection selection;
    internal readonly List<Entry> Items;
    internal FacetIndex(FacetSelection selection,IEnumerable<Entry> entries){
        this.selection=selection;
        Items=entries.Where(e=>e!=null && !e.Novel && !String.IsNullOrWhiteSpace(e.Title)).ToList();
        subjects=Items.Where(e=>e.SubjectId>0).GroupBy(e=>e.SubjectId).ToDictionary(g=>g.Key,g=>MostDetailed(g));
        titles=Items.SelectMany(e=>e.LocalKeys.Select(key=>new {key,e})).ToLookup(x=>x.key,x=>x.e);
    }
    static Entry MostDetailed(IEnumerable<Entry> entries){
        var rows=entries.ToList();
        if(rows.Where(e=>e.SubjectId>0).Select(e=>e.SubjectId).Distinct().Take(2).Count()>1)return null;
        return rows.OrderByDescending(e=>e.TagUpdatedUtc).ThenByDescending(e=>e.Labels==null?0:e.Labels.Detail).ThenByDescending(e=>!String.IsNullOrEmpty(e.AirDate)).FirstOrDefault();
    }
    static bool ExactName(string name,string title){
        return String.Equals((name??"").Normalize(System.Text.NormalizationForm.FormKC).Trim(),
            title.Normalize(System.Text.NormalizationForm.FormKC).Trim(),StringComparison.OrdinalIgnoreCase);
    }
    static Entry BestTitle(List<Entry> options,string title){
        // Punctuation can distinguish a sequel. Never pick the first of two different IDs.
        if(options.Where(e=>e.SubjectId>0).Select(e=>e.SubjectId).Distinct().Take(2).Count()<2)return MostDetailed(options);
        options=options.Where(e=>e.SubjectId>0).ToList();
        var direct=options.Where(e=>ExactName(e.DisplayTitle,title)).ToList();
        if(direct.Count>0)return MostDetailed(direct);
        var exact=options.Where(e=>e.Names.Any(n=>ExactName(n,title))).ToList();
        return MostDetailed(exact.Count==0?options:exact);
    }
    internal Entry Find(Entry entry){
        Entry selected;
        if(entry.SubjectId>0)subjects.TryGetValue(entry.SubjectId,out selected);
        else selected=BestTitle(entry.LocalKeys.SelectMany(key=>titles[key]).Where(e=>e.Number==entry.Number).ToList(),entry.DisplayTitle);
        return selected;
    }
    internal bool Matches(Entry entry){
        if(entry.Novel)return selection.Accept(new ShowLabels{Format="轻小说"},entry.AirDate);
        var selected=Find(entry);
        return selection.Accept(selected==null || selected.Labels==null?entry.Labels:selected.Labels,
            selected==null || String.IsNullOrEmpty(selected.AirDate)?entry.AirDate:selected.AirDate);
    }
    static Entry MovieTags(IEnumerable<Entry> candidates,string title,bool series){
        var films=candidates.Where(e=>e.Labels!=null && e.Labels.Format=="剧场版" &&
            e.Names.Any(n=>ExactName(n,title))).GroupBy(e=>e.SubjectId).Select(MostDetailed).ToList();
        if(films.Count<2)return films.FirstOrDefault();
        if(!series)return null;
        // A set of films can share one local shelf. Retain only common tags,
        // never the first title's date, origin or ID for the entire collection.
        var first=films[0].Labels;
        var common=(first.Themes??"").Split('|').Where(t=>films.All(e=>(e.Labels.Themes??"").Split('|').Contains(t)));
        return new Entry{Labels=new ShowLabels{Format="剧场版",Themes=String.Join("|",common),
            Origin=films.All(e=>e.Labels.Origin==first.Origin)?first.Origin:null}};
    }
    internal Entry Find(Work work,Work.Section section){
        if(work.Bookmark!=null)return Find(work.Bookmark.Series);
        var related=titles[work.Rows[0].Key];
        if(section.Films){
            var movieIds=work.Rows.Where(v=>v.IsFilm && v.CatalogId>0).Select(v=>v.CatalogId).Distinct().Take(2).ToList();
            Entry exact;
            if(movieIds.Count==1 && work.Rows.Where(v=>v.IsFilm).All(v=>v.CatalogId==movieIds[0]) &&
                subjects.TryGetValue(movieIds[0],out exact) && exact.Labels!=null && exact.Labels.Format=="剧场版")return exact;
            var movie=MovieTags(related,work.Title,work.Rows.Count(v=>v.IsFilm)>1);
            return movie??new Entry{Labels=new ShowLabels{Format="剧场版"}};
        }
        string season=section.Season.ToString();
        var ids=work.Rows.Where(v=>!v.IsFilm && v.CatalogId>0 && Math.Max(1,v.Season)==section.Season).Select(v=>v.CatalogId).Distinct().Take(2).ToArray();
        if(ids.Length>1)return null;
        Entry link=null;
        if(ids.Length>0)subjects.TryGetValue(ids[0],out link);
        else{
            var options=related.Where(e=>e.Number==season && (e.Labels==null || e.Labels.Format!="剧场版")).ToList();
            var main=options.Where(e=>e.Labels!=null && (e.Labels.Format=="TV" || e.Labels.Format=="WEB")).ToList();
            link=BestTitle(main.Count>0?main:options,work.Title);
            // Older scans may have mistaken a number in a film title for an
            // episode. Never transfer film tags to a run of numbered episodes.
            if(options.Count==0 && work.Sections.Count==1 && section.Season==1){
                var primary=work.Rows.Where(v=>String.IsNullOrEmpty(v.Extra)).ToList();
                if(primary.Count>0 && (primary.All(v=>v.Ep==0) || primary.Count==1)){
                    var film=MovieTags(related,work.Title,false);
                    if(film!=null && (primary[0].Ep<=1 || film.Names.Any(n=>Regex.IsMatch(n,@"(?<!\d)"+primary[0].Ep+@"(?!\d)"))))link=film;
                }
            }
        }
        return link;
    }
    internal bool Matches(Work work,Work.Section section){
        if(work.Bookmark!=null)return Matches(work.Bookmark.Series);
        var link=Find(work,section);
        return selection.Accept(link==null?null:link.Labels,link==null?null:link.AirDate);
    }
}
