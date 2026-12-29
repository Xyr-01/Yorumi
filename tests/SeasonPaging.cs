using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Web.Script.Serialization;

partial class Tests {
    static string AirPage(int offset,int count,int total,bool limit=true){
        var page=new Dictionary<string,object>{
            {"offset",offset},{"total",total},
            {"data",Enumerable.Range(offset+1,count).Select(id=>new{
                id=id,type=2,name="秋季作品 "+id,platform="TV",date="2026-10-02"
            }).ToArray()}
        };
        if(limit)page.Add("limit",20);
        return new JavaScriptSerializer().Serialize(page);
    }
    static int AirOffset(string url){return Int32.Parse(url.Substring(url.IndexOf("offset=")+7));}
    static void SeasonPagingTests(){
        int active=0,peak=0;
        var starts=new List<int>();
        var previews=new List<AirQuarter>();
        using(var ahead=new ManualResetEventSlim()){
            var q=AirQuarter.Fetch(2026,4,(url,body)=>{
                int at=AirOffset(url);
                lock(starts){starts.Add(at);peak=Math.Max(peak,++active);}
                try{
                    if(at==20 && !ahead.Wait(2500))throw new Exception("expected overlapping requests");
                    if(at==40)ahead.Set();
                    return AirPage(at,Math.Min(20,59-at),59);
                }finally{lock(starts)active--;}
            },null,s=>previews.Add(s));
            Assert(starts.SequenceEqual(new[]{0,20,40}) && peak==2 && q.Shows.Select(x=>x.Id).SequenceEqual(Enumerable.Range(1,59)),
                "calendar overlaps only the next full page and publishes in offset order");
            Assert(previews.Select(x=>x.Shows.Count).SequenceEqual(new[]{20,40}) && previews.All(x=>!x.TagsRequested) && q.TagsRequested,
                "calendar preview is stable while later pages arrive");
        }
        using(var ahead=new ManualResetEventSlim())
        using(var release=new ManualResetEventSlim())
        using(var staleDone=new ManualResetEventSlim()){
            starts.Clear();peak=0;
            try{
                var q=AirQuarter.Fetch(2026,4,(url,body)=>{
                    int at=AirOffset(url);
                    lock(starts){starts.Add(at);peak=Math.Max(peak,++active);}
                    try{
                        if(at==0)return AirPage(0,20,80);
                        if(at==20){
                            if(!ahead.Wait(2500))throw new Exception("missing speculative request");
                            return AirPage(20,3,65);
                        }
                        if(at==40){ahead.Set();release.Wait(3000);throw new IOException("outdated speculative result");}
                        if(at==23){Thread.Sleep(240);return AirPage(23,20,65);}
                        if(at==43){Thread.Sleep(240);release.Set();return AirPage(43,20,65);}
                        return AirPage(at,2,65);
                    }finally{
                        lock(starts)active--;
                        if(at==40)staleDone.Set();
                    }
                });
                Assert(staleDone.Wait(2000) && peak==2 && starts.SequenceEqual(new[]{0,20,40,23,43,63}) &&
                    q.Shows.Select(r=>r.Id).SequenceEqual(Enumerable.Range(1,65)),
                    "a short page invalidates the speculative cursor, keeping two in flight even as totals change");
            }finally{release.Set();}
        }
        starts.Clear();
        var compact=AirQuarter.Fetch(2026,4,(url,body)=>{
            int at=AirOffset(url);starts.Add(at);
            return at==0?AirPage(0,1,2,false):at==1?AirPage(1,2,4,false):AirPage(3,1,4,false);
        });
        Assert(compact.Shows.Count==4 && starts.SequenceEqual(new[]{0,1,3}),"missing page limit follows actual counts and a growing total");
        foreach(var bad in new[]{AirPage(1,1,2),AirPage(0,0,2),AirPage(0,21,21),"{\"offset\":0,\"data\":[]}","{\"total\":0,\"data\":[]}"}){
            bool invalid=false;
            try{AirQuarter.Fetch(2026,4,(url,body)=>bad);}
            catch(InvalidDataException){invalid=true;}
            Assert(invalid,"incomplete or misaligned calendar response cannot become a cache");
        }
        int calls=0;bool cancel=false;
        try{
            AirQuarter.Fetch(2026,4,(url,body)=>{calls++;return AirPage(0,20,60);},()=>cancel,s=>cancel=true);
            throw new Exception("cancelled page returned");
        }catch(OperationCanceledException){Assert(calls==1,"cancellation at preview stops subsequent requests");}
        using(var running=new ManualResetEventSlim())
        using(var release=new ManualResetEventSlim())
        using(var done=new ManualResetEventSlim()){
            try{
                AirQuarter.Fetch(2026,4,(url,body)=>{
                    running.Set();
                    try{release.Wait(3000);throw new IOException("late failure");}
                    finally{done.Set();}
                },()=>running.IsSet);
                throw new Exception("in-flight cancellation failed");
            }catch(OperationCanceledException){
                Assert(!done.IsSet,"navigation cancels without waiting for a slow provider");
            }finally{release.Set();done.Wait(2000);}
        }
        calls=0;
        var recovered=AirQuarter.Fetch(2026,4,(url,body)=>{
            if(++calls==1)throw new WebException("incomplete response",WebExceptionStatus.ReceiveFailure);
            return AirPage(0,1,1);
        });
        Assert(calls==2 && recovered.Shows.Single().Id==1,"one transient receive failure recovers the same page");
        foreach(var code in new[]{WebExceptionStatus.Timeout,WebExceptionStatus.ReceiveFailure,WebExceptionStatus.ProtocolError,WebExceptionStatus.UnknownError}){
            calls=0;
            bool transient=code==WebExceptionStatus.Timeout || code==WebExceptionStatus.ReceiveFailure;
            try{
                AirQuarter.Fetch(2026,4,(url,body)=>{calls++;throw new WebException("mock",code);});
                throw new Exception("request failure swallowed");
            }catch(WebException){Assert(calls==(transient?2:1),"calendar retry bound for "+code);}
        }
    }
}
