using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Xml;
using System.Xml.Linq;

// Interactive lookup only. A catalog match identifies a work, never a proven volume.
// No acquisition requests, previews or automatic reminders are issued from this class.
internal static class OpdsCatalog {
    const string Host="https://opds.wol.moe/zh_CN/";
    internal const string Search=Host+"search.opds?q=";
    internal const string Snapshot="https://raw.githubusercontent.com/mojimoon/wenku8/main/out/wenku_catalog.json";
    const int FeedLimit=2*1024*1024,IndexLimit=4*1024*1024;
    internal static readonly SourceCooldown Cooldown=new SourceCooldown();
    static readonly object gate=new object();
    static Book[] cached;
    static DateTime expires;
    static readonly Regex Qualifier=new Regex(@"(?i)外[传傳伝史]|番外|短篇|[续續続]篇|前[传傳伝]|[后後]日[谈談]|[新改][装裝]版|[册冊]$|第[一二三四五六七八九十\d]+部$|增[订訂]版|[节節][选選]|[删刪][减減]版|限定版|特[裝装]版|特[典別别]|漫[画畫]|コミック|[画畫]集|[剧劇][场場]版|篇$|\bSS\d*\b|\bZERO$");

    internal sealed class Book {
        internal string Id,Title,Author,Updated;
        internal string[] Names(){
            var title=BookNumber.Normalize(Title);
            var part=Regex.Match(title,@"^(.+?)\(([^()]+)\)$");
            if(!part.Success || Qualifier.IsMatch(part.Groups[1].Value) || Qualifier.IsMatch(part.Groups[2].Value))return new[]{title};
            return new[]{title,part.Groups[1].Value.Trim(),part.Groups[2].Value.Trim()};
        }
    }
    sealed class IndexPage {public Dictionary<string,Row[]> pages {get;set;}}
    sealed class Row {
        public int aid {get;set;}
        public string title {get;set;}
        public string author {get;set;}
        public string update {get;set;}
        public bool blocked {get;set;}
    }
    static Book Make(string id,string title,string author,string updated){
        title=(title??"").Trim();author=(author??"").Trim();
        if(!Regex.IsMatch(id??"",@"\A[1-9][0-9]{0,5}\z") || title.Length==0 || title.Length>300 || author.Length>160 ||
            title.Contains("|") || title.Contains("｜") || title.Any(Char.IsControl) || author.Any(Char.IsControl))return null;
        string date=Regex.Match(updated??"",@"^\d{4}-\d\d-\d\d").Value;
        return new Book{Id=id,Title=title,Author=author,Updated=date};
    }
    internal static Book[] ParseFeed(string xml){
        XNamespace atom="http://www.w3.org/2005/Atom";
        var settings=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=FeedLimit};
        XElement root;
        using(var reader=XmlReader.Create(new StringReader(xml),settings))root=XDocument.Load(reader).Root;
        if(root==null || root.Name!=atom+"feed")throw new InvalidDataException("电子书目录格式不正确。");
        var books=new List<Book>();
        var ids=new HashSet<string>();
        foreach(var row in root.Elements(atom+"entry")){
            string id=Regex.Match((string)row.Element(atom+"id")??"",@"\Aurn:wenku8articleid:([1-9][0-9]{0,5})\z").Groups[1].Value;
            if(id=="" || ids.Contains(id) || !row.Elements(atom+"link").Any(link=>
                (string)link.Attribute("type")=="application/epub+zip" &&
                (string)link.Attribute("rel")=="http://opds-spec.org/acquisition" &&
                (string)link.Attribute("href")==Host+"epub/"+id+".epub"))continue;
            var credit=row.Element(atom+"author");
            var book=Make(id,(string)row.Element(atom+"title"),credit==null?"":(string)(credit.Element(atom+"name")??credit),(string)row.Element(atom+"updated"));
            if(book!=null){ids.Add(id);books.Add(book);}
        }
        if(books.Count==0 && root.Elements(atom+"entry").Any())throw new InvalidDataException("无法核对文库的下载地址。");
        return books.ToArray();
    }
    internal static Book[] ParseSnapshot(string json){
        var data=new JavaScriptSerializer{MaxJsonLength=IndexLimit,RecursionLimit=12}.Deserialize<IndexPage>(json);
        if(data==null || data.pages==null)throw new InvalidDataException("备用目录不可用。");
        var books=data.pages.Values.Where(page=>page!=null).SelectMany(page=>page)
            .Where(row=>row!=null && !row.blocked && !String.IsNullOrWhiteSpace(row.update))
            .Select(row=>Make(row.aid.ToString(CultureInfo.InvariantCulture),row.title,row.author,row.update))
            .Where(b=>b!=null).GroupBy(b=>b.Id).Select(g=>g.First()).ToArray();
        if(books.Length==0)throw new InvalidDataException("备用目录不可用。");
        return books;
    }
    static string Read(string url,CancellationToken token){
        token.ThrowIfCancellationRequested();
        bool index=url==Snapshot;
        int limit=index?IndexLimit:FeedLimit;
        var request=(HttpWebRequest)WebRequest.Create(url);
        var host=request.RequestUri.Host;
        Cooldown.Check(host,DateTime.UtcNow);
        request.AllowAutoRedirect=false;
        request.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
        request.Timeout=request.ReadWriteTimeout=12000;
        request.UserAgent=BuildInfo.Client+" (Windows; OPDS reader)";
        request.Accept=index?"application/json, text/plain":"application/atom+xml, application/xml, text/xml";
        try{
            using(token.Register(request.Abort))
            using(var response=(HttpWebResponse)request.GetResponse()){
                var mime=(response.ContentType??"").Split(';')[0].Trim().ToLowerInvariant();
                bool valid=index?mime=="application/json" || mime=="text/plain":
                    mime=="application/atom+xml" || mime=="application/xml" || mime=="text/xml";
                if(!valid || response.StatusCode!=HttpStatusCode.OK || response.ContentLength>limit)
                    throw new InvalidDataException("书目响应无效或过大。");
                using(var input=response.GetResponseStream())
                using(var ms=new MemoryStream()){
                    var bytes=new byte[16384];int n;
                    while((n=input.Read(bytes,0,bytes.Length))>0){
                        token.ThrowIfCancellationRequested();
                        if(ms.Length+n>limit)throw new InvalidDataException("返回书目太多，请输入更完整的书名。");
                        ms.Write(bytes,0,n);
                    }
                    return new UTF8Encoding(false,true).GetString(ms.GetBuffer(),0,(int)ms.Length).TrimStart('\uFEFF');
                }
            }
        }catch(WebException error){
            using(var response=error.Response as HttpWebResponse){
                if(response!=null && (int)response.StatusCode==429)
                    Cooldown.Pause(host,response.Headers["Retry-After"],DateTime.UtcNow);
                token.ThrowIfCancellationRequested();
                throw;
            }
        }
    }
    internal static Book[] BackupCatalog(CancellationToken token){
        lock(gate){
            token.ThrowIfCancellationRequested();
            if(cached!=null && DateTime.UtcNow<expires)return cached;
            cached=ParseSnapshot(Read(Snapshot,token));expires=DateTime.UtcNow.AddHours(1);
            return cached;
        }
    }
    static Hit Offer(Entry query,Book book,bool exact,bool distinct){
        // A keyword, author or related series is never used as the name of the downloaded book.
        string name=exact && !distinct?query.DisplayTitle:book.Title;
        if(distinct && !String.IsNullOrWhiteSpace(book.Author))name+=" · "+book.Author;
        string url=Host+"epub/"+book.Id+".epub";
        var file=new EpubFile{Title=book.Title,Series=name,Volume=query.Number,OpdsId=book.Id,OpdsAuthor=book.Author,
            SourceDate=book.Updated,OpdsScript="zh_CN",OpdsExact=exact,Url=url};
        var line=Video.Join(" · ",book.Title,book.Author,book.Updated);
        return new Hit{Title=line,Spec=book.Title,BookFile=file,Source="文库 OPDS",Url=url,Group="中文 EPUB",
            Episode=file.Label,Reason=line+"\n从原书中提取"+file.Label+"。卷号不明或正文缺失时不会保存。",
            Passed=false,Eligible=false,Rank=exact?40:10};
    }
    internal static Batch Lookup(Entry query,CancellationToken token){
        return Lookup(query,token,Read);
    }
    internal static Batch Lookup(Entry query,CancellationToken token,Func<string,CancellationToken,string> get){
        var result=new Batch();
        var known=BookRef.Find(query.Names);
        string word=known!=null?known.Names[0]:query.DisplayTitle;
        var keys=new HashSet<string>(BookRef.Aliases(query).Select(Entry.Norm).Where(k=>k!=""));
        var terms=word.Split(new[]{' ','　'},StringSplitOptions.RemoveEmptyEntries).Select(Entry.Norm).Where(k=>k!="").ToArray();
        if(terms.Length==0 || keys.Count==0)return result;
        try{
            token.ThrowIfCancellationRequested();
            Book[] rows=null;
            bool fallback=false,failed=false;
            try{rows=ParseFeed(get(Search+Uri.EscapeDataString(word.Trim()),token));}
            catch(Exception){
                token.ThrowIfCancellationRequested();
                if(get==Read)Cooldown.Check("opds.wol.moe",DateTime.UtcNow);
                failed=true;
            }
            if(rows==null || rows.Length==0){
                fallback=true;
                var index=get==Read?BackupCatalog(token):ParseSnapshot(get(Snapshot,token));
                rows=index.Where(book=>{
                    var title=Entry.Norm(book.Title);
                    return keys.Any(key=>title.Contains(key)) || terms.All(t=>(title+Entry.Norm(book.Author)).Contains(t));
                }).ToArray();
            }
            token.ThrowIfCancellationRequested();
            var matches=rows.Select(b=>new{Book=b,Exact=b.Names().Any(n=>keys.Contains(Entry.Norm(n)))}).OrderByDescending(x=>x.Exact).ToList();
            bool ambiguous=matches.Count(x=>x.Exact)>1;
            var duplicate=new HashSet<string>(rows.GroupBy(b=>Entry.Norm(b.Title)).Where(g=>g.Count()>1).Select(g=>g.Key));
            foreach(var item in matches.Take(50))
                result.Hits.Add(Offer(query,item.Book,item.Exact,item.Exact && ambiguous || duplicate.Contains(Entry.Norm(item.Book.Title))));
            result.Successful=failed && matches.Count==0?0:1;
            result.Notes.Add("文库 OPDS"+(fallback?"（备用目录）":"")+" · "+(result.Successful==0?"主目录暂时不可用，备用目录没有匹配项":
                matches.Count>50?"仅显示前 50 条，请补全书名":matches.Count+" 条书目，下载时核对卷号"));
        }catch(Exception){
            if(!token.IsCancellationRequested){
                var resume=Cooldown.Until("opds.wol.moe");
                result.Notes.Add(resume>DateTime.UtcNow?"文库 OPDS · 请求过于频繁，请在 "+resume.ToLocalTime().ToString("HH:mm:ss")+" 后重试。":"文库 OPDS · 暂时无法读取书目，请稍后重试。");
            }
        }
        return result;
    }
}
