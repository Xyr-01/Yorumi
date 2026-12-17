using System;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

internal sealed class ReleaseClient {
    internal const string Repository="Xyr-01/Yorumi";
    internal const string Releases="https://github.com/"+Repository+"/releases";
    const string Api="https://api.github.com/repos/"+Repository+"/releases/";
    const long Limit=310L*1024*1024;
    internal class Asset {
        public long id {get;set;}
        public string name {get;set;}
        public string state {get;set;}
        public long size {get;set;}
        public string digest {get;set;}
    }
    class Release {
        public string tag_name {get;set;}
        public bool prerelease {get;set;}
        public bool draft {get;set;}
        public Asset[] assets {get;set;}
    }
    internal readonly string VersionName,Hash;
    readonly long id,size;
    ReleaseClient(Asset file,string version){VersionName=version;Hash=file.digest.Substring(7);id=file.id;size=file.size;}
    internal static bool Newer(string version){
        Version v;
        return version!=null && Regex.IsMatch(version,@"^\d{1,5}\.\d{1,5}\.\d{1,5}$") &&
            Version.TryParse(version,out v) && v.ToString(3)==version && v>new Version(BuildInfo.Version.Split('-')[0]);
    }
    internal static ReleaseClient Parse(string response){
        var r=new JavaScriptSerializer().Deserialize<Release>(response);
        if(r==null || r.draft || r.prerelease || String.IsNullOrEmpty(r.tag_name) || !r.tag_name.StartsWith("v"))
            throw new InvalidDataException("没有可用的正式版。");
        var version=r.tag_name.Substring(1);
        if(!Newer(version))return null;
        string expected="Yorumi-"+version+"-"+BuildInfo.Edition+"-Windows-x64.zip";
        foreach(var asset in r.assets??new Asset[0]){
            if(asset==null || asset.name!=expected || asset.state!="uploaded")continue;
            if(asset.id<=0 || asset.size<=0 || asset.size>Limit || !Regex.IsMatch(asset.digest??"",@"^sha256:[A-Fa-f0-9]{64}$"))
                throw new InvalidDataException("发布包缺少有效的大小或 SHA-256 校验值。");
            return new ReleaseClient(asset,version);
        }
        throw new InvalidDataException("新版尚未提供对应的 "+BuildInfo.Edition+" 包。");
    }
    static HttpWebRequest Request(Uri uri,bool asset){
        var req=(HttpWebRequest)WebRequest.Create(uri);
        req.AllowAutoRedirect=false;req.Timeout=20000;req.ReadWriteTimeout=30000;
        req.UserAgent=BuildInfo.Client;req.Accept=asset?"application/octet-stream":"application/vnd.github+json";
        if(!Allowed(uri) && (uri.Scheme!="https" || !uri.IsDefaultPort || uri.UserInfo!="" ||
            !uri.AbsoluteUri.StartsWith(Api,StringComparison.Ordinal)))throw new InvalidOperationException("更新地址不匹配。");
        req.UseDefaultCredentials=false;
        return req;
    }
    static HttpWebResponse Get(HttpWebRequest req,CancellationToken cancel){
        cancel.ThrowIfCancellationRequested();
        using(cancel.Register(req.Abort)){
            try{return (HttpWebResponse)req.GetResponse();}
            catch(WebException ex){
                var response=ex.Response as HttpWebResponse;
                if(response!=null){
                    int status=(int)response.StatusCode;response.Close();
                    if(status==403 || status==429)throw new InvalidOperationException("GitHub 暂时限制了检查频率，请稍后重试。");
                    if(status==404)throw new InvalidOperationException("暂时找不到正式发布，请稍后重试。");
                }
                throw new IOException("暂时无法连接 GitHub，请稍后重试。");
            }
        }
    }
    internal static ReleaseClient Latest(CancellationToken cancel){
        using(var response=Get(Request(new Uri(Api+"latest"),false),cancel)){
            if(response.StatusCode!=HttpStatusCode.OK || response.ContentLength>2000000)throw new InvalidDataException("无法读取发布信息。");
            using(var reader=new StreamReader(response.GetResponseStream()))return Parse(reader.ReadToEnd());
        }
    }
    internal static bool Allowed(Uri uri){
        return uri!=null && uri.IsAbsoluteUri && uri.Scheme=="https" && uri.IsDefaultPort && uri.UserInfo=="" &&
            (uri.Host=="release-assets.githubusercontent.com" || uri.Host=="objects.githubusercontent.com" || uri.Host=="github-releases.githubusercontent.com");
    }
    internal void Download(string file,Action<int> progress,CancellationToken cancel){
        var response=Get(Request(new Uri(Api+"assets/"+id),true),cancel);
        if(response.StatusCode==HttpStatusCode.Found){
            string target=response.Headers[HttpResponseHeader.Location];response.Close();
            Uri uri;
            if(!Uri.TryCreate(target,UriKind.Absolute,out uri) || !Allowed(uri))throw new InvalidDataException("发布包跳转到了不受信任的地址。");
            response=Get(Request(uri,true),cancel);
        }
        using(response){
            if(response.StatusCode!=HttpStatusCode.OK)throw new IOException("发布包下载失败。");
            using(var input=response.GetResponseStream())
            using(var stream=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                long total=0;int n,last=-1;var bytes=new byte[81920];
                while((n=input.Read(bytes,0,bytes.Length))!=0){
                    cancel.ThrowIfCancellationRequested();
                    total+=n;if(total>size)throw new InvalidDataException("发布包大小不符。");
                    stream.Write(bytes,0,n);
                    int next=(int)(total*100/size);
                    if(next!=last){last=next;progress(next);}
                }
                if(total!=size)throw new InvalidDataException("下载不完整，已保留当前版本。");
            }
        }
        if(!Hash.Equals(Upgrade.Hash(file),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("发布包校验失败，已保留当前版本。");
    }
}
