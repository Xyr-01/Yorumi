using System;
using System.IO;
using System.Linq;
using System.Windows.Controls;
using System.Windows;
using System.Text;
using System.Collections.Generic;

partial class Tests {
    static partial void ProviderTests();
    static partial void DownloadTests(){
        SwarmTests();
        var query=new Entry{Title="星河",Number="1"};
        var wrong=Hit.Anime(query,"[字幕组][星河 Beyond][BDRip][日语 FLAC 简中外挂]","","");
        var right=Hit.Anime(query,"[字幕组][星河/Galaxy][01-12TV全集][BDRip][日语 FLAC 简中外挂]","","");
        Assert(!wrong.Passed && !wrong.Eligible && right.Passed && right.Episode.Contains("01–12"),"unmarked story arc cannot trigger S1");
        var sample=Encoding.ASCII.GetBytes("d4:infod6:lengthi3e4:name5:a.mkv12:piece lengthi32e6:pieces20:12345678901234567890ee");
        var t=Torrent.Parse(sample);
        Assert(t.Files.Single().Name=="a.mkv" && t.Hash.Length==40,"metainfo parse");
        right.ApplyFiles(query,t);
        Assert(!right.Passed && right.Subtitle=="无","video-only file list invalidates an external-subtitle claim");
        var manifest=new Torrent();
        foreach(string name in new[]{"[01].mkv","[01].scjp.ass","[01].tcjp.ass","[01].eng.srt",@"PV\PV01.mkv","Fonts.rar"})
            manifest.Files.Add(new Torrent.Part{Name=name,Length=120});
        var facts=manifest.Details;
        Assert(facts.MainCount==1 && facts.SubtitleCount==3 && facts.TextCount==2 && facts.Caption=="简繁外挂 ASS" &&
            manifest.Files[1].Label.Contains("简日") && manifest.Files[2].Label.Contains("繁日"),"sidecar languages and formats / separate extras");
        Assert(new[]{"show.S01E01.ass","music.srt","[01].en.ass","[01].jp.srt","[01].tc.ass.txt"}.All(n=>new Torrent.Part{Name=n}.Language=="") &&
            new Torrent.Part{Name="show.S01E01.zh-Hans.srt"}.Language=="简中" && new Torrent.Part{Name="show.cht.ass"}.Language=="繁中","unknown subtitle languages remain unknown");
        var candidateFiles=Hit.Anime(query,"[星组] 星河 S01E01 BDRip 日语 FLAC","https://acg.rip/t/1","ACG.RIP");
        candidateFiles.ApplyFiles(query,manifest);
        Assert(candidateFiles.Passed && candidateFiles.Captions=="简繁外挂 ASS" && candidateFiles.EvidenceLabel.Contains("清单"),"public manifest enriches a matching BD release");
        candidateFiles.ApplyPage(query,Hit.Anime(query,candidateFiles.Title,candidateFiles.Url,candidateFiles.Source,"音轨：日语 FLAC"));
        Assert(candidateFiles.Passed && candidateFiles.Captions=="简繁外挂 ASS","late description preserves file evidence");
        var wrongSource=Hit.Anime(query,"[星组] 星河 S01E01 WEB-DL 日语 FLAC","","");
        wrongSource.ApplyFiles(query,manifest);
        Assert(!wrongSource.Passed && wrongSource.External,"external captions cannot promote WEB to BD");
        bool rejected=false;try{Torrent.Parse(Encoding.ASCII.GetBytes("d4:infod6:lengthi3e4:name5:../ab12:piece lengthi32e6:pieces20:12345678901234567890ee"));}catch(InvalidDataException){rejected=true;}
        Assert(rejected,"reject traversal in file list");
        var rows=QB.Parse("[{\"hash\":\"x\",\"name\":\"one\",\"state\":\"stalledDL\",\"progress\":0.4,\"dlspeed\":0}]");
        Assert(rows.Single().State.Contains("卡住"),"Web UI stalled state parser");
        if(Environment.GetCommandLineArgs().Contains("--real")){
            string root=Environment.GetEnvironmentVariable("YORUMI_TEST_LIBRARY");
            if(String.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
                throw new DirectoryNotFoundException("Set YORUMI_TEST_LIBRARY to a read-only test library for --real.");
            var start=DateTime.Now;
            int skip;var files=Video.Scan(root,out skip);
            var works=Work.Build(files);
            Console.WriteLine("Read-only scan: {0} titles, {1} videos, {2} extras, {3} skipped, {4}ms",works.Count,files.Count,files.Count(x=>x.Extra!=null),skip,(DateTime.Now-start).TotalMilliseconds);
            var work=works.First(x=>x.Title=="刀剑神域");
            var split=work.Sections.Where(x=>x.Season==3).Select(section=>work.Rows.Count(v=>v.Season==3 && v.Extra==null && v.Arc==section.Arc)).OrderBy(x=>x).ToArray();
            Console.WriteLine("Season 3 story arcs: "+String.Join(", ",split));
            Assert(split.SequenceEqual(new[]{23,24}),"actual S3 numbered arcs remain separate");
            foreach(var group in work.Rows.Where(v=>v.Extra==null).GroupBy(v=>v.Season))
                Console.WriteLine("SAO S"+group.Key+" "+String.Join(" ",group.Select(x=>x.Ep)));
            Assert(works.Count>=130 && !files.Any(v=>v.IsBook) && work.Rows.Count(v=>v.Season==1 && v.Extra==null && v.Ep>0)==25 && work.Rows.Count(v=>v.Season==2 && v.Extra==null && v.Ep>0)==24,"actual library / SAO S1 25 S2 24");
            var blue=works.First(x=>x.Title=="碧蓝之海");
            Assert(blue.Rows.Any(v=>v.Season==1 && v.Version=="BD")&&blue.Rows.Any(v=>v.Season==2 && v.Version=="WEB / TV"),"actual Grand Blue S1 BD and S2 WEB");
            var selected=blue.Rows.First(v=>v.Season==1 && v.Ep==1);
            var before=new FileInfo(selected.FileName);
            var len=before.Length;var time=before.LastWriteTimeUtc;
            Console.WriteLine(Tracks.Inspect(selected.FileName).Split('　')[0]);
            before.Refresh();Assert(len==before.Length && time==before.LastWriteTimeUtc,"MKV read-only");
        }
        if(Environment.GetCommandLineArgs().Contains("--live")){
            var releases=Source.Run(new Entry{Title="败犬女主太多了",Number="1"},Source.All.Take(2),Source.Get);
            foreach(var p in new[]{"蜜柑计划","ACG.RIP"}){
                var candidate=releases.Hits.First(h=>h.Source==p && h.Group=="DBD-Raws" && h.Title.Contains("01-12TV") && h.Torrent!=null);
                var meta=Torrent.Fetch(candidate);
                Console.WriteLine(p+" "+meta.Report+" "+meta.Hash);
                var saved=meta.Save("build/metadata/"+p);
                Assert(meta.Files.Any(v=>v.Kind=="视频") && meta.Files.Any(v=>v.Kind=="字幕") && File.Exists(saved),"real preview "+p);
            }
            var tw=Source.Run(new Entry{Title="刀剑神域",Number="7",Novel=true},Source.All.Where(x=>x.Name=="金石堂"),Source.Get);
            Console.WriteLine(String.Join(" ",tw.Notes));
            Assert(tw.Hits.Any(h=>h.Title.Contains("刀劍神域")) && tw.Hits.All(h=>!h.Eligible && !h.Title.Contains("Progressive")),"live traditional Chinese volume");
        }
        ProviderTests();
    }
}
