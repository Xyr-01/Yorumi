using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml.Linq;

partial class Tests {
    // Original test prose, no dependency on a live catalog, personal book or service.
    internal static byte[] OpdsSample(string script="zh_CN",string issue=""){
        using(var stream=new MemoryStream()){
            using(var zip=new ZipArchive(stream,ZipArchiveMode.Create,true)){
                Action<string,string> write=(name,text)=>{
                    using(var w=new StreamWriter(zip.CreateEntry(name).Open(),new UTF8Encoding(false)))w.Write(text);
                };
                write("mimetype","application/epub+zip");
                write("META-INF/container.xml","<container><rootfiles><rootfile full-path='O/book.opf'/></rootfiles></container>");
                if(issue=="encrypted")write("META-INF/encryption.xml","<encryption/>");
                if(issue=="path")write("../outside","bad");
                string title=script=="zh_TW"?"郵局來信":"邮局来信";
                var metadata="<metadata xmlns:dc='http://purl.org/dc/elements/1.1/'><dc:identifier>wk842</dc:identifier><dc:language>"+script+
                    "</dc:language><dc:title>"+title+"</dc:title><dc:creator>林云</dc:creator></metadata>";
                string manifest="<item id='toc' href='toc.ncx' media-type='application/x-dtbncx+xml'/><item id='nav' properties='nav' href='nav.xhtml' media-type='application/xhtml+xml'/>"+
                    "<item id='pic' href='stamp.png' media-type='image/png'/>";
                string toc="",order="";
                string[] volumes={"第一卷",issue=="extra"?"第二卷 外传":issue=="half"?"第二卷（上）":"第二卷 送信人",issue=="duplicate"?"第二卷":issue=="decimal"?"2.5":"第 2.5 卷"};
                int page=0;
                foreach(string name in volumes){
                    Func<int,string> filename=n=>issue=="plates"?"c-"+(20+n)+".xhtml":"pages/p"+n+".xhtml";
                    toc+="<navPoint><navLabel><text>"+name+"</text></navLabel><content src='"+filename(page)+"'/>";
                    int chapters=issue=="stub" && page==2?1:2;
                    for(int i=0;i<chapters;i++,page++){
                        string chapter=i==0?"启程":"回信",href=filename(page);
                        if(page==3 && issue=="quoted")chapter="第一卷 后记";
                        if(page==3 && issue=="pending")chapter="新章（待补）";
                        if(page==3 && issue=="blank-art")chapter="插图";
                        manifest+="<item id='p"+page+"' href='"+href+"' media-type='application/xhtml+xml'/>";
                        order+="<itemref idref='p"+(issue=="order" && page==3?0:page)+"'/>";
                        toc+="<navPoint><navLabel><text>"+chapter+"</text></navLabel><content src='"+href+"'/></navPoint>";
                        Func<int,string> prose=n=>String.Concat(Enumerable.Repeat("信笺"+n+"。傍晚的钟声响起时，值班员才在信箱里发现这封信。<br/>",9));
                        string body=prose(page);
                        if(page==3 && (issue=="overlap" || issue=="mention"))
                            body+="第 2.5 卷 启程<br/>"+(issue=="overlap"?prose(4):prose(9))+"第 2.5 卷 回信<br/>"+prose(5);
                        if(page==2)body+="<img src='"+(issue=="plates"?"":"../")+"stamp.png'/><a href='https://example.invalid/'>戳记</a>";
                        if(issue=="plates"){
                            if(page==0)body+="<img src='https://pic.777743.xyz/0/42/20/1.jpg'/>";
                            if(page==2)body+="<img src='https://pic.777743.xyz/0/42/22/1.jpg'/><img src='https://pic.777743.xyz/0/42/22/1.jpg'/>"+
                                "<img src='https://pic.777743.xyz/0/42/23/1.jpg'/><img src='https://example.invalid/0/42/22/1.jpg'/>";
                            if(page==3)body+="<img src='https://pic.777743.xyz/0/42/23/2.jpg'/>";
                        }
                        if(page==3 && (issue=="empty" || issue=="blank-art"))body="  ";
                        if(page==3 && issue=="notice")body="（待补）";
                        if(page==3 && issue=="active")body+="<script>evil()</script>";
                        if(page==3 && issue=="missing")continue;
                        write("O/"+href,"<html xmlns='http://www.w3.org/1999/xhtml'><body><h1>"+chapter+"</h1><div class='content'><p>"+body+"</p></div></body></html>");
                    }
                    toc+="</navPoint>";
                }
                write("O/toc.ncx","<ncx><navMap>"+toc+"</navMap></ncx>");
                write("O/nav.xhtml","<html><body>目录</body></html>");
                write("O/book.opf","<package>"+metadata+"<manifest>"+manifest+"</manifest><spine>"+order+"</spine></package>");
                var pixel=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
                using(var image=zip.CreateEntry("O/stamp.png").Open())image.Write(pixel,0,issue=="image"?17:pixel.Length);
            }
            return stream.ToArray();
        }
    }
    static void OpdsImageTests(string input,string output){
        var bytes=OpdsSample("zh_CN","plates");
        File.WriteAllBytes(input,bytes);
        byte[] jpeg;
        using(var bitmap=new System.Drawing.Bitmap(8,8))
        using(var ms=new MemoryStream()){bitmap.Save(ms,System.Drawing.Imaging.ImageFormat.Jpeg);jpeg=ms.ToArray();}
        const string good="https://pic.777743.xyz/0/42/22/1.jpg";
        const string damaged="https://pic.777743.xyz/0/42/23/2.jpg";
        var addresses=new[]{good+"?a",good+"#z",good.Replace("42","43"),good.Replace("22","21"),good.Replace("/0/","/1/"),
            good.Replace("1.jpg","00.jpg"),good.Replace("1.jpg","../1.jpg"),good.Replace("https","http"),
            good.Replace("xyz","xyz.example.invalid"),good.Replace("xyz","xyz:443"),good.Replace("pic","user@pic")};
        Assert(addresses.All(x=>OpdsImages.Address("42","c-22.xhtml",x)==null) && OpdsImages.Address("42","bad/c-22.xhtml",good)==null &&
            OpdsImages.Address("3123","c-22.xhtml","https://pic.777743.xyz/3/3123/22/1.jpg")!=null,"OPDS plates require exact host, book, bucket and page without suffixes");
        int calls=0,missing=-1;
        OpdsImages.Fetch read=(url,limit,token)=>{
            calls++;
            if(url==good)return jpeg;
            if(url==damaged)return new byte[]{255,216,255,1,2,3,4,5,6,7,255,217};
            throw new Exception("Unexpected OPDS image request.");
        };
        EpubSave.ExportOpds(input,output,"42","zh_CN","邮局来信","林云",null,CancellationToken.None,n=>missing=n,read);
        Assert(calls==0 && missing==6 && File.ReadAllBytes(output).SequenceEqual(bytes),"OPDS collection reports external images and never requests them");
        File.Delete(output);
        EpubSave.ExportOpds(input,output,"42","zh_CN","邮局来信","林云","2",CancellationToken.None,n=>missing=n,read);
        Assert(calls==2 && missing==3 && EpubSave.Validate(output)=="2","OPDS only requests the selected volume, deduplicates links and skips unavailable plates");
        using(var zip=new ZipArchive(File.OpenRead(output),ZipArchiveMode.Read)){
            Func<string,XDocument> xml=name=>{using(var stream=zip.GetEntry(name).Open())return XDocument.Load(stream);};
            var plate=zip.Entries.Single(e=>e.Name.EndsWith(".jpg"));
            var chapters=new[]{xml("EPUB/p1.xhtml"),xml("EPUB/p2.xhtml")};
            using(var data=new BinaryReader(plate.Open()))
                Assert(data.ReadBytes(jpeg.Length+1).SequenceEqual(jpeg) &&
                    xml("EPUB/book.opf").Descendants().Any(e=>(string)e.Attribute("href")==plate.Name && (string)e.Attribute("media-type")=="image/jpeg") &&
                    chapters.SelectMany(x=>x.Descendants()).Count(e=>(string)e.Attribute("src")==plate.Name)==2 &&
                    !chapters.Any(x=>x.ToString().Contains("777743.xyz")),"OPDS renders local JPEG references and omits remote URLs");
        }
        File.Delete(output);
        using(var stop=new CancellationTokenSource()){
            bool cancelled=false;
            try{
                EpubSave.ExportOpds(input,output,"42","zh_CN","邮局来信","林云","2",stop.Token,null,(url,max,token)=>{
                    stop.Cancel();token.ThrowIfCancellationRequested();return jpeg;
                });
            }catch(OperationCanceledException){cancelled=true;}
            Assert(cancelled && !File.Exists(output),"OPDS cancelling remote plate fetch cleans the staged volume");
        }
        calls=0;
        var failed=new OpdsImages((url,limit,token)=>{calls++;throw new IOException("unavailable");});
        for(int i=1;i<=5;i++)failed.Embed("42","c-22.xhtml",good.Replace("1.jpg",i+".jpg"),CancellationToken.None,null);
        Assert(calls==3,"OPDS stops after three consecutive plate failures");
        calls=0;
        var bounded=new OpdsImages((url,limit,token)=>{calls++;return jpeg;});
        int saved=0;
        for(int i=1;i<=85;i++)bounded.Embed("42","c-22.xhtml",good.Replace("1.jpg",i+".jpg"),CancellationToken.None,(key,data)=>saved++);
        Assert(saved==80 && calls==80,"OPDS enforces the per-volume plate cap");
        calls=0;
        var tooLarge=new OpdsImages((url,limit,token)=>{calls++;return new byte[limit+1];});
        Assert(tooLarge.Embed("42","c-22.xhtml",good,CancellationToken.None,null)==null &&
            tooLarge.Embed("42","c-22.xhtml",good,CancellationToken.None,null)==null && calls==1,"OPDS does not embed or retry oversized images");
    }
    static void OpdsVolumeTests(){
        var folder=Directory.CreateDirectory("build/opds-volume-"+Guid.NewGuid().ToString("N")).FullName;
        var input=Path.Combine(folder,"source.epub");
        var output=Path.Combine(folder,"selected.epub");
        Func<string,string> export=volume=>EpubSave.ExportOpds(input,output,"42","zh_CN","邮局来信","林云",volume,CancellationToken.None);
        var sample=OpdsSample();
        File.WriteAllBytes(input,sample);
        Assert(export(null)=="1,2,2.5" && File.ReadAllBytes(output).SequenceEqual(sample),"verified OPDS collection keeps original bytes and volume hints");
        File.Delete(output);
        Assert(export("2")=="2" && EpubSave.Validate(output)=="2","OPDS exact single volume written, with only its own TOC number");
        var bytes=File.ReadAllBytes(output);
        Assert(BitConverter.ToUInt16(bytes,8)==0 && Encoding.ASCII.GetString(bytes,30,28)=="mimetypeapplication/epub+zip","OPDS export starts with the uncompressed EPUB MIME entry");
        using(var zip=new ZipArchive(File.OpenRead(output),ZipArchiveMode.Read)){
            Func<string,XDocument> read=name=>{using(var stream=zip.GetEntry(name).Open())return XDocument.Load(stream);};
            var opf=read(zip.Entries.Single(x=>x.Name.EndsWith(".opf")).FullName);
            var chapters=zip.Entries.Where(x=>x.Name.EndsWith(".xhtml")).Select(x=>read(x.FullName)).ToArray();
            var text=String.Join("",chapters.Select(x=>x.Root.Value));
            Assert(opf.Descendants().Count(x=>x.Name.LocalName=="itemref")==2 && zip.Entries.Count(x=>x.Name.EndsWith(".png"))==1 &&
                chapters.SelectMany(x=>x.Descendants()).Any(x=>x.Name.LocalName=="img") && zip.Entries.Any(x=>x.Name.EndsWith(".ncx")) &&
                text.Contains("信笺2") && text.Contains("信笺3") && !text.Contains("信笺0") && !text.Contains("信笺4") &&
                !chapters.Any(x=>x.ToString().Contains("example.invalid")),"OPDS chapter selection preserves text + image, removes other volumes and remote links");
        }
        bool kept=false;
        try{export("2.5");}catch(IOException){kept=true;}
        Assert(kept && File.ReadAllBytes(output).SequenceEqual(bytes),"OPDS export never replaces an existing destination");
        File.Delete(output);
        foreach(var issue in new[]{"","decimal"}){
            File.WriteAllBytes(input,OpdsSample("zh_CN",issue));
            Assert(EpubSave.CollectionHints(input)=="1,2,2.5","rescan recognizes both full and abbreviated decimal TOC labels");
            Assert(export("2.5")=="2.5" && EpubSave.Validate(output)=="2.5","OPDS fractional volume is never rounded");
            File.Delete(output);
        }
        foreach(var issue in new[]{"overlap","mention"}){
            File.WriteAllBytes(input,OpdsSample("zh_CN",issue));
            export("2");
            using(var zip=new ZipArchive(File.OpenRead(output),ZipArchiveMode.Read))
            using(var chapter=new StreamReader(zip.GetEntry("EPUB/p2.xhtml").Open())){
                var body=chapter.ReadToEnd();
                Assert(body.Contains("信笺3") && body.Contains("信笺5")==(issue=="mention"),"OPDS trims only corroborated chapter overlap: "+issue);
            }
            File.Delete(output);
        }
        foreach(var issue in new[]{"quoted","blank-art"}){
            File.WriteAllBytes(input,OpdsSample("zh_CN",issue));
            Assert(export("2")=="2" && EpubSave.Validate(output)=="2","OPDS retains valid volume with "+issue);
            File.Delete(output);
        }
        foreach(var issue in new[]{"volume","id","author","title","script","duplicate","extra","half","empty","notice","image","missing","order","encrypted","path","active","pending","stub"}){
            File.WriteAllBytes(input,OpdsSample("zh_CN",issue));
            bool rejected=false;
            try{EpubSave.ExportOpds(input,output,issue=="id"?"43":"42",issue=="script"?"zh_TW":"zh_CN",issue=="title"?"来信":"邮局来信",
                issue=="author"?"林山":"林云",issue=="volume"?"3":"2",CancellationToken.None);}
            catch(InvalidDataException){rejected=true;}
            Assert(rejected && !File.Exists(output),"OPDS rejects "+issue+" before publication");
        }
        File.WriteAllBytes(input,OpdsSample("zh_TW"));
        EpubSave.ExportOpds(input,output,"42","zh_TW","邮局来信","林云","2",CancellationToken.None);
        Assert(EpubSave.Validate(output)=="2","OPDS accepts corresponding traditional metadata for actual zh_TW edition");
        File.Delete(output);
        bool cancelled=false;
        try{EpubSave.ExportOpds(input,output,"42","zh_TW","邮局来信","林云","2",new CancellationToken(true));}
        catch(OperationCanceledException){cancelled=true;}
        Assert(cancelled && !File.Exists(output),"OPDS cancelled export leaves no output");
        OpdsImageTests(input,output);
    }
}
