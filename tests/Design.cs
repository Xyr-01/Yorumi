using System;
using System.IO;
using System.Linq;
partial class Tests {
    static partial void VisualTests();
    static partial void ProviderTests(){
        Assert(Source.Traditional("刀剑神域")=="刀劍神域","Traditional title marshaling excludes uninitialized buffer");
        var e=new Entry{Title="星河",Number="1"};
        var second=new Entry{Title="星河",Number="2"};
        var anime=new Subject{id=12,platform="TV",name="星河 第二季",eps=12};
        var another=new Subject{id=23,platform="TV",name="星河 第二季",eps=23};
        Assert(App.ExactSeason(second,new[]{anime})==anime && App.ExactSeason(e,new[]{anime})==null &&
            App.ExactSeason(second,new[]{anime,another})==null,"exact season count only, no ambiguous entries");
        var side=Video.Parse(FixturePath(@"番剧\星河\小劇場\星河 [03] [BD].mkv"));
        Assert(side.Ep==0 && side.Extra=="小剧场" && side.ChipName(14)=="小剧场 03" &&
            !new Torrent.Part{Name="星河/Mini Theater [04].mkv"}.Main,"mini episodes are separate from the series");
        Assert(Video.Missing(new[]{51,53},12,3).SequenceEqual(new[]{52}) && !Video.Missing(new[]{51,52},0,3).Any(),"absolute numbering in later seasons");
        var sample=Video.Parse(FixturePath(@"番剧\星河\[4K_HDR][DBD-Raws] Star S01E03 [UHDBDRip][2160P][HEVC-10bit][FLACx2].mkv"));
        Assert(sample.Version=="BD" && sample.Quality=="2160p HEVC 10bit HDR  ·  FLAC×2" && sample.Caption.Contains("DBD-Raws"),"UHD disc, audio, picture and group");
        Assert(new[]{"BDREMUX","Blu-Ray","BD-MV","BDRip","BD1080p","BRRip"}.All(x=>Video.Format(x)=="BD") &&
            Video.Format("[DBD-Raws][Ma10p_1080p][x265_flac]")=="未知" && Video.Format("WEBRip BD")=="来源冲突" &&
            Video.Format("DVD-Rip")=="DVD","no source from encoder, team or audio");
        var h=Hit.Anime(e,"[星组] 星河 S01 E01-E12 BDRip","https://acg.rip/t/1","ACG.RIP");
        var enriched=h.Enrich(e,x=>"<div class=\"panel-body post-content\">音轨：FLAC 日语<br>字幕：简中外挂 ASS</div><div class=\"panel-footer\">内嵌");
        Assert(!h.Passed && enriched.Eligible && enriched.Episode.Contains("01–12"),"read structured description, ignore footer");
        Assert(!Hit.Anime(e,"[星组] 星河 S01 WEB-DL","","","片源：BDRip\n音轨：日语 FLAC\n字幕：简中外挂").Passed &&
            !Hit.Anime(e,"[星组] 星河 S01 BD FLAC","","","音轨：日语 AAC\n字幕：简中外挂").Passed &&
            !Hit.Anime(e,"[星组] 星河 S01 BD FLAC","","","字幕：中文日语外挂").Passed,"contradictory sources, tracks and subtitle language");
        var missing=Hit.Anime(e,"[DBD-Raws] 星河 [x265] [CHS]","","");
        Assert(missing.Medium=="未知" && missing.Resolution=="未知" && missing.Audio=="未知" && missing.Subtitle=="未知" && missing.Episode=="季未知 · 集未知","unreported facts stay unknown");
        var stream=Hit.Anime(e,"[S] 星河 S01E02 WEB-DL 1080p H.264 AAC 简中内嵌","","");
        Assert(stream.Medium=="WEB-DL" && stream.Episode.Contains("02") && stream.Resolution=="1080p" && stream.Audio=="AAC" && stream.Subtitle=="硬字幕" && !stream.Passed,"WEB parameters remain comparable");
        var book=Video.Parse(FixturePath(@"轻小说\星河\[作者].星河.07.后篇.epub"));
        Assert(book.Series=="星河" && book.Volume=="7","dotted novel volume");
        if(Environment.GetCommandLineArgs().Contains("--pages")){
            var title=new Entry{Title="败犬女主太多了",Number="1"};
            var list=Source.Run(title,Source.All.Take(2),Source.Get);
            foreach(var site in new[]{"蜜柑计划","ACG.RIP"}){
                var a=list.Hits.First(x=>x.Source==site && x.Group=="DBD-Raws" && x.Title.Contains("01-12TV"));
                var b=a.Enrich(title,Source.Get);
                Console.WriteLine(b.Spec+" "+b.Reason+" "+b.Url);
                Assert(b.Evidence.Contains("FLAC 日语") && b.Passed && b.Eligible,"release description "+site);
            }
        }
        VisualTests();CalendarTests();WeeklyTests();BookTests();ClientCheck();Journey();Playback();
    }
}
