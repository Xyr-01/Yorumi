using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.IO;
using System.Xml;
using System.Xml.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;

public partial class Source {
    public static string HexHash(string hash){
        if(Regex.IsMatch(hash,@"(?i)^[0-9a-f]{40}$"))return hash.ToLowerInvariant();
        if(!Regex.IsMatch(hash,@"(?i)^[a-z2-7]{32}$"))return null;
        var result=new StringBuilder();int buffer=0,bits=0;
        foreach(char c in hash.ToUpperInvariant()){
            buffer=(buffer<<5)|"ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".IndexOf(c);bits+=5;
            if(bits>=8){bits-=8;result.Append(((buffer>>bits)&255).ToString("x2"));}
        }
        return result.ToString();
    }
    internal static long ParseSize(string text){
        var m=Regex.Match(text??"",@"(?i)([\d.]+)\s*([KMGT])i?B");double number;
        if(!m.Success||!Double.TryParse(m.Groups[1].Value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out number))return 0;
        return (long)(number*Math.Pow(1024," KMGT".IndexOf(m.Groups[2].Value.ToUpperInvariant(),StringComparison.Ordinal)));
    }
    static Source Feed(string name,string url,string host){
        var s=Rss(name,url,host);
        s.Lookup=(e,get)=>s.Read(e,get(url));return s;
    }
    static List<Hit> OpenFilms(Entry e,Func<string,string> get){
        var hits=new List<Hit>();
        string text=get("https://raw.githubusercontent.com/webtorrent/webtorrent/master/docs/free-torrents.md");
        foreach(Match m in Regex.Matches(text,@"(?m)^- (.*?) \[.*?\]\((https://webtorrent\.io/torrents/[\w.-]+\.torrent)\).*?(magnet:\?xt=urn:btih:[a-f0-9]{40})")){
            string title=m.Groups[1].Value;
            if(e.Names.Any(n=>Entry.Norm(title).Contains(Entry.Norm(n))))hits.Add(new Hit{
                Title=title,Url="https://github.com/webtorrent/webtorrent/blob/master/docs/free-torrents.md",Torrent=m.Groups[2].Value,
                Magnet=m.Groups[3].Value,Group="开放作品",Spec="公开发行",Source="WebTorrent · 开放作品",Episode="独立作品",Reason="非 BD · 开放许可",Description="WebTorrent 公开作品目录，可预览文件清单和验证下载客户端。"});
        }
        return hits;
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    static extern int LCMapString(uint locale,uint flags,string src,int size,StringBuilder dest,int max);
    internal static string Traditional(string input){
        var b=new StringBuilder(input.Length*2+4);
        return LCMapString(0x804,0x4000000,input,-1,b,b.Capacity)>0?b.ToString():input;
    }
    static Hit Listing(Entry e,string src,string title,string url,string label,string description){
        return new Hit{Source=src,Group=label,Spec=label,Title=title,Url=url,Description=description,Passed=true,
            Reason="书目线索 · 请在原页核对，不触发汉化提醒",Episode=e.Label};
    }
    static List<Hit> King(Entry e,Func<string,string> get){
        var hits=new List<Hit>();
        foreach(var n in BookRef.Aliases(e).Where(x=>!Regex.IsMatch(x,@"[\u3040-\u30ff]")).Select(Traditional)
            .Select(x=>x.TrimEnd('！','!','。',' ')).Where(x=>x.Length>1).Distinct().Take(3)){
            string html=get("https://www.kingstone.com.tw/search/key/"+Uri.EscapeDataString(n+" ("+e.Number+")")+"/");
            if(!html.Contains("金石堂"))throw new Exception("书目页面不可用");
            foreach(Match m in Regex.Matches(html,@"href=""(/basic/\d+/)[^""]*"">([^<\r\n]+)</a>")){
                string title=WebUtility.HtmlDecode(m.Groups[2].Value).Normalize(NormalizationForm.FormKC);
                if(Regex.IsMatch(title,"漫畫|畫集|試閱|海報|周邊|特典|設定集|掛曆"))continue;
                string plain=Regex.Replace(title,"^【電子書】","");
                if(!Hit.Volume(plain,n,e.Number) && !Hit.Volume(Regex.Replace(plain,@"^[a-zA-Z0-9 '._-]+",""),n,e.Number))continue;
                hits.Add(Listing(e,"金石堂",title,"https://www.kingstone.com.tw"+m.Groups[1].Value,
                    title.Contains("電子書")?"繁中电子书":"繁中书目","金石堂公开商品目录。购买、试读和上架情况见原页，未核验整卷可读。"));
            }
            if(hits.Count>0)break;
        }
        return hits;
    }
    static List<Hit> Rakuten(Entry e,Func<string,string> get){
        var hits=new List<Hit>();
        foreach(var n in e.Names.Take(3)){
            string html=get("https://books.rakuten.co.jp/search?sitem="+Uri.EscapeDataString(n+e.Number));
            if(!html.Contains("楽天ブックス"))throw new Exception("未返回乐天书目页");
            foreach(Match m in Regex.Matches(html,@"href=""(https://books\.rakuten\.co\.jp/rb/\d+/)[^""]*"">\s*<img[^>]+alt=""([^""]+)""")){
                string title=WebUtility.HtmlDecode(m.Groups[2].Value);
                if(Hit.Volume(title,n,e.Number))hits.Add(Listing(e,"乐天图书",title,m.Groups[1].Value,"日文出版目录","可在商店原页查看出版社、发售和购买信息。"));
            }
        }
        return hits;
    }
    static List<Hit> Ndl(Entry e,Func<string,string> get){
        var hits=new List<Hit>();
        foreach(var n in e.Names.Take(3)){
            var xml=get("https://ndlsearch.ndl.go.jp/api/opensearch?title="+Uri.EscapeDataString(n+" "+e.Number)+"&cnt=100");
            using(var reader=XmlReader.Create(new StringReader(xml),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null})){
                var doc=XDocument.Load(reader);
                if(doc.Root.Name.LocalName!="rss")throw new Exception("未返回公开书目");
                foreach(var item in doc.Descendants("item")){
                    string title=(string)item.Element("title"),url=(string)item.Element("link"),details=(string)item.Element("description")??"";
                    string volume=(string)item.Elements().FirstOrDefault(x=>x.Name.LocalName=="volume");
                    if(String.IsNullOrEmpty(volume) || String.IsNullOrEmpty(title) || !Regex.IsMatch(url??"",@"^https://ndlsearch\.ndl\.go\.jp/books/") || !Regex.IsMatch(details,@"913\.6|ライトノベル|電撃文庫|MF文庫|ファンタジア文庫"))continue;
                    if(!Hit.Volume(title+" "+volume,n,e.Number))continue;
                    hits.Add(Listing(e,"日本国会图书馆",title+" "+volume,url,"日文馆藏",WebUtility.HtmlDecode(Regex.Replace(details,"<[^>]*>"," "))));
                }
            }
        }
        return hits;
    }
}
