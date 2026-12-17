using System;
using System.IO;
using System.Linq;

partial class Tests {
    static partial void Extra();
    static partial void Stage3(){
        var e=new Entry{Title="星空",Novel=true,Number="7",Catalog="https://www.linovelib.com/novel/3095.html"};
        var text="<h1>星空</h1>volume-list<div class=\"volume clearfix\"><h2><a href=\"/novel/3095/vol_1.html\">星空 第七卷</a></h2>"+
            String.Join("",new[]{"序章","第一章","终章","后记"}.Select((x,i)=>"<li><a href=\"/novel/3095/"+(i+11)+".html\">"+x+"</a></li>"))+"</ul>";
        Assert(!Bili.Lookup(e,x=>text.Replace("后记","试读")).Single().Eligible && !Bili.Lookup(e,x=>text.Replace("/novel/3095/11.html","javascript:cid(0)")).Single().Eligible,"trial and blocked catalog");
        Assert(Bili.Lookup(e,x=>text.Replace("第七卷","第十七卷")).Count==0,"skip wrong Chinese volume");
        var batch=new Batch{Successful=1,Hits=Bili.Lookup(e,x=>text)};
        Assert(!Bili.Lookup(e,x=>text.Replace("12.html","11.html")).Single().Eligible &&
            !Bili.Lookup(e,x=>text.Replace("/3095/13.html","/999/13.html")).Single().Eligible &&
            Bili.Lookup(e,x=>text.Replace("/3095/vol_","/999/vol_")).Count==0,"duplicate chapters and cross-book links rejected");
        var previous=new Entry{Title=e.Title,Novel=true,Number="7",Told=true};
        Assert(App.Record(previous,batch) && !App.Record(previous,batch),"stronger catalog evidence supersedes a legacy notice once");
        Assert(App.Record(e,batch),"first notification");
        var db=new Library{Auto=true};db.Put(e);
        var path=Path.GetFullPath("build/notify.xml");db.Save(path);
        var loaded=Library.Read(path);
        Assert(loaded.Auto && !App.Record(loaded.Items.Single(),batch),"no repeat across restart");
        var a=new Entry{Title="星空",Number="1"};
        batch.Hits.Clear();batch.Hits.Add(Hit.Anime(a,"[星组] 星空 S01 BD 日语 FLAC 简中外挂 ASS","https://acg.rip/t/1","ACG.RIP"));
        Assert(App.Record(a,batch) && !App.Record(a,batch),"BD once");
        if(Environment.GetCommandLineArgs().Contains("--live")){
            e.Title="败北女角太多了！";
            var hits=Bili.Lookup(e,Source.Get);
            Console.WriteLine(hits.Single().Title+" "+hits.Single().Url);
            Assert(hits.Single().Eligible && hits[0].Url.EndsWith("vol_241192.html"),"public CN catalog exact 7");
        }
        Extra();
    }
}
