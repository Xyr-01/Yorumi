using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Xml.Serialization;
using System.Windows.Media.Imaging;

// Public title cross-references. IDs point to the series, not to a specific volume.
// Validate each network response and volume again before showing a result.
public class BookRef {
    public int Bgm,Bili;
    public string[] Names;
    public BookRef(int bgm,int bili,params string[] names){Bgm=bgm;Bili=bili;Names=names;}
    public static readonly BookRef[] Registry={
        new BookRef(0,4451,"这里是终局停滞委员会。","这里是终末停滞委员会。","這裡是終局停滯委員會。","こちら、終末停滞委員会。"),
        new BookRef(5397,1667,"刀剑神域","刀剑神域 Sword Art Online","Sword Art Online","ソードアート・オンライン","刀劍神域","SAO"),
        new BookRef(343241,3095,"败犬女主太多了","败北女角太多了！","敗北女角太多了！","負けヒロインが多すぎる！"),
        new BookRef(101114,2013,"无职转生","无职转生 ～到了异世界就拿出真本事～","無職轉生～到了異世界就拿出真本事～","無職転生 ～異世界行ったら本気だす～"),
        new BookRef(432919,0,"无职转生 蛇足篇","無職転生 蛇足編"),
        new BookRef(156126,2600,"药屋少女的呢喃","药师少女的独语","藥師少女的獨語","薬屋のひとりごと"),
        new BookRef(0,6,"关于我转生变成史莱姆这档事","關於我轉生變成史萊姆這檔事","転生したらスライムだった件"),
        new BookRef(0,2025,"青春猪头少年","青春豬頭少年"),
        new BookRef(219247,2342,"86-不存在的战区-","86―エイティシックス―","86－不存在的戰區－"),
        new BookRef(341376,2979,"Silent Witch 沉默魔女的秘密","沉默魔女的秘密","Silent Witch 沉默魔女的祕密","サイレント・ウィッチ 沈黙の魔女の隠しごと"),
        new BookRef(132823,8,"欢迎来到实力至上主义的教室","歡迎來到實力至上主義的教室","ようこそ実力至上主義の教室へ"),
        new BookRef(300270,2727,"我们不可能成为恋人！绝对不行。 (※似乎可行？)","恋人不行","わたしが恋人になれるわけないじゃん、ムリムリ！（※ムリじゃなかった!?）"),
        new BookRef(328731,2890,"义妹生活","義妹生活"),
        new BookRef(385028,3379,"铃芽之旅","鈴芽之旅","小説 すずめの戸締まり"),
        new BookRef(329803,3279,"没有明天的我们，在昨天相恋"),
        new BookRef(3559,824,"魔法禁书目录","魔法禁書目錄","とある魔術の禁書目録"),
        new BookRef(573423,4649,"玩乐关系","玩玩的恋爱关系","あそびのかんけい"),
        new BookRef(270200,75,"想要成为影之实力者","我想成为影之强者","我想成為影之強者！","陰の実力者になりたくて!"),
        new BookRef(50538,9,"游戏人生","游戏人生 NO GAME NO LIFE","NO GAME NO LIFE","ノーゲーム・ノーライフ"),
        new BookRef(210070,0,"游戏人生 · 外传","游戏人生外传 实践性战争游戏"),
        new BookRef(86421,3,"在地下城寻求邂逅是否搞错了什么","期待在地下城邂逅有錯嗎","ダンジョンに出会いを求めるのは間違っているだろうか"),
        new BookRef(130540,3006,"期待在地下城邂逅有错吗 外传 剑姬神圣谭","剑姬神圣谭","在地下城寻求邂逅是否搞错了什么 · 外传","剑姬神圣谭 (在地下城寻求邂逅是否搞错了什么 外传)"),
        new BookRef(613150,0,"超辉夜姬！","超时空辉夜姬","超かぐや姫！")
    };
    public static BookRef Find(params string[] terms){
        var keys=new HashSet<string>(terms.Where(x=>!String.IsNullOrWhiteSpace(x)).Select(Entry.Norm));
        return Registry.FirstOrDefault(r=>r.Names.Any(n=>keys.Contains(Entry.Norm(n))));
    }
    public static string[] Aliases(Entry e){
        var known=Find(e.Names);
        return e.Names.Concat(known==null?new string[0]:known.Names).Distinct().ToArray();
    }
    public static bool Equal(string a,string b){
        if(Entry.Norm(a)==Entry.Norm(b))return true;
        var x=Find(a);
        return x!=null && x==Find(b);
    }
}
public class BookVolume {
    public string Number,Title,Image;
    public int Id;
    public string Url {get{return "https://bgm.tv/subject/"+Id;}}
}
public class BookCatalog {
    public int Id;
    public string Title,Native,Image;
    public List<BookVolume> Volumes=new List<BookVolume>();
    public static string NumberOf(string title,string name){return BookNumber.Match(title,name);}
    public static string FileFor(string dir,string title){
        return CacheFile.Keyed(dir,Entry.Norm(title),".xml");
    }
    public static BookCatalog Cached(string dir,string title){
        string file=FileFor(dir,title);
        if(!File.Exists(file))return null;
        try{using(var f=File.OpenRead(file)){
            var book=(BookCatalog)new XmlSerializer(typeof(BookCatalog)).Deserialize(f);
            foreach(var v in book.Volumes)v.Number=NumberOf(v.Title,book.Native);
            return book;
        }}
        catch(Exception){return null;}
    }
    public void Save(string dir,string key){
        CacheFile.Write(FileFor(dir,key),f=>new XmlSerializer(typeof(BookCatalog)).Serialize(f,this));
    }
    public static BookCatalog Fetch(string key,Func<string,string> get,Subject chosen=null){
        var known=BookRef.Find(key);
        var ser=new JavaScriptSerializer{MaxJsonLength=6500000};
        var s=chosen;
        if(s==null && known!=null && known.Bgm>0)s=ser.Deserialize<Subject>(get("https://api.bgm.tv/v0/subjects/"+known.Bgm));
        if(s==null){
            var rows=Subject.Find(key,true).Where(x=>!x.nsfw && x.platform=="小说" && x.Titles().Any(n=>!String.IsNullOrWhiteSpace(n) && BookRef.Equal(key,n))).ToArray();
            if(rows.Count(x=>x.series)==1)s=rows.First(x=>x.series);
            else if(rows.Length==1)s=rows[0];
        }
        if(s==null || s.nsfw || s.id<=0 || s.platform!="小说" || s.type!=1)throw new Exception("没有精确匹配的轻小说书目");
        if(chosen==null && known!=null && known.Bgm!=0 && (known.Bgm!=s.id || !s.Titles().Any(n=>!String.IsNullOrEmpty(n) && known.Names.Any(a=>Entry.Norm(a)==Entry.Norm(n)))))
            throw new Exception("书目名称与目录不符");
        var result=new BookCatalog{Id=s.id,Title=String.IsNullOrEmpty(s.name_cn)?s.name:s.name_cn,Native=s.name,Image=s.images==null?null:s.images.common??s.images.large};
        if(!s.series)return result;
        var related=ser.Deserialize<List<Subject>>(get("https://api.bgm.tv/v0/subjects/"+s.id+"/subjects"));
        foreach(var v in related.Where(x=>x.type==1 && x.relation=="单行本" && x.id>0 && !x.nsfw && !String.IsNullOrWhiteSpace(x.name))){
            string number=NumberOf(v.name,s.name);
            result.Volumes.Add(new BookVolume{Id=v.id,Title=v.name,Number=number,Image=v.images==null?null:v.images.common??v.images.large});
        }
        if(result.Volumes.Count>0 && String.IsNullOrEmpty(result.Image))result.Image=result.Volumes[0].Image;
        return result;
    }
    // Some series have one unnumbered, identically named book alongside
    // volumes 2 onward. Offer a lead on the shelf only. Never mutate Number
    // or let the lead qualify as an exact release or a download.
    internal BookVolume PossibleFirst(){
        if(String.IsNullOrWhiteSpace(Native) || Volumes.Any(v=>v.Number=="1") || !Volumes.Any(v=>v.Number=="2"))return null;
        string name=BookNumber.Normalize(Native);
        var same=Volumes.Where(v=>v.Id>0 && v.Id!=Id && String.IsNullOrEmpty(v.Number) &&
            BookNumber.Normalize(v.Title)==name).Take(2).ToArray();
        return same.Length==1?same[0]:null;
    }
    public Hit FindVolume(Entry e){
        var v=Volumes.FirstOrDefault(x=>x.Number==e.Number);
        if(v==null)return null;
        return new Hit{Title=v.Title,Url=v.Url,Source="Bangumi 书目",Group="日文单行本",Spec="日文单行本",Episode=e.Label,
            Description="系列单行本目录，卷号匹配。",Passed=true,Reason="公开书目",Rank=2};
    }
    public BitmapImage Art(string dir,Work w,bool online){
        return Posters.Get(dir,w,online,new Subject{id=Id,images=new Subject.Images{common=Image}},true);
    }
}
