using System;
using System.Linq;
using System.IO;
using System.Text.RegularExpressions;

public partial class Video {
    const string Disc=@"(?<![a-z])(?:(?:uhd|4k|jp|jpn|us|uk|fr|de)[ ._-]*)?(?:bd(?:[ ._-]?(?:rip|remux|mv|iso|mux))?|blu[ ._-]?ray(?:[ ._-]?(?:rip|remux))?|br[ ._-]?rip)(?![a-z])|蓝光|藍光";
    static bool Has(string s,string regex){return Regex.IsMatch(s,regex,RegexOptions.IgnoreCase);}
    public static string Medium(string s){
        bool web=Has(s,@"(?<![a-z])(?:web(?:[ ._-]?(?:dl|rip|hd|cap|mux))?|hdtv|tvrip)(?![a-z])");
        bool bd=Has(s,Disc);
        bool dvd=Has(s,@"(?<![a-z])dvd(?:rip|iso)?(?![a-z])");
        if((web?1:0)+(bd?1:0)+(dvd?1:0)>1)return "来源冲突";
        if(web)return "WEB / TV";
        if(dvd)return "DVD";
        if(Has(s,@"(?:等|待|非|求|无|無|计划|計劃)\s*(?:bd|蓝光|藍光)|(?:bd|蓝光|藍光)\s*(?:计划|計劃|预告|預告|发售|發售)"))return "未知";
        if(bd || Vcb.IsMatch(s))return "BD";
        return "未知";
    }
    internal static readonly Regex Vcb=new Regex(@"(?i)(?<![a-z0-9])VCB(?:[ ._-]*Studio)?(?![a-z0-9])");
    // A library hint is not enough to trigger an automatic BD download.
    internal static string LocalMedium(string leaf,string folder){
        if(Vcb.IsMatch(leaf) || Vcb.IsMatch(folder??""))return "BD";
        string source=Format(leaf);
        if(source!="未知")return source;
        source=Format(folder??"");
        if(source!="未知")return source;
        if(Has(leaf,@"(?:等|待|非|求|无|無|计划|計劃)\s*(?:bd|蓝光|藍光)|WEB|HDTV|DVD|TVRip|流媒体|[网網][络絡]源"))return "未知";
        bool hd=Has(leaf,@"(?:1080[pPiI]|2160[pP]|(?:1920|3840)\s*[x×]\s*\d{3,4})");
        bool lossless=Has(leaf,@"FLAC|TRUE[ ._-]?HD|LPCM|DTS[ ._-]?HD[ ._-]?MA");
        bool encoding=Has(leaf,@"[hx][ ._-]?26[45]|HEVC|AVC|AV1") && Has(leaf,@"(?:Ma|Hi)10p|10[ ._-]?bit|Main[ ._-]?10|yuv420p10");
        return hd && lossless && (encoding || Has(leaf,@"(?i)Remux|DTS[ ._-]?HD[ ._-]?MA|TRUE[ ._-]?HD|LPCM"))?"BD":"未知";
    }
    public static string DiscLabel(string s,string ver){
        if(ver!="BD")return ver;
        string t=Regex.Match(s,Disc,RegexOptions.IgnoreCase).Value.ToUpperInvariant();
        return (t.Contains("UHD")?"UHD ":"")+(t.Contains("RIP")?"BDRip":t.Contains("REMUX")?"BDRemux":t.Contains("MV")?"BDMV":t.Contains("ISO")?"BD ISO":"BD");
    }
    public static string Pixels(string s){
        return Has(s,@"2160[pPiI]|3840\s*[x×]\s*2160|(?<![a-z0-9])4k(?![a-z0-9])")?"2160p":
            Has(s,@"1080i")?"1080i":Has(s,@"1080p|1920\s*[x×]\s*1080|BD1080\b")?"1080p":
            Has(s,@"720p|1280\s*[x×]\s*720")?"720p":Has(s,@"480p|720\s*[x×]\s*480")?"480p":"";
    }
    public static string Picture(string s){
        string enc=Has(s,@"HEVC|[xh][ ._-]?265")?"HEVC":Has(s,@"AVC|[xh][ ._-]?264|Hi10p")?"AVC":Has(s,"AV1")?"AV1":"";
        return Join(" ",Pixels(s),enc,Has(s,@"(?:Ma|Hi)10p|10[ ._-]?bit|Main[ ._-]?10")?"10bit":Has(s,@"8[ ._-]?bit")?"8bit":"",
            Has(s,@"Dolby[ ._-]?Vision|DoVi")?"Dolby Vision":Has(s,"HDR10\\+")?"HDR10+":Has(s,"HDR")?"HDR":"");
    }
    public static string Audio(string s){
        var codecs=Regex.Matches(s,@"(?i)FLAC(?:[x×]\d+)?|TRUE[ ._-]?HD|LPCM|DTS[ ._-]?HD[ ._-]?MA|DTS(?:[ ._-]?HD)?|AAC|Opus|E?AC[ ._-]?3|DDP(?=\d|\b)").Cast<Match>().Select(m=>m.Value.ToUpperInvariant().Replace("FLACX","FLAC×")).Distinct().ToList();
        if(codecs.Any(c=>c.StartsWith("FLAC×")))codecs.Remove("FLAC");
        return String.Join(" + ",codecs.Take(4));
    }
    public static string Join(string sep,params string[] values){return String.Join(sep,values.Where(x=>!String.IsNullOrWhiteSpace(x)));}
    public static string Team(string s){
        s=Regex.Replace(s,@"(?i)^(?:[\[【](?:rev|4k(?:_hdr)?|1080p|2160p|720p|bd(?:rip)?|mkv|\d+月新番)[\]】]\s*)+","");
        var m=Regex.Match(s,@"^(?:[\[【]([^\]】]{1,42})[\]】]|([^★]{1,35})★)");
        if(m.Success && !Has(m.Groups[1].Value,@"^\d+(?:-\d+)?$"))return (m.Groups[1].Value+m.Groups[2].Value).Trim();
        return Regex.Match(s,@"(?i)(?:\]|\)|\d|FLAC|AAC|HEVC)-([a-z][a-z0-9_]{1,25})(?:\.mkv|\.mp4)?$").Groups[1].Value;
    }
    public string DisplaySlot {get{return Join(" · ",IsBook?Episode:!String.IsNullOrEmpty(Extra)?Extra:Ep>0?"第 "+Ep+" 集":"未编号",CustomName);}}
    public string DisplayVersion {get{return DiscLabel(Leaf+" "+Arc,Version);}}
    internal static string AudioLabel(string codecs){
        return codecs==null?null:codecs.Replace(" + "," / ");
    }
    internal string ShortAudio {get{
        var tracks=Regex.Matches(Check??"",@"(?m)^音轨 \d+  ·  (.+?)  ·  ([^\r\n]+)").Cast<Match>().ToList();
        var track=tracks.FirstOrDefault(m=>m.Groups[1].Value=="日语")??tracks.FirstOrDefault();
        if(track!=null)return track.Groups[2].Value=="编码未标"?"":track.Groups[2].Value;
        var single=Regex.Match(Check??"",@"^轨道标签确认：[^\n]*?音轨 A_([A-Za-z0-9_]+)");
        return single.Success?single.Groups[1].Value:Audio(Leaf).Split(new[]{" + ","×"},StringSplitOptions.None)[0];
    }}
    internal string CompactQuality {get{return IsBook?"":Join("  ·  ",PictureLabel??Picture(Leaf),AudioOverride??ShortAudio);}}
    public string Quality {get{
        if(IsBook)return "";
        var confirmed=Regex.Match(Check??"",@"^已核对 (\d+ 条音轨)\n");
        if(confirmed.Success)return Join("  ·  ",Picture(Leaf),confirmed.Groups[1].Value);
        var single=Regex.Match(Check??"",@"^轨道标签确认：([^\n]*?)音轨 A_([A-Za-z0-9_]+)");
        return Join("  ·  ",Picture(Leaf),single.Success?single.Groups[1].Value+" "+single.Groups[2].Value:AudioLabel(Audio(Leaf)));
    }}
    public string Caption {get{
        if(IsBook)return DisplaySlot+"  ·  "+Series;
        string tracks=Regex.Replace(Check??"",@"同名外挂文件：.*","已找到同名外挂字幕");
        return Join("\n",Join("  ·  ",Team(Leaf),tracks.StartsWith("已核对 ")?Picture(Leaf):Quality),tracks);
    }}
    public static void BookName(Video v,string first,string stem){
        if(first=="")return;
        if(!Regex.IsMatch(first,@"(?i)^(?:epub|txt|pdf|mobi|kindle.*|电子书|小说|完结|连载)$"))
            v.Series=first+(Regex.IsMatch(stem,@"外传|外傳|蛇足篇")?" · "+Regex.Match(stem,@"外传|外傳|蛇足篇").Value:"");
    }
}
