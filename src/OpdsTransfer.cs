using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Text.RegularExpressions;
using System.Threading;

// The acquisition link generates a book. Only its versioned reply carries the file.
// Never use a link from the search results as a request target.
internal static class OpdsTransfer {
    internal const long Limit=512L*1024*1024;
    const int PrepareMs=200000;
    const string Waiting="书库仍在打包，请稍后重试，或手动切换简繁版本。";

    internal sealed class Reply : IDisposable {
        internal int Code;
        internal string Location,Mime,RetryAfter,Range,ETag;
        internal long Size;
        internal Stream Body;
        internal HttpWebResponse Response;
        internal CancellationTokenRegistration Abort;
        public void Dispose(){
            Abort.Dispose();
            if(Response!=null)Response.Close();
            else if(Body!=null)Body.Dispose();
        }
    }

    internal delegate Reply Fetch(string url,long start,string tag,CancellationToken token);
    static Reply Open(string url,long start,string tag,CancellationToken token){
        token.ThrowIfCancellationRequested();
        var req=(HttpWebRequest)WebRequest.Create(url);
        req.UserAgent=BuildInfo.Client+" (Windows; OPDS reader)";
        req.Accept="application/epub+zip";
        req.AllowAutoRedirect=false;req.UseDefaultCredentials=false;
        req.CachePolicy=new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
        req.Timeout=18000;req.ReadWriteTimeout=30000;
        if(start>0){
            req.AddRange(start);
            if(tag!=null)req.Headers[HttpRequestHeader.IfRange]=tag;
        }
        var reply=new Reply{Abort=token.Register(req.Abort)};
        try{
            try{reply.Response=(HttpWebResponse)req.GetResponse();}
            catch(WebException ex){
                reply.Response=ex.Response as HttpWebResponse;
                if(reply.Response==null)throw;
            }
            var res=reply.Response;
            reply.Code=(int)res.StatusCode;
            reply.Location=res.Headers[HttpResponseHeader.Location];
            reply.RetryAfter=res.Headers[HttpResponseHeader.RetryAfter];
            reply.Range=res.Headers[HttpResponseHeader.ContentRange];
            reply.ETag=res.Headers[HttpResponseHeader.ETag];
            reply.Mime=res.ContentType;reply.Size=res.ContentLength;
            if(reply.Code==200 || reply.Code==206)reply.Body=res.GetResponseStream();
            return reply;
        }catch{reply.Dispose();throw;}
    }

    static Fetch Guard(Fetch open,SourceCooldown cooldown){
        return (url,start,tag,token)=>{
            token.ThrowIfCancellationRequested();
            string host=new Uri(url).Host;
            try{cooldown.Check(host,DateTime.UtcNow);}
            catch(WebException ex){throw new IOException(ex.Message,ex);}
            var reply=open(url,start,tag,token);
            if(reply.Code!=429 && reply.Code!=503)return reply;
            using(reply){
                if(reply.Code==503)throw new IOException("书库暂时不可用，请稍后重试。");
                cooldown.Pause(host,reply.RetryAfter,DateTime.UtcNow);
                throw new IOException("书库请求过于频繁，请在 "+cooldown.Until(host).ToLocalTime().ToString("MM-dd HH:mm:ss")+" 后重试。");
            }
        };
    }

    static int Delay(string after,int attempt){
        int seconds=Math.Min(5+3*attempt,20);
        long value;
        DateTimeOffset date;
        if(Int64.TryParse(after,NumberStyles.None,CultureInfo.InvariantCulture,out value))
            seconds=Math.Max(seconds,(int)Math.Min(value,PrepareMs/1000));
        else if(DateTimeOffset.TryParse(after,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out date))
            seconds=Math.Max(seconds,(int)Math.Min(PrepareMs/1000,Math.Max(0,Math.Ceiling((date-DateTimeOffset.UtcNow).TotalSeconds))));
        return seconds*1000;
    }

    static string Prepare(string id,string script,CancellationToken token,Action<string> status,
        Fetch open,Action<int,CancellationToken> wait){
        var url="https://opds.wol.moe/"+script+"/epub/"+id+".epub";
        var prefix="https://opds-epub.wol.moe/"+id+"_"+script+"_";
        var clock=Stopwatch.StartNew();
        int waited=0,attempt=0;
        for(;;){
            token.ThrowIfCancellationRequested();
            string after=null;
            bool retry=false;
            try{
                using(var reply=open(url,0,null,token)){
                    if(reply.Code==302 || reply.Code==303 || reply.Code==307){
                        var target=reply.Location??"";
                        if(!target.StartsWith(prefix,StringComparison.Ordinal) ||
                            !Regex.IsMatch(target.Substring(prefix.Length),@"\A[A-Za-z0-9]{6,32}\.epub\z"))
                            throw new InvalidDataException("书库返回的下载地址与所选书目或简繁版本不符。");
                        return target;
                    }
                    // Only the first lookup may retry a transient connection failure.
                    retry=waited==0 && (reply.Code==502 || reply.Code==504);
                    if(!retry && reply.Code!=202)throw new IOException("所选版本暂时不可用，请稍后重试或手动切换简繁版本。");
                    after=reply.RetryAfter;
                }
            }catch(WebException ex){
                token.ThrowIfCancellationRequested();
                if(waited!=0 || !(ex.Status==WebExceptionStatus.Timeout || ex.Status==WebExceptionStatus.ConnectFailure ||
                    ex.Status==WebExceptionStatus.ConnectionClosed || ex.Status==WebExceptionStatus.ReceiveFailure))throw;
                retry=true;
            }
            int delay=retry?1800:Delay(after,attempt++);
            if(Math.Max(clock.ElapsedMilliseconds,waited)+delay>=PrepareMs)throw new IOException(Waiting);
            status(retry?"连接中断，正在重试…":"书库正在打包，完成后自动下载。");
            wait(delay,token);
            waited+=delay;
        }
    }

    static void CheckBody(Reply reply){
        var mime=(reply.Mime??"").Split(';')[0].Trim().ToLowerInvariant();
        if(reply.Size>Limit)throw new InvalidDataException("电子书超过 512 MiB，未保存。");
        if(reply.Body==null ||
            (mime!="application/epub+zip" && mime!="application/octet-stream" && mime!="application/zip"))
            throw new InvalidDataException("书库没有返回有效的 EPUB 文件。");
    }

    // Only a failed network read may trigger one continuation. A normal EOF with
    // the wrong length, or a failed write to disk, is never a reason to retry.
    static bool Copy(Stream input,Stream output,long length,CancellationToken token,Action<long,long> progress){
        var bytes=new byte[81920];
        for(;;){
            token.ThrowIfCancellationRequested();
            int n;
            try{n=input.Read(bytes,0,bytes.Length);}
            catch(IOException){return false;}
            catch(WebException ex){
                if(ex.Status!=WebExceptionStatus.Timeout && ex.Status!=WebExceptionStatus.ReceiveFailure &&
                    ex.Status!=WebExceptionStatus.ConnectionClosed)throw;
                return false;
            }
            if(n==0){
                if(output.Position!=length)throw new IOException("电子书接收不完整，请重试。");
                return true;
            }
            if(output.Position+n>length)throw new InvalidDataException("电子书长度不符，未保存。");
            output.Write(bytes,0,n);
            if(progress!=null)progress(output.Position,length);
        }
    }

    static void Receive(string url,Stream output,CancellationToken token,Action<long,long> progress,Action<string> status,Fetch open){
        long length;
        string tag;
        using(var reply=open(url,0,null,token)){
            CheckBody(reply);
            if(reply.Code!=200 || reply.Size<256 || reply.Range!=null)throw new InvalidDataException("书库未返回完整的电子书。");
            length=reply.Size;
            tag=Regex.IsMatch(reply.ETag??"",@"\A""[!#-~]{1,160}""\z")?reply.ETag:null;
            if(Copy(reply.Body,output,length,token,progress))return;
        }
        token.ThrowIfCancellationRequested();
        long start=output.Position;
        if(start==0 || start>=length)throw new IOException("下载中断，请重试。");
        status("下载中断，正在从断点继续…");
        using(var reply=open(url,start,tag,token)){
            CheckBody(reply);
            string range=String.Format(CultureInfo.InvariantCulture,"bytes {0}-{1}/{2}",start,length-1,length);
            if(reply.Code!=206 || reply.Range!=range || reply.Size!=length-start || (tag!=null && reply.ETag!=tag))
                throw new InvalidDataException("续传的文件版本或范围不符，已停止下载。");
            if(!Copy(reply.Body,output,length,token,progress))throw new IOException("续传中断，请重试。");
        }
    }

    internal static void Download(EpubFile file,string dest,CancellationToken token,Action<long,long> progress,Action<string> status){
        Transfer(file,dest,token,progress,status,Open,(ms,cancel)=>cancel.WaitHandle.WaitOne(ms),OpdsCatalog.Cooldown);
    }

    internal static void Transfer(EpubFile file,string dest,CancellationToken token,Action<long,long> progress,Action<string> status,
        Fetch open,Action<int,CancellationToken> wait,SourceCooldown cooldown){
        token.ThrowIfCancellationRequested();
        open=Guard(open,cooldown);
        string id=file.OpdsId,script=file.OpdsScript;
        if(!Regex.IsMatch(id??"",@"\A[1-9][0-9]{0,5}\z") || (script!="zh_CN" && script!="zh_TW"))
            throw new InvalidDataException("请选择有效的书目和简繁版本。");
        if(!String.Equals(Path.GetExtension(dest),".epub",StringComparison.OrdinalIgnoreCase) || File.Exists(dest) || Directory.Exists(dest))
            throw new IOException("请换一个未使用的 .epub 文件名，已有文件会保留。");
        if(status==null)status=delegate{};
        string folder=Path.GetDirectoryName(Path.GetFullPath(dest));
        string source=Path.Combine(folder,Path.GetRandomFileName()+".part");
        string output=Path.Combine(folder,Path.GetRandomFileName()+".part");
        bool created=false,exported=false;
        try{
            status("正在准备"+(script=="zh_CN"?"简体":"繁体")+" EPUB…");
            using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(token)){
                bool preparing=true;
                try{
                    timeout.CancelAfter(PrepareMs);
                    string target=Prepare(id,script,timeout.Token,status,open,wait);
                    timeout.Token.ThrowIfCancellationRequested();
                    preparing=false;
                    timeout.CancelAfter(150000);
                    status("正在下载原书…");
                    using(var writer=new FileStream(source,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                        created=true;
                        Receive(target,writer,timeout.Token,progress,status,open);
                        writer.Flush(true);
                    }
                    timeout.Token.ThrowIfCancellationRequested();
                }catch(Exception ex){
                    token.ThrowIfCancellationRequested();
                    if(timeout.IsCancellationRequested)throw new IOException(preparing?Waiting:"下载超时，请检查网络后重试。");
                    if(ex is WebException)throw new IOException("无法连接书库，请检查网络后重试。",ex);
                    throw;
                }
            }
            token.ThrowIfCancellationRequested();
            status(file.IsCollection?"正在核对合集目录和正文…":"正在核对目录并提取第 "+file.Volume+" 卷…");
            // ExportOpds exclusively creates the output and cleans up on failure.
            var contents=EpubSave.ExportOpds(source,output,id,script,file.Title,file.OpdsAuthor,file.Volume,token,n=>file.MissingImages=n);
            exported=true;
            File.Delete(source);
            created=false;
            token.ThrowIfCancellationRequested();
            File.Move(output,dest);
            exported=false;
            file.Contents=contents;
        }finally{
            try{if(created)File.Delete(source);}
            finally{if(exported)File.Delete(output);}
        }
    }
}
