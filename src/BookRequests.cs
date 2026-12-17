using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

// Short-lived per-window cache for repeated interactive checks. It is never
// used for notification evidence, downloads, automatic checks or credentials.
internal sealed class BookRequestCache<T> {
    sealed class Slot {
        internal DateTime Time;
        internal Lazy<T> Result;
    }
    readonly Dictionary<string,Slot> entries=new Dictionary<string,Slot>(StringComparer.Ordinal);
    readonly int capacity;
    readonly Func<T,bool> keep;
    internal BookRequestCache(int capacity,Func<T,bool> keep){this.capacity=capacity;this.keep=keep;}
    internal T Read(string url,Func<T> fetch,DateTime now){
        Slot slot;
        lock(entries){
            if(!entries.TryGetValue(url,out slot) || now-slot.Time>=TimeSpan.FromMinutes(2)){
                if(entries.Count>=capacity && slot==null)entries.Remove(entries.OrderBy(p=>p.Value.Time).First().Key);
                entries[url]=slot=new Slot{Time=now,Result=new Lazy<T>(fetch)};
            }
        }
        bool usable=false;
        try{
            T result=slot.Result.Value;
            usable=keep(result);
            return result;
        }finally{
            if(!usable)lock(entries){
                Slot current;
                if(entries.TryGetValue(url,out current) && current==slot)entries.Remove(url);
            }
        }
    }
}

partial class App {
    readonly BookRequestCache<string> catalogPages=new BookRequestCache<string>(3,
        html=>!String.IsNullOrEmpty(html) && html.Length<1000000 && html.Contains("volume-list") &&
            html.Contains("<h1>") && html.Contains("class=\"volume clearfix\""));
    readonly BookRequestCache<bool> checkedFiles=new BookRequestCache<bool>(24,ok=>ok);
    string ReadBookPage(string url){
        if(!url.EndsWith("/catalog",StringComparison.Ordinal))return Source.Get(url);
        return catalogPages.Read(url,()=>Source.Get(url),DateTime.UtcNow);
    }
    Task<Batch> CheckBookFiles(Hit[] files,int request,Func<EpubFile,bool> probe){
        return Task.Run(()=>{
            var result=new Batch();
            foreach(var hit in files){
                if(request!=bookRequest || closing)break;
                var file=hit.BookFile;
                if(checkedFiles.Read(file.Url,()=>probe(file),DateTime.UtcNow))result.Hits.Add(hit);
            }
            int failed=files.Length-result.Hits.Count;
            result.Notes.Add("EPUB · "+result.Hits.Count+(files[0].BookFile.IsCollection?" 个合集":" 个单卷文件")+
                (failed>0?" · "+failed+" 个链接未通过检查":""));
            return result;
        });
    }
}
