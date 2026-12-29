using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Media.Imaging;

// Per-volume state. Only an exact, provider-specific book/chapter/picture tuple
// can generate a request. Never pass an EPUB-supplied URL to the network stack.
internal sealed class OpdsImages {
    internal delegate byte[] Fetch(string url,int limit,CancellationToken token);
    const int OneImage=5*1024*1024,TotalBytes=64*1024*1024,TotalMs=35000;
    readonly Dictionary<string,string> saved=new Dictionary<string,string>(StringComparer.Ordinal);
    readonly Stopwatch clock=new Stopwatch();
    readonly Fetch fetch;
    int bytes,failures;
    internal OpdsImages(Fetch read){fetch=read??Read;}

    internal static string Address(string id,string page,string src){
        if(!Regex.IsMatch(id??"",@"\A[1-9][0-9]{0,5}\z") || String.IsNullOrEmpty(src) || src.Length>100)return null;
        var chapter=Regex.Match(page??"",@"\Ac-([1-9][0-9]{0,8})\.xhtml\z");
        var picture=Regex.Match(src,@"/([1-9][0-9]{0,8})\.jpg\z");
        if(!chapter.Success || !picture.Success)return null;
        string folder=(Int32.Parse(id,CultureInfo.InvariantCulture)/1000).ToString(CultureInfo.InvariantCulture);
        string url="https://pic.777743.xyz/"+folder+"/"+id+"/"+chapter.Groups[1].Value+"/"+picture.Groups[1].Value+".jpg";
        return src==url?url:null;
    }
    static byte[] Read(string url,int limit,CancellationToken token){
        token.ThrowIfCancellationRequested();
        var req=(HttpWebRequest)WebRequest.Create(url);
        req.AllowAutoRedirect=false;req.UseDefaultCredentials=false;req.CookieContainer=null;
        req.CachePolicy=new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
        req.Timeout=req.ReadWriteTimeout=10000;
        req.UserAgent=BuildInfo.Client+" (Windows; OPDS reader)";
        req.Accept="image/jpeg";
        using(token.Register(req.Abort))
        using(var response=(HttpWebResponse)req.GetResponse()){
            if(response.StatusCode!=HttpStatusCode.OK || response.ContentLength<64 || response.ContentLength>limit ||
                !String.Equals((response.ContentType??"").Split(';')[0].Trim(),"image/jpeg",StringComparison.OrdinalIgnoreCase))return null;
            using(var reader=new BinaryReader(response.GetResponseStream())){
                var data=reader.ReadBytes((int)response.ContentLength+1);
                return data.Length==response.ContentLength?data:null;
            }
        }
    }
    static bool Jpeg(byte[] data){
        if(data.Length<64 || data[0]!=255 || data[1]!=216 || data[2]!=255 ||
            data[data.Length-2]!=255 || data[data.Length-1]!=217)return false;
        try{
            using(var stream=new MemoryStream(data,false)){
                var frame=new JpegBitmapDecoder(stream,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.None).Frames[0];
                int width=frame.PixelWidth,height=frame.PixelHeight;
                if(width<1 || height<1 || width>8192 || height>8192 || (long)width*height>24000000)return false;
                int stride=(width*frame.Format.BitsPerPixel+7)/8;
                frame.CopyPixels(new Int32Rect(0,height-1,width,1),new byte[stride],stride,0);
                return true;
            }
        }catch(FileFormatException){return false;}
        catch(IOException){return false;}
        catch(NotSupportedException){return false;}
        catch(ArgumentException){return false;}
        catch(InvalidOperationException){return false;}
        catch(System.Runtime.InteropServices.COMException){return false;}
    }
    internal string Embed(string id,string page,string src,CancellationToken token,Action<string,byte[]> write){
        token.ThrowIfCancellationRequested();
        string url=Address(id,page,src);
        if(url==null)return null;
        string href;
        if(saved.TryGetValue(url,out href))return href;
        int limit=Math.Min(OneImage,TotalBytes-bytes);
        if(!clock.IsRunning)clock.Start();
        long remaining=TotalMs-clock.ElapsedMilliseconds;
        if(saved.Count>=80 || failures>=3 || limit<64 || remaining<=0)return null;
        byte[] data=null;
        using(var wait=CancellationTokenSource.CreateLinkedTokenSource(token)){
            wait.CancelAfter((int)Math.Min(10000,remaining));
            try{data=fetch(url,limit,wait.Token);}
            catch(WebException ex){
                using(var response=ex.Response as HttpWebResponse){
                    if(response!=null && ((int)response.StatusCode==429 || (int)response.StatusCode==503))failures=3;
                }
            }
            catch(IOException){}
            catch(OperationCanceledException){}
            catch(ObjectDisposedException){}
            token.ThrowIfCancellationRequested();
            if(data!=null)bytes+=Math.Min(limit,data.Length);
            if(data==null || data.Length>limit || wait.IsCancellationRequested || !Jpeg(data)){
                failures++;saved[url]=null;
                return null;
            }
        }
        token.ThrowIfCancellationRequested();
        string key="plate"+saved.Count;
        write(key,data);
        failures=0;
        return saved[url]=key+".jpg";
    }
}
