using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Serialization;

public partial class Video {
    string key;
    internal void SetSeries(string name){Series=name;key=null;}
    [XmlIgnore] public string Key {get{return key??(key=Entry.Norm(Series??""));}}
    public static string RootOf(string path){
        var m=Regex.Match(path,@"(?i)^.*?\\(?:番剧下载|番劇下載|番剧|番劇|动画|動漫|动漫|轻小说|輕小說|anime|light novels?)\\");
        return m.Success?m.Value.TrimEnd('\\'):null;
    }
    static readonly Regex ExtraTag=new Regex(@"(?i)(?:^|[\[【 ._\\-])(?:NC(?:OP|ED)|OP|ED|PV|CM|SP|Menu|Extras?|Bonus|Trailers?|Creditless|Specials?|映像特典|特典|花絮|WEB予告|予告|预告|片头|片尾)(?![a-z])");
    // Some disc sets put dozens of numbered mini-features in an SPs folder.
    // Only a full path segment is a signal. "TV + SPs" is a mixed pack.
    internal static readonly Regex BonusDirectory=new Regex(@"(?i)(?:^|[\\/])(?:SPs|Specials?|Extras?|Bonus|映像特典|特典)[\\/]");
    internal static readonly Regex MiniTheater=new Regex(@"(?i)小[剧劇][场場]|迷你(?:[动動]画|[剧劇][场場])|ミニ(?:アニメ|劇場)|(?<![a-z])mini[ ._-]*(?:theat(?:er|re)|anime)(?![a-z])");
    static readonly Regex SeasonFolder=new Regex(@"(?i)(?:^|\s)(VIII|VII|VI|IV|V|III|II|I)(?:$|[\s.])");
    static readonly Regex Metadata=new Regex(@"(?i)\.(?:ass|srt|ssa|sub|sup|idx|vtt|cue|mkv|mp4|nfo)(?:\(\d+\))?\.txt$|(?:^|\\)(?:readme|说明|下载说明|必读|字幕说明|免责声明|校验|staff|fonts?)\b");
    // A labelled episode is stronger evidence than an earlier bracketed number
    // in a series name. Keep ranges together and never parse "第 2 季" as EP02.
    static readonly Regex MarkedNumber=new Regex(@"(?i)(?:S\d{1,3}[ ._-]*E|(?<![a-z])(?:EP?|Episode)[ ._-]*|第\s*(?=\d{1,3}(?:\.\d+)?\s*[话話集])|(?<!\d)\s[-–—]\s+|(?<=\s[1-9])\s[-–—]\s+(?=0\d|\d{2,3}\s*[\[【(])|(?:S\d{1,3}|第\s*\d+\s*[季期])\s*[-–—]\s+)(\d{1,3}(?:\.\d{1,2})?)(?:\s*[-~～–]\s*E?(\d{1,3}))?(?=$|[. +_\]】()话話集]|[-–—]\s*[\[【(]|[\[【「]|TV|v\d|END|全集)");
    // Preserve offsets used by callers, but never read the suffix of a CRC as E123.
    internal static readonly Regex Checksum=new Regex(@"(?i)(?<![a-z0-9])[0-9a-f]{8}(?![a-z0-9])");
    static string WithoutChecksum(string name){return Checksum.Replace(name,"________");}
    internal static Match MarkedEpisode(string name){
        var number=MarkedNumber.Match(WithoutChecksum(name));
        return number.Success && number.Groups[1].Value!="480" && number.Groups[1].Value!="720"?number:Match.Empty;
    }
    public static Video Describe(string path,string root){
        var v=Basic(path);string stem=Path.GetFileNameWithoutExtension(path).Normalize(NormalizationForm.FormKC);
        string known=RootOf(path);
        if(known!=null)root=known;
        var bits=(root!=null && path.StartsWith(root.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase)
            ?path.Substring(root.TrimEnd('\\').Length+1):Path.GetFileName(path)).Split('\\');
        string first=bits.Length>1?bits[0]:"";
        string legacy=Intake.LegacyTitle(first);
        if(legacy!=null)first=legacy;
        bool anime=root!=null && Regex.IsMatch(root,@"(?i)\\(?:番剧|番劇|动画|動漫|动漫|anime)$");
        if(v.IsBook){
            if(Metadata.IsMatch(path) || (anime && !Regex.IsMatch(path,@"(?i)\.(epub|azw3|mobi)$")))return null;
            BookName(v,first,stem);
            if(Regex.IsMatch(first,@"(?i)^Kindle(?:\s*用)?$|^(?:EPUB|TXT|PDF|电子书)$")){
                string name=stem.TrimEnd(' ','-','_','.');
                if(String.IsNullOrEmpty(v.Volume) || v.Series==first){v.Series=name;v.Volume="";}
                if(Entry.Norm(name)=="游戏人生nogamenolife")v.Series="游戏人生";
            }
            if(bits.Length>=3 && Regex.IsMatch(bits[bits.Length-2],@"^(外传|外傳)$") && !v.Series.Contains("外传"))v.Series+=" · 外传";
            var story=Regex.Match(stem,@"(?i)番外|短篇集?|IF线|IF線|特典|SSS|合集|合订本|合訂本|上册|下册|上冊|下冊|(?<=卷\s)[上下](?=$|\s)");
            if(story.Success){v.Extra=story.Value;v.Volume="";}
            if(v.Extra=="合集" && v.Series==stem){
                var suffix=Regex.Match(stem,@"^(.+?)\s+合集(?:\s+繁体)?$");
                if(suffix.Success)v.Series=suffix.Groups[1].Value.TrimEnd();
            }
            return v;
        }
        string dirs=String.Join("\\",bits.Skip(1).Take(Math.Max(0,bits.Length-2)));
        // A release folder titled "全集+特典" does not make every episode a bonus.
        string tags=String.Join("\\",dirs.Split('\\').Where(d=>!LibraryTitles.MixedPackage.IsMatch(d) && !Regex.IsMatch(d,@"[\[【].*[\]】].*[\[【]")));
        bool extra=ExtraTag.IsMatch(tags+"\\"+stem) || BonusDirectory.IsMatch(String.Join("\\",bits));
        var special=Regex.Match(tags+"\\"+stem,@"(?i)剧场版|劇場版|Gekijouban|(?<![a-z])(?:OVA|OAD|movie)(?![a-z])|番外|特别篇|外传|外傳|Extra Edition|(?:^| )EX$");
        if(MiniTheater.IsMatch(tags+"\\"+stem))v.Extra="小剧场";
        else if(extra)v.Extra="特典";
        else if(special.Success)v.Extra="特别篇 / 电影";
        if(first!="" && !Regex.IsMatch(first,@"(?i)^(?:season\s*\d+|s\d+|第.+季|NCOP.*|specials?|extras?|BD|WEB|1080p)$")){
            if(known!=null || (!first.StartsWith("[") && !first.StartsWith("【") && !first.StartsWith("第")))v.Series=first;
        }
        int season=GetSeason(stem);
        if(season==0)season=dirs.Split('\\').Reverse().Where(d=>!LibraryTitles.MixedPackage.IsMatch(d))
            .Select(d=>GetSeason(d)).FirstOrDefault(n=>n>0);
        if(season==0){
            var roman=SeasonFolder.Match(dirs.Replace('\\',' ').Normalize(NormalizationForm.FormKC));
            if(roman.Success)season=Array.IndexOf(new[]{"","I","II","III","IV","V","VI","VII","VIII"},roman.Groups[1].Value.ToUpperInvariant());
        }
        v.Season=season>0?season:v.Season;
        if(dirs!="")v.Arc=dirs.Split('\\')[0];
        var ep=Regex.Match(stem,@"(?i)(?:S\d+E|EP\.?\s*|第|\[|【)(\d{1,3})(?=[\]】(]|v\d|END|[话話集]|$)");
        var explicitNo=MarkedEpisode(stem);
        int marked;
        if(explicitNo.Success && !explicitNo.Groups[2].Success && int.TryParse(explicitNo.Groups[1].Value,out marked))v.Ep=marked;
        else if(ep.Success)v.Ep=int.Parse(ep.Groups[1].Value);
        if(v.Extra==null && v.Ep==0 && (explicitNo.Success && Regex.IsMatch(explicitNo.Groups[1].Value,"^0+$") ||
            Regex.IsMatch(stem,@"(?i)\[(?:00|0)\]|第0+[集话話]|S\d+E0+(?!\d)")))v.Extra="第 0 集";
        if(v.Extra==null && Regex.IsMatch(stem,@"(?i)(?<![a-z])S0+[ ._-]*E\d+"))v.Extra="特别篇 "+v.Ep;
        var recap=Regex.Match(stem,@"(?:\[|【|第|[Ee])(\d{1,3}\.\d+)(?:[\]】话話集]|$)");
        if(v.Extra==null && recap.Success)v.Extra="第 "+recap.Groups[1].Value+" 集";
        if(!String.IsNullOrEmpty(v.Extra))v.Ep=0;
        if(v.Version=="未知" || Vcb.IsMatch(stem+"\\"+first+"\\"+dirs))v.Version=LocalMedium(stem,first+"\\"+dirs);
        LibraryTitles.FromScan(v,dirs);
        return v;
    }
}
public partial class Work {
    // Two releases of the same season frequently start at 01 in separate
    // BD/WEB folders. Those aren't narrative arcs with independent numbering.
    static readonly Regex EditionFolder=new Regex(@"(?i)^(?:[\s\[\]()【】._+-]|(?:s(?:eason)?\s*\d+|第[一二三四五六七八九十\d]+[季期]|BD(?:Rip|Remux)?|Blu[ .-]?ray|WEB(?:[ .-]?(?:DL|Rip))?|DVD(?:Rip)?|HDTV|TV|UHD|4K|(?:480|720|1080|2160)[pi]?|HEVC|AVC|[xh]\.?26[45]|10bit|HDR|AAC|FLAC|简中|繁中|简繁|中字|CHS|CHT|GB|BIG5))+$");
    public List<Video> Rows;
    public string Title {get;set;}
    internal string MatchedMovie;
    public string PosterTitle {get{return MatchedMovie??Title;}}
    public bool Novel {get;set;}
    public string CountText {get;set;}
    public string Info {get;set;}
    public readonly HashSet<Video> Upgrades=new HashSet<Video>();
    public readonly HashSet<Video> Gaps=new HashSet<Video>();
    public bool Web {get{return Upgrades.Count>0;}}
    public bool Matches(Video v,int kind){
        if(kind==7)return v.LastOpen>0;
        if(Novel || !String.IsNullOrEmpty(v.Extra) && !v.IsFilm)return false;
        switch(kind){
            case 1:return v.SourceMark=="BD";
            case 2:return v.SourceMark=="WEB";
            case 3:return v.SourceMark=="DVD";
            case 4:return v.SourceMark=="未知";
            case 5:return Upgrades.Contains(v);
            case 6:return Gaps.Contains(v);
            default:return true;
        }
    }
    public bool Gap {get{return Gaps.Count>0;}}
    public bool BD {get;set;}
    public string Mark {get{return Novel?"书":Web?"升":BD?"BD":"TV";}}
    public string Color {get{return Novel?"#66599E":Web?"#A45626":BD?"#11685A":"#506A89";}}
    public int[] Seasons;
    public class Section {
        public bool Films;
        public int Season;
        public string Arc,Name;
        public override string ToString(){
            if(Films)return "剧场版";
            string label=Video.Join(" · ","第 "+Season+" 季",Name);
            if(Arc==null || Arc=="")return label;
            string part=Regex.Replace(Arc,@"\[[^\]]*\]|【[^】]*】","").Trim();
            if(part=="")return label;
            return label+" · "+part;}
    }
    public List<Section> Sections=new List<Section>();
    internal void UpdateGaps(IEnumerable<Entry> subscriptions){
        if(Novel)return;
        Gaps.Clear();
        var main=Rows.Where(v=>String.IsNullOrEmpty(v.Extra)).ToList();
        var totals=(subscriptions??Enumerable.Empty<Entry>()).Where(e=>!e.Novel && e.Total>0 && MatchesSeries(e))
            .GroupBy(e=>e.Number).ToDictionary(g=>g.Key,g=>g.Max(e=>e.Total));
        foreach(var section in Sections.Where(s=>!s.Films)){
            var part=main.Where(v=>Math.Max(1,v.Season)==section.Season && (section.Arc==null || (v.Arc??"")==section.Arc)).ToList();
            int known=0;
            if(section.Arc==null)totals.TryGetValue(section.Season.ToString(),out known);
            if(Video.Missing(part.Select(v=>v.Ep),known,section.Season).Any())Gaps.UnionWith(part);
        }
        Info=(Web?"可升级":BD?"已有 BD":main.Select(v=>v.SourceMark).FirstOrDefault()??"未知")+(Gap?"  ·  缺集":"");
        if(PropertyChanged!=null)foreach(string name in new[]{"Info","Gap","Flag"})
            PropertyChanged(this,new System.ComponentModel.PropertyChangedEventArgs(name));
    }
    public static List<Work> Build(IEnumerable<Video> videos,IEnumerable<Entry> subscriptions=null){
        var list=new List<Work>();
        foreach(var g in videos.GroupBy(x=>new{x.IsBook,x.Key})){
            var w=new Work{Rows=g.OrderBy(x=>Math.Max(1,x.Season)).ThenBy(x=>x.Ep>0?x.Ep:Int32.MaxValue)
                .ThenBy(x=>x.Leaf,NaturalOrder.Instance).ThenBy(x=>x.FileName,StringComparer.OrdinalIgnoreCase).ToList(),Title=g.First().Series,Novel=g.Key.IsBook};
            var main=g.Where(v=>String.IsNullOrEmpty(v.Extra)).ToList();
            w.Seasons=main.Select(x=>Math.Max(x.Season,1)).Distinct().OrderBy(x=>x).ToArray();
            bool films=g.Any(x=>x.IsFilm);
            if(films && main.Count==0){
                var titles=g.Where(v=>v.IsFilm).Select(v=>v.CatalogId>0?v.MovieName:null).Distinct().Take(2).ToList();
                if(titles.Count==1 && !String.IsNullOrWhiteSpace(titles[0]))w.MatchedMovie=titles[0];
            }
            if(w.Seasons.Length==0 && !films)w.Seasons=new[]{1};
            foreach(int n in w.Seasons){
                var arcs=main.Where(x=>Math.Max(1,x.Season)==n && x.Ep>0).GroupBy(x=>x.Arc??"").Where(a=>a.Select(x=>x.Ep).Distinct().Count()>=3 && a.Any(x=>x.Ep==1)).ToList();
                if(arcs.Count>1 && arcs.Any(a=>a.Key!="" && !EditionFolder.IsMatch(a.Key))){
                    foreach(var arc in main.Where(x=>Math.Max(1,x.Season)==n).Select(x=>x.Arc??"").Distinct().OrderBy(x=>x.Length))
                        w.Sections.Add(new Section{Season=n,Arc=arc});
                }else w.Sections.Add(new Section{Season=n});
            }
            w.BD=g.Any(v=>(v.IsFilm || String.IsNullOrEmpty(v.Extra)) && v.Version=="BD");
            int count=0;
            foreach(var section in w.Sections){
                var part=main.Where(v=>Math.Max(1,v.Season)==section.Season && (section.Arc==null || (v.Arc??"")==section.Arc)).ToList();
                section.Name=part.Select(v=>v.SeasonName).FirstOrDefault(n=>!String.IsNullOrEmpty(n));
                var numbered=part.Where(v=>v.Ep>0).Select(v=>v.Ep).Distinct().ToList();
                var owned=new HashSet<int>(part.Where(v=>v.Version=="BD" && v.Ep>0).Select(v=>v.Ep));
                w.Upgrades.UnionWith(part.Where(v=>v.Version=="WEB / TV" && !owned.Contains(v.Ep)));
                count+=numbered.Count;
            }
            int volumes=main.Where(v=>!String.IsNullOrEmpty(v.Volume)).Select(v=>v.Volume).Distinct().Count();
            if(films)w.Sections.Add(new Section{Films=true});
            w.CountText=w.Novel?(volumes==0?g.Count():volumes)+" 卷"+(volumes>0 && g.Any(v=>v.Extra=="合集")?" · 合集":""):
                count>0?(w.Seasons.Length>1?w.Seasons.Length+" 季  ·  ":"")+count+" 集":
                films?"剧场版":main.Count==0?"特典":"正片";
            if(w.Novel)w.Info=String.Join(" / ",g.Select(x=>x.Version).Distinct());
            else w.UpdateGaps(subscriptions);
            list.Add(w);
        }
        return list.OrderBy(x=>x.Novel).ThenBy(x=>x.Title,NaturalOrder.Instance).ToList();
    }
    public static int Migrate(Library db){
        if(db.FormatVersion>=4)return 0;
        int old=db.Inventory.Count;
        var rows=new List<Video>();
        foreach(var v in db.Inventory){
            string root=Video.RootOf(v.FileName);
            if(root!=null && !db.Folders.Contains(root))db.Folders.Add(root);
            if(root==null)root=db.Folders.Where(d=>v.FileName.StartsWith(d.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase)).OrderBy(d=>d.Length).FirstOrDefault();
            var updated=Video.Describe(v.FileName,root);
            if(updated==null)continue;
            updated.LastOpen=v.LastOpen;updated.Check=v.Check;rows.Add(updated);
        }
        db.Inventory=rows;db.FormatVersion=4;
        foreach(var e in db.Items)e.Owned=Video.Summary(rows,e);
        return old-rows.Count;
    }
}
