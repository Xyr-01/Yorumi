using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;
using System.Xml.Linq;

internal static partial class EpubSave {
    // The OPDS file is a whole book. Neither its file name nor the sequence of
    // files inside the ZIP establishes the requested volume.
    internal static string ExportOpds(string source,string output,string id,string script,string title,string author,string volume,CancellationToken token,
            Action<int> reportMissing=null,OpdsImages.Fetch fetchImage=null){
        bool created=false,complete=false;
        try{
            token.ThrowIfCancellationRequested();
            using(var input=File.OpenRead(source))
            using(var zip=new ZipArchive(input,ZipArchiveMode.Read)){
                var book=new OpdsPublication(zip,token,fetchImage);
                book.Load(id,script,title,author);
                var selected=book.Select(volume);
                string hints;
                using(var result=new FileStream(output,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
                    created=true;
                    if(selected!=null){
                        book.WriteVolume(result,selected);
                        hints=selected.Number;
                    }else{
                        hints=book.VerifyCollection();
                        input.Position=0;
                        var buffer=new byte[65536];int count;
                        while((count=input.Read(buffer,0,buffer.Length))!=0){
                            token.ThrowIfCancellationRequested();
                            result.Write(buffer,0,count);
                        }
                    }
                    result.Flush(true);
                }
                token.ThrowIfCancellationRequested();
                if(selected!=null && Validate(output)!=hints)throw new InvalidDataException("分卷目录校验失败。");
                if(reportMissing!=null)reportMissing(book.Missing);
                complete=true;
                return hints;
            }
        }catch(XmlException ex){throw new InvalidDataException("EPUB 目录或正文格式不完整。",ex);}
        finally{if(created && !complete)File.Delete(output);}
    }

    sealed class OpdsPublication {
        internal sealed class Page {
            internal string Label,Heading,Path;
            internal int Index;
            internal ZipArchiveEntry Entry;
        }
        internal sealed class Group {
            internal string Title,Number;
            internal List<Page> Pages=new List<Page>();
        }
        readonly ZipArchive zip;
        readonly CancellationToken token;
        readonly OpdsImages plates;
        readonly List<ZipArchiveEntry> otherPages=new List<ZipArchiveEntry>();
        internal int Missing;
        readonly List<Group> groups=new List<Group>();
        readonly List<Page> pages=new List<Page>();
        readonly Dictionary<string,string> images=new Dictionary<string,string>(StringComparer.Ordinal);
        readonly Dictionary<string,string> copies=new Dictionary<string,string>(StringComparer.Ordinal);
        readonly XNamespace html="http://www.w3.org/1999/xhtml",epub="http://www.idpf.org/2007/ops",
            pkg="http://www.idpf.org/2007/opf",dc="http://purl.org/dc/elements/1.1/",ncx="http://www.daisy.org/z3986/2005/ncx/";
        string identifier,bookTitle,credit,language,cover;
        long textLength,expanded;
        internal OpdsPublication(ZipArchive archive,CancellationToken cancellation,OpdsImages.Fetch fetchImage){
            zip=archive;token=cancellation;plates=new OpdsImages(fetchImage);
        }

        static void Require(bool valid,string message="EPUB 目录或章节不完整。"){
            if(!valid)throw new InvalidDataException(message);
        }
        static XElement Child(XElement node,string name){
            var child=node.Elements().FirstOrDefault(x=>x.Name.LocalName==name);
            Require(child!=null);
            return child;
        }
        static string Label(XElement point){
            string label=Child(Child(point,"navLabel"),"text").Value.Trim();
            Require(label.Length>0 && label.Length<=500);
            return label;
        }
        internal static string Number(string label){
            var text=BookNumber.Normalize(label).Replace('叁','三').Replace('參','三');
            if(Regex.IsMatch(text,@"^[0-9]{1,4}\.[0-9]{1,2}$"))text="第"+text+"卷";
            text=Regex.Replace(text,@"^(第?\s*[\d零〇一二两兩三四五六七八九十百千.]+)\s*集","$1卷");
            if(Regex.IsMatch(text,@"[卷巻]\s*[\p{P}\s]*(?:特[别別]篇|特[装裝]版|限定版|[发發]售[纪紀]念|[一二三]年[级級]篇|[上下中](?:\p{P}|\s|$)|SS\b)"))return null;
            return VolumeHeading(text);
        }
        static bool Same(string a,string b){
            a=BookNumber.Normalize(a);b=BookNumber.Normalize(b);
            return a==b || Source.Traditional(a)==Source.Traditional(b);
        }
        static bool SameTitle(string id,string title,string expected,string author){
            if(Same(title,expected))return true;
            // Accept only complete unqualified aliases, never a substring of a sequel.
            var book=new OpdsCatalog.Book{Title=expected};
            if(!String.IsNullOrEmpty(author) && title.Length>=4 && book.Names().Skip(1).Any(n=>Same(title,n)))return true;
            return id=="3617" && Same(author,"坂石游作") && Same(expected,"魔法使的搬运铺(魔法师的搬家公司／魔女货拉拉)") && Same(title,"魔法师的搬家公司(魔女货拉拉)") ||
                id=="4535" && Same(author,"白鸟かおる") && Same(expected,"唯独不会选择你") && Same(title,"绝不选择你");
        }
        internal void Load(string id,string script,string expected,string author){
            Require(zip.Entries.Count>0 && zip.Entries.Count<=18000 && zip.Entries.Sum(e=>e.Length)<=768L*1024*1024,"电子书解压后超出限制。");
            var paths=new HashSet<string>(StringComparer.Ordinal);
            foreach(var entry in zip.Entries){
                var path=entry.FullName.TrimEnd('/');
                Require(path.Length<=512 && !path.Contains("\\") && !path.Contains(":") && !path.Split('/').Any(s=>s=="" || s=="." || s=="..") &&
                    paths.Add(path) && entry.Length<=32*1024*1024,"EPUB 文件路径、大小或重复条目异常。");
            }
            Require(zip.GetEntry("META-INF/encryption.xml")==null,"此电子书需要专用阅读器。");
            var mime=zip.Entries[0];
            Require(mime.FullName=="mimetype" && mime.Length==20);
            using(var reader=new StreamReader(mime.Open()))Require(reader.ReadToEnd()=="application/epub+zip");
            var container=ReadXml(zip.GetEntry("META-INF/container.xml"));
            string root=container.Descendants().Where(x=>x.Name.LocalName=="rootfile").Select(x=>(string)x.Attribute("full-path")).FirstOrDefault();
            Require(root!=null && root.EndsWith(".opf",StringComparison.Ordinal));
            var package=ReadXml(zip.GetEntry(root)).Root;
            Require(package!=null && package.Name.LocalName=="package");
            var metadata=Child(package,"metadata");
            Func<string,string> field=name=>((string)metadata.Element(dc+name)??"").Trim();
            bookTitle=field("title");credit=field("creator");identifier=field("identifier");
            Require(Regex.IsMatch(id??"",@"\A[1-9][0-9]{0,5}\z") && identifier=="wk8"+id &&
                (script=="zh_CN" || script=="zh_TW") && field("language").Replace('-','_')==script &&
                bookTitle.Length>0 && bookTitle.Length<=300 && credit.Length<=160 && SameTitle(id,bookTitle,expected,author) &&
                (String.IsNullOrWhiteSpace(author) || Same(credit,author) || id=="2956" && Same(credit,"叁嶋与梦") && Same(author,"三嶋与梦")),
                "文件与所选书名、作者、书号或简繁版本不符，请重新搜索。");
            language=script=="zh_CN"?"zh-Hans":"zh-Hant";
            var manifest=new Dictionary<string,ZipArchiveEntry>(StringComparer.Ordinal);
            ZipArchiveEntry toc=null,nav=null;
            foreach(var item in Child(package,"manifest").Elements().Where(x=>x.Name.LocalName=="item")){
                var key=(string)item.Attribute("id");var target=Linked(zip,root,(string)item.Attribute("href"));
                Require(!String.IsNullOrEmpty(key) && !manifest.ContainsKey(key) && target!=null,"EPUB 清单中的文件缺失或重复。");
                manifest.Add(key,target);
                var type=(string)item.Attribute("media-type");
                string[] properties=((string)item.Attribute("properties")??"").Split(' ');
                if(type=="application/x-dtbncx+xml"){Require(toc==null);toc=target;}
                if(properties.Contains("nav")){Require(nav==null);nav=target;}
                if(properties.Contains("cover-image"))cover=target.FullName;
                if(type=="image/jpeg" || type=="image/png" || type=="image/gif")images[target.FullName]=type;
            }
            Require(toc!=null && (cover==null || images.ContainsKey(cover)));
            if(nav!=null)otherPages.Add(nav);
            var spine=new List<ZipArchiveEntry>();
            foreach(var item in Child(package,"spine").Elements().Where(x=>x.Name.LocalName=="itemref")){
                string key=(string)item.Attribute("idref");
                Require(key!=null && manifest.ContainsKey(key),"EPUB 阅读顺序包含未知章节。");
                if(manifest[key]!=nav)spine.Add(manifest[key]);
            }
            var map=Child(ReadXml(toc,true).Root,"navMap");
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var point in map.Elements().Where(x=>x.Name.LocalName=="navPoint")){
                var group=new Group{Title=Label(point)};
                group.Number=Number(group.Title);
                foreach(var node in point.DescendantsAndSelf().Where(x=>x.Name.LocalName=="navPoint" && !x.Elements().Any(c=>c.Name.LocalName=="navPoint"))){
                    var entry=Linked(zip,toc.FullName,(string)Child(node,"content").Attribute("src"));
                    Require(entry!=null && entry.Name.EndsWith(".xhtml",StringComparison.OrdinalIgnoreCase) &&
                        seen.Count<spine.Count && spine[seen.Count]==entry && seen.Add(entry.FullName),"EPUB 目录与阅读顺序不一致。");
                    string folder=root.Substring(0,root.LastIndexOf('/')+1);
                    group.Pages.Add(new Page{Label=Label(node),Entry=entry,Path=entry.FullName==folder+entry.Name?entry.Name:null});
                }
                Require(group.Pages.Count>0);
                if(groups.Count==0 && group.Pages.Count==1 && group.Pages[0].Entry.Name=="intro.xhtml"){
                    otherPages.Add(group.Pages[0].Entry);continue;
                }
                foreach(var page in group.Pages){
                    page.Index=pages.Count;
                    page.Heading=Entry.Norm(group.Title+page.Label);
                    pages.Add(page);
                }
                groups.Add(group);
            }
            Require(groups.Count>0 && spine.Count==seen.Count,"EPUB 目录与阅读顺序不一致。");
        }
        internal Group Select(string volume){
            if(String.IsNullOrEmpty(volume))return null;
            var found=groups.Where(g=>g.Number==volume).ToArray();
            Require(found.Length==1,found.Length==0?"目录中没有明确的第 "+volume+" 卷，可另选合集。":"目录中有多个第 "+volume+" 卷，无法确定分卷，请核对合集。");
            Require(found[0].Pages.Count>1,"第 "+volume+" 卷的目录只有一项，无法核实是否完整。可选择下载合集后查看。");
            Require(!found[0].Pages.Any(p=>Regex.IsMatch(p.Label,@"[（(]待[补補][）)]\s*$")),"本卷含待补章节，未保存为单卷。");
            return found[0];
        }
        // Embedded raster illustrations are resolved inside the original archive.
        string Picture(ZipArchiveEntry file,ZipArchive output,XElement manifest){
            Require(file!=null && images.ContainsKey(file.FullName),"章节中缺少插图文件。");
            string href;
            if(copies.TryGetValue(file.FullName,out href))return href;
            var type=images[file.FullName];
            Require(file.Length>=12 && file.Length<=16*1024*1024,"插图大小异常。");
            byte[] data;
            using(var input=new BinaryReader(file.Open()))data=input.ReadBytes((int)file.Length+1);
            bool jpeg=type=="image/jpeg",png=type=="image/png";
            var prefix=jpeg?new byte[]{255,216,255}:png?new byte[]{137,80,78,71,13,10,26,10}:new byte[]{71,73,70,56};
            var suffix=jpeg?new byte[]{255,217}:png?new byte[]{0,0,0,0,73,69,78,68,174,66,96,130}:new byte[]{59};
            Require(data.Length==file.Length && data.Take(prefix.Length).SequenceEqual(prefix) && data.Skip(data.Length-suffix.Length).SequenceEqual(suffix),
                "电子书插图不完整。");
            string key="image"+copies.Count;
            href=key+(jpeg?".jpg":png?".png":".gif");
            copies[file.FullName]=href;
            if(output!=null){
                Reserve(data.Length);
                using(var stream=output.CreateEntry("EPUB/"+href).Open())stream.Write(data,0,data.Length);
                manifest.Add(Item(key,href,type,file.FullName==cover?"cover-image":null));
            }
            return href;
        }
        static string Plain(string text){return Regex.Replace(text,@"[\s\p{Cf}]+","");}
        static bool External(string src){
            return src!=null && (src.Contains(":") || src.StartsWith("//",StringComparison.Ordinal));
        }
        static int ExternalCount(XElement root){
            return root.Descendants().Count(x=>x.Name.LocalName=="img" && External((string)x.Attribute("src")));
        }
        List<XElement> Lines(Page page,bool collection=false){
            token.ThrowIfCancellationRequested();
            var root=ReadXml(page.Entry,true).Root;
            Require(root!=null && root.Name.LocalName=="html" && !root.Descendants().Any(x=>
                x.Name.LocalName=="script" || x.Name.LocalName=="iframe" || x.Name.LocalName=="object" ||
                x.Attributes().Any(a=>a.Name.LocalName.StartsWith("on",StringComparison.OrdinalIgnoreCase))),"章节包含异常内容。");
            var body=Child(root,"body");
            if(collection)Missing+=ExternalCount(body);
            var content=body.Descendants().FirstOrDefault(x=>(string)x.Attribute("class")=="content")??body;
            var lines=new List<XElement>();
            var line=new StringBuilder();
            var heading=Plain(page.Label);
            string error="「"+page.Label+"」正文不完整，未保存文件。";
            Action flush=()=>{
                string value=line.ToString().Trim();line.Clear();
                string chars=Plain(value);
                if(chars=="" || lines.Count==0 && (chars==heading || chars.Length<=200 && Entry.Norm(chars)==page.Heading))return;
                Require(!chars.Contains("\uFFFD"),error);
                lines.Add(new XElement(html+"p",value));
            };
            Action<XElement,int> walk=null;
            walk=(parent,depth)=>{
                Require(depth<48,error);
                foreach(var node in parent.Nodes()){
                    var text=node as XText;
                    if(text!=null){line.Append(text.Value);continue;}
                    var element=node as XElement;
                    if(element==null)continue;
                    var tag=element.Name.LocalName;
                    if(tag=="br"){flush();continue;}
                    if(tag=="img"){
                        flush();
                        string src=(string)element.Attribute("src")??"";
                        lines.Add(new XElement(html+"img",new XAttribute("src",src),new XAttribute("alt","插图")));
                        continue;
                    }
                    if(tag=="style")continue;
                    bool block=tag=="div" || tag=="p" || tag=="li" || tag=="section" || tag=="blockquote" || tag.Length==2 && tag[0]=='h';
                    if(block)flush();
                    walk(element,depth+1);
                    if(block)flush();
                }
            };
            walk(content,0);flush();
            return lines;
        }
        // Some chapters include the following chapters verbatim. Trim only when
        // two successive NCX headings AND a passage in the next file corroborate it.
        void TrimOverlap(Page page,List<XElement> lines){
            if(page.Index+2>=pages.Count)return;
            var next=pages[page.Index+1];var after=pages[page.Index+2];
            if(next.Heading==after.Heading || next.Heading.Length<3)return;
            int first=-1;
            for(int i=1;i<lines.Count;i++){
                string value=lines[i].Value;
                if(value.Length==0 || value.Length>200)continue;
                var label=Entry.Norm(value);
                if(label==next.Heading){first=i;continue;}
                if(first<0 || label!=after.Heading)continue;
                string sample=Plain(String.Concat(lines.Skip(first+1).Take(i-first-1).Select(x=>x.Value)));
                if(sample.Length<80)return;
                string neighbor=Plain(String.Concat(Lines(next).Select(x=>x.Value)));
                if(neighbor.Contains(sample.Substring(0,Math.Min(180,sample.Length))))lines.RemoveRange(first,lines.Count-first);
                return;
            }
        }
        XElement Chapter(Page page,ZipArchive output,XElement manifest){
            var lines=Lines(page,output==null);
            if(output!=null)TrimOverlap(page,lines);
            var result=new XElement(html+"body",new XElement(html+"h1",new XAttribute("id","chapter"),page.Label));
            string error="「"+page.Label+"」正文不完整，未保存文件。";
            int count=0,illustrations=0;
            foreach(var line in lines){
                if(line.Name==html+"img"){
                    var src=(string)line.Attribute("src");
                    illustrations++;
                    if(External(src)){
                        if(output==null)continue;
                        var href=plates.Embed(identifier.Substring(3),page.Path,src,token,(key,data)=>{
                            Reserve(data.Length);
                            using(var stream=output.CreateEntry("EPUB/"+key+".jpg").Open())stream.Write(data,0,data.Length);
                            manifest.Add(Item(key,key+".jpg","image/jpeg"));
                        });
                        if(href==null){
                            Missing++;
                            result.Add(new XElement(html+"p","此处插图暂缺。"));continue;
                        }
                        line.SetAttributeValue("src",href);
                    }else line.SetAttributeValue("src",Picture(Linked(zip,page.Entry.FullName,src),output,manifest));
                }else{
                    string chars=Plain(line.Value);
                    if(chars.Length<=50)Require(!Regex.IsMatch(BookNumber.Normalize(chars),@"^(?:[轻輕]小[说說]文[库庫][注註]:)?(?:[暂暫]缺)?\(?待[补補]\)?(?:\(wenku8\.com\))?$"),error);
                    count+=chars.Length;
                }
                if(output!=null)result.Add(line);
            }
            if(count==0 && illustrations==0 && Regex.IsMatch(BookNumber.Normalize(page.Label),
                @"^(?:插[图圖画畫]|彩[页頁插图圖]|彩色插[图圖画畫]|封面|扉[页頁]|[口卷][绘繪]|人物[设設][计計][图圖]?)(?:\s*\d+)?$")){
                Missing++;
                if(output!=null)result.Add(new XElement(html+"p","此插图页暂缺图片。"));
            }else Require(count>0 || illustrations>0,error);
            textLength+=count;
            return result;
        }
        internal string VerifyCollection(){
            if(cover!=null)Picture(zip.GetEntry(cover),null,null);
            foreach(var entry in otherPages)Missing+=ExternalCount(ReadXml(entry,true).Root);
            foreach(var group in groups)foreach(var page in group.Pages)Chapter(page,null,null);
            Require(textLength>=200,"合集没有足够的小说正文。");
            var numbers=groups.Where(g=>g.Number!=null).Select(g=>g.Number).Distinct().OrderBy(n=>Decimal.Parse(n,CultureInfo.InvariantCulture)).Take(500);
            return numbers.Any()?String.Join(",",numbers):null;
        }
        // ZipArchive.Update retains pending entries in memory until it is disposed.
        void Reserve(int bytes){
            expanded+=bytes;
            Require(expanded<=192L*1024*1024,"单卷内容过大，请选择下载合集。");
        }
        XElement Item(string id,string name,string type,string property=null){
            return new XElement(pkg+"item",new XAttribute("id",id),new XAttribute("href",name),new XAttribute("media-type",type),
                property==null?null:new XAttribute("properties",property));
        }
        void WriteXml(ZipArchive output,string name,XElement document){
            var data=Encoding.UTF8.GetBytes(document.ToString(SaveOptions.DisableFormatting));
            Reserve(data.Length);
            using(var stream=output.CreateEntry(name).Open())stream.Write(data,0,data.Length);
        }
        XElement Html(string title,XElement body){
            return new XElement(html+"html",new XAttribute(XNamespace.Xml+"lang",language),new XAttribute("lang",language),
                new XElement(html+"head",new XElement(html+"title",title),
                    new XElement(html+"style","body{line-height:1.7;margin:5%}img{max-width:100%;height:auto}p{margin:.35em 0}")),body);
        }
        XElement Point(int index,string name,string href){
            return new XElement(ncx+"navPoint",new XAttribute("id","pt"+index),new XAttribute("playOrder",index),
                new XElement(ncx+"navLabel",new XElement(ncx+"text",name)),new XElement(ncx+"content",new XAttribute("src",href)));
        }
        internal void WriteVolume(Stream result,Group group){
            // Framework 4.8 encodes NoCompression as DEFLATE (8). Seed the ZIP with
            // one STORED (0) "mimetype" entry containing only "application/epub+zip".
            byte[] seed=Convert.FromBase64String("UEsDBBQAAAAAAAAAIQBvYassFAAAABQAAAAIAAAAbWltZXR5cGVhcHBsaWNhdGlvbi9lcHViK3ppcFBLAQIUABQAAAAAAAAAIQBvYassFAAAABQAAAAIAAAAAAAAAAAAAAAAAAAAAABtaW1ldHlwZVBLBQYAAAAAAQABADYAAAA6AAAAAAA=");
            result.Write(seed,0,seed.Length);result.Position=0;
            using(var output=new ZipArchive(result,ZipArchiveMode.Update,true)){
                XNamespace container="urn:oasis:names:tc:opendocument:xmlns:container";
                WriteXml(output,"META-INF/container.xml",new XElement(container+"container",new XAttribute("version","1.0"),
                    new XElement(container+"rootfiles",new XElement(container+"rootfile",new XAttribute("full-path","EPUB/book.opf"),new XAttribute("media-type","application/oebps-package+xml")))));
                string uid="urn:yorumi:"+identifier+":"+language+":"+group.Number;
                var label=VolumeHeading(group.Title)==group.Number?group.Title:"第 "+group.Number+" 卷 · "+group.Title;
                string title=bookTitle+" · "+label;
                var metadata=new XElement(pkg+"metadata",new XAttribute(XNamespace.Xmlns+"dc",dc),
                    new XElement(dc+"identifier",new XAttribute("id","uid"),uid),new XElement(dc+"title",title),
                    new XElement(dc+"language",language),new XElement(dc+"creator",credit),new XElement(dc+"source",identifier),
                    new XElement(pkg+"meta",new XAttribute("property","dcterms:modified"),DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ",CultureInfo.InvariantCulture)));
                var manifest=new XElement(pkg+"manifest",Item("toc","toc.ncx","application/x-dtbncx+xml"),Item("nav","nav.xhtml","application/xhtml+xml","nav"));
                var spine=new XElement(pkg+"spine",new XAttribute("toc","toc"));
                var point=Point(1,label,"p1.xhtml");
                var links=new XElement(html+"ol");
                if(cover!=null)Picture(zip.GetEntry(cover),output,manifest);
                int index=0;
                foreach(var page in group.Pages){
                    string key="p"+(++index),href=key+".xhtml";
                    WriteXml(output,"EPUB/"+href,Html(page.Label,Chapter(page,output,manifest)));
                    manifest.Add(Item(key,href,"application/xhtml+xml"));
                    spine.Add(new XElement(pkg+"itemref",new XAttribute("idref",key)));
                    links.Add(new XElement(html+"li",new XElement(html+"a",new XAttribute("href",href+"#chapter"),page.Label)));
                    point.Add(Point(index+1,page.Label,href+"#chapter"));
                }
                Require(textLength>=200,"所选卷没有足够的小说正文，请核对目录。");
                var nav=new XElement(html+"nav",new XAttribute(XNamespace.Xmlns+"epub",epub),new XAttribute(epub+"type","toc"),
                    new XElement(html+"h1","目录"),new XElement(html+"ol",new XElement(html+"li",
                        new XElement(html+"a",new XAttribute("href","p1.xhtml"),label),links)));
                WriteXml(output,"EPUB/nav.xhtml",Html("目录",new XElement(html+"body",nav)));
                var head=new XElement(ncx+"head");
                foreach(string item in new[]{"uid","depth","totalPageCount","maxPageNumber"})
                    head.Add(new XElement(ncx+"meta",new XAttribute("name","dtb:"+item),new XAttribute("content",item=="uid"?uid:item=="depth"?"2":"0")));
                WriteXml(output,"EPUB/toc.ncx",new XElement(ncx+"ncx",new XAttribute("version","2005-1"),head,
                    new XElement(ncx+"docTitle",new XElement(ncx+"text",title)),new XElement(ncx+"navMap",point)));
                WriteXml(output,"EPUB/book.opf",new XElement(pkg+"package",new XAttribute("version","3.0"),new XAttribute("unique-identifier","uid"),
                    metadata,manifest,spine));
                token.ThrowIfCancellationRequested();
            }
        }
    }
}
