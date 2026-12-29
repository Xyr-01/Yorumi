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
    internal const int DiskConcurrency=4;
    readonly HashSet<Airing> reading=new HashSet<Airing>();
    readonly Func<Airing,bool,CancellationToken,BitmapImage> load;
    readonly Action<Airing[]> cacheChanged;
    readonly Dispatcher dispatcher=Dispatcher.CurrentDispatcher;
    readonly DispatcherTimer publish=new DispatcherTimer(DispatcherPriority.Background);
    readonly DispatcherTimer wake=new DispatcherTimer(DispatcherPriority.Background);
    readonly Dictionary<Airing,CancellationTokenSource> active=new Dictionary<Airing,CancellationTokenSource>();
    sealed class Result {
        internal string Url;
        internal BitmapImage Image;
    }
    readonly Dictionary<Airing,Result> ready=new Dictionary<Airing,Result>();
    Airing[] rows=new Airing[0];
    bool online,queued,disposed;
    int visible;
    DateTime prefetchAt;
    internal SeasonCovers(Func<Airing,bool,CancellationToken,BitmapImage> read,Action<Airing[]> changed){
        load=read;cacheChanged=changed;
        publish.Interval=TimeSpan.FromMilliseconds(16);
        publish.Tick+=delegate{Flush();};
        wake.Tick+=delegate{wake.Stop();Queue();};
    }

    internal void SetViewport(Airing[] next,int inView,bool allowNetwork){
        if(disposed)return;
        bool moved=visible!=inView || online!=allowNetwork || !next.Take(inView).SequenceEqual(rows.Take(visible));
        rows=next;visible=inView;online=allowNetwork;
        foreach(var row in rows)row.ArtOffline=!allowNetwork;
        if(moved)prefetchAt=DateTime.UtcNow.AddMilliseconds(120);
        // Cancel a jump to a different area, not a small change in scroll offset.
        foreach(var pair in active)
            if(!online || !rows.Contains(pair.Key))pair.Value.Cancel();
        if(rows.Length==0)Flush();
        Queue();
    }
    void Queue(){
        if(queued || disposed)return;
        queued=true;
        dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(Pump));
    }
    void Pump(){
        queued=false;wake.Stop();
        if(disposed || rows.Length==0)return;
        // Keep a few independent reads in flight. Pick the next job from the latest
        // viewport so a slow image cannot hold up a whole row or a fast scroll.
        foreach(var row in rows){
            if(reading.Count>=DiskConcurrency)break;
            if(row.Cover!=null || row.CacheChecked || active.ContainsKey(row) || !reading.Add(row))continue;
            ReadCache(row);
        }
        if(!online || active.Count>=Concurrency)return;
        var now=DateTime.UtcNow;
        var cooldown=Source.CoverResume;
        if(cooldown>now){WakeAt(cooldown);return;}
        var next=DateTime.MaxValue;
        for(int i=0;i<rows.Length && active.Count<Concurrency;i++){
            var row=rows[i];
            if((row.Cover!=null && !row.ReplaceArt) || !row.CacheChecked || row.ArtAttempts>=2 || active.ContainsKey(row) || ready.ContainsKey(row))continue;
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
    async void ReadCache(Airing row){
        string url=row.Image;
        BitmapImage image=null;
        try{
            image=await Task.Run(()=>load(row,false,CancellationToken.None));
        }catch(Exception){/* A damaged image is a cache miss. */}
        finally{
            reading.Remove(row);
            if(!disposed){
                row.CacheChecked=row.Image==url;
                if(row.CacheChecked && row.Cover==null && image!=null)row.Cover=image;
                Queue();
            }
        }
    }
    async void Download(Airing row,CancellationTokenSource cancel){
        string url=row.Image;
        BitmapImage image=null;
        bool failed=false;
        try{
            image=await Task.Run(()=>load(row,true,cancel.Token),cancel.Token);
        }catch(Exception){failed=true;}
        finally{
            active.Remove(row);
            bool stopped=cancel.IsCancellationRequested || url!=row.Image;
            cancel.Dispose();
            if(!disposed && stopped && row.Cover==null)row.CacheChecked=false;
            if(!disposed && !stopped){
                if(image!=null){
                    ready[row]=new Result{Url=url,Image=image};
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
        var batch=new List<Airing>(ready.Count);
        var completed=ready.ToArray();ready.Clear();
        foreach(var pair in completed){
            // A detail lookup may have supplied a corrected URL between
            // decoding and the next dispatcher tick.
            if(pair.Key.Image!=pair.Value.Url){
                pair.Key.CacheChecked=false;Queue();continue;
            }
            if(pair.Key.Cover!=null && !pair.Key.ReplaceArt)continue;
            pair.Key.Cover=pair.Value.Image;
            pair.Key.ReplaceArt=false;
            batch.Add(pair.Key);
        }
        if(batch.Count>0)cacheChanged(batch.ToArray());
    }
    public void Dispose(){
        disposed=true;wake.Stop();publish.Stop();
        foreach(var request in active.Values)request.Cancel();
        ready.Clear();rows=new Airing[0];
    }
}
