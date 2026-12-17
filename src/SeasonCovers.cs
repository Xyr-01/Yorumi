using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// All queue state and bindings live on the dispatcher. Workers only do I/O and decode frozen bitmaps.
internal sealed class SeasonCovers : IDisposable {
    internal const int Concurrency=4;
    readonly Func<Airing,bool,CancellationToken,BitmapImage> load;
    readonly Action<Airing[]> cacheChanged;
    readonly Dispatcher dispatcher=Dispatcher.CurrentDispatcher;
    readonly DispatcherTimer publish=new DispatcherTimer(DispatcherPriority.Background);
    readonly DispatcherTimer wake=new DispatcherTimer(DispatcherPriority.Background);
    readonly Dictionary<Airing,CancellationTokenSource> active=new Dictionary<Airing,CancellationTokenSource>();
    readonly Dictionary<Airing,BitmapImage> ready=new Dictionary<Airing,BitmapImage>();
    Airing[] rows=new Airing[0];
    bool online,reading,queued,disposed;
    int visible;
    DateTime prefetchAt;
    internal SeasonCovers(Func<Airing,bool,CancellationToken,BitmapImage> read,Action<Airing[]> changed){
        load=read;cacheChanged=changed;
        publish.Interval=TimeSpan.FromMilliseconds(55);
        publish.Tick+=delegate{Flush();};
        wake.Tick+=delegate{wake.Stop();Queue();};
    }

    internal void SetViewport(Airing[] next,int inView,bool allowNetwork){
        if(disposed)return;
        rows=next;visible=inView;online=allowNetwork;
        prefetchAt=DateTime.UtcNow.AddMilliseconds(180);
        // Cancel a jump to a different area, not a small change in scroll offset.
        foreach(var pair in active)
            if(!online || !rows.Contains(pair.Key))pair.Value.Cancel();
        if(rows.Length==0)Flush();
        Queue();
    }
    void Queue(){
        if(queued || disposed)return;
        queued=true;
        dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(Pump));
    }
    void Pump(){
        queued=false;wake.Stop();
        if(disposed || rows.Length==0)return;
        // Disk hits must not wait behind a slow HTTP response. One short batch at a time
        // also limits wasted decoding if the user drags the scrollbar to another page.
        if(!reading){
            var local=rows.Where(r=>r.Cover==null && !r.CacheChecked && !active.ContainsKey(r)).Take(12).ToArray();
            if(local.Length>0)ReadCache(local);
        }
        if(!online || active.Count>=Concurrency)return;
        var now=DateTime.UtcNow;
        var cooldown=Source.CoverResume;
        if(cooldown>now){WakeAt(cooldown);return;}
        var next=DateTime.MaxValue;
        for(int i=0;i<rows.Length && active.Count<Concurrency;i++){
            var row=rows[i];
            if(row.Cover!=null || !row.CacheChecked || row.ArtAttempts>=2 || active.ContainsKey(row) || ready.ContainsKey(row))continue;
            var due=i>=visible && prefetchAt>row.RetryArtAt?prefetchAt:row.RetryArtAt;
            if(due>now){if(due<next)next=due;continue;}
            var cancel=new CancellationTokenSource();
            active.Add(row,cancel);
            Download(row,cancel);
        }
        if(next!=DateTime.MaxValue)WakeAt(next);
    }
    void WakeAt(DateTime due){
        wake.Interval=TimeSpan.FromMilliseconds(Math.Max(10,Math.Min(3600000,(due-DateTime.UtcNow).TotalMilliseconds)));
        wake.Start();
    }
    async void ReadCache(Airing[] batch){
        reading=true;
        var images=new BitmapImage[batch.Length];
        try{
            await Task.Run(()=>{
                for(int i=0;i<batch.Length;i++){
                    try{images[i]=load(batch[i],false,CancellationToken.None);}
                    catch(Exception){/* Treat an unreadable local image as a cache miss. */}
                }
            });
            if(disposed)return;
            for(int i=0;i<batch.Length;i++){
                var row=batch[i];
                row.CacheChecked=true;
                if(row.Cover==null && images[i]!=null)row.Cover=images[i];
            }
        }finally{reading=false;Queue();}
    }
    async void Download(Airing row,CancellationTokenSource cancel){
        BitmapImage image=null;
        bool failed=false;
        try{
            image=await Task.Run(()=>load(row,true,cancel.Token),cancel.Token);
        }catch(Exception){failed=true;}
        finally{
            active.Remove(row);
            bool stopped=cancel.IsCancellationRequested;
            cancel.Dispose();
            if(!disposed && stopped)row.CacheChecked=false;
            if(!disposed && !stopped){
                if(image!=null){
                    ready[row]=image;
                    if(!publish.IsEnabled)publish.Start();
                }else if(failed){
                    // A rate limit pauses the host rather than consuming every poster's retry.
                    if(Source.CoverResume<=DateTime.UtcNow)row.ArtAttempts++;
                    row.RetryArtAt=DateTime.UtcNow.AddSeconds(3);
                }else row.ArtAttempts=2; // No image URL for this entry.
            }
            Queue();
        }
    }
    void Flush(){
        publish.Stop();
        if(disposed || ready.Count==0)return;
        var batch=ready.ToArray();ready.Clear();
        foreach(var pair in batch)if(pair.Key.Cover==null)pair.Key.Cover=pair.Value;
        cacheChanged(batch.Select(pair=>pair.Key).ToArray());
    }
    public void Dispose(){
        disposed=true;wake.Stop();publish.Stop();
        foreach(var request in active.Values)request.Cancel();
        ready.Clear();rows=new Airing[0];
    }
}
