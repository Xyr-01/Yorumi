using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Windows.Media.Imaging;

public static partial class Posters {
    // Older stored quarters only keep the common URL. All official size variants
    // retain the same host, path, subject number and edition suffix.
    static IEnumerable<string> CoverSizes(string url,bool preview){
        var original=Original(url);
        if(original==null)yield break;
        yield return url;
        const string host="https://lain.bgm.tv/";
        string path=original.Substring(host.Length);
        foreach(string size in preview?new[]{"200","400"}:new[]{"800","200"})
            yield return host+"r/"+size+"/"+path;
        if(!preview)yield return original;
    }
    static byte[] ReadBytes(string url,CancellationToken cancel){return Source.Bytes(url,null,cancel);}
    internal static BitmapImage ReadCover(string url,int width,CancellationToken cancel,
        Func<string,CancellationToken,byte[]> read,out byte[] data){
        data=null;
        Exception last=null;
        foreach(var candidate in CoverSizes(url,width<=100).Distinct(StringComparer.Ordinal)){
            cancel.ThrowIfCancellationRequested();
            if(Source.CoverResume>DateTime.UtcNow)throw new WebException("封面服务暂时限流。");
            using(var attempt=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
                attempt.CancelAfter(width<=100?2400:3500);
                try{
                    var bytes=read(candidate,attempt.Token);
                    attempt.Token.ThrowIfCancellationRequested();
                    if(bytes==null || bytes.Length<32 || bytes.Length>6000000 || NativeWidth(bytes)<32)
                        throw new InvalidDataException("封面图像无效。");
                    var image=Decode(bytes,width);
                    cancel.ThrowIfCancellationRequested();
                    data=bytes;
                    return image;
                }catch(Exception ex){
                    cancel.ThrowIfCancellationRequested();
                    if(Source.CoverResume>DateTime.UtcNow)throw;
                    var web=ex as WebException;
                    if(web!=null && web.Response!=null){
                        var status=web.Data[Source.CoverStatusKey] as int?;
                        if(status!=404 && status!=410 && status!=502 && status!=504)throw;
                    }
                    if(web!=null && (web.Status==WebExceptionStatus.NameResolutionFailure ||
                        web.Status==WebExceptionStatus.TrustFailure || web.Status==WebExceptionStatus.SecureChannelFailure))throw;
                    if(!(ex is IOException || ex is InvalidDataException || ex is WebException || ex is NotSupportedException ||
                        ex is FileFormatException || ex is ArgumentException || ex is System.Runtime.InteropServices.COMException ||
                        ex is OperationCanceledException && attempt.IsCancellationRequested))throw;
                    last=ex;
                }
            }
        }
        if(last!=null)throw new IOException("暂时无法加载封面。",last);
        return null;
    }
}
