using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Controls;

partial class App {
    internal Torrent FromCache(Hit h,Torrent torrent){
        previews[h.CacheKey]=torrent;
        return FetchFiles(h).GetAwaiter().GetResult();
    }
}
partial class Tests {
    static void SwarmTests(){
        RouteTests();
        var query=new Entry{Title="Star",Number="1"};
        string one=Hit.Link(new string('A',40)),two=Hit.Link(new string('B',40));
        string md="- Star One [a](https://webtorrent.io/torrents/one.torrent) "+one+"\n- Star Two [b](https://webtorrent.io/torrents/two.torrent) "+two;
        var films=Source.Run(query,Source.All.Where(s=>s.Name.StartsWith("WebTorrent")),url=>md).Hits;
        Assert(films.Count==2 && films[0].Url==films[1].Url && films[0].HashKey!=films[1].HashKey &&
            films[0].CacheKey!=films[1].CacheKey,"shared catalogs preserve independent torrents");
        bool rejected=false;
        try{Isolated().FromCache(films[1],new Torrent{Hash=new string('a',40)});}catch(InvalidDataException){rejected=true;}
        Assert(rejected && films[1].Magnet==two,"cached torrent mismatch does not replace a release magnet");
        var unknown=new Hit{Torrent="https://example.invalid/a.torrent",Url=films[0].Url};
        var other=new Hit{Torrent="https://example.invalid/A.torrent",Url=films[0].Url};
        Assert(unknown.HashKey!=other.HashKey && Hit.Link(new string('A',32))==Hit.Link(new string('0',40)),"torrent URLs preserve case and base32 normalizes to BTIH");
        string rss="<rss xmlns:nyaa='https://nyaa.si'><channel><item><title>[Sub] Star S01E02 WEB 1080p</title><guid>https://nyaa.si/view/123</guid>"+
            "<nyaa:seeders>26</nyaa:seeders><nyaa:leechers>4</nyaa:leechers><nyaa:infoHash>"+new string('a',40)+"</nyaa:infoHash></item></channel></rss>";
        var mirror=Source.All.Single(s=>s.Name=="Nyaa").Read(query,rss).Single();
        Hit.MergeHealth(films.Concat(new[]{mirror}));
        var dead=new Hit{Magnet=Hit.Link(new string('c',40)),Seeders=0};
        Assert(films[0].Seeders==26 && films[0].SeedInfo.Contains("Nyaa") && films[1].SeedText=="未知" &&
            Hit.ActiveFirst(new[]{dead,films[1],mirror}).SequenceEqual(new[]{mirror,films[1],dead}),"active, unknown, zero seeds and cross-source health");
        Func<string,Torrent.Part> part=n=>new Torrent.Part{Name=n,Length=1};
        var files=Enumerable.Range(1,12).Select(n=>part("星河 ["+n.ToString("00")+"].mkv")).ToList();
        files.Add(part("星河 [01].sc.ass"));files.Add(part("星河 [01].tc.ass"));
        var facts=new Torrent.Facts(files);
        var entry=new Entry{Title="星河",Number="1"};
        var hit=Hit.Anime(entry,"[星组] 星河 S01 BD 日语 FLAC 简中外挂 ASS","","","",facts);
        Assert(!hit.Passed && !hit.Eligible && facts.Covered==1 && hit.Reason.Contains("1/12"),"multiple subtitle files for episode one do not cover an entire season");
        var alert=new Batch();
        var candidate=Hit.Anime(entry,hit.Title,"https://example.invalid","测试");
        candidate.Torrent="https://example.invalid/a.torrent";candidate.Magnet=one;
        var twin=Hit.Anime(entry,hit.Title,"https://example.invalid/b","相同版本");twin.Magnet=one;
        alert.Hits.Add(candidate);alert.Hits.Add(twin);
        Assert(candidate.Eligible && twin.Eligible,"precondition: external subtitle claim appears eligible");
        App.CheckReminderFiles(entry,alert,h=>new Torrent{Files=files,Hash=new string('a',40)});
        Assert(!App.Record(entry,alert) && !twin.Eligible && !candidate.Eligible,"partial coverage in manifest blocks duplicate mirrors from notifying");
        var wrong=new Torrent{Files=new List<Torrent.Part>{part("星河 S03E08.mkv")}};
        rejected=false;try{Weekly.Verify(wrong,7,"3");}catch(InvalidDataException){rejected=true;}
        Weekly.Verify(wrong,8,"3");
        Assert(rejected,"automatic handoff rejects a mislabeled episode in the file list");
        files.AddRange(Enumerable.Range(2,11).Select(n=>part("Subs\\星河 [0"+n+"].chs.srt")));
        var full=new Torrent.Facts(files);
        Assert(full.Complete && full.Covered==12 && Hit.Anime(entry,hit.Title,"","","",full).Passed,"per-episode coverage accepts alternate subtitle locations");
        var unclear=new Torrent.Facts(new List<Torrent.Part>{part("one.mkv"),part("two.mkv"),part("subs.zh.ass")});
        Assert(!unclear.Complete && unclear.Unclear==2,"unmapped Chinese sidecars never imply complete coverage");
    }
}
