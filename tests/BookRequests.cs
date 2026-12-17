using System;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using System.Windows.Controls;

partial class App {
    internal Task<Batch> SimulateCheck(Hit hit,Func<EpubFile,bool> probe){
        return CheckBookFiles(new[]{hit},bookRequest,probe);
    }
}

partial class Tests {
    static void BookRequestTests(){
        var cache=new BookRequestCache<string>(2,s=>s=="valid");
        var clock=new DateTime(2026,12,1,0,0,0,DateTimeKind.Utc);
        int reads=0;
        Func<string> load=()=>{reads++;return "valid";};
        cache.Read("one",load,clock);
        cache.Read("one",load,clock.AddMinutes(1));
        Assert(reads==1,"quick changes of volume reuse a valid series catalogue");
        cache.Read("one",load,clock.AddMinutes(2));
        cache.Read("two",load,clock.AddMinutes(3));
        cache.Read("three",load,clock.AddMinutes(4));
        cache.Read("one",load,clock.AddMinutes(4));
        Assert(reads==5,"catalogue cache expires and retains only a bounded set");
        cache.Read("retry",()=>"blocked",clock.AddMinutes(5));
        bool failed=false;
        try{cache.Read("retry",()=>{throw new TimeoutException();},clock.AddMinutes(5));}catch(TimeoutException){failed=true;}
        Assert(failed && cache.Read("retry",load,clock.AddMinutes(5))=="valid" && reads==6,
            "timeouts and challenge pages never become cached evidence");
        var app=Isolated();
        var bundle=new Hit{BookFile=new EpubFile{Url="https://example.invalid/bundle.epub"}};
        var volume=new Hit{BookFile=new EpubFile{Volume="7",Url="https://example.invalid/seven.epub"}};
        int checks=0;
        using(var release=new ManualResetEventSlim()){
            var slow=app.SimulateCheck(bundle,file=>{Interlocked.Increment(ref checks);return release.Wait(8000);});
            var same=app.SimulateCheck(bundle,file=>{Interlocked.Increment(ref checks);return release.Wait(8000);});
            bool early;
            try{
                var ready=app.SimulateCheck(volume,file=>true);
                early=ready.Wait(5000) && ready.Result.Hits.Single()==volume && !slow.IsCompleted;
            }finally{release.Set();}
            Assert(early && slow.Result.Hits.Single()==bundle && same.Result.Hits.Single()==bundle && checks==1,
                "two checks share a slow collection request and the direct volume completes independently");
        }
        var bad=new Hit{BookFile=new EpubFile{Volume="8",Url="https://example.invalid/eight.epub"}};
        Assert(app.SimulateCheck(bad,file=>false).Result.Hits.Count==0 && app.SimulateCheck(bad,file=>true).Result.Hits.Single()==bad,
            "a failed EPUB check is hidden and a successful retry can appear immediately");
    }
}
