using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;

public partial class Hit {
    // The site rounds these labels. Keep them separate from exact lengths and never
    // use them to validate a file, a manifest or a download.
    internal string DirectorySize;
    long directoryBytes;
    internal long SizeForSort {get{return Bytes>1?Bytes:directoryBytes;}}
    internal bool FillSize(string label){
        if(Bytes>1 || DirectorySize==label)return false;
        long value=global::Source.ParseSize(label);
        if(value<=1)return false;
        directoryBytes=value;DirectorySize=label;
        Notify();return true;
    }
}

internal sealed class GardenSizes {
    internal const string Site="动漫花园";
    const int MaxPages=3;
    readonly Dictionary<string,string> cache=new Dictionary<string,string>();
    static readonly Regex Rows=new Regex(@"(?is)<tr\b[^>]*>(.*?)</tr\s*>",RegexOptions.None,TimeSpan.FromMilliseconds(300));
    static readonly Regex Cells=new Regex(@"(?is)<td\b[^>]*>(.*?)</td\s*>",RegexOptions.None,TimeSpan.FromMilliseconds(300));
    static readonly Regex Magnet=new Regex(@"(?i)\bhref\s*=\s*[""']magnet:\?xt=urn:btih:([a-z2-7]{32}|[a-f0-9]{40})(?=[&""'])");
    static readonly Regex Label=new Regex(@"(?i)^\s*(\d{1,5}(?:\.\d{1,3})?)\s*([KMGT]i?B)\s*$");
    internal static Dictionary<string,string> Parse(string html){
        var sizes=new Dictionary<string,string>();
        foreach(Match row in Rows.Matches(html)){
            string line=row.Groups[1].Value;
            if(line.Length>32768 || !line.Contains("/topics/view/"))continue;
            string id=null;
            foreach(Match cell in Cells.Matches(line)){
                string contents=cell.Groups[1].Value;
                if(id!=null){
                    var m=Label.Match(contents);
                    if(!m.Success)break;
                    var value=m.Groups[1].Value+" "+m.Groups[2].Value;
                    string existing;
                    sizes[id]=sizes.TryGetValue(id,out existing) && existing!=value?null:value;
                    break;
                }
                var link=Magnet.Match(contents);
                if(link.Success)id=Hit.Digest(link.Groups[1].Value);
            }
        }
        return sizes;
    }
    internal bool Apply(IEnumerable<Hit> hits){
        bool changed=false;
        foreach(var h in hits.Where(x=>x.SizeForSort<=1)){
            var key=Hit.Digest(h.Magnet);
            string label;
            if(key!=null && cache.TryGetValue(key,out label))changed|=h.FillSize(label);
        }
        return changed;
    }
    internal async Task Complete(string term,IEnumerable<Hit> rows,Func<string,string> read,Action refresh,CancellationToken cancel){
        var pending=new HashSet<string>(rows.Where(x=>x.Source==Site && x.SizeForSort<=1)
            .Select(x=>Hit.Digest(x.Magnet)).Where(x=>x!=null && !cache.ContainsKey(x)));
        if(pending.Count==0 || String.IsNullOrWhiteSpace(term))return;
        // Fetch a bounded number of result pages from the same enabled source, never one page per row.
        for(int page=1;page<=MaxPages && pending.Count>0;page++){
            cancel.ThrowIfCancellationRequested();
            string url="https://share.dmhy.org/topics/list"+(page==1?"":"/page/"+page)+"?keyword="+Uri.EscapeDataString(term);
            var result=await Task.Run(()=>{
                string html;
                try{html=read(url);}
                catch(Exception){html="";} // Optional metadata, including a source cooldown or redirect.
                cancel.ThrowIfCancellationRequested();
                return new{Sizes=Parse(html),More=html.Contains("/topics/list/page/"+(page+1)+"?")};
            },cancel);
            cancel.ThrowIfCancellationRequested();
            if(cache.Count>=1600)cache.Clear();
            bool changed=false;
            foreach(var pair in result.Sizes){
                if(pair.Value==null || !pending.Remove(pair.Key))continue;
                cache[pair.Key]=pair.Value;changed=true;
            }
            if(changed)refresh();
            if(!result.More || result.Sizes.Count==0)break;
        }
    }
}

partial class App {
    readonly GardenSizes releaseSizes=new GardenSizes();
    CancellationTokenSource sizeRequest;
    internal bool ReadingSizes {get{return sizeRequest!=null;}}
    void StopSizes(){
        if(sizeRequest!=null){sizeRequest.Cancel();sizeRequest=null;}
    }
    async void CompleteSizes(int id,Entry entry,Batch batch){
        var request=sizeRequest=new CancellationTokenSource();
        var token=request.Token;
        try{
            await releaseSizes.Complete(Source.SearchTerms(entry).FirstOrDefault(),batch.Hits,
                url=>Encoding.UTF8.GetString(Source.Bytes(url,null,token)),()=>{
                    if(closing || id!=searchId || results==null || !releaseSizes.Apply(results.Hits))return;
                    int order=UI<ComboBox>("Order").SelectedIndex;
                    if(order==2 || order==3 || sortedRelease!=null && sortedRelease.SortMemberPath=="Bytes")Display();
                    else if(Chosen!=null)ShowIntro(Chosen);
                },token);
        }catch(OperationCanceledException){}
        catch(RegexMatchTimeoutException){}
        finally{
            if(sizeRequest==request)sizeRequest=null;
            request.Dispose();
        }
    }
}
