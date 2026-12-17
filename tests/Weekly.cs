using System;
using System.Linq;
using System.IO;
using System.Windows.Controls;
using System.Windows;
using System.Windows.Threading;
using System.Collections.Generic;

partial class App {
    internal void ShowReleases(Entry e,List<Hit> rows){
        Fill(e);Tab=SearchPage;query=e;results=new Batch{Successful=1};results.Hits.AddRange(rows);LayoutColumns(false);Display();
    }
}
partial class Tests {
    static Hit WebSample(Entry e,string episode,string group="星组",string spec="WEB-DL 1080P 简繁内封",string site="ACG.RIP"){
        var row=Hit.Anime(e,"["+group+"] 星河 第三季 / Star ["+episode+"]["+spec+"]","https://acg.rip/t/"+episode,site);
        if(row!=null){row.Magnet="magnet:?xt=urn:btih:"+new string('c',40);row.Date=DateTime.UtcNow.AddMinutes(-12);}
        return row;
    }
    static void WeeklyTests(){
        HandoffTests();
        var e=new Entry{Title="星河 | Star",Number="3",Total=12};
        var selected=WebSample(e,"01");
        var baseline=DateTime.UtcNow.AddMinutes(-90);
        var rule=Weekly.Create(e,selected,new[]{selected,WebSample(e,"02")},baseline);
        Assert(rule.Start==2 && rule.Group=="星组","subscription starts after latest episode in same version");
        var rows=new[]{"01","02","03","03v2","03","04 END","05.5","04-06","07+08","PV01","NCED","1080P"}
            .Select(n=>WebSample(e,n)).Where(t=>t!=null).ToList();
        rows.AddRange(new[]{
            WebSample(e,"05","别组"),WebSample(e,"06","星组","WebRip 1080P 简繁内封"),
            WebSample(e,"07","星组","WEB-DL 720P 简繁内封"),WebSample(e,"08","星组","WEB-DL 1080P 简繁内封","蜜柑计划"),
            WebSample(e,"09","星组","BDRip 日语 FLAC 简中外挂"),WebSample(e,"10","星组","WEB-DL 简中内嵌"),
            WebSample(e,"11","星组","WEB-DL 无字幕"),WebSample(e,"12","星组","WEB-DL")
        });
        var historic=WebSample(e,"15");historic.Date=baseline.AddDays(-1);rows.Add(historic);
        var ordered=rule.Updates(e,rows,DateTime.UtcNow);
        Assert(ordered.Select(v=>v.No).SequenceEqual(new[]{3,4}),"no other group, site, quality, old release, special, batch or duplicate revision");
        Assert(Weekly.Read(e,WebSample(e,"10","星组","WEB-DL 简中内嵌"))==null && Weekly.Read(e,WebSample(e,"12","星组","WEB-DL"))==null,"hard-sub or unknown translation cannot subscribe");
        var indexed=new[]{Video.Parse(FixturePath(@"番剧\星河\星河 S03E03 [WEB].mkv"))};
        Assert(Weekly.Local(e,3,indexed) && !Weekly.Local(e,4,indexed),"skip local episode of same season");
        e.Weekly=rule;
        var mirror=WebSample(e,"03",site:"镜像");mirror.Rank=999;
        var pinned=WebSample(e,"03");
        var deduped=Source.Run(e,new[]{new Source{Name="镜像",Lookup=(entry,get)=>new List<Hit>{mirror}},
            new Source{Name=pinned.Source,Lookup=(entry,get)=>new List<Hit>{pinned}}},url=>"");
        Assert(deduped.Hits.Single()==pinned && rule.Updates(e,deduped.Hits,DateTime.UtcNow).Single().No==3,
            "cross-site de-duplication retains a pinned team's matching release exactly once");
        var path=Path.Combine(Directory.CreateDirectory("build/week-"+Guid.NewGuid().ToString("N")).FullName,"library.xml");
        var db=new Library();db.Put(e);rule.Done.Add(3);db.Save(path);
        var again=Library.Read(path).Put(new Entry{Title="星河",Number="3"});
        Assert(again.Weekly.Updates(again,rows,DateTime.UtcNow).Single().No==4 && again.Total==12,"weekly ledger survives restart and BD subscription edit");
        again.Weekly.Paused=true;
        Assert(again.Weekly.Updates(again,rows,DateTime.UtcNow).Count==0,"weekly pause");
        var match=new Batch{Successful=1};match.Hits.Add(WebSample(e,"09","星组","BDRip 日语 FLAC 简中外挂"));
        Assert(App.Record(again,match) && !App.Record(again,match) && again.Weekly.Paused,"BD reminder independent from weekly state");
        if(!Environment.GetCommandLineArgs().Contains("--weekly"))return;
        System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var live=new Entry{Title="药屋少女的呢喃",Number="3"};
        var releases=Source.Run(live,Source.All.Take(1),Source.Get);
        Console.WriteLine(String.Join(" ",releases.Notes));
        var selection=releases.Hits.Where(h=>Weekly.Read(live,h)!=null).ToList();
        var chain=selection.GroupBy(h=>Weekly.Read(live,h).Key).OrderByDescending(g=>g.Count()).First().OrderBy(x=>x.Date).ToList();
        var previous=chain[chain.Count-2];var last=chain.Last();
        var historical=Weekly.Create(live,previous,new[]{previous},previous.Date);
        var found=historical.Updates(live,selection,DateTime.UtcNow);
        Console.WriteLine(historical.Group+" / "+historical.Start+" => "+String.Join(", ",found.Select(ep=>ep.No)));
        Assert(found.Count==1 && found[0].Hit==last,"real dated weekly sequence exact group, no delivery");
        var app=Isolated();
        app.ShowReleases(live,selection);
        var pane=(FrameworkElement)app.win.Content;
        app.UI<ComboBox>("Quality").SelectedIndex=4;
        app.UI<DataGrid>("Results").SelectedItem=last;
        Draw(pane,1490,910,"web");
        Assert(app.UI<Button>("Follow").Visibility==Visibility.Visible,"subscribe button for a real eligible release");
        app.SaveWeekly(live,Weekly.Create(live,last,selection,DateTime.UtcNow),false);
        Assert(app.db.Items.Count==1 && !app.db.Auto && app.db.History.Count==0,"choose a live group without downloading old episodes");
        Press(app,"PauseFollow");Assert(app.db.Items[0].Weekly.Paused,"pause subscribed group");
        Press(app,"PauseFollow");Assert(!app.db.Items[0].Weekly.Paused,"resume subscribed group");
        Draw(pane,1210,750,"watch");
    }
}
