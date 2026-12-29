using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class Tests {
    static void EmbeddedCoverTests(){
        string dir=Directory.CreateDirectory("build/book-art-"+Guid.NewGuid().ToString("N")).FullName;
        var book=new Work{Title="星空邮局",Novel=true,Rows=new List<Video>()};
        Func<bool,byte[]> image=jpeg=>{
            BitmapEncoder encoder=jpeg?(BitmapEncoder)new JpegBitmapEncoder():new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(40,60,96,96,PixelFormats.Bgra32,null,new byte[9600],160)));
            using(var stream=new MemoryStream()){encoder.Save(stream);return stream.ToArray();}
        };
        var png=image(false);var jpg=image(true);
        Func<string,Video> sample=kind=>{
            string path=Path.Combine(dir,kind+".epub");
            using(var file=File.Create(path))
            using(var zip=new ZipArchive(file,ZipArchiveMode.Create)){
                Action<string,byte[]> save=(name,data)=>{
                    using(var stream=zip.CreateEntry(name).Open())stream.Write(data,0,data.Length);
                };
                Action<string,string> text=(name,data)=>save(name,Encoding.UTF8.GetBytes(data));
                text("mimetype","application/epub+zip");
                text("META-INF/container.xml","<container><rootfiles><rootfile full-path='OPS/book.opf'/></rootfiles></container>");
                bool legacy=kind=="epub2";
                string src=kind=="external"?"https://example.invalid/cover.png":"pic/book%20art."+(legacy?"jpg":"png");
                text("OPS/book.opf","<package xmlns='http://www.idpf.org/2007/opf'><metadata>"+
                    (legacy?"<meta name='cover' content='poster'/>":"")+"</metadata><manifest><item id='poster' href='"+src+
                    "' media-type='image/"+(legacy?"jpeg":"png")+"' "+(legacy || kind=="unmarked"?"":"properties='other cover-image'")+
                    "/></manifest></package>");
                if(kind=="protected")text("META-INF/encryption.xml","<encryption/>");
                if(kind!="missing")save("OPS/pic/book art."+(legacy?"jpg":"png"),legacy?jpg:kind=="broken"?new byte[50]:
                    kind=="huge"?new byte[8*1024*1024+1]:png);
            }
            return new Video{FileName=path,IsBook=true};
        };
        foreach(var kind in new[]{"external","unmarked","missing","broken","protected","huge"}){
            book.Rows.Clear();book.Rows.Add(sample(kind));
            Assert(Posters.BookCover(dir,book)==null,"offline cover skips "+kind+" art");
        }
        var epub3=sample("epub3");
        var original=File.ReadAllBytes(epub3.FileName);
        book.Rows.Add(epub3);
        var poster=Posters.BookCover(dir,book);
        Assert(poster!=null && poster.IsFrozen && poster.PixelWidth==40 && poster.PixelHeight==60,
            "EPUB 3 cover-image works after a bad volume, including escaped spaces");
        Assert(original.SequenceEqual(File.ReadAllBytes(epub3.FileName)) &&
            Directory.EnumerateFiles(dir).All(f=>f.EndsWith(".epub")),"local cover never changes an EPUB or creates cache files");
        book.Rows.Clear();book.Rows.Add(sample("epub2"));
        Assert(Posters.BookCover(dir,book)!=null,"EPUB 2 cover metadata resolves a JPEG by manifest id");
        File.WriteAllBytes(Posters.Location(dir,book),png);
        Assert(Posters.BookCover(dir,book).PixelWidth==350,"existing user-selected art wins over embedded art");
    }
}
