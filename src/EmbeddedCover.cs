using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

public static partial class Posters {
    internal static BitmapImage BookCover(string dir,Work work){
        if(work==null || !work.Novel)return null;
        // A cover explicitly chosen for this series always wins. The embedded
        // fallback is held only by the current Work, never written to the cache.
        try{
            var existing=Get(dir,work,false);
            if(existing!=null)return existing;
        }catch(Exception){}
        if(work.Rows==null)return null;
        foreach(var row in work.Rows.Where(r=>r!=null && r.IsBook && r.FileName!=null &&
            r.FileName.EndsWith(".epub",StringComparison.OrdinalIgnoreCase)).Take(3)){
            try{
                var bytes=EpubSave.EmbeddedCover(row.FileName);
                if(bytes==null)continue;
                using(var input=new MemoryStream(bytes,false)){
                    var frame=BitmapDecoder.Create(input,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.None).Frames[0];
                    int w=frame.PixelWidth,h=frame.PixelHeight;
                    if(w<=0 || h<=0 || w>8192 || h>8192 || h>w*6 || (long)w*h>24000000)continue;
                    return Decode(bytes,Math.Min(w,350));
                }
            }catch(Exception){/* An inaccessible or malformed volume must not stop the rest of the shelf. */}
        }
        return null;
    }
}

internal static partial class EpubSave {
    internal static byte[] EmbeddedCover(string file){
        if(!Regex.IsMatch(file,@"\A[A-Za-z]:\\[^:]+\.epub\z",RegexOptions.IgnoreCase))return null;
        var info=new FileInfo(file);
        var drive=new DriveInfo(Path.GetPathRoot(info.FullName)).DriveType;
        if(drive!=DriveType.Fixed && drive!=DriveType.Removable)return null;
        Intake.CheckPath(info.DirectoryName);
        if(!info.Exists || (info.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0 ||
           info.Length<128 || info.Length>OpdsTransfer.Limit)return null;
        using(var input=info.OpenRead())
        using(var zip=new ZipArchive(input,ZipArchiveMode.Read)){
            if(zip.Entries.Count>18000 || zip.Entries.Sum(e=>e.Length)>768L*1024*1024 ||
                zip.GetEntry("META-INF/encryption.xml")!=null)return null;
            var mime=zip.GetEntry("mimetype");
            if(mime==null || mime.Length!=20)return null;
            using(var reader=new BinaryReader(mime.Open()))
                if(Encoding.ASCII.GetString(reader.ReadBytes(21))!="application/epub+zip")return null;
            var container=ReadXml(zip.GetEntry("META-INF/container.xml"));
            string root=container.Descendants().Where(e=>e.Name.LocalName=="rootfile")
                .Select(e=>(string)e.Attribute("full-path")).FirstOrDefault();
            if(String.IsNullOrWhiteSpace(root) || root.Length>512 || root.Contains("\\") || root.Contains(":") ||
                root.Split('/').Any(s=>s=="" || s==".." || s=="."))return null;
            var package=ReadXml(zip.GetEntry(root)).Root;
            if(package==null || package.Name.LocalName!="package")return null;
            XNamespace ns=package.Name.Namespace;
            var metadata=package.Element(ns+"metadata");var manifest=package.Element(ns+"manifest");
            if(manifest==null)return null;
            var items=manifest.Elements(ns+"item");
            var cover=items.FirstOrDefault(e=>((string)e.Attribute("properties")??"")
                .Split((char[])null,StringSplitOptions.RemoveEmptyEntries).Contains("cover-image"));
            if(cover==null && metadata!=null){
                var id=metadata.Elements(ns+"meta").Where(e=>(string)e.Attribute("name")=="cover")
                    .Select(e=>(string)e.Attribute("content")).FirstOrDefault();
                if(!String.IsNullOrWhiteSpace(id))cover=items.SingleOrDefault(e=>(string)e.Attribute("id")==id);
            }
            if(cover==null)return null;
            string type=(string)cover.Attribute("media-type"),href=(string)cover.Attribute("href");
            if((type!="image/jpeg" && type!="image/png") || String.IsNullOrWhiteSpace(href) || href.Length>1024)return null;
            var image=Linked(zip,root,href);
            if(image==null || image.Length<24 || image.Length>8*1024*1024)return null;
            byte[] data;
            using(var reader=new BinaryReader(image.Open()))data=reader.ReadBytes((int)image.Length+1);
            if(data.Length!=image.Length)return null;
            var signature=type=="image/jpeg"?new byte[]{255,216,255}:new byte[]{137,80,78,71,13,10,26,10};
            return data.Take(signature.Length).SequenceEqual(signature)?data:null;
        }
    }
}
