using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

// Explicit, single-release requests only. The token stays in the password field for
// this popup; it is never put into a URL, preferences, the clipboard or a log.
internal sealed class TorBox {
    const string Api="https://api.torbox.app/v1/api/torrents/";
    internal delegate string Transport(string method,string url,string token,string mime,byte[] body);
    readonly Transport send;
    internal TorBox(Transport transport=null){send=transport??Request;}
    internal static string PublicHash(Hit hit){
        var digest=hit==null?null:Hit.Digest(hit.Magnet);
        if(digest==null || hit.Private || hit.Inconsistent)throw new InvalidOperationException("仅支持带有有效公开标识的资源。");
        return digest;
    }
    static string Request(string method,string url,string token,string mime,byte[] body){
        var req=(HttpWebRequest)WebRequest.Create(url);
        req.AllowAutoRedirect=false;
        req.Method=method;req.Timeout=15000;req.ReadWriteTimeout=15000;
        req.Headers[HttpRequestHeader.Authorization]="Bearer "+token;
        req.UserAgent=BuildInfo.Client+" (Windows)";req.Accept="application/json";
        try{
            if(body!=null){
                req.ContentType=mime;req.ContentLength=body.Length;
                using(var stream=req.GetRequestStream())stream.Write(body,0,body.Length);
            }
            using(var response=(HttpWebResponse)req.GetResponse()){
                if(response.StatusCode!=HttpStatusCode.OK || response.ContentLength>300000)
                    throw new InvalidDataException("TorBox 响应异常。");
                using(var reader=new StreamReader(response.GetResponseStream(),Encoding.UTF8)){
                    char[] chars=new char[300001];int count=reader.ReadBlock(chars,0,chars.Length);
                    if(count==chars.Length)throw new InvalidDataException("TorBox 响应过大。");
                    return new string(chars,0,count);
                }
            }
        }catch(WebException ex){
            using(var res=ex.Response as HttpWebResponse){
                var status=res==null?0:(int)res.StatusCode;
                throw new IOException(status==401 || status==403?"TorBox 未授权，请核对密钥和套餐。":
                    status==404?"资源未缓存或缓存已失效。":
                    status==429?"TorBox 暂时限流，请稍后再试。":
                    "TorBox 未返回成功状态。"+(status>0?" HTTP "+status:"请检查网络。"));
            }
        }
    }
    static string Key(string token){
        string key=(token??"").Trim();
        if(key.Length<1 || key.Length>512 || key.Any(c=>c<33 || c>126))throw new ArgumentException("请输入有效的 TorBox API 密钥。");
        return key;
    }
    internal class Item {
        public string hash {get;set;}
        public string name {get;set;}
        public long size {get;set;}
        public long? torrent_id {get;set;}
    }
    class Response<T> {public bool success {get;set;}public T data {get;set;}}
    static T Decode<T>(string json) where T:class{
        Response<T> result;
        try{result=new JavaScriptSerializer{RecursionLimit=12,MaxJsonLength=300000}.Deserialize<Response<T>>(json);}
        catch(Exception){throw new InvalidDataException("TorBox 返回的数据格式无法识别。");}
        if(result==null || !result.success || result.data==null)throw new InvalidDataException("TorBox 请求未成功。");
        return result.data;
    }
    public Item Check(Hit hit,string key){
        var hash=PublicHash(hit);
        var rows=Decode<List<Item>>(send("GET",Api+"checkcached?format=list&hash="+hash,Key(key),null,null));
        if(rows.Count==0)return null;
        var found=rows.FirstOrDefault(r=>r!=null && Hit.Digest(r.hash)==hash);
        if(found==null)throw new InvalidDataException("缓存标识与所选资源不一致。");
        return found;
    }
    public long AddCached(Hit hit,Item found,string key){
        var hash=PublicHash(hit);
        if(found==null || Hit.Digest(found.hash)!=hash)throw new InvalidOperationException("请先查询当前资源的缓存。");
        var boundary="----Yorumi"+Guid.NewGuid().ToString("N");
        Func<string,string,string> part=(name,value)=>"--"+boundary+"\r\nContent-Disposition: form-data; name=\""+name+"\"\r\n\r\n"+value+"\r\n";
        var data=Encoding.UTF8.GetBytes(part("magnet",Hit.Link(hash))+part("add_only_if_cached","true")+"--"+boundary+"--\r\n");
        var result=Decode<Item>(send("POST",Api+"createtorrent",Key(key),"multipart/form-data; boundary="+boundary,data));
        if(Hit.Digest(result.hash)!=hash || !result.torrent_id.HasValue || result.torrent_id<0)
            throw new InvalidDataException("未能核对 TorBox 任务，请在云端确认。");
        return result.torrent_id.Value;
    }
}

partial class App {
    Hit cloudHit;
    int cloudRequest;
    TorBox.Item cloudCache;
    bool cloudSubmitting;
    readonly TorBox torbox=new TorBox();
    void SetupCloud(){
        var pop=UI<Popup>("CloudMenu");
        var key=UI<PasswordBox>("CloudKey");
        Click("UseTorBox",()=>{
            if(Chosen==null || !Chosen.CanDownload)return;
            if(cloudSubmitting){Status("上一项云端任务仍在提交，请稍等。");return;}
            CloseMenus();
            cloudHit=Chosen;cloudRequest++;
            Text("CloudTitle").Text=Chosen.Title;
            Text("CloudNote").Text="仅发送本条公开资源的哈希。密钥只在本窗口使用。";
            key.IsEnabled=Btn("CloudCheck").IsEnabled=true;Btn("CloudAdd").IsEnabled=false;
            pop.IsOpen=true;key.Focus();
        });
        Click("CloudCheck",()=>CloudAction(false));
        Click("CloudAdd",()=>CloudAction(true));
        Click("CloudClose",()=>pop.IsOpen=false);
        Click("CloudDashboard",()=>Open("https://torbox.app/dashboard"));
        key.PasswordChanged+=delegate{cloudCache=null;cloudRequest++;Btn("CloudAdd").IsEnabled=false;};
        pop.Closed+=delegate{cloudRequest++;cloudHit=null;cloudCache=null;key.Clear();};
        win.Closed+=delegate{pop.IsOpen=false;key.Clear();};
    }
    async void CloudAction(bool add){
        var h=cloudHit;var owner=query;var pop=UI<Popup>("CloudMenu");
        if(h==null || !pop.IsOpen || h!=Chosen || cloudSubmitting)return;
        var key=UI<PasswordBox>("CloudKey");
        int id=++cloudRequest;
        var previouslyChecked=cloudCache;
        string token=key.Password;
        bool submitted=false;
        Btn("CloudCheck").IsEnabled=Btn("CloudAdd").IsEnabled=key.IsEnabled=false;
        try{
            if(String.IsNullOrWhiteSpace(token))throw new Exception("请填写 TorBox API 密钥。");
            if(h.Torrent!=null && !add){
                Text("CloudNote").Text="正在核对资源标识和公开状态…";
                var meta=await FetchFiles(h);
                if(closing || id!=cloudRequest || Chosen!=h || !pop.IsOpen)return;
                h.Magnet=meta.Magnet;h.ApplyFiles(owner,meta);
            }
            ValidateChoice(h,alternativeTo);
            TorBox.PublicHash(h);
            if(!add){
                Text("CloudNote").Text="正向 TorBox 查询缓存，尚未添加任务。";
                var found=await Task.Run(()=>torbox.Check(h,token));
                if(closing || id!=cloudRequest || Chosen!=h || !pop.IsOpen)return;
                cloudCache=found;
                Text("CloudNote").Text=found==null?"未命中缓存。可返回结果列表换一个版本。":
                    "缓存可用  "+(found.size>0?Hit.FormatBytes(found.size):"")+"\n"+(found.name??h.Title);
            }else{
                if(previouslyChecked==null)throw new Exception("请先重新查询。");
                cloudSubmitting=true;
                Text("CloudNote").Text="正在添加已缓存的任务…";
                submitted=true;
                long task=await Task.Run(()=>torbox.AddCached(h,previouslyChecked,token));
                if(closing)return;
                string msg="已添加至 TorBox，任务 #"+task+"。请在云端查看并下载。";
                try{LogTransfer(h,"TorBox · 已添加 #"+task,owner);}catch(Exception){msg+=" 本地记录写入失败。";}
                Status(msg);
                if(id==cloudRequest){Text("CloudNote").Text=msg;cloudCache=null;key.Clear();id=cloudRequest;}
            }
        }catch(Exception ex){
            string message=ex.Message+(submitted?" 请先核对云端任务再重试。":"");
            if(id==cloudRequest){Text("CloudNote").Text=message;cloudCache=null;}
            if(submitted)Status(message);
        }finally{
            token=null;
            if(add)cloudSubmitting=false;
            if(id==cloudRequest){
                key.IsEnabled=true;
                Btn("CloudCheck").IsEnabled=true;Btn("CloudAdd").IsEnabled=cloudCache!=null;
            }
        }
    }
}
