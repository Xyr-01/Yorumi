using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

// Shared by the book shelf, online catalogs, release labels and local filenames.
internal static class BookNumber {
    const string Numeric=@"[0-9]{1,4}(?:\.[0-9]{1,2})?";
    const string Cjk=@"[零〇一二两兩三四五六七八九十百千]+";
    static readonly Regex Partial=new Regex(@"(?i)试读|試し読み|試読|試閱|試讀|预览|預覽|样章|特別版サンプル|合本|合订|合訂|分冊|分册|漫画|漫畫|コミック|先行公開|体験版|セット|特典のみ|ダイジェスト|合集|[上下中]册|[上下中]冊|(?:^|\s|[【\[(])(?:上|下|中|前篇|后篇|後篇|上篇|下篇)(?:\s|$|[】\])])");
    static readonly Regex Variant=new Regex(@"(?i)外传|外傳|外伝|番外|蛇足篇|短篇|短編|特典|前传|前傳|后传|後傳|プログレッシブ|\bProgressive\b|\bSide\s*Story\b");
    static readonly Regex Mark=new Regex(@"(?i)(?<!\d)(?:第\s*|(?:Vol|Ep)\.?\s*)?(?<no>"+Numeric+"|"+Cjk+@")\s*[卷巻]|(?<!\d)(?:第\s*|(?:Vol|Ep)\.?\s*|[\[【(]\s*)?(?<no>"+Numeric+@")(?=\s|$|[.:\]】)])");
    static readonly string[] Romans={"","I","II","III","IV","V","VI","VII","VIII","IX","X","XI","XII","XIII","XIV","XV","XVI","XVII","XVIII","XIX","XX"};
    internal static string Normalize(string text){return (text??"").Normalize(NormalizationForm.FormKC).Trim();}
    public static int Chinese(string text){
        int value=0,digit=-1,prev=10000;
        foreach(char c in text.Replace('〇','零').Replace('两','二').Replace('兩','二')){
            int unit=c=='十'?10:c=='百'?100:c=='千'?1000:0;
            if(unit>0){
                if(unit>=prev)return 0;
                value+=Math.Max(1,digit)*unit;prev=unit;digit=-1;
            }else{
                int n="零一二三四五六七八九".IndexOf(c);
                if(n<0 || digit>999)return 0;
                digit=Math.Max(0,digit)*10+n;
            }
        }
        return value+Math.Max(0,digit);
    }
    static string Read(string token){
        if(token=="")return null;
        if(!Char.IsDigit(token[0]))token=Chinese(token).ToString(CultureInfo.InvariantCulture);
        decimal number;
        return decimal.TryParse(token,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out number) && number>0 && number<=9999
            ?number.ToString("0.##",CultureInfo.InvariantCulture):null;
    }
    public static string Match(string title,string name){
        var s=Normalize(title);var expected=Entry.Norm(name??"");
        if(expected=="" || Partial.IsMatch(s))return null;
        foreach(Match m in Regex.Matches(s,@"(?<=\s)([IVX]{1,6})(\.5)?(?=\s|$)")){
            if(Entry.Norm(s.Remove(m.Index,m.Length))!=expected)continue;
            int index=Array.IndexOf(Romans,m.Groups[1].Value);
            if(index>0)return index+m.Groups[2].Value;
        }
        foreach(Match m in Mark.Matches(s)){
            if(m.Index==0 || Entry.Norm(s.Substring(0,m.Index))!=expected)continue;
            string tail=s.Substring(m.Index+m.Length).TrimStart(' ',')',']','】','-','.',':');
            if(Variant.IsMatch(tail) || Partial.IsMatch(tail) || Regex.IsMatch(tail,@"^(?:~|～|至|到|\+|–)\s*\d"))continue;
            return Read(m.Groups["no"].Value);
        }
        return null;
    }
    public static string Split(string text,bool allowPlain,out string title){
        title=Normalize(text);
        var match=Regex.Match(title,@"(?i)(?:\s*第?\s*(?<no>"+Numeric+"|"+Cjk+@")\s*[卷巻]|\s+Vol\.?\s*(?<no>"+Numeric+@"))$");
        if(!match.Success && allowPlain)match=Regex.Match(title,@"\s+(?:第\s*)?(?<no>"+Numeric+@")$");
        if(!match.Success || match.Index==0 || Char.IsDigit(title[match.Index-1]) && Char.IsDigit(title[match.Index]))return null;
        var no=Read(match.Groups["no"].Value);
        if(no==null)throw new Exception("卷号应为正数，例如 7 或 7.5。");
        title=title.Substring(0,match.Index).Trim();
        return no;
    }
    public static string FileNumber(string stem,out string series){
        stem=Normalize(stem);series=stem;
        if(Partial.IsMatch(stem))return null;
        // Prefer an explicit volume marker over a number in the series name (e.g. 86).
        var candidates=Mark.Matches(stem).Cast<Match>().Where(x=>x.Index==0 || !Char.IsDigit(stem[x.Index-1])).ToList();
        var match=candidates.LastOrDefault(x=>Regex.IsMatch(x.Value,@"(?i)第|[巻卷]|vol|ep"))??
            candidates.LastOrDefault(x=>x.Index>0 || x.Length==stem.Length || !Char.IsDigit(x.Value[0]));
        if(match==null)return null;
        var suffix=stem.Substring(match.Index+match.Length);
        if(Variant.IsMatch(suffix))return null;
        if(match.Groups["no"].Length==4 && Regex.IsMatch(match.Value,@"^(?:19|20)\d\d$"))return null;
        series=stem.Substring(0,match.Index).Trim(' ','.','-','_','[','(');
        return Read(match.Groups["no"].Value);
    }
}
