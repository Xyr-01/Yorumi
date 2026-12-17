using System;
using System.IO;
using System.Linq;
using System.Net;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Windows.Controls;

partial class Tests {
    static bool ValidSeventhVolume(Hit row){
        if(row.HasBookShare)return !row.Passed && !row.Eligible && row.Episode.StartsWith("标至 ") &&
            row.Url.StartsWith("https://wenku8.lanzov.com/") && row.ActionLabel=="复制码打开" && !row.CanDownload;
        if(row.HasBookFile && row.BookFile.IsCollection)
            return !row.Passed && !row.Eligible && row.Episode=="合集" && String.IsNullOrEmpty(row.BookFile.Volume);
        return row.Episode=="第 7 卷" && (!row.HasBookFile || row.BookFile.Volume=="7");
    }
    static byte[] SampleEpub(bool chapter){
        using(var ms=new MemoryStream()){
            using(var z=new ZipArchive(ms,ZipArchiveMode.Create,true)){
                Action<string,string> add=(name,content)=>{
                    using(var w=new StreamWriter(z.CreateEntry(name).Open(),new UTF8Encoding(false)))w.Write(content);
                };
                add("mimetype","application/epub+zip");
                add("META-INF/container.xml","<container><rootfiles><rootfile full-path='book/content.opf'/></rootfiles></container>");
                add("book/content.opf","<package><manifest><item id='a' href='ch.xhtml'/><item id='t' media-type='application/x-dtbncx+xml' href='toc.ncx'/><item id='nav' properties='nav' href='nav.xhtml'/></manifest><spine><itemref idref='a'/></spine></package>");
                add("book/toc.ncx","<ncx><navMap><navPoint><navLabel><text>第七卷</text></navLabel><content src='ch.xhtml#start'/></navPoint>"+
                    "<navPoint><navLabel><text>第八卷 外传</text></navLabel><content src='ch.xhtml#other'/></navPoint></navMap></ncx>");
                add("book/nav.xhtml","<html><nav role='doc-toc'><a href='missing.xhtml'>第10卷</a><a href='ch.xhtml'>第7.5卷</a><a href='ch.xhtml'>序章</a></nav></html>");
                if(chapter)add("book/ch.xhtml","<html xmlns='http://www.w3.org/1999/xhtml'><body>星河</body></html>");
            }
            return ms.ToArray();
        }
    }
    static void LiveEpubTransfer(string root){
        // Opt-in end-to-end test. Two small artifacts, unique temporary folder, only inspect
        // container metadata; never keep the payload or include it in builds.
        foreach(string title in new[]{"败犬女主太多了","吉永家的石像怪"}){
            var entry=new Entry{Title=title,Novel=true,Number="7"};
            var rows=EpubIndex.Lookup(entry,Source.Get);
            var file=rows.First(h=>h.HasBookFile && h.BookFile.IsCollection==(title=="败犬女主太多了")).BookFile;
            Assert(EpubSave.Probe(file),"live EPUB header check "+title);
            var path=Path.Combine(root,Guid.NewGuid().ToString("N")+".epub");
            try{
                long count=0;
                EpubSave.Download(file,path,CancellationToken.None,(done,total)=>{count=done;});
                EpubSave.Validate(path);
                Console.WriteLine("TOC "+title+" volumes="+(file.Contents??"unconfirmed"));
                var host=new App(Path.Combine(root,Guid.NewGuid().ToString("N")+".xml"));
                host.IndexBook(file,path);
                Assert(count>0 && new FileInfo(path).Length==count && host.db.Inventory.Single().Volume==(file.Volume??""),
                    "HTTPS EPUB transfer, metadata validation and shelf "+title+" "+file.Label+" bytes="+count);
            }finally{if(File.Exists(path))File.Delete(path);}
        }
    }
    static void EpubTests(string[] args){
        var novel=new Entry{Title="星河",Number="7",Novel=true};
        const string test=@"<script type=""application/json"" id=""data"">{""items"":[
          {""t"":""银汉"",""a"":""星河"",""n"":""17"",""au"":""星"",""x"":""2025"",""xu"":""2025-07-07"",""B"":[{""v"":[[""外传"",31],[""第七卷"",80],[""第7卷 下"",42],[""第七卷 外传"",48]]}]},
          {""t"":""星河 外传"",""x"":""2024/旁篇.epub""},
          {""t"":""星河"",""n"":""18"",""x"":""https://example.invalid/unknown.epub"",""B"":[{""r"":""other/repo"",""v"":[[""第7卷"",99]]}]}
        ]}</script>";
        const string shareIndex=@"<script id=""data"">{""lz"":""https://wenku8.lanzov.com/"",""items"":[
         {""t"":""星河"",""l"":""b0testsample"",""p"":""abcd"",""v"":""第九卷"",""vs"":""9""},
         {""t"":""星河"",""l"":""b01234test"",""p"":""abcd"",""v"":""第九卷"",""vs"":""9""},
         {""t"":""星河"",""l"":""b00000test"",""p"":""abcd"",""v"":""外传"",""vs"":""9""}
         ]}</script>";
        var share=EpubIndex.Lookup(novel,url=>shareIndex).Single();
        Assert(ValidSeventhVolume(share) && !share.Url.Contains("abcd") && !share.Reason.Contains("abcd") && share.Episode=="标至 9 卷",
            "public folder has a separate action, no confirmed volume or embedded access code");
        Assert(EpubIndex.Lookup(novel,url=>shareIndex.Replace("wenku8.lanzov.com","example.invalid")).Count==0 &&
            EpubIndex.Lookup(new Entry{Title="星河",Novel=true,Number="10"},url=>shareIndex).Count==0,
            "unrecognized host and outdated share suppressed");
        var hits=EpubIndex.Lookup(novel,url=>test);
        Assert(hits.Count==2 && hits.All(ValidSeventhVolume) && hits.First().Url.EndsWith("/book-17/17-v02.epub") &&
            hits.Last().BookFile.IsCollection && hits.All(h=>!h.CanDownload && h.ActionLabel==(h.BookFile.IsCollection?"下载合集":"下载")),"EPUB file slot is independent of volume and partial releases");
        Assert(hits.All(h=>EpubSave.Allowed(new Uri(h.Url),false)) && !EpubSave.Allowed(new Uri("https://example.invalid/x.epub"),false)
            && !EpubSave.Allowed(new Uri("https://github.com/other/repo/releases/download/book-1/1-v02.epub"),false),"EPUB download confined to public file stores");
        var root=Directory.CreateDirectory("build/epub-"+Guid.NewGuid().ToString("N")).FullName;
        var dest=Path.Combine(root,EpubSave.Name(hits[0].BookFile));
        var bytes=SampleEpub(true);
        string lengthy=Path.Combine(root,new string('长',Math.Max(3,244-root.Length))+" 第7卷.epub");
        EpubSave.Store(new MemoryStream(bytes),bytes.Length,lengthy,CancellationToken.None,null,"7");
        Assert(lengthy.Length<260 && File.ReadAllBytes(lengthy).SequenceEqual(bytes) && !Directory.EnumerateFiles(root,"*.part").Any(),
            "a valid long EPUB filename does not lose its remaining path budget to the staging suffix");
        File.Delete(lengthy);
        foreach(var bad in new[]{Encoding.UTF8.GetBytes("<html>Login</html>"),SampleEpub(false)}){
            bool rejected=false;
            try{EpubSave.Store(new MemoryStream(bad),bad.Length,dest,CancellationToken.None);}catch(InvalidDataException){rejected=true;}
            Assert(rejected && !File.Exists(dest) && !Directory.EnumerateFiles(root).Any(),"invalid EPUB leaves no partial data");
        }
        bool canceled=false;
        try{EpubSave.Store(new MemoryStream(bytes),bytes.Length,dest,new CancellationToken(true));}catch(OperationCanceledException){canceled=true;}
        Assert(canceled && !Directory.EnumerateFiles(root).Any(),"cancellation cleans up staged EPUB");
        bool wrong=false;
        try{EpubSave.Store(new MemoryStream(bytes),bytes.Length,dest,CancellationToken.None,null,"6");}catch(InvalidDataException){wrong=true;}
        Assert(wrong && !File.Exists(dest),"reject a mismatched EPUB before publishing");
        EpubSave.Store(new MemoryStream(bytes),bytes.Length,dest,CancellationToken.None);
        Assert(EpubSave.CollectionHints(dest)=="7,7.5","EPUB2 and EPUB3 volume hints require local targets and exclude side stories");
        string dir=Directory.CreateDirectory(Path.Combine(root,"collection")).FullName;
        var bundle=Path.Combine(dir,"星河 合集.epub");File.Copy(dest,bundle);
        int ignored;var library=Video.Scan(dir,out ignored);
        var parts=BookSlot.Build(Work.Build(library).Single(),null);
        Assert(library.Single().Series=="星河" && Video.Summary(library,novel).Contains("未核正文") &&
            parts.Single(x=>x.Number=="7").FromCollection && parts.All(x=>x.Number!="8") && parts.Count==3,
            "rescanned collection remains distinct from verified single volume");
        bool exists=false;
        try{EpubSave.Store(new MemoryStream(new byte[0]),0,dest,CancellationToken.None);}catch(IOException){exists=true;}
        Assert(exists && File.ReadAllBytes(dest).SequenceEqual(bytes),"saved EPUB is intact and cannot be overwritten");
        var path=Path.Combine(root,"test.xml");
        var app=new App(path);app.db.Disabled.AddRange(Source.All.Where(x=>x.Novel).Select(x=>x.Name));
        app.OpenShelfSearch(novel,true);
        Assert(!app.bookBusy && app.UI<TextBlock>("BookSignalHint").Text.Contains("已关闭"),"no Japanese or catalog lookup when book sources disabled");
        app.IndexBook(hits.First().BookFile,dest);
        var reopen=new App(path);
        Assert(reopen.db.Inventory.Single().Volume=="7" && reopen.db.History.Count==1 && reopen.UI<ListBox>("Shelf").Items.Count==1,"EPUB round trip into local shelf");
        if(args.Contains("--epub-transfer"))LiveEpubTransfer(root);
        if(!args.Contains("--epub-links"))return;
        foreach(string title in new[]{"败犬女主太多了","刀剑神域","吉永家的石像怪"}){
            var rows=EpubIndex.Lookup(new Entry{Title=title,Novel=true,Number="7"},Source.Get);
            var h=rows.First();
            Assert(rows.All(ValidSeventhVolume) && EpubSave.Allowed(new Uri(h.Url),false),"public EPUB metadata "+title);
            var url=new Uri(h.Url);
            for(int hop=0;hop<2;hop++){
                if(!EpubSave.Allowed(url,hop==1))throw new InvalidDataException("Unexpected redirect target.");
                var req=(HttpWebRequest)WebRequest.Create(url);
                req.Method="HEAD";req.AllowAutoRedirect=false;req.Timeout=16000;req.UserAgent=BuildInfo.Client;
                using(var res=(HttpWebResponse)req.GetResponse()){
                    if((int)res.StatusCode==302 && hop==0){url=new Uri(res.Headers["Location"]);continue;}
                    Console.WriteLine(title+" "+h.Episode+" HEAD "+(int)res.StatusCode+" length "+res.ContentLength);
                    Assert(res.StatusCode==HttpStatusCode.OK && res.ContentLength!=0,"HEAD only, no book body "+title);break;
                }
            }
        }
    }
}
