using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

internal static partial class EpubSave {
    // No extraction. Resolve links inside the archive; fragments can point to a heading.
    static ZipArchiveEntry Linked(ZipArchive zip,string from,string href){
        if(String.IsNullOrWhiteSpace(href) || href.StartsWith("#") || href.Contains("\\") || href.Contains(":") || href.StartsWith("/"))return null;
        Uri target;
        if(!Uri.TryCreate(new Uri("https://book.invalid/"+from),href,out target) || target.Host!="book.invalid")return null;
        string name=Uri.UnescapeDataString(target.AbsolutePath.TrimStart('/'));
        return zip.GetEntry(name);
    }
    static string VolumeHeading(string text){
        if(String.IsNullOrWhiteSpace(text) || text.Length>300)return null;
        var value=text.Trim().Normalize(NormalizationForm.FormKC);
        if(!Regex.IsMatch(value,@"(?i)^(?:第?\s*[\d零〇一二两兩三四五六七八九十百千]+(?:\.\d+)?\s*[卷巻]|vol\.?\s*\d+)"))return null;
        return BookNumber.Match("书 "+value,"书");
    }
    static string Contents(ZipArchive zip,XDocument opf,string root){
        var hints=new HashSet<string>();
        var identifiers=opf.Descendants().Where(x=>x.Name.LocalName=="identifier").Select(x=>x.Value.Trim()).ToArray();
        bool catalog=identifiers.Any(id=>Regex.IsMatch(id,@"^wk8[1-9][0-9]{0,5}$"));
        bool topOnly=catalog || identifiers.Any(id=>id.StartsWith("urn:yorumi:wk8",StringComparison.Ordinal));
        Func<string,string> volume=label=>catalog?OpdsPublication.Number(label):VolumeHeading(label);
        var files=opf.Descendants().Where(x=>x.Name.LocalName=="item" &&
            ((string)x.Attribute("media-type")=="application/x-dtbncx+xml" || ((string)x.Attribute("properties")??"").Split(' ').Contains("nav")));
        foreach(var file in files.Take(2)){
            try{
                var entry=Linked(zip,root,(string)file.Attribute("href"));if(entry==null)continue;
                var navigation=ReadXml(entry,true);
                foreach(var point in navigation.Descendants().Where(x=>x.Name.LocalName=="navPoint")){
                    if(topOnly && point.Ancestors().Any(x=>x.Name.LocalName=="navPoint"))continue;
                    var label=point.Elements().FirstOrDefault(x=>x.Name.LocalName=="navLabel");
                    string number=volume(label==null?null:label.Value);if(number==null)continue;
                    var link=point.Descendants().FirstOrDefault(x=>x.Name.LocalName=="content");
                    if(link!=null && Linked(zip,entry.FullName,(string)link.Attribute("src"))!=null)hints.Add(number);
                }
                foreach(var nav in navigation.Descendants().Where(x=>x.Name.LocalName=="nav" && x.Attributes().Any(a=>
                    a.Name.LocalName=="type" && a.Value.Split(' ').Contains("toc") || a.Name.LocalName=="role" && a.Value=="doc-toc"))){
                    foreach(var link in nav.Descendants().Where(x=>x.Name.LocalName=="a")){
                        if(topOnly && link.Ancestors().Count(x=>x.Name.LocalName=="li")>1)continue;
                        string number=volume(link.Value);
                        if(number!=null && Linked(zip,entry.FullName,(string)link.Attribute("href"))!=null)hints.Add(number);
                    }
                }
            }catch(Exception){/* an optional table of contents is not proof of a complete volume */}
        }
        return hints.Count==0?null:String.Join(",",hints.OrderBy(x=>decimal.Parse(x,CultureInfo.InvariantCulture)).Take(500));
    }
    internal static string CollectionHints(string path){
        try{return new FileInfo(path).Length<=OpdsTransfer.Limit?Validate(path):null;}
        catch(Exception){return null;}
    }
}
