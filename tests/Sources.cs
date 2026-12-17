using System;
using System.IO;
using System.Linq;
using System.Net;
partial class Tests {
    static partial void Stage3();
    static partial void More(){
        var a=new Entry{Title="星空",Number="2"};
        Func<string,Hit> hit=s=>Hit.Anime(a,"[星组] 星空 S02 [01-12] "+s,"","test");
        Assert(hit("BDRip 日语 FLAC 简中外挂 ASS").Passed && hit("BD 日语 FLAC 繁中外挂 SRT").Passed,"BD Japanese FLAC sidecars");
        Assert(!hit("WEB-DL 日语 FLAC 简中外挂 ASS").Passed && !hit("WEB BD 日语 FLAC 简中外挂 ASS").Passed && !hit("BD 日语 FLAC 简中内嵌").Passed,"no WEB / mixed / burned");
        Assert(!hit("BD 日语 FLAC 中文内封 MKV").Passed && !hit("BD FLAC 简中外挂").Passed,"strict soft subs / unverified language");
        a.Soft=true;Assert(hit("BD 日语 FLAC 中文内封 MKV").Passed,"soft opt-in");
        Assert(Hit.Anime(a,"星空 S01 BD","", "test")==null,"wrong season");
        Assert(Hit.Volume("ソードアート・オンライン７　マザーズ・ロザリオ","ソードアート・オンライン","7") && Hit.Volume("星空 (07)","星空","7") && new[]{"星空 17","星空 7.5","星空 70","星空外传7","星空 第7卷 试读","星空 6"}.All(x=>!Hit.Volume(x,"星空","7")),"exact volume, no sample or spinoff");
        var batch=Source.Run(a,Source.All.Take(2),u=>{if(u.Contains("mikanani"))throw new IOException("site down");return "<rss><channel><item><title>[星组] 星空 S02 BD 日语 FLAC 简中外挂 ASS</title><link>https://acg.rip/t/1</link></item></channel></rss>";});
        Assert(batch.Successful==1 && batch.Hits.Single().Passed && batch.Notes[0].Contains("site down"),"site error isolated");
        var pauses=new SourceCooldown();
        var now=new DateTime(2026,1,1,0,0,0,DateTimeKind.Utc);
        pauses.Pause("source.example","93",now);
        pauses.Pause("source.example","3",now);
        pauses.Check("independent.example",now);
        bool blocked=false;
        try{pauses.Check("SOURCE.EXAMPLE",now.AddSeconds(92));}catch(WebException ex){blocked=ex.Message.Contains("限流");}
        pauses.Check("source.example",now.AddSeconds(93));
        Assert(blocked && SourceCooldown.ResumeTime(null,now)==now.AddMinutes(5) &&
            SourceCooldown.ResumeTime(now.AddMinutes(7).ToString("r"),now)==now.AddMinutes(7),
            "429 honors Retry-After, isolates each host and expires without retry loops");
        Stage3();
        if(Environment.GetCommandLineArgs().Contains("--live")){
            var anime=new Entry{Title="刀剑神域",Number="1"};
            var book=new Entry{Title="ソードアート・オンライン",Number="7",Novel=true};
            foreach(var e in new[]{anime,book}){
                var b=Source.Run(e,Source.All,Source.Get);
                Console.WriteLine(String.Join(" | ",b.Notes)+" "+b.Report(e));
                foreach(var h in b.Hits.Take(3))Console.WriteLine(h.Title+" "+h.Reason+" "+h.Url);
                if(!e.Novel)Assert(b.Hits.Any(h=>h.Title.Contains("Alicization")) && b.Hits.All(h=>!h.Title.Contains("Alicization") || (!h.Passed && !h.Eligible)),"S3 title never qualifies as S1");
                if(e.Novel){
                    var japanese=b.Hits.Where(h=>h.Source=="Bangumi 书目" || Source.All.Any(s=>s.Japanese && s.Name==h.Source)).ToList();
                    Assert(japanese.Any(h=>h.Title.Contains("マザーズ")) && japanese.All(h=>!h.Eligible && h.Episode==book.Label),"live JP exact vol 7");
                    Assert(b.Hits.All(h=>!h.Title.Contains("プログレッシブ") && (!h.Eligible || h.Source=="哔哩轻小说" && h.Episode==book.Label)),"mixed catalog keeps reminders separate from Japanese metadata");
                }
                else Assert(b.Hits.Any(h=>h.Magnet!=null) && b.Hits.Select(h=>h.Source).Distinct().Count()>=2 && b.Hits.Any(h=>!h.Passed && h.Spec.StartsWith("BD")) && b.Hits.All(h=>!h.Passed || h.Spec.StartsWith("BD")),"live two feeds, BD filtering and magnet");
            }
        }
    }
}
