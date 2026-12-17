using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Serialization;

public partial class Entry {
    public string Title {get;set;}
    public string Number {get;set;}
    public bool Novel {get;set;}
    public int Total {get;set;}
    public int SubjectId {get;set;}
    public string AirDate {get;set;}
    public string Owned {get;set;}
    public string News {get;set;}
    public bool Told {get;set;}
    public int CatalogEvidence {get;set;}
    public bool Soft {get;set;}
    public string Catalog {get;set;}
    public string Notice {get;set;}
    public Weekly Weekly {get;set;}
    [XmlIgnore] public string DisplayTitle {get{return Names.FirstOrDefault()??Title;}}
    [XmlIgnore] public string Progress {get{return Weekly==null?Owned:Video.Join("\n",Weekly.Group+" · "+(Weekly.Paused?"暂停":"追至 "+Weekly.Latest),Owned,Weekly.Summary);}}
    [XmlIgnore] public string Label { get {return Novel?"第 "+Number+" 卷":"第 "+Number+" 季";} }
    [XmlIgnore] public string Want { get {return Novel?"等整卷汉化":Weekly!=null?(Weekly.Paused?"WEB 暂停 · 等 BD":"追 WEB · 等 BD"):Soft?"等 BD · 含软字幕":"等 BD";} }
    [XmlIgnore] public string[] Names { get {return Title.Split('|','｜').Select(x=>x.Trim()).Where(x=>x!="").Distinct().ToArray();} }
    public static string Norm(string s){return Regex.Replace(s.Normalize(NormalizationForm.FormKC).ToLowerInvariant(),@"[^\p{L}\p{Nd}]","");}
    public static string Num(string s,bool book){
        s=s.Trim().Normalize(NormalizationForm.FormKC);
        if(!Regex.IsMatch(s,book?@"^\d{1,4}(?:\.\d{1,2})?$":@"^\d{1,3}$")) throw new Exception(book?"卷号请填数字，例如 7 或 7.5":"季号请填正整数");
        decimal n=Decimal.Parse(s,System.Globalization.CultureInfo.InvariantCulture);
        if(n<=0)throw new Exception("季或卷号应大于 0");
        return n.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture);
    }
}
public partial class Library {
    public List<Entry> Items=new List<Entry>();
    public int FormatVersion;
    public string QB;
    public string PlayerPath;
    public bool MpvOriginal;
    public int Density;
    public bool CompactNav;
    public int Scale;
    public int Theme;
    public bool Murasame,UseMoonIcon;
    public bool ReduceMotion;
    public bool GrayText;
    public bool PlainHeader,HideExtras,SinglePlay,ForgetPlay;
    public int ManualRoute;
    public string DownloadPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads","Yorumi");
    public int Port=8080;
    public List<Transfer> History=new List<Transfer>();
    public List<string> Folders=new List<string>();
    public List<Video> Inventory=new List<Video>();
    public bool Auto;
    public long LastCheck;
    public bool OfflineCovers;
    public bool OfflineHints;
    public bool ManualPreview;
    public bool ConfirmDownload;
    public List<string> Disabled=new List<string>();
    public static Library Read(string path){
        if(!File.Exists(path))return new Library();
        using(var f=File.OpenRead(path))
        using(var reader=System.Xml.XmlReader.Create(f,new System.Xml.XmlReaderSettings{DtdProcessing=System.Xml.DtdProcessing.Prohibit,XmlResolver=null})){
            var result=(Library)new XmlSerializer(typeof(Library)).Deserialize(reader);
            if(result==null || result.Items.Any(e=>e==null || String.IsNullOrWhiteSpace(e.Title) || String.IsNullOrWhiteSpace(e.Number)) ||
                result.Inventory.Any(v=>v==null || String.IsNullOrWhiteSpace(v.FileName)))
                throw new InvalidDataException("媒体库包含无效条目。");
            result.CheckFormat();
            return result;
        }
    }
    public void Save(string path){
        CheckFormat();
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string tmp=path+".new";
        // Keep evidence of an interrupted write. Do not truncate it on the next save.
        if(File.Exists(tmp))File.Move(tmp,tmp+"-"+Guid.NewGuid().ToString("N"));
        using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            new XmlSerializer(typeof(Library)).Serialize(f,this);f.Flush(true);
        }
        if(File.Exists(path))File.Replace(tmp,path,path+".bak");else File.Move(tmp,path);
    }
    internal Entry FindSubscription(Entry item){
        if(item.Novel)return Items.Find(x=>x.Novel && x.Number==item.Number && x.Names.Select(Entry.Norm).Intersect(item.Names.Select(Entry.Norm)).Any());
        var candidates=Items.Where(item.SameSeason).ToList();
        if(item.SubjectId>0){
            var exact=candidates.FirstOrDefault(x=>x.SubjectId==item.SubjectId);
            if(exact!=null)return exact;
        }
        if(candidates.Count>1)throw new InvalidOperationException("找到多个同名订阅，请先选择对应的 Bangumi 条目。");
        return candidates.FirstOrDefault();
    }
    public Entry Put(Entry item){
        var old=FindSubscription(item);
        if(old!=null){
            item.Told=old.Told;item.News=old.News;item.CatalogEvidence=old.CatalogEvidence;
            if(item.Total==0)item.Total=old.Total;
            if(item.Weekly==null)item.Weekly=old.Weekly;
            if(item.SubjectId==0){item.SubjectId=old.SubjectId;item.AirDate=old.AirDate;}
            if(item.SubjectId==old.SubjectId){
                if(item.Labels==null || old.Labels!=null && item.Labels.Detail<old.Labels.Detail)item.Labels=old.Labels;
                if(String.IsNullOrEmpty(item.AirDate))item.AirDate=old.AirDate;
            }
            item.Notice=old.Notice;
            if(String.IsNullOrEmpty(item.Catalog))item.Catalog=old.Catalog;
            if(String.IsNullOrEmpty(item.Owned))item.Owned=old.Owned;
            item.Title=String.Join(" | ",item.Names.Concat(old.Names).Distinct());
            Items.Remove(old);
        }
        Items.Insert(0,item);return item;
    }
}
public partial class Video {
    public string Extra {get;set;}
    public string Arc {get;set;}
    public string Leaf {get{return Path.GetFileName(FileName);}}
    public string Slot {get{return !String.IsNullOrEmpty(Extra)?Extra:Episode;}}
    public bool IsBook {get;set;}
    public string Volume {get;set;}
    public string VolumeHints {get;set;}
    public bool ListsVolume(string number){
        return !String.IsNullOrEmpty(number) && !String.IsNullOrEmpty(VolumeHints) && VolumeHints.Split(',').Contains(number);
    }
    public string FileName {get;set;}
    public string Series {get;set;}
    public string Version {get;set;}
    public int Season {get;set;}
    public int Ep {get;set;}
    public string Check {get;set;}
    public string Episode {get{return IsBook?(String.IsNullOrEmpty(Volume)?"卷未知":"第 "+Volume+" 卷"):IsFilm?Extra:"第 "+Math.Max(1,Season)+" 季 · "+DisplaySlot;}}
    public static string Format(string s){return Medium(s);}
    public static int GetSeason(string s){
        var m=Regex.Match(s,@"(?i)(?<![a-z])(?:s|season[ ._-]*)(\d{1,3})(?!\d)|第\s*([一二三四五六七八九十\d]+)\s*[季期]|(\d+)(?:st|nd|rd|th) season");
        if(!m.Success)return 0;
        string n=m.Groups.Cast<Group>().Skip(1).First(g=>g.Success).Value;
        int i;
        if(int.TryParse(n,out i))return i;
        if(n.Contains("十")){
            var parts=n.Split('十');
            return (parts[0]==""?1:"零一二三四五六七八九".IndexOf(parts[0],StringComparison.Ordinal))*10+
                (parts[1]==""?0:"零一二三四五六七八九".IndexOf(parts[1],StringComparison.Ordinal));
        }
        return Math.Max(0,"零一二三四五六七八九".IndexOf(n,StringComparison.Ordinal));
    }
    public static Match EpisodeMatch(string s){
        return Regex.Match(s,@"(?i)(?:第\s*|(?:ep?|episode)[ ._-]*|[\[【]|[ ._-]+|^)(\d{1,4})(?:\s*[-~～]\s*(\d{1,4}))?(?=集|话|話|v\d|TV|[\]】 ._+]|$)");
    }
    public static Video Parse(string path){return Describe(path,null);}
    static Video Basic(string path){
        string s=Path.GetFileNameWithoutExtension(path).Normalize(NormalizationForm.FormKC);
        string dir=Path.GetFileName(Path.GetDirectoryName(path));
        if(Regex.IsMatch(path,@"(?i)\.(epub|txt|pdf|azw3|mobi)$")){
            string series;
            string no=BookNumber.FileNumber(s,out series)??"";
            return new Video{IsBook=true,FileName=path,Series=series==""?dir:series,Volume=no,Version=Path.GetExtension(path).Substring(1).ToUpperInvariant(),Check="按文件名识别"};
        }
        var m=Regex.Match(s,@"(?i)(?:S\d{1,3}E|第|EP)(\d{1,4})(?=话|話|集|v\d|[\]】 ._]|$)");
        if(!m.Success)m=EpisodeMatch(WithoutChecksum(s));
        int ep=m.Success && !m.Groups[2].Success?int.Parse(m.Groups[1].Value):0;
        if(ep==1080||ep==720||ep==2160||ep>=1900)ep=0;
        string name=Regex.Replace(s,@"^(?:\[[^\]]+\]|【[^】]+】)\s*(?=\D)","");
        name=Regex.Split(name,@"(?i)\s*(?:[._ -]*s\d+e\d+|第[一二三四五六七八九十\d]+[季集话話]|\[|【| - \d+|[ ._-]+(?:web|bd|ep?\d+|s\d+\b|\d{1,3}(?=\s|$))|\d+$)")[0].Trim(' ','.','-','_');
        if(name.Length==0){
            var bracket=Regex.Match(s,@"[\[【]([^\]】]+)[\]】]\s*[\[【]\d{1,3}[\]】]");
            name=bracket.Success?bracket.Groups[1].Value:dir;
            if(Regex.IsMatch(name,@"(?i)^(?:S|season ?)\d+$"))name=Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(path)))??dir;
        }
        int season=GetSeason(s);if(season==0)season=GetSeason(dir);
        var version=Format(s);
        return new Video{Series=name,FileName=path,Season=season,Ep=ep,Version=version=="未知"?Format(dir):version,Check="未检查轨道"};
    }
    public static List<Video> Scan(string root,out int skipped){
        var list=new List<Video>();var dirs=new Stack<string>();dirs.Push(root); skipped=0;
        while(dirs.Count>0){
            string dir=dirs.Pop();
            try{
                foreach(var p in Directory.EnumerateFileSystemEntries(dir)){
                    try{
                        var a=File.GetAttributes(p);
                        if((a&FileAttributes.Directory)!=0 && MediaRecognition.SystemFolder(p))continue;
                        if((a&FileAttributes.ReparsePoint)!=0){skipped++;continue;}
                        if((a&FileAttributes.Directory)!=0)dirs.Push(p);
                        else if(Regex.IsMatch(p,@"(?i)\.(mkv|mp4|avi|m4v|ts|m2ts|webm|mov|wmv|epub|txt|pdf|mobi|azw3)$")){
                            var v=Describe(p,root);
                            if(v!=null){
                                if(!v.IsBook && (a&FileAttributes.Offline)==0)LibraryTitles.CheckFilmHeader(v);
                                if(v.IsBook && v.Extra=="合集" && v.Version=="EPUB")v.VolumeHints=EpubSave.CollectionHints(p);
                                list.Add(v);
                            }
                        }
                    }catch(Exception){skipped++;}
                }
            }catch(Exception){skipped++;}
        }
        return list.OrderBy(x=>x.Series).ThenBy(x=>x.Season).ThenBy(x=>x.Ep).ToList();
    }
    public static IEnumerable<int> Missing(IEnumerable<int> episodes,int total,int season){
        var seen=new HashSet<int>(episodes.Where(n=>n>0));
        if(seen.Count==0)return Enumerable.Empty<int>();
        int last=seen.Max();
        bool cumulative=season>1 && seen.Min()>1 && (total==0 || last>total);
        int first=cumulative?seen.Min():1;
        int end=cumulative || total<1?last:total;
        return Enumerable.Range(first,Math.Max(0,end-first+1)).Except(seen);
    }
    public static string Summary(IEnumerable<Video> videos,Entry e){
        var matches=videos.Where(v=>v.MatchesSeries(e));
        if(e.Novel)return matches.Any(v=>v.Volume==e.Number)?"已有第 "+e.Number+" 卷":
            matches.Any(v=>v.ListsVolume(e.Number))?"合集目录含第 "+e.Number+" 卷 · 未核正文":"";
        var rows=matches.Where(v=>String.IsNullOrEmpty(v.Extra)).Where(v=>v.Season.ToString()==e.Number || (v.Season==0 && e.Number=="1")).ToList();
        if(rows.Count==0)return "";
        var eps=rows.Select(x=>x.Ep).Where(x=>x>0).Distinct().ToList();
        var miss=Missing(eps,e.Total,int.Parse(e.Number)).ToList();
        return "已有 "+String.Join(" / ",rows.Select(v=>v.SourceMark).Distinct())+" · "+eps.Count+" 集"+Intake.EpisodeSummary(eps)+
            (rows.Any(x=>x.Version=="WEB / TV" && !rows.Any(b=>b.Version=="BD" && b.Ep==x.Ep && b.Ep>0))?" · 可升级":"")+
            (miss.Count>0?" · 缺 "+String.Join(",",miss.Take(24))+(miss.Count>24?"…":""):"")+
            (e.Total==0?" · 总集数未知":"");
    }
}
