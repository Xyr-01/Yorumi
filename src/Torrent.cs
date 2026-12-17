using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

// The payload is never opened or extracted. Only the info dictionary is read.
public partial class Torrent {
    public class Part {
        public string Name {get;set;}
        public long Length {get;set;}
        public string Size {get{return Hit.FormatBytes(Length);}}
        public string Suffix {get{return Path.GetExtension(Name).TrimStart('.').ToUpperInvariant();}}
        public string Language {get{
            if(Kind!="字幕")return "";
            string name=Path.GetFileNameWithoutExtension(Name);
            var tag=Regex.Match(name,@"(?i)(?:^|[._ \[\]【】()\-])(?<lang>chs|cht|sc|tc|zh[-_]?(?:hans|cn|sg|hant|tw|hk)|简体?|簡體?|繁體?|繁体|简中|簡中|繁中|中文|中|zh|chi|zho|cmn)(?:[._&+\-]?(?<jp>jp|ja|jpn|日语?|日語))?(?:\]|\)|】)?$");
            if(!tag.Success)return "";
            string lang=tag.Groups["lang"].Value;
            bool jp=tag.Groups["jp"].Success;
            if(Regex.IsMatch(lang,@"(?i)chs|^sc$|cn|sg|hans|简|簡"))return jp?"简日":"简中";
            if(Regex.IsMatch(lang,@"(?i)cht|^tc$|tw|hk|hant|繁"))return jp?"繁日":"繁中";
            return jp?"中日":"中文";
        }}
        public string Bonus {get{return Video.MiniTheater.IsMatch(Name)?"小剧场":Video.BonusDirectory.IsMatch(Name)?"特典":
            Regex.Match(Name,@"(?i)(?<![a-z])(?:NCOP|NCED|MENU|PV|OP|ED|SP|CM|Trailer|Extras?|Bonus|Tokuten)(?![a-z])\d*|特典").Value;}}
        public bool Main {get{return Kind=="视频" && Bonus=="";}}
        public string EpisodeKey {get{
            string name=Path.GetFileNameWithoutExtension(Name);
            var m=Video.MarkedEpisode(name);
            if(!m.Success)m=Regex.Match(name,@"(?i)(?:S\d{1,2}E|(?<![a-z])EP?\.?\s*|第|\[|【|(?:^|[. _-]))(\d{1,3}(?:\.\d+)?)(?=$|[\]】话話集 ._-]|v\d)");
            if(!m.Success || m.Groups[1].Value=="480" || m.Groups[1].Value=="720")return "";
            return m.Groups[1].Value.TrimStart('0');
        }}
        public string Stem {get{
            var leaf=Path.GetFileNameWithoutExtension(Name);
            if(Kind!="字幕" || Language=="")return leaf;
            return Regex.Replace(leaf,@"(?i)[._ \[【(\-]+(?:chs|cht|sc|tc|zh[-_]?(?:hans|cn|sg|hant|tw|hk)|简体?|簡體?|繁體?|繁体|简中|簡中|繁中|中文|中|zh|chi|zho|cmn)(?:[._&+\-]?(?:jp|ja|jpn|日语?|日語))?[\])】]?$","");
        }}
        public string Label {get{
            string leaf=Path.GetFileName(Name);
            string ext=Path.GetExtension(leaf).TrimStart('.').ToUpperInvariant();
            if(Kind=="其他")return ext==""?"附属文件":ext+" 文件";
            var m=Video.MarkedEpisode(leaf);
            if(!m.Success)m=Regex.Match(leaf,@"(?i)(?:\[|【|第|S\d+E|EP| - )(\d{1,3}(?:\.\d+)?)(?=[\]】话話集 .]|v\d)");
            string slot=Bonus;
            string number=m.Success && !new[]{"480","720"}.Contains(m.Groups[1].Value)?m.Groups[1].Value:"";
            return Video.Join("  ·  ",slot!=""?slot+(number==""?"":" "+number):number!=""?"第 "+number+" 集":"未编号",
                Kind=="字幕"?(Language==""?"语种未知":Language):Video.Picture(leaf),Kind=="视频"?Video.AudioLabel(Video.Audio(leaf)):"",ext);
        }}
        public string Kind {get{
            if(Regex.IsMatch(Name,@"(?i)\.(mkv|mp4|avi|m2ts|ts|webm)$"))return "视频";
            if(Regex.IsMatch(Name,@"(?i)\.(ass|srt|ssa|sup|idx|sub)$"))return "字幕";
            return "其他";
        }}
    }
    public class Facts {
        public string Caption;
        public readonly string EpisodeRange;
        internal readonly int NamedSeason;
        public bool NoSidecars;
        public int MainCount;
        public int TextCount;
        public int SubtitleCount,Covered,Unclear;
        public bool Complete {get{return MainCount>0 && Covered==MainCount;}}
        public string Coverage {get{
            int missing=MainCount-Covered-Unclear;
            return "外挂中字覆盖 "+Covered+"/"+MainCount+(missing>0?" · 缺 "+missing+" 集":"")+(Unclear>0?" · "+Unclear+" 集未匹配":"");
        }}
        public Facts(List<Part> list){
            MainCount=list.Count(p=>p.Main);
            var all=list.Where(p=>p.Kind=="字幕").ToList();
            SubtitleCount=all.Count;
            NoSidecars=MainCount>0 && all.Count==0 && !list.Any(p=>Regex.IsMatch(p.Name,@"(?i)\.(?:rar|zip|7z|tar|gz|001)$"));
            var text=all.Where(p=>(p.Suffix=="ASS" || p.Suffix=="SRT") && p.Language!="" && p.Bonus=="").ToList();
            TextCount=text.Count;
            var videos=list.Where(p=>p.Main).ToArray();
            // Only display an interval when every main file has a distinct,
            // consecutive integer number in the same season. This is not
            // evidence of total episode count and never authorizes a download.
            if(videos.Length>1){
                int low=Int32.MaxValue,high=0;
                var numbers=new HashSet<int>();
                foreach(var part in videos){
                    int n;
                    if(!Int32.TryParse(part.EpisodeKey,out n) || n<1 || !numbers.Add(n))break;
                    int season=Video.GetSeason(part.Name);
                    if(season!=0 && NamedSeason!=0 && NamedSeason!=season)break;
                    if(season>0)NamedSeason=season;
                    low=Math.Min(low,n);high=Math.Max(high,n);
                    if(numbers.Count==videos.Length && high-low+1==numbers.Count)EpisodeRange=low+"–"+high;
                }
            }
            var byNo=videos.ToLookup(p=>p.EpisodeKey);
            var sidecars=text.ToLookup(p=>p.EpisodeKey);
            var stems=new HashSet<string>(text.Select(p=>p.Stem),StringComparer.OrdinalIgnoreCase);
            var unique=videos.ToLookup(p=>p.Stem,StringComparer.OrdinalIgnoreCase);
            bool ambiguous=text.Any(x=>x.EpisodeKey=="");
            foreach(var video in videos){
                string no=video.EpisodeKey;
                var season=Video.GetSeason(video.Name);
                if(stems.Contains(video.Stem) && unique[video.Stem].Count()==1)Covered++;
                else if(no!="" && byNo[no].Count()==1 && sidecars[no].Any(x=>{
                    int subSeason=Video.GetSeason(x.Name);
                    return season==0 || subSeason==0 || season==subSeason;
                }))Covered++;
                else if(no=="" || ambiguous || byNo[no].Count()>1)Unclear++;
            }
            if(TextCount==0)return;
            bool sc=text.Any(x=>x.Language.StartsWith("简")),tc=text.Any(x=>x.Language.StartsWith("繁"));
            string lang=sc && tc?"简繁":sc?"简中":tc?"繁中":"中文";
            Caption=Complete?lang+"外挂 "+String.Join("/",text.Select(p=>p.Suffix).Distinct().OrderBy(x=>x)):"中字 "+Covered+"/"+MainCount;
        }
    }
    Facts facts;
    public Facts Details {get{return facts??(facts=new Facts(Files));}}
    public List<Part> Files=new List<Part>();
    public string Hash;
    public bool Private;
    public string Magnet {get{return "magnet:?xt=urn:btih:"+Hash;}}
    public string Report {get{return Files.Count+" 个文件  ·  "+Hit.FormatBytes(Files.Sum(p=>p.Length))+"  ·  视频 "+Files.Count(p=>p.Kind=="视频")+"  /  字幕 "+Files.Count(p=>p.Kind=="字幕");}}
    byte[] data;int pos,budget=180000;
    int Peek(){if(pos>=data.Length)throw Invalid();return data[pos];}
    static Exception Invalid(){return new InvalidDataException("种子格式异常或超出预览限制，请查看发布页。");}
    long Number(char terminator){
        int start=pos;
        while(Peek()!=terminator){
            if(pos-start>=19 || Peek()<'0'||Peek()>'9')throw Invalid();pos++;
        }
        long value;
        if(!long.TryParse(Encoding.ASCII.GetString(data,start,pos-start),out value))throw Invalid();
        pos++;return value;
    }
    string ReadString(){
        long length=Number(':');if(length>data.Length-pos)throw Invalid();
        int start=pos;pos+=(int)length;
        if(length>16384)return "";
        return Encoding.UTF8.GetString(data,start,(int)length);
    }
    object Read(int depth){
        if(--budget<0 || depth>18)throw Invalid();
        int c=Peek();
        if(c=='i'){pos++;return Number('e');}
        if(c=='l'){
            pos++;var list=new List<object>();
            while(Peek()!='e')list.Add(Read(depth+1));
            pos++;return list;
        }
        if(c=='d'){
            pos++;var map=new Dictionary<string,object>();
            while(Peek()!='e'){
                string key=ReadString();int start=pos;
                object v;
                if(depth==1 && key=="pieces" && Peek()>='0' && Peek()<='9'){
                    long n=Number(':');if(n>data.Length-pos)throw Invalid();
                    pieceOffset=pos;pieceBytes=(int)n;pos+=pieceBytes;v="";
                }else v=Read(depth+1);
                if(map.ContainsKey(key))throw Invalid();
                if(depth==0 && key=="info"){
                    using(var sha=SHA1.Create())Hash=BitConverter.ToString(sha.ComputeHash(data,start,pos-start)).Replace("-","").ToLowerInvariant();
                }
                map.Add(key,v);
            }
            pos++;return map;
        }
        return ReadString();
    }
    static string Safe(object part){
        string s=part as string;
        if(String.IsNullOrWhiteSpace(s) || s.TrimEnd(' ','.')!=s || s.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || s==".." || s=="." || s.Length>1024 || s.IndexOfAny(new[]{'/','\\',':','\0'})>=0)throw Invalid();
        return s;
    }
    static object Field(Dictionary<string,object> dict,string name){
        object result;if(dict==null || !dict.TryGetValue(name,out result))throw Invalid();
        return result;
    }
    public static Torrent Parse(byte[] bytes){
        var t=new Torrent{data=bytes};
        var top=t.Read(0) as Dictionary<string,object>;
        var info=Field(top,"info") as Dictionary<string,object>;
        if(info==null || t.pos!=bytes.Length || !info.ContainsKey("pieces") || !info.ContainsKey("piece length"))throw Invalid();
        t.Private=info.ContainsKey("private") && !Object.Equals(info["private"],0L);
        string name=Safe(Field(info,info.ContainsKey("name.utf-8")?"name.utf-8":"name"));
        t.blockLength=Convert.ToInt64(info["piece length"]);
        if(info.ContainsKey("files")){
            t.Root=name;
            var list=info["files"] as List<object>;
            if(list==null || list.Count>20000 || list.Count==0)throw Invalid();
            foreach(var item in list){
                var file=item as Dictionary<string,object>;
                if(file==null)throw Invalid();
                var path=Field(file,file.ContainsKey("path.utf-8")?"path.utf-8":"path") as List<object>;
                if(path==null || path.Count==0 || path.Count>60)throw Invalid();
                t.Files.Add(new Part{Name=String.Join("\\",path.Select(Safe)),Length=(long)Field(file,"length")});
            }
        }else t.Files.Add(new Part{Name=name,Length=(long)Field(info,"length")});
        if(t.Files.Any(x=>x.Length<0) || t.Files.Sum(x=>x.Length)<=0)throw Invalid();
        return t;
    }
    public static Torrent Fetch(Hit hit){
        if(hit.Torrent==null)throw new Exception("此来源没有公开种子，请查看原页。");
        return Matching(hit,Parse(Source.Bytes(hit.Torrent)));
    }
    internal static Torrent Matching(Hit hit,Torrent meta){
        if(meta==null || Hit.Digest(meta.Hash)==null || (!String.IsNullOrEmpty(hit.Magnet) && Hit.Link(hit.Magnet)!=meta.Magnet))
        {
            hit.Inconsistent=true;
            throw new InvalidDataException("文件清单与资源哈希不符，已停止。");
        }
        return meta;
    }
    public string Save(string directory){
        Directory.CreateDirectory(directory);
        string file=Path.Combine(directory,Hash+".torrent");
        if(File.Exists(file)){
            if(new FileInfo(file).Length!=data.Length || !File.ReadAllBytes(file).SequenceEqual(data))throw new IOException("同名种子内容不同，已保留原件。");
            return file;
        }
        using(var f=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))f.Write(data,0,data.Length);
        return file;
    }
}
