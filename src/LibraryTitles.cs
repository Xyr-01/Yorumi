using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

// Only resolve exact aliases. Keep short, ambiguous initials out of global title matching.
internal static class LibraryTitles {
    const string Eupho="吹响吧！上低音号";
    static readonly Dictionary<string,string> names=new Dictionary<string,string>();
    static LibraryTitles(){
        Register(Eupho,"京吹","吹響吧！上低音號","响け！ユーフォニアム","響け！ユーフォニアム","Hibike! Euphonium","Sound! Euphonium");
        Register("DARLING in the FRANXX","DitF","DarliFra","ダーリン・イン・ザ・フランキス","国家队","比翼之吻");
    }
    static void Register(string canonical,params string[] variants){
        foreach(var term in variants.Concat(new[]{canonical}))names[Entry.Norm(term)]=canonical;
    }
    internal static string Canonical(string title){
        string known;
        return names.TryGetValue(Entry.Norm(title),out known)?known:title;
    }
    internal static void Expand(HashSet<string> keys){
        if(!keys.Any(names.ContainsKey))return;
        var groups=new HashSet<string>(keys.Where(names.ContainsKey).Select(x=>names[x]));
        foreach(var pair in names)if(groups.Contains(pair.Value))keys.Add(pair.Key);
    }
    static readonly Regex FilmMarker=new Regex(@"(?i)[剧劇][场場](?:版|[总總][集编編]篇)|特[別别]上映版|映画版?|(?<![a-z])(?:the[ ._-]+movie|movies?|gekijou?ban|eiga)(?![a-z])");
    static readonly Regex Noise=new Regex(@"(?i)[\[【][^\]】]*[\]】]|\s*[\(（]?(?:BDRip|BDRemux|Blu-ray|WEB-?DL|[1-4]\d{3}p|720p|HEVC|[xh]26[45]|FLAC|AAC)\b.*$");
    // https://anime-eupho.com/news/?pageID=26  Titles only, never movie sequence numbers.
    static readonly Dictionary<string,Regex> films=new Dictionary<string,Regex>{
        {"欢迎来到北宇治高中吹奏乐部",new Regex("北宇治高校吹奏[楽乐樂]部へようこそ|欢迎来到北宇治|歡迎來到北宇治|kitaujikoukousuisougakubuheyoukoso|kitaujikokosuisogakubueyokoso|welcometothekitauji")},
        {"想要传达的旋律",new Regex("届けたいメロディ|想要传达的旋律|想传达的旋律|想要傳達的旋律|todoketaimelo[d]+y|todoketaimerodi|maythemelodyreachyou")},
        {"誓言的终章",new Regex("誓いのフィナーレ|誓言的[终終]章|誓[约約]的[终終]章|chikainofinale|chikainofinaare|ouroath")},
        {"利兹与青鸟",new Regex("リズと青い鳥|利[兹茲]与青鸟|莉兹与青鸟|リズと青い[鸟鳥]|li[zs]toaoitori|rizutoaoitori|lizandthebluebird")},
        {"合奏比赛",new Regex("アンサンブルコンテスト|合奏[比赛競賽]{2}|ensemblecontest")}
    };
    static string EuphoFilm(string title){
        var found=films.Where(f=>f.Value.IsMatch(title)).Select(f=>f.Key).Take(2).ToList();
        return found.Count==1?found[0]:null;
    }
    internal static readonly Regex MixedPackage=new Regex(@"(?i)(?:[+＆&]\s*(?:movies?|[剧劇][场場]版|映画)|(?:movies?|[剧劇][场場]版|映画)\s*[+＆&]|S\d+\s*[-~]\s*S?\d+.*movie)");
    static readonly Regex Generic=new Regex(@"(?i)^(?:正片|本[篇編]|movie|part|vol|disc|cd|main|s\d+e?|season|第\s*\d+[季期]|[IVX]{1,5}|BD|WEB|SPs?|TV|4K|[0-9]{3,4}p)?[ ._-]*\d*$");
    static readonly Regex Extras=new Regex(@"(?i)主題歌|取材地実景映像|劇伴|Making Of|Music Video|特報|ノンテロップ|(?:^|[\[ ._-])(?:Lite|Summary|Trailer|NCOP|NCED|PV|CM)(?![a-z])");
    static readonly char[] Trim={' ',':','：','-','_','.','～','~','!','！','·','－','—','「','」'};
    static string Caption(string raw,string series){
        string value=Noise.Replace(Regex.Replace(raw??"", @"(?i)\([0-9a-f]{8}\)\s*$",""),"").Trim(Trim);
        value=FilmMarker.Replace(value," ").Trim(Trim);
        string prefix=series.Trim(Trim);
        if(prefix.Length>0 && value.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)){
            var tail=value.Substring(prefix.Length);
            if(tail.Length==0 || Trim.Contains(tail[0]))value=tail.Trim(Trim);
        }
        if(value.Length>75 || Generic.IsMatch(value) || Entry.Norm(value)=="" ||
            Regex.IsMatch(value,@"(?i)^(?:\d{4}[ ._-]*)?(?:S\d+)?E\d+$|[\\/\[\]【】]|^(?:Ma10p|Hi10p|x26[45]|HDR\d*|4K[_. -])|[+＆&]\s*(?:OVA|SP|TV|BD)"))return null;
        return value;
    }
    static string MovieCaption(Video row,string folder,string stem){
        var raw=(folder??"").Split('\\').Reverse().Concat(new[]{row.Arc}).FirstOrDefault(a=>
            !String.IsNullOrEmpty(a) && !MixedPackage.IsMatch(a) && Caption(a,row.Series)!=null);
        var arc=Caption(raw,row.Series);
        var chapter=Regex.Match(stem,@"[\[【]\d{1,3}[\]】]\s*[\[【]([^\]】]+)[\]】]");
        string subtitle=chapter.Success?Caption(chapter.Groups[1].Value,row.Series):null;
        if(subtitle!=null)return subtitle;
        if(arc!=null && (raw.StartsWith(row.Series.Trim(Trim),StringComparison.OrdinalIgnoreCase) ||
            Regex.IsMatch(arc,@"[\u3400-\u9fff]")))return arc;
        var clean=Noise.Replace(stem,"");
        var marker=FilmMarker.Match(clean);
        string suffix=marker.Success?Caption(clean.Substring(marker.Index+marker.Length),row.Series):null;
        if(suffix!=null)return suffix;
        if(arc!=null)return arc;
        var label=Caption(stem,row.Series);
        if(!marker.Success && label!=null && (Regex.IsMatch(label,@"[\u3400-\u9fff]") || Regex.IsMatch(label,@"(?i)\bRe(?:[：:]Re)*[：:]*$")))return label;
        return row.Series;
    }
    internal static void SetFilm(Video row,string title){
        row.Extra="剧场版："+(String.IsNullOrWhiteSpace(title)?row.Series:title.Trim());
        row.Ep=row.OriginalEp=0;
    }
    internal static bool ProbeCandidate(Video row){
        return !row.IsBook && !String.IsNullOrWhiteSpace(row.FileName) && row.DurationSeconds<=0 &&
            (row.IsFilm || row.Ep==0 && row.Extra==null) &&
            Regex.IsMatch(row.FileName,@"(?i)\.(?:mkv|webm|mp4|m4v|mov)$");
    }
    internal static void CheckFilmHeader(Video row){
        if(!ProbeCandidate(row))return;
        try{
            if((File.GetAttributes(row.FileName)&(FileAttributes.Offline|FileAttributes.ReparsePoint))!=0)return;
            int seconds;
            string title=null;
            using(var f=new FileStream(row.FileName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                if(Regex.IsMatch(row.FileName,@"(?i)\.(mkv|webm)$"))title=Tracks.SegmentInfo(f,out seconds);
                else seconds=Tracks.MovieSeconds(f);
            }
            row.DurationSeconds=seconds;
            if(row.Series==Eupho && !String.IsNullOrWhiteSpace(title)){
                string name=EuphoFilm(Entry.Norm(title));
                if(name!=null)SetFilm(row,name);
            }
            Identify(row,row.Arc);
        }catch(InvalidDataException){}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal static void Identify(Video row,string folder){
        if(row.IsBook || String.IsNullOrEmpty(row.Series) || row.Extra!=null && row.Extra!="特别篇 / 电影")return;
        string stem=Path.GetFileNameWithoutExtension(row.FileName);
        string dirs=String.Join("\\",(folder??"").Split('\\').Where(x=>!MixedPackage.IsMatch(x)));
        string evidence=dirs+"\\"+stem;
        if(Extras.IsMatch(stem)){row.Extra="特典";row.Ep=0;return;}
        string name=null;
        if(row.Series==Eupho || Regex.IsMatch(evidence,@"(?i)吹[响響]吧|響け|Hibike[!. _-]+Euphonium|Sound[!. _-]+Euphonium|京吹"))
            name=EuphoFilm(Entry.Norm(evidence));
        bool movie=FilmMarker.IsMatch(stem) || FilmMarker.IsMatch(dirs) || FilmMarker.IsMatch(row.Series);
        if(name==null && !movie){
            if(Regex.IsMatch(stem,@"^\s*正片[ ._-]*\d{1,3}\s*$"))row.Ep=0;
            // A long unnumbered feature can stand on its own. Respect series markers and specials.
            if(row.DurationSeconds<3600 || row.Ep>0 || row.Extra!=null ||
                Regex.IsMatch(stem,@"(?i)(?:S\d+E|EP|第)\d+|\d+\s*[-~]\s*\d+|(?:^|[\[ ._-])(?:OVA|OAD|SP|TV|EX)(?![a-z])|特别篇|特別篇|总集篇"))return;
        }
        SetFilm(row,name??MovieCaption(row,dirs,stem));
    }
    internal static void FromScan(Video v,string dirs){
        string series=v.Series;
        if(String.IsNullOrWhiteSpace(series))return;
        if(v.Extra==null && (Video.BonusDirectory.IsMatch((dirs??"")+"\\") ||
            !String.IsNullOrWhiteSpace(v.FileName) && Video.BonusDirectory.IsMatch(Path.GetFileName(Path.GetDirectoryName(v.FileName))+"\\"))){
            v.Extra="特典";v.Ep=0;
        }
        // Common release folders wrap the work name in [team] and [spec]
        // labels. Strip those only when what remains is an exact known alias.
        if(series.StartsWith("[") || series.StartsWith("【")){
            string plain=Noise.Replace(series,"").Trim();
            string candidate=Entry.BaseTitle(plain,Video.GetSeason(plain).ToString());
            if(names.ContainsKey(Entry.Norm(candidate)))series=plain;
        }
        int n=Video.GetSeason(series);
        if(n>0){
            string core=Entry.BaseTitle(series,n.ToString());
            if(core!=series){
                if(v.Season<=0)v.Season=n;
                series=core;
            }
        }
        v.SetSeries(Canonical(series));
        Identify(v,dirs);
    }
    // Subscriptions can explicitly link alternative spellings. Do not collapse
    // homonyms that were attached to different works or manually edited.
    internal static void Resolve(Library db,List<Video> rows){
        var identities=db.Items.Concat(db.Marks.Select(m=>m.Series)).Where(e=>e!=null && !e.Novel && !String.IsNullOrWhiteSpace(e.Title)).ToList();
        var byTitle=identities.SelectMany(e=>e.LocalKeys.Select(k=>new{Key=k,Item=e})).ToLookup(p=>p.Key,p=>p.Item);
        var aliases=identities.Where(e=>e.Names.Length>1)
            .SelectMany(e=>e.LocalKeys.Select(k=>new{Key=k,Name=Canonical(Entry.BaseTitle(e.DisplayTitle,e.Number))}))
            .GroupBy(p=>p.Key).Where(g=>g.Select(p=>Entry.Norm(p.Name)).Distinct().Count()==1)
            .ToDictionary(g=>g.Key,g=>g.First().Name);
        var fixedPaths=new HashSet<string>(db.Edits.Select(c=>c.FileName),Intake.Paths);
        var fixedNames=new HashSet<string>(db.Renamed.Where(r=>!r.Novel).SelectMany(r=>new[]{r.Key,Entry.Norm(r.Title)}));
        foreach(var row in rows){
            if(row.IsBook || fixedPaths.Contains(row.FileName) || fixedNames.Contains(row.Key))continue;
            if(String.IsNullOrWhiteSpace(row.Series))row.SetSeries(Path.GetFileNameWithoutExtension(row.FileName));
            FromScan(row,row.Arc);
            string linked;
            if(!aliases.TryGetValue(row.Key,out linked) || row.Series==linked || fixedNames.Contains(Entry.Norm(linked)))continue;
            var subjects=byTitle[row.Key].Where(e=>e.Number==Math.Max(1,row.Season).ToString() && e.SubjectId>0)
                .Select(e=>e.SubjectId).Distinct().Take(2).ToArray();
            if(subjects.Length>1 || row.CatalogId>0 && (subjects.Length!=1 || row.CatalogId!=subjects[0]))continue;
            row.SetSeries(linked);
        }
    }
}
public partial class Video {
    public bool IsFilm {get{return !IsBook && Extra!=null && Extra.StartsWith("剧场版");}}
}
public partial class Work {
    public string CardCount {get{
        if(Novel || Bookmark!=null)return CountText;
        if(Seasons.Length==1 && CountText.EndsWith(" 集"))return "1 季  ·  "+CountText;
        return CountText;
    }}
    internal int SectionFor(Video row){
        if(row==null)return 0;
        return Sections.FindIndex(s=>row.IsFilm?s.Films:!s.Films && s.Season==Math.Max(1,row.Season) &&
            (s.Arc==null || s.Arc==(row.Arc??"")));
    }
}
