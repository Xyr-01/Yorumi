using System;
using System.IO;
using System.Collections.Generic;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Net;
using System.Xml;
using System.Xml.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

internal static partial class EpubSave {
    const long MaxBytes=128L*1024*1024;
    public static bool Allowed(Uri uri,bool redirect){
        if(uri==null || !uri.IsAbsoluteUri || uri.Scheme!="https" || !uri.IsDefaultPort || uri.UserInfo!="")return false;
        if(redirect)return uri.Host=="release-assets.githubusercontent.com" || uri.Host=="objects.githubusercontent.com";
        return uri.Query=="" && uri.Fragment=="" && (
            uri.Host=="raw.githubusercontent.com" && Regex.IsMatch(uri.AbsolutePath,@"^/ixinzhi/lightnovel-20\d\d(?:to20\d\d)?/master/[^/]+\.epub$") ||
            uri.Host=="github.com" && Regex.IsMatch(uri.AbsolutePath,@"^/mojimoon/wenku8-epub/releases/download/book-(\d+)/\1-(?:\d+-)?v\d+\.epub$"));
    }
    // Check the EPUB signature, not just a successful HTML response or a catalog listing.
    internal static bool Probe(EpubFile file){
        try{
            var url=new Uri(file.Url);
            for(int hop=0;hop<2;hop++){
                if(!Allowed(url,hop!=0))return false;
                var req=(HttpWebRequest)WebRequest.Create(url);
                req.UserAgent=BuildInfo.Client+" (Windows; EPUB reader)";
                req.AllowAutoRedirect=false;req.Timeout=6500;req.ReadWriteTimeout=5000;
                req.AddRange(0,63);
                using(var res=(HttpWebResponse)req.GetResponse()){
                    int code=(int)res.StatusCode;
                    if(hop==0 && url.Host=="github.com" && (code==302 || code==307) && res.Headers["Location"]!=null){
                        url=new Uri(url,res.Headers["Location"]);continue;
                    }
                    if(code!=200 && code!=206 || res.ContentLength>MaxBytes)return false;
                    using(var input=new BinaryReader(res.GetResponseStream())){
                        var head=input.ReadBytes(64);
                        if(head.Length<58 || BitConverter.ToUInt32(head,0)!=0x04034b50 ||
                            BitConverter.ToUInt16(head,26)!=8 || Encoding.ASCII.GetString(head,30,8)!="mimetype")return false;
                        int offset=38+BitConverter.ToUInt16(head,28);
                        if(offset>=head.Length)return false;
                        int method=BitConverter.ToUInt16(head,8);
                        if(method!=0 && method!=8)return false;
                        using(var bytes=new MemoryStream(head,offset,head.Length-offset,false))
                        using(var decoded=method==8?(Stream)new DeflateStream(bytes,CompressionMode.Decompress):bytes)
                        using(var mime=new BinaryReader(decoded))
                            return Encoding.ASCII.GetString(mime.ReadBytes("application/epub+zip".Length))=="application/epub+zip";
                    }
                }
            }
        }catch(WebException ex){if(ex.Response!=null)ex.Response.Dispose();}
        catch(InvalidDataException){}catch(IOException){}catch(UriFormatException){}
        return false;
    }
    public static string Name(EpubFile file){
        string name=new string((file.Series??"轻小说").Select(c=>Path.GetInvalidFileNameChars().Contains(c)?' ':c).Take(90).ToArray()).Trim(' ','.');
        return (name==""?"轻小说":name)+" "+file.Label+(file.OpdsScript=="zh_TW"?" 繁体":"")+".epub";
    }
    static XDocument ReadXml(ZipArchiveEntry entry,bool navigation=false){
        if(entry==null || entry.Length>3000000)throw new InvalidDataException("缺少有效的 EPUB 目录文件。");
        var settings=new XmlReaderSettings{XmlResolver=null,DtdProcessing=navigation?DtdProcessing.Ignore:DtdProcessing.Prohibit,MaxCharactersInDocument=3000000};
        using(var s=entry.Open())using(var r=XmlReader.Create(s,settings))return XDocument.Load(r);
    }
    internal static string Validate(string file){
        using(var stream=File.OpenRead(file))
        using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
            if(zip.Entries.Count>15000 || zip.Entries.Sum(x=>x.Length)>512L*1024*1024)throw new InvalidDataException("电子书解压后超出大小上限。");
            if(zip.Entries.Any(x=>x.FullName.StartsWith("/") || x.FullName.Contains("\\") || x.FullName.Contains(":") || x.FullName.Split('/').Contains("..")))
                throw new InvalidDataException("电子书条目路径异常。");
            var mime=zip.GetEntry("mimetype");
            if(mime==null || mime.Length>80)throw new InvalidDataException("响应不是 EPUB 文件。");
            using(var reader=new StreamReader(mime.Open()))if(reader.ReadToEnd().Trim()!="application/epub+zip")throw new InvalidDataException("EPUB 类型不符。");
            var xml=ReadXml(zip.GetEntry("META-INF/container.xml"));
            var root=xml.Descendants().Where(x=>x.Name.LocalName=="rootfile").Select(x=>(string)x.Attribute("full-path")).FirstOrDefault();
            if(String.IsNullOrWhiteSpace(root))throw new InvalidDataException("缺少电子书目录。");
            var opf=ReadXml(zip.GetEntry(root));
            if(opf.Root==null || opf.Root.Name.LocalName!="package" || !opf.Descendants().Any(x=>x.Name.LocalName=="itemref"))
                throw new InvalidDataException("电子书没有阅读顺序。");
            var ids=opf.Descendants().Where(x=>x.Name.LocalName=="itemref").Select(x=>(string)x.Attribute("idref")).Where(x=>x!=null).ToArray();
            string folder=root.Substring(0,root.LastIndexOf('/')+1);
            if(!opf.Descendants().Where(x=>x.Name.LocalName=="item" && ids.Contains((string)x.Attribute("id")))
                .Select(x=>(string)x.Attribute("href")).Where(s=>!String.IsNullOrEmpty(s)).Any(s=>zip.GetEntry(folder+Uri.UnescapeDataString(s))!=null))
                throw new InvalidDataException("电子书清单中没有有效的章节文件。");
            return Contents(zip,opf,root);
        }
    }
    internal static string Store(Stream input,long size,string dest,CancellationToken token,Action<long,long> progress=null,string expected=null){
        if(size>MaxBytes)throw new InvalidDataException("此 EPUB 超过 128 MiB。");
        if(File.Exists(dest) || !String.Equals(Path.GetExtension(dest),".epub",StringComparison.OrdinalIgnoreCase))
            throw new IOException("请换一个未使用的 .epub 文件名，已有文件会保留。");
        // A long series title can leave room for the final EPUB but not a
        // GUID appended to that filename. Keep the partial file next to it.
        var temp=Path.Combine(Path.GetDirectoryName(dest),Path.GetRandomFileName()+".part");
        bool created=false;
        try{
            using(var writer=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                created=true;
                var buffer=new byte[65536];int n;long count=0;
                do{
                    token.ThrowIfCancellationRequested();
                    n=input.Read(buffer,0,buffer.Length);
                    count+=n;if(count>MaxBytes)throw new InvalidDataException("此 EPUB 超过 128 MiB。");
                    if(n>0)writer.Write(buffer,0,n);
                    if(progress!=null)progress(count,size);
                }while(n>0);
                if(size>=0 && count!=size)throw new IOException("文件接收不完整，请重试。");
                writer.Flush(true);
            }
            string contents=Validate(temp);token.ThrowIfCancellationRequested();
            if(!String.IsNullOrEmpty(expected) && !String.IsNullOrEmpty(contents) && !contents.Split(',').Contains(expected))
                throw new InvalidDataException("EPUB 目录卷号与所选卷不符。");
            File.Move(temp,dest);
            created=false;
            return contents;
        }finally{if(created)File.Delete(temp);}
    }
    internal static void Download(EpubFile file,string dest,CancellationToken token,Action<long,long> progress,Action<string> status=null){
        if(file.OpdsId!=null){
            OpdsTransfer.Download(file,dest,token,progress,status);
            return;
        }
        var uri=new Uri(file.Url);
        for(int hop=0;hop<2;hop++){
            token.ThrowIfCancellationRequested();
            if(!Allowed(uri,hop!=0))throw new IOException("未识别的电子书下载地址。");
            var req=(HttpWebRequest)WebRequest.Create(uri);
            req.AllowAutoRedirect=false;req.Timeout=18000;req.ReadWriteTimeout=30000;
            req.UserAgent=BuildInfo.Client+" (Windows; EPUB reader)";
            using(token.Register(req.Abort))
            using(var res=(HttpWebResponse)req.GetResponse()){
                var code=(int)res.StatusCode;
                if(hop==0 && uri.Host=="github.com" && (code==302 || code==307) && !String.IsNullOrEmpty(res.Headers["Location"])){
                    uri=new Uri(uri,res.Headers["Location"]);continue;
                }
                if(code!=200)throw new IOException("电子书服务器未返回完整文件。");
                using(var input=res.GetResponseStream())file.Contents=Store(input,res.ContentLength,dest,token,progress,file.Volume);
                return;
            }
        }
        throw new IOException("电子书下载地址已失效。");
    }
}

partial class App {
    CancellationTokenSource bookDownload;
    internal void IndexBook(EpubFile file,string destination,int? request=null){
        var found=files.FirstOrDefault(x=>String.Equals(x.FileName,destination,StringComparison.OrdinalIgnoreCase));
        if(found!=null)return;
        var v=new Video{IsBook=true,Series=file.Series,FileName=destination,Volume=file.Volume??"",Extra=file.IsCollection?"合集":null,
            Version="EPUB",Check=file.OpdsId!=null?"EPUB 目录与正文已核对":"EPUB 目录已校验",VolumeHints=file.IsCollection?file.Contents:null};
        var visible=db.ApplyLibraryRules(new List<Video>{v}).Count!=0;
        if(visible)files.Add(v);
        foreach(var e in db.Items.Where(e=>e.Novel))e.Owned=Video.Summary(files,e);
        db.History.Insert(0,new Transfer{Title=file.Series+" · "+file.Label,State="EPUB 已保存",Percent="100%",Speed=DateTime.Now.ToString("yyyy-MM-dd HH:mm")});
        Save();
        if(!visible)return;
        var shelf=Work.Build(files.Where(x=>x.IsBook && x.Key==v.Key)).Single();
        var previous=ShelfBook;
        bool changed=request.HasValue && request.Value!=bookRequest;
        bool localShelf=ReferenceEquals(Shelf.ItemsSource,bookRows);
        var old=works.FirstOrDefault(w=>w.Novel && w.Rows[0].Key==v.Key);
        if(old!=null){shelf.Cover=old.Cover;works[works.IndexOf(old)]=shelf;}else works.Add(shelf);
        if(previous!=null && previous.Title==shelf.Title)shelf.Cover=previous.Cover;
        GatherSeries();
        if(HasBookFilters && String.IsNullOrWhiteSpace(Box("ShelfQuery").Text))ShowLocalBooks();
        else if(previous!=null && (previous.Title==shelf.Title || !changed && file.OpdsId!=null)){
            bool same=previous.Title==shelf.Title;
            changingBook=true;
            Shelf.ItemsSource=bookRows;Shelf.SelectedItem=shelf;
            if(!onlineShelf)Shelf.ScrollIntoView(shelf);
            if(!same){Box("ShelfQuery").Text=shelf.Title;Box("Catalog").Clear();}
            Text("ShelfCount").Text=bookRows.Count+" 部";
            changingBook=false;
            string requested=Box("ShelfNumber").Text;
            ChooseShelf(shelf,changed || file.IsCollection?requested:file.Volume,same?bookData:null,true,changed);
            if(!changed && file.IsCollection && !v.ListsVolume(requested))Volumes.SelectedItem=Volumes.Items.Cast<BookSlot>().FirstOrDefault(x=>x.Label!=null && x.Files.Contains(v));
        }else if(localShelf || previous==null && String.IsNullOrWhiteSpace(Box("ShelfQuery").Text)){
            changingBook=true;
            Shelf.ItemsSource=bookRows;Shelf.SelectedItem=previous??shelf;
            ShelfViewState(bookRows.Count,false);
            changingBook=false;
            if(previous==null)ChooseShelf(shelf,file.Volume,null,false);
        }
        if(!liveView)History();
    }
    internal Func<EpubFile,string> chooseBookPath {get;set;}
    internal Action<EpubFile,string,CancellationToken,Action<long,long>,Action<string>> downloadBook=EpubSave.Download;
    string BookDestination(EpubFile file){
        var kind=file.IsCollection?"合集":file.Label;
        var title=file.OpdsId==null?(file.IsCollection?"保存纯文字合集 · 未核实包含所选卷":"保存"+kind+" EPUB"):
            "保存"+(file.OpdsScript=="zh_TW"?"繁体":"简体")+" EPUB · "+kind+" · "+file.Title+" · "+file.OpdsAuthor;
        var dialog=new SaveFileDialog{Filter="EPUB 电子书|*.epub",DefaultExt=".epub",AddExtension=true,OverwritePrompt=false,
            FileName=EpubSave.Name(file),Title=title};
        if(Directory.Exists(db.DownloadPath))dialog.InitialDirectory=db.DownloadPath;
        return dialog.ShowDialog(win)==true?dialog.FileName:null;
    }
    async void SaveBook(Hit hit,bool bundle=false){
        if(bookDownload!=null){Status("有一本书正在保存，可在书架取消。");return;}
        if(hit==null || hit.BookFile==null || hit.Sending || hit.SendingBundle)return;
        var traditional=UI<CheckBox>("OpdsTraditional");
        int request=bookRequest;
        var file=hit.HasOpds?hit.BookFile.SelectOpds(bundle,traditional.IsChecked==true):hit.BookFile;
        if(db.Disabled.Contains(EpubIndex.Site)){Status("文库 EPUB 来源已关闭，可在设置中重新开启。");return;}
        try{
            var dest=(chooseBookPath??BookDestination)(file);
            if(String.IsNullOrEmpty(dest))return;
            if(File.Exists(dest)){Status("已有同名文件，未覆盖。请换个文件名。");return;}
            var source=bookDownload=new CancellationTokenSource();
            var token=source.Token;
            UI<Border>("EpubProgress").Visibility=Visibility.Visible;
            var meter=UI<ProgressBar>("EpubMeter");
            meter.Value=0;Grid("BookResults").Tag="Busy";
            traditional.IsEnabled=false;
            if(bundle)hit.SendingBundle=true;else hit.Sending=true;
            hit.Notify();
            string info="正在保存「"+file.Series+"」"+file.Label;
            Text("EpubStatus").Text=info;Status("");var last=DateTime.MinValue;
            Action<string> update=message=>{
                win.Dispatcher.BeginInvoke(new Action(()=>{
                    if(bookDownload==source && !closing)Text("EpubStatus").Text=message+"  ·  "+file.Series+" "+file.Label;
                }));
            };
            await Task.Run(()=>downloadBook(file,dest,token,(count,total)=>{
                if((DateTime.UtcNow-last).TotalMilliseconds<180)return;last=DateTime.UtcNow;
                if(total>0)win.Dispatcher.BeginInvoke(new Action(()=>{
                    if(bookDownload!=source || closing)return;
                    meter.Visibility=Visibility.Visible;meter.Value=Math.Min(100,100.0*count/total);
                }));
                update("下载中  "+Hit.FormatBytes(count)+(total>0?" / "+Hit.FormatBytes(total):""));
            },update));
            if(closing)return;
            if(bundle)hit.SentBundle=true;else hit.Sent=true;
            try{
                IndexBook(file,dest,request);
                string images=file.MissingImages==0?"":"  ·  "+file.MissingImages+(file.IsCollection?" 张外链插图离线时可能无法显示":" 张插图未能嵌入");
                Status("已保存"+(files.Any(v=>String.Equals(v.FileName,dest,StringComparison.OrdinalIgnoreCase))?"并加入书架":"（此书已在移除列表中）")+images+"  "+dest+
                    (file.IsCollection && file.OpdsId==null?(String.IsNullOrEmpty(file.Contents)?"  ·  请在阅读器中核对卷号。":"  ·  目录列出 "+file.Contents+" 卷，未核正文。"):""));
            }catch(Exception ex){Status("文件已保存至 "+dest+"，加入书架失败。"+ex.Message);}
        }catch(Exception ex){
            if(!closing)Status(bookDownload!=null && bookDownload.IsCancellationRequested?"已取消下载。":"EPUB 未保存。"+ex.Message);
        }finally{
            if(bookDownload!=null){bookDownload.Dispose();bookDownload=null;}
            hit.Sending=hit.SendingBundle=false;hit.Notify();
            traditional.IsEnabled=true;
            Grid("BookResults").Tag=null;
            UI<ProgressBar>("EpubMeter").Visibility=Visibility.Collapsed;
            UI<Border>("EpubProgress").Visibility=Visibility.Collapsed;
        }
    }
}
