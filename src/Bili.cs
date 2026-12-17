using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Net;

public static class Bili {
    const string Home="https://www.linovelib.com";
    // Published volume pages verified against the public catalog. Never use as notification evidence.
    internal static Hit SavedPage(Entry entry){
        var known=BookRef.Find(entry.Names);
        if(known==null || known.Bili!=4451 || !String.IsNullOrWhiteSpace(entry.Catalog))return null;
        string id=entry.Number=="5"?"310983":entry.Number=="6"?"331632":null;
        if(id==null)return null;
        return new Hit{Title=known.Names[0]+" "+entry.Label,Episode=entry.Label,Source="哔哩轻小说",Spec="已存目录链接",
            Url=Home+"/novel/4451/vol_"+id+".html",Reason="本次无法读取目录，打开已收录的卷页。",Eligible=false,Passed=false};
    }
    public static string Clean(string input){
        if(String.IsNullOrWhiteSpace(input))return "";
        var m=Regex.Match(input.Trim(),@"^https://www\.linovelib\.com/novel/(\d{1,9})(?:\.html|/catalog/?)$");
        if(!m.Success)throw new Exception("只接受 https://www.linovelib.com/novel/数字.html 或 /novel/数字/catalog 公开地址，请去掉参数。");
        return Home+"/novel/"+m.Groups[1].Value+"/catalog";
    }
    public static List<Hit> Lookup(Entry e,Func<string,string> get){
        string catalog=Clean(e.Catalog);
        var named=BookRef.Find(e.Names);
        var names=BookRef.Aliases(e).Select(Entry.Norm).ToArray();
        if(catalog=="" && named!=null && named.Bili>0)catalog=Home+"/novel/"+named.Bili+"/catalog";
        if(catalog==""){
            var home=get(Home+"/");
            foreach(Match a in Regex.Matches(home,@"<a [^>]*?href=""(?:https://www\.linovelib\.com)?/novel/(\d+)\.html""[^>]*>([^<]+)</a>")){
                if(!names.Contains(Entry.Norm(WebUtility.HtmlDecode(a.Groups[2].Value))))continue;
                catalog=Home+"/novel/"+a.Groups[1].Value+"/catalog";break;
            }
            if(catalog=="")throw new Exception("公开首页无匹配，站内搜索需验证，可填公开目录");
        }
        var root=new Uri(catalog).AbsolutePath.Replace("catalog","");
        var html=get(catalog);
        string book=WebUtility.HtmlDecode(Regex.Match(html,"<h1>([^<]+)</h1>").Groups[1].Value);
        if(!html.Contains("volume-list") || book=="")throw new Exception("目录不可用或需验证");
        if(!names.Contains(Entry.Norm(book)))throw new Exception("目录书名不符，请核对或添加别名「"+book+"」");
        var hits=new List<Hit>();
        foreach(var block in Regex.Split(html,"<div class=\"volume clearfix\"").Skip(1)){
            var heading=Regex.Match(block,@"<h2[^>]*><a href=""(/novel/\d+/vol_\d+\.html)"">([^<]+)</a>");
            if(!heading.Success || !heading.Groups[1].Value.StartsWith(root,StringComparison.Ordinal))continue;
            string title=WebUtility.HtmlDecode(heading.Groups[2].Value);
            if(!title.StartsWith(book,StringComparison.Ordinal))title=book+" "+title;
            if(!Hit.Volume(Regex.Replace(title,@"[（(]网译[）)]$",""),book,e.Number))continue;
            string list=block.Split(new[]{"</ul>"},StringSplitOptions.None)[0];
            bool blocked=Regex.IsMatch(list,@"试读|試閱|试看|試讀|预览|樣章|日版|原文|待翻译|未完|施工中|连载中|付费|需登录");
            var chapters=new HashSet<string>();bool end=false;
            foreach(Match link in Regex.Matches(list,@"<li[^>]*>\s*<a href=""([^""]+)""[^>]*>([^<]*)</a>")){
                var href=link.Groups[1].Value;
                var label=WebUtility.HtmlDecode(link.Groups[2].Value).Trim();
                if(!href.StartsWith(root,StringComparison.Ordinal) || !Regex.IsMatch(href,@"^/novel/\d+/\d+\.html$") ||
                    label=="" || !chapters.Add(href)){blocked=true;continue;}
                if(Regex.IsMatch(label,@"^(?:后记|後記|译后记|譯後記|全卷完|本卷完)")){end=true;break;}
            }
            bool full=end && chapters.Count>=4 && !blocked;
            hits.Add(new Hit{Source="哔哩轻小说",Group="中文目录",Description=String.Join("\n",Regex.Matches(list,@"<li[^>]*>\s*<a [^>]*>([^<]*)</a>").Cast<Match>().Select(m=>WebUtility.HtmlDecode(m.Groups[1].Value))),Episode=e.Label,Title=title,Url=Home+heading.Groups[1].Value,
                Spec=full?"中文目录 · 含后记":"中文目录",Reason=full?chapters.Count+" 个独立章节链接，含后记，未核实全文":"未确认完整 · 不提醒",Passed=true,Eligible=full,Rank=full?10:1});
        }
        return hits;
    }
    public static int Chinese(string s){return BookNumber.Chinese(s);}
}
