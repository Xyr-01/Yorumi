using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using System.Threading;
using System.Threading.Tasks;

public partial class Hit {
    public string Source {get;set;}
    public string Title {get;set;}
    public string Url {get;set;}
    public string Group {get;set;}
    public string Episode {get;set;}
    public string Spec {get;set;}
    public string Reason {get;set;}
    public bool Eligible {get;set;}
    public int Rank;
    public string Magnet;
    public string Torrent,Description;
    public long Bytes;
    public DateTime Date;
    public string When {get{return Date==default(DateTime)?"未知":Date.ToString("yyyy-MM-dd");}}
    public string Size {get{return Bytes<=0?"未知":FormatBytes(Bytes);}}
    public string Summary {get{return Source+"   /   "+Episode+"   /   "+Size+"   /   "+When;}}
    public string Rating {get{return Passed?(Spec.Contains("日文")?"日文":Source=="哔哩轻小说" || Source=="金石堂"?"中文":"符合"):Spec.StartsWith("BD")?"BD":Spec.StartsWith("WEB")?"WEB":"其他";}}
    public string Tint {get{return Passed?"#11685A":Spec.StartsWith("BD")?"#84501D":"#607387";}}
    public static string FormatBytes(long size){
        double amount=size;int n=0;while(amount>=1024 && n<4){amount/=1024;n++;}
        return amount.ToString("0.##")+" "+new[]{"B","KiB","MiB","GiB","TiB"}[n];
    }
    public bool Passed;
    // A bare series name inside a longer story arc is insufficient for a season match.
    public static bool PlainTitle(Entry e,string title){
        foreach(string alias in e.Names){
            string name=alias.Normalize(NormalizationForm.FormKC);
            int at=title.IndexOf(name,StringComparison.OrdinalIgnoreCase);
            if(at<0)continue;
            string tail=title.Substring(at+name.Length).TrimStart(' ','!','?','。','~','-','·','_');
            if(Regex.IsMatch(tail,@"(?i)^(?:$|[/\[\]【】()|★]|第\s*\d+|(?:BD(?:Rip)?|WEB|FLAC|1080p|720p|2160p|日语|日語|全集|合集)|\d{1,3}(?:$|\s*[-~]))"))return true;
        }
        return false;
    }
    public static Hit Anime(Entry e,string title,string url,string source,string details="",Torrent.Facts manifest=null){
        string s=title.Normalize(NormalizationForm.FormKC);
        if(!e.Names.Any(n=>Entry.Norm(n)!="" && Entry.Norm(s).Contains(Entry.Norm(n))))return null;
        int season=Video.GetSeason(s);
        if(season>0 && season.ToString()!=e.Number)return null;
        string group=Video.Team(s);
        if(e.Names.Any(n=>Entry.Norm(n)==Entry.Norm(group)) || Regex.IsMatch(group,@"(?i)^(?:[第\d一二三四五六七八九十]+(?:月|季|集)|\d{3,4}[pi]|\d+k|BD|简|繁|字幕$|合[集辑]|[0-9-]+$|中文|新番|HEVC|AVC|WEB|MKV|[SＥ]\d+|[01-9a-f]{8}$)"))group="";
        string version=Video.Format(s);
        string claims=Fields(details);
        var sourceLine=Regex.Match(claims,@"(?im)^(?:片源|视频来源|視頻來源|Source|Video source|视频|視頻|Video)\s*[:：].*").Value;
        if(sourceLine!="" && !Regex.IsMatch(sourceLine,@"计划|計劃|以后|以後|待定|预告|預告|(?:非|无|無)\s*BD"))version=Video.Format(s+" "+sourceLine);
        string evidence=s+"\n"+claims;
        string episode=EpisodeText(s,claims,season);
        string audioText=Regex.Replace(s,@"(?i)(?:日语|日語|Japanese|jpn)\s*(?:字[幕體]|subs?)","")+" "+String.Join(" ",claims.Split('\n').Where(x=>Regex.IsMatch(x,@"(?i)^(音|Audio)")));
        string subText=s+" "+String.Join(" ",claims.Split('\n').Where(x=>Regex.IsMatch(x,@"(?i)^(字|sub)")));
        Func<string,bool> subHas=pattern=>Regex.IsMatch(subText,pattern,RegexOptions.IgnoreCase);
        Func<string,bool> has=pattern=>Regex.IsMatch(evidence,pattern,RegexOptions.IgnoreCase);
        bool hard=has(@"硬字|内嵌|內嵌|烧录|燒錄|hard[ ._-]?sub|hardsubbed");
        const string japanese=@"(?i)日[语語文]音[轨軌]|日[语語配]|日文原声|日文原聲|[国國]日双[语語]|[国國]日雙語|(?<![a-z])(?:jpn|japanese|ja)(?![a-z])";
        const string highFidelity=@"(?i)FLAC|TRUE[ ._-]?HD|LPCM|DTS[ ._-]?HD[ ._-]?MA|无损|無損";
        bool ja=Regex.IsMatch(audioText,japanese);
        var audioRows=AudioLines(claims);
        // A different dub's FLAC track must not qualify lossy Japanese audio.
        bool lossless=audioRows.Length>0 && ja?audioRows.Any(row=>Regex.IsMatch(row,japanese) && Regex.IsMatch(row,highFidelity)):Regex.IsMatch(audioText,highFidelity);
        if(has(@"(?:日[语語]|JPN)\s*(?:AAC|OPUS|AC3|DDP)|(?:AAC|OPUS|AC3|DDP)\s*(?:日[语語]|JPN)|(?:非|伪|偽)无损|有损转|有損轉"))lossless=false;
        bool zh=subHas(@"简[体中繁日]|簡[體中繁日]|繁[中體体日]|中文|CH[ST]|GB_BIG5|zh[-_](?:cn|tw|hans|hant)");
        bool noSubs=subHas(@"(?:无|無|不含|没有|沒有|不带|未附)\s*(?:中文|简中|繁中|简繁)?(?:外挂|外掛|字幕|中字)|(?:外挂|外掛)(?:字幕)?\s*[:：]?\s*(?:无|無)|no[ ._-]?(?:subtitles?|subs)");
        bool external=zh && !noSubs && subHas(@"外挂|外掛|external|sidecar") && !subHas(@"(?:外挂|外掛|external)\s*(?:音轨|音軌|audio|评论音轨|英语|英文|日文字幕)|(?:音轨|音軌|audio)\s*(?:外挂|外掛|external)");
        if(hard)external=false;
        if(subHas(@"(?:PGS|VobSub|图形字幕|圖形字幕)") && !has(@"(?<![a-z])(?:ASS|SRT)(?![a-z])"))external=false;
        bool text=subHas(@"(?<![a-z])(?:ass|srt)(?![a-z])");
        bool internalText=subHas(@"内封|內封|软字|軟字|softsub") && !has("pgs|vobsub");
        bool soft=has("mkv") && internalText;
        bool listed=manifest!=null && manifest.Caption!=null && !hard;
        if(listed){external=zh=text=true;noSubs=false;}
        else if(manifest!=null && manifest.NoSidecars && external){external=false;if(!soft)noSubs=true;}
        bool alt=has(@"剧场|劇場|映画|外传|外傳|番外|OVA|OAD|MOVIE|特别篇|特別篇|スピンオフ") &&
            !e.Names.Any(n=>Regex.IsMatch(n,@"剧场|劇場|映画|外传|外傳|番外|OVA|OAD|MOVIE|特别篇|特別篇",RegexOptions.IgnoreCase));
        var why=new List<string>();
        if(Regex.IsMatch(s,@"(?i)(?:S(?:eason)?\s*\d+(?:\s*[-~–～&+]\s*S(?:eason)?\s*\d+|[-~–～&+]\d+)|第[一二三四五六七八九十\d]+[-~–～][一二三四五六七八九十\d]+季)"))why.Add("跨季合集");
        if(Regex.IsMatch(s,@"(?i)无字幕|無字幕|不含字幕|预告|預告|招募|求种|求種"))why.Add("需核对发布内容");
        if(version!="BD")why.Add(version=="未知"?"片源不明":version);
        if(season==0 && e.Number!="1")why.Add("季未注明");
        if(season==0 && e.Number=="1" && !PlainTitle(e,s))why.Add("未标明篇名或季次");
        if(has(@"(?i)\bOST\b|歌曲集|音乐合集|音樂合集|原声集|イラスト集|\bGAME\b"))why.Add("非正片标签");
        if(alt)why.Add("衍生作");
        if(Video.MiniTheater.IsMatch(s))why.Add("小剧场");
        if(!ja)why.Add("日语未明");
        if(!lossless)why.Add("无损未明");
        if(hard)why.Add("硬字幕");
        else if(noSubs)why.Add("未附外挂中字");
        else if(!zh)why.Add("中文未明");
        else if(!external && !(soft && e.Soft))why.Add(soft?"未开启软字幕":"外挂未明");
        string lang=subHas("简|簡|CHS|zh[-_](?:cn|hans)")?(subHas("繁|CHT|zh[-_](?:tw|hant)")?"简繁":"简中"):subHas("繁|CHT|zh[-_](?:tw|hant)")?"繁中":"中文";
        string sub=hard?"硬字幕":noSubs?"无":external?lang+"外挂"+(text?" "+Regex.Match(subText,@"(?i)(?<![a-z])(?:ass|srt)(?![a-z])").Value.ToUpperInvariant():""):internalText && zh?lang+"内封":subHas(@"PGS|VobSub")?"未知 · 图形字幕":"未知";
        if(listed)sub=manifest.Caption;
        if(manifest!=null && manifest.MainCount>0 && !manifest.Complete && !(soft && e.Soft) &&
            (manifest.SubtitleCount>0 || external)){
            why.Add(manifest.Coverage);external=false;
            if(manifest.Caption==null)sub="字幕覆盖不全";
        }
        if(manifest!=null && manifest.MainCount==0)why.Add("清单中未见正片");
        string visual=s+" "+sourceLine;
        string pixels=Known(Video.Pixels(visual));
        string encoding=Known(Video.Picture(visual).Replace(pixels,"").Trim());
        string audio=Known(Video.Audio(audioText));
        string medium=Video.DiscLabel(visual,version).Replace("UHD BDRip","BDRip UHD").Replace("UHD BD","BD UHD");
        if(version=="WEB / TV")medium=Regex.IsMatch(visual,@"(?i)HDTV|TVRip")?"TV":Regex.IsMatch(visual,@"(?i)web[ ._-]?dl")?"WEB-DL":Regex.IsMatch(visual,@"(?i)web[ ._-]?rip")?"WEBRip":"WEB";
        if(medium=="来源冲突")medium="未知 · 冲突";
        var hit=new Hit{Title=title,Source=source,Url=url,Group=Known(group),
            Episode=episode,Medium=medium,Resolution=pixels,Codec=encoding,Audio=audio,Language=ja?"日语":"未知",Subtitle=sub,Lossless=lossless,External=external,
            Spec=medium+" · "+pixels+" · "+encoding+" · "+(audioRows.Length>0?String.Join(" / ",audioRows):
                (ja?"日语":"语言未知")+" "+Video.AudioLabel(audio)+(lossless?" 无损":""))+" · "+sub,
            Passed=why.Count==0,Eligible=why.Count==0 && group!="" && !has("预告|預告|招募|求种|求種|S[0-9]+(?:-|~|–)S?[0-9]+") &&
                !Regex.IsMatch(group,@"(?i)^(?:4k|1080p|720p|bdrip|bd|mkv|简中|繁中)$"),
            Reason=why.Count==0?(listed?manifest.Coverage:claims==""?"标题标注符合条件":"发布说明符合条件"):String.Join("、",why),Rank=(version=="BD"?100:0)-(alt?60:0)-(season==0 && e.Number!="1"?48:0)+(has("全集|合集|01-12|01-24")?8:0)+(external?20:0)+(text && external?5:0)+(has("简|簡|CHS")?4:0)+(lossless?18:0)+(ja?8:0)+(has("原生")?3:0)};
        if(source=="蜜柑计划" && Regex.IsMatch(url,@"^https://mikanani\.me/Home/Episode/[a-fA-F0-9]{40}$"))
            hit.Magnet="magnet:?xt=urn:btih:"+url.Substring(url.Length-40);
        hit.ShortTitle=e.Names.First();hit.Evidence=claims;hit.Manifest=manifest;
        return hit;
    }
    public static bool Volume(string title,string name,string number){
        return !String.IsNullOrEmpty(number) && BookNumber.Match(title,name)==number;
    }
}
public class Batch {
    public List<Hit> Hits=new List<Hit>();
    public List<string> Notes=new List<string>();
    public int Successful;
    public string Report(Entry e){
        if(Successful==0)return "没有可用来源，请检查来源状态";
        if(Hits.Any(h=>h.Passed))return "匹配 "+Hits.Count(h=>h.Passed)+" 条";
        return e.Novel?"未找到书名和卷号均匹配的结果":"未找到符合规格的版本";
    }
}
public partial class Source {
    public string Name;
    public bool Novel;
    public bool Japanese {get{return Novel && (Name=="日本国会图书馆" || Name=="乐天图书" || Name=="BOOK☆WALKER 日本");}}
    public string Prefix;
    public Func<Entry,string,List<Hit>> Read;
    public Func<Entry,Func<string,string>,List<Hit>> Lookup;
    public static readonly Source[] All={
        Rss("蜜柑计划","https://mikanani.me/RSS/Search?searchstr=","mikanani.me"),
        Rss("ACG.RIP","https://acg.rip/.xml?term=","acg.rip"),
        Rss(GardenSizes.Site,"https://share.dmhy.org/topics/rss/rss.xml?keyword=","share.dmhy.org"),
        Rss("萌番组 · Garden","https://api.animes.garden/feed.xml?provider=moe&search=","animes.garden"),
        Rss("Nyaa","https://nyaa.si/?page=rss&c=1_0&q=","nyaa.si"),
        Feed("萌番组 · 最新","https://bangumi.moe/rss/latest","bangumi.moe"),
        Feed("ANi · 最新","https://api.ani.rip/ani-download.xml","resources.ani.rip"),
        new Source{Name="WebTorrent · 开放作品",Lookup=OpenFilms},
        new Source{Name="Bangumi 书目",Novel=true,Lookup=(e,get)=>{
            var info=BookCatalog.Fetch(e.Names[0],get);
            var row=info.FindVolume(e);
            return row==null?new List<Hit>():new List<Hit>{row};
        }},
        new Source{Name=EpubIndex.Site,Novel=true,Lookup=EpubIndex.Lookup},
        new Source{Name="金石堂",Novel=true,Lookup=King},
        new Source{Name="日本国会图书馆",Novel=true,Lookup=Ndl},
        new Source{Name="乐天图书",Novel=true,Lookup=Rakuten},
        new Source{Name="哔哩轻小说",Novel=true,Lookup=Bili.Lookup},
        new Source{Name="BOOK☆WALKER 日本",Novel=true,Prefix="https://bookwalker.jp/category/3/?word=",Read=Japan}
    };
    public static string Get(string url){return Request(url,null);}
    internal static string Request(string url,string json){return Encoding.UTF8.GetString(Bytes(url,json)).TrimStart('\uFEFF');}
    static readonly SourceCooldown cooldown=new SourceCooldown();
    internal static DateTime CoverResume {get{return cooldown.Until("lain.bgm.tv");}}
    internal const string CoverStatusKey="Yorumi.CoverHttpStatus";
    internal static void CloseCoverResponse(WebException error,int status){
        // Framework 4.8 throws on StatusCode after disposal. Preserve only the
        // status so the cover loader can distinguish a missing size from a denial.
        using(error.Response)error.Data[CoverStatusKey]=status;
    }
    public static byte[] Bytes(string url,string json=null){
        return Bytes(url,json,CancellationToken.None);
    }
    internal static byte[] Bytes(string url,string json,CancellationToken cancel){
        cancel.ThrowIfCancellationRequested();
        var req=(HttpWebRequest)WebRequest.Create(url);
        string host=req.RequestUri.Host;
        cooldown.Check(host,DateTime.UtcNow);
        // Increase only the poster CDN's connection pool. The request queue is bounded separately.
        if(host=="lain.bgm.tv" && req.ServicePoint.Address.Host==host && req.ServicePoint.ConnectionLimit<SeasonCovers.Concurrency)
            req.ServicePoint.ConnectionLimit=SeasonCovers.Concurrency;
        try{
            using(cancel.Register(req.Abort))return Receive(req,url,json);
        }
        catch(WebException ex){
            var response=ex.Response as HttpWebResponse;
            if(response==null)throw;
            int status=(int)response.StatusCode;
            if(status!=429){
                if(host=="lain.bgm.tv")CloseCoverResponse(ex,status);
                else response.Dispose();
                throw;
            }
            var now=DateTime.UtcNow;
            using(response)cooldown.Pause(host,response.Headers["Retry-After"],now);
            cooldown.Check(host,now);
            throw;
        }
    }
    static byte[] Receive(HttpWebRequest req,string url,string json){
        if(url.EndsWith(".torrent") || req.RequestUri.Host=="lain.bgm.tv")req.AllowAutoRedirect=false;
        req.UserAgent=BuildInfo.Client+" (Windows; personal media catalog)";
        req.Timeout=13000;req.ReadWriteTimeout=13000;req.MaximumAutomaticRedirections=3;
        req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
        if(json!=null){
            req.Method="POST";req.ContentType="application/json";
            var data=Encoding.UTF8.GetBytes(json);
            // Send the small search body with its headers on direct connections.
            // A proxy's service point may be shared by unrelated destinations.
            if(req.RequestUri.Host=="api.bgm.tv" && req.RequestUri.AbsolutePath=="/v0/search/subjects"){
                req.ContentLength=data.Length;
                if(req.ServicePoint.Address.Host==req.RequestUri.Host)req.ServicePoint.Expect100Continue=false;
            }
            using(var output=req.GetRequestStream())output.Write(data,0,data.Length);
        }
        using(var r=(HttpWebResponse)req.GetResponse())
        using(var stream=r.GetResponseStream())
        using(var ms=new MemoryStream()){
            if(r.ResponseUri.Host!=req.RequestUri.Host || r.ResponseUri.Scheme!="https")throw new Exception("重定向至其他站点，已跳过");
            var buf=new byte[32768];int n;
            while((n=stream.Read(buf,0,buf.Length))>0){
                if(ms.Length+n>6000000){
                    if(req.RequestUri.Host=="lain.bgm.tv")throw new InvalidDataException("封面文件过大。");
                    throw new Exception("页面过大");
                }
                ms.Write(buf,0,n);
            }
            return ms.ToArray();
        }
    }
    static Source Rss(string name,string prefix,string host){
        return new Source{Name=name,Prefix=prefix,Read=(e,xml)=>{
            var list=new List<Hit>();
            using(var reader=XmlReader.Create(new StringReader(xml),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null})){
                var channel=XDocument.Load(reader).Root.Element("channel");
                if(channel==null)throw new Exception("没有 RSS 频道");
                foreach(var item in channel.Elements("item")){
                    Uri link;var title=(string)item.Element("title");
                    bool nyaa=host=="nyaa.si";
                    string raw=(string)item.Element(nyaa?"guid":"link");
                    if(host=="share.dmhy.org"){
                        if(!Regex.IsMatch((string)item.Element("category")??"","動畫|全集|劇場|动画"))continue;
                        raw=(raw??"").Replace("http://share.dmhy.org/","https://share.dmhy.org/");
                    }
                    if(String.IsNullOrWhiteSpace(title)|| !Uri.TryCreate(raw,UriKind.Absolute,out link) || link.Host!=host || link.Scheme!="https" || link.UserInfo!="" || !link.IsDefaultPort)continue;
                    if(!e.Names.Any(n=>Entry.Norm(title).Contains(Entry.Norm(n))))continue;
                    string desc=(string)item.Element("description")??"";
                    desc=WebUtility.HtmlDecode(Regex.Replace(Regex.Replace(desc,@"(?i)<(?:br\s*/?|/p)>","\n"),"<[^>]*>","")).Trim();
                    var hit=Hit.Anime(e,title,link.AbsoluteUri,name,desc);if(hit==null)continue;
                    hit.Description=desc.StartsWith(title,StringComparison.Ordinal)?desc.Substring(title.Length):desc;
                    var enc=item.Element("enclosure");
                    Uri source;
                    string enclosure=nyaa?(string)item.Element("link"):enc==null?null:(string)enc.Attribute("url");
                    if(Uri.TryCreate(enclosure,UriKind.Absolute,out source) && source.Scheme=="https" && source.Host==host && source.IsDefaultPort && source.UserInfo=="" && source.AbsolutePath.EndsWith(".torrent"))
                        hit.Torrent=source.AbsoluteUri;
                    long.TryParse((string)item.Descendants().FirstOrDefault(n=>n.Name.LocalName=="contentLength")??(enc==null?null:(string)enc.Attribute("length")),out hit.Bytes);
                    DateTime.TryParse((string)item.Descendants().FirstOrDefault(n=>n.Name.LocalName=="pubDate"),System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.AllowWhiteSpaces,out hit.Date);
                    if(hit.Bytes<=1)hit.Bytes=ParseSize((string)item.Elements().FirstOrDefault(x=>x.Name.LocalName=="size"));
                    string hash=(string)item.Elements().FirstOrDefault(x=>x.Name.LocalName=="infoHash");
                    if(hash==null && enclosure!=null)hash=Regex.Match(enclosure,@"(?i)^magnet:\?xt=urn:btih:([a-z0-9]+)").Groups[1].Value;
                    if(!String.IsNullOrEmpty(hash)){
                        hash=HexHash(hash);
                        if(hash!=null)hit.Magnet="magnet:?xt=urn:btih:"+hash;
                    }
                    hit.Seeders=Hit.CountOf((string)item.Elements().FirstOrDefault(x=>x.Name.LocalName=="seeders"));
                    hit.Leechers=Hit.CountOf((string)item.Elements().FirstOrDefault(x=>x.Name.LocalName=="leechers"));
                    if(hit.Seeders.HasValue){hit.SeedSource=name;hit.Description=hit.SeedInfo+"\n"+hit.Description;}
                    list.Add(hit);
                }
            }return list;
        }};
    }
    static List<Hit> Japan(Entry e,string html){
        var hits=new List<Hit>();
        if(!html.Contains("BOOK☆WALKER") || (!html.Contains("t-o-heading-book-title") && !html.Contains("見つかりません") && !html.Contains("該当する作品")))throw new Exception("没有可解析的公开书目，可能无结果或页面已变更");
        foreach(Match m in Regex.Matches(html,@"href=""(https://bookwalker\.jp/de[a-f0-9-]{36}/)""[^>]{0,500}class=""t-o-heading-book-title__link[^""]*""[^>]{0,250}title=""([^""]+)""")){
            string title=WebUtility.HtmlDecode(m.Groups[2].Value);
            if(!e.Names.Any(n=>Hit.Volume(title,n,e.Number)))continue;
            hits.Add(new Hit{Title=title,Spec="日文书目 · 发售状态见原页",Reason="商店原页 · 非汉化",Source="BOOK☆WALKER 日本",Url=m.Groups[1].Value,Group="日文原版",Episode=e.Label,Passed=true});
        }
        return hits;
    }
    internal static IEnumerable<string> SearchTerms(Entry e){
        return e.Names.Select(x=>e.Novel?x:Regex.Replace(x,@"(?i)\s*(?:第[一二三四五六七八九十\d]+[季期]|\sS\d{1,2})$",""))
            .Where(x=>Entry.Norm(x)!="").Distinct().Take(4);
    }
    public static Batch Run(Entry e,IEnumerable<Source> sources,Func<string,string> get){
        var result=new Batch();
        foreach(var src in sources.Where(x=>x.Novel==e.Novel)){
            var local=new List<Hit>();string error=null;bool ok=false;
            if(src.Lookup!=null){
                try{local.AddRange(src.Lookup(e,get));ok=true;}
                catch(Exception ex){error=ex.Message;}
            }else foreach(string n in SearchTerms(e)){
                try{
                    string url=src.Prefix+Uri.EscapeDataString(n+(src.Novel?e.Number:""))+(src.Novel?"&order=score&np=1":"");
                    local.AddRange(src.Read(e,get(url)));ok=true;
                }catch(Exception ex){error=ex.Message;break;}
            }
            if(ok)result.Successful++;
            result.Hits.AddRange(local);
            result.Notes.Add(src.Name+" · "+(ok?local.Select(x=>x.HashKey).Distinct().Count()+" 条":"")+(error==null?"":" "+error));
        }
        if(result.Notes.Count==0)result.Notes.Add("此类来源均已关闭");
        Hit.MergeHealth(result.Hits);
        // An identical release may arrive from several sites. Preserve an exact weekly pin
        // before collapsing mirrors, otherwise a faster mirror can hide the requested site.
        result.Hits=result.Hits.GroupBy(h=>h.HashKey).Select(g=>{
            if(e.Weekly!=null && g.Skip(1).Any()){
                var pinned=e.Weekly.Matched(e,g).OrderByDescending(x=>x.Hit.Date).FirstOrDefault();
                if(pinned!=null)return pinned.Hit;
            }
            return g.OrderByDescending(h=>h.Passed).ThenByDescending(h=>h.Rank).First();
        }).OrderByDescending(h=>h.Passed).ThenByDescending(h=>h.Rank).ToList();
        return result;
    }
}
