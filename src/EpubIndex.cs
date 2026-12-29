using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

public partial class Hit {
    public EpubFile BookFile {get;set;}
    public bool HasBookFile {get{return BookFile!=null;}}
    public bool HasOpds {get{return HasBookFile && BookFile.OpdsId!=null;}}
    public string BookCredit {get{return HasOpds?BookFile.OpdsAuthor:null;}}
    public string BundleAction {get{return SendingBundle?"保存中":SentBundle?"已保存":"下载合集";}}
    internal bool SendingBundle,SentBundle;
    internal string PublicShareCode;
    public bool HasBookShare {get{return PublicShareCode!=null;}}
}

public sealed class EpubFile {
    public string Title,Series,Volume,Url,SourceDate;
    internal string Contents;
    internal string OpdsId,OpdsScript,OpdsAuthor;
    internal bool OpdsExact;
    internal int MissingImages;
    internal EpubFile SelectOpds(bool collection,bool traditional){
        if(OpdsId==null)throw new InvalidOperationException("请先选择文库版本。");
        var copy=(EpubFile)MemberwiseClone();
        if(collection)copy.Volume=null;
        copy.OpdsScript=traditional?"zh_TW":"zh_CN";
        return copy;
    }
    public bool IsCollection {get{return String.IsNullOrEmpty(Volume);}}
    public string Label {get{return IsCollection?"合集":"第 "+Volume+" 卷";}}
}

// Read the public catalog only. Only construct URLs in the catalog's two public file
// stores, and ignore arbitrary URLs, external drive entries and private credentials.
public static class EpubIndex {
    public const string Site="文库 EPUB";
    public const string Home="https://wenku.mojimoon.top/";
    const string ShareRoot="https://wenku8.lanzov.com/";
    public sealed class Document {public List<Record> items {get;set;}public string lz {get;set;}}
    public sealed class Record {
        public string t {get;set;}
        public string a {get;set;}
        public string au {get;set;}
        public string n {get;set;}
        public string x {get;set;}
        public string xu {get;set;}
        public string du {get;set;}
        public string l {get;set;}
        public string p {get;set;}
        public string v {get;set;}
        public string vs {get;set;}
        public List<Edition> B {get;set;}
        public string[] Names {get{return new[]{t,a}.Where(x=>!String.IsNullOrWhiteSpace(x)).ToArray();}}
    }
    public sealed class Edition {
        public string d {get;set;}
        public string r {get;set;}
        public string t {get;set;}
        public string u {get;set;}
        public int[] i {get;set;}
        public object[][] v {get;set;}
    }
    static readonly object gate=new object();
    static volatile Record[] cache;
    static DateTime updated;
    public static Record[] Read(string html){
        var block=Regex.Match(html,@"(?si)<script\b[^>]*\bid\s*=\s*[""']data[""'][^>]*>(.*?)</script>");
        if(!block.Success)throw new FormatException("下载索引暂时不可用");
        var data=new JavaScriptSerializer{MaxJsonLength=6000000,RecursionLimit=24}.Deserialize<Document>(block.Groups[1].Value);
        if(data==null || data.items==null || data.items.Count==0)throw new FormatException("未读取到书目索引");
        if(data.lz!=ShareRoot)foreach(var row in data.items.Where(r=>r!=null)){row.l=null;row.p=null;}
        return data.items.Where(row=>row!=null && !String.IsNullOrWhiteSpace(row.t) && row.t.Length<=260).ToArray();
    }
    static Record[] Records(Func<string,string> get){
        if(get!=Source.Get)return Read(get(Home));
        lock(gate){
            if(cache!=null && DateTime.UtcNow-updated<TimeSpan.FromHours(6))return cache;
            try{
                cache=Read(get(Home));updated=DateTime.UtcNow;
            }catch(Exception){if(cache==null)throw;}
            return cache;
        }
    }
    internal static IEnumerable<Record> Suggestions(string word,bool refresh){
        var data=refresh?Records(Source.Get):cache;string key=Entry.Norm(word);
        if(data==null || key.Length<2)return Enumerable.Empty<Record>();
        return data.Where(x=>x.Names.Any(n=>Entry.Norm(n).Contains(key)))
            .OrderByDescending(x=>x.Names.Any(n=>Entry.Norm(n).StartsWith(key)))
            .ThenBy(x=>x.t.Length).Take(7);
    }
    static string PlainUrl(Record row){
        if(String.IsNullOrEmpty(row.x))return null;
        var fields=row.x.Split('/');
        if(fields.Length>2 || !Regex.IsMatch(fields[0],@"^20[0-9]{2}(?:to20[0-9]{2})?$"))return null;
        string file;
        if(fields.Length==2)file=fields[1];
        else{
            if(!Regex.IsMatch(row.xu??"", @"^\d{4}-\d\d-\d\d$"))return null;
            file=row.t+(String.IsNullOrEmpty(row.a)?"":"("+row.a+")")+" - "+row.au+" - "+row.xu.Replace("-","")+".epub";
        }
        if(!file.EndsWith(".epub",StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(file,@"[\\/\p{Cc}]") || file.Length>400)return null;
        return "https://raw.githubusercontent.com/ixinzhi/lightnovel-"+fields[0]+"/master/"+Uri.EscapeDataString(file);
    }
    static Hit Build(Entry query,Record row,string url,string volume,string label,string date){
        var file=new EpubFile{Series=query.DisplayTitle,Title=row.t,Url=url,Volume=volume,SourceDate=date};
        var info=file.IsCollection?"纯文字合集，未核实包含所选卷。":"按卷名匹配，未核实全文。";
        var details=Video.Join("  ·  ",row.t,row.au,label,date);
        return new Hit{Title=details,BookFile=file,Source=Site,Group="中文 EPUB",Spec=file.IsCollection?"纯文字 EPUB":"单卷 EPUB",Url=url,
            Episode=file.Label,Reason=details+"\n"+info+"  点击选择保存位置。",Description=info,
            Passed=!file.IsCollection,Eligible=false,Rank=file.IsCollection?3:25};
    }
    static Hit Share(Entry entry,Record row){
        if(!Regex.IsMatch(row.l??"",@"\Ab[a-zA-Z0-9]{8,9}\z") || !Regex.IsMatch(row.p??"",@"\A[a-zA-Z0-9]{4}\z"))return null;
        decimal latest,wanted;
        if(!Decimal.TryParse(row.vs,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out latest) ||
            !Decimal.TryParse(entry.Number,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out wanted) ||
            latest<wanted || latest>9999 || !Hit.Volume(row.t+" "+row.v,row.t,row.vs))return null;
        // The catalog lists the latest update only. A share is not evidence of any complete volume.
        string desc=Video.Join(" · ",row.t,row.au,"标至第 "+row.vs+" 卷",row.du);
        string note=desc+"\n公开分享目录，未逐卷核实。点击复制公开提取码并打开蓝奏云，自行选择文件。";
        return new Hit{Title=desc,Source="蓝奏云",Url=ShareRoot+row.l,Group="中文 EPUB",Spec="网盘目录",Episode="标至 "+row.vs+" 卷",
            Reason=note,Description=note,PublicShareCode=row.p,Rank=2,Passed=false,Eligible=false};
    }
    public static List<Hit> Lookup(Entry entry,Func<string,string> get){
        var keys=new HashSet<string>(BookRef.Aliases(entry).Select(Entry.Norm).Where(x=>x!=""));
        var rows=Records(get).Where(r=>r.Names.Any(n=>keys.Contains(Entry.Norm(n)))).ToList();
        var hits=new List<Hit>();
        foreach(var row in rows){
            if(row.B!=null && Regex.IsMatch(row.n??"", @"^[1-9]\d{0,8}$")){
                foreach(var edition in row.B){
                    if(edition==null || edition.v==null || !String.IsNullOrEmpty(edition.r) || !String.IsNullOrEmpty(edition.t) ||
                        !Regex.IsMatch(edition.d??"", @"^\d{0,5}$"))continue;
                    for(int k=0;k<edition.v.Length;k++){
                        var part=edition.v[k];
                        if(part==null || part.Length<1)continue;
                        // The physical file index can include side stories; it is NOT a volume number.
                        var label=Convert.ToString(part[0],CultureInfo.InvariantCulture);
                        if(!Hit.Volume(row.t+" "+label,row.t,entry.Number))continue;
                        int slot=edition.i==null?k+1:k<edition.i.Length?edition.i[k]:0;
                        if(slot<=0 || slot>9999)continue;
                        var path=row.n+"-"+(String.IsNullOrEmpty(edition.d)?"":edition.d+"-")+"v"+slot.ToString("00")+".epub";
                        hits.Add(Build(entry,row,"https://github.com/mojimoon/wenku8-epub/releases/download/book-"+row.n+"/"+path,entry.Number,label,edition.u));
                    }
                }
            }
            var raw=PlainUrl(row);if(raw!=null)hits.Add(Build(entry,row,raw,null,"合集",row.xu));
            var share=Share(entry,row);if(share!=null)hits.Add(share);
        }
        return hits;
    }
}
