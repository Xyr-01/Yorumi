using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Controls;

partial class App {
    internal bool CachedTagsReady {get{return loadedLabels && !loadingLabels && !fetchingTags;}}
    internal void SelectTestTag(string group,string value,bool watch){
        (watch?watchFacets:libraryFacets).Choose(group,value,true);
        if(watch)Refresh();else FilterWorks();
    }
}
partial class Tests {
    static void TagCacheRegression(){
        var subject=new Subject{id=101,type=2,name_cn="初夏",name="青い空",date="2024-04-01",platform="TV",
            infobox=new[]{new Subject.Info{key="别名",value="Early Summer"}},meta_tags=new[]{"漫改","校園"}};
        var sequel=new Subject{id=102,type=2,name_cn="初夏！！",platform="TV",date="2026-10-03",
            infobox=new[]{new Subject.Info{key="别名",value="初夏 第二季"}},meta_tags=new[]{"轻改","音乐"}};
        var entries=new List<SubjectTags>{SubjectTags.From(subject),SubjectTags.From(sequel)};
        var app=Isolated();
        app.db.OfflineCovers=app.db.OfflineHints=true;
        var dir=app.SeasonDir;
        SubjectTags.Save(dir,entries);
        var cache=SubjectTags.Read(dir);
        Assert(cache.Count==2 && cache[1].Number=="2" && cache[0].ToEntry().Names.Contains("Early Summer"),
            "public label cache retains aliases and identifies a season from explicit alternative titles");
        var root=app.db.DownloadPath;
        app.Import(root,new[]{"初夏 S01E01.mp4","初夏 S02E02.mp4","夜星 S01E01.mp4"}
            .Select(n=>Video.Parse(Path.Combine(root,n))).ToList(),0);
        app.UI<TabControl>("Tabs").SelectedIndex=App.LibraryPage;
        var filter=app.UI<TextBox>("Filter");
        filter.Text="校园";
        WaitFor(()=>app.CachedTagsReady,4);
        Assert(app.UI<ListBox>("Works").Items.Count==1 && app.UI<TextBlock>("WorkTitle").Text=="初夏",
            "library search finds cached themes even before opening the filter popover");
        filter.Clear();
        app.SelectTestTag("题材","音乐",false);
        Assert(app.UI<ListBox>("Works").Items.Count==1 && app.UI<ComboBox>("SeasonList").SelectedIndex==1,
            "genre filter selects the matching local season");
        app.db.Items.Add(new Entry{Title="Early Summer",Number="1"});
        app.db.Items.Add(new Entry{Title="夜星",Number="1"});
        app.SelectTestTag("来源","漫画改",true);
        Assert(app.UI<DataGrid>("List").Items.Count==1,"watch filter reuses tags by an exact public alias");
        int requests=0;
        app.scoreRequest=e=>{
            requests++;
            return Airing.From(new Subject{type=2,id=220,name_cn="夜星",platform="TV",date="2025-03-01",meta_tags=new[]{"原创","推理"}});
        };
        Press(app,"FetchTags");
        Assert(requests==0,"offline mode performs no tag lookups");
        app.db.OfflineCovers=app.db.OfflineHints=false;
        Press(app,"FetchTags");
        WaitFor(()=>app.CachedTagsReady,4);
        Assert(requests==1 && SubjectTags.Read(dir).Any(x=>x.Id==220 && x.Labels.Themes=="推理"),
            "explicit label refresh requests only missing titles and writes reusable filter data");
        var set=new FacetSelection();set.Choose("题材","音乐",true);
        var options=entries.Select(t=>t.ToEntry()).ToList();
        options[1].Number="1";
        var index=new FacetIndex(set,options);
        Assert(!index.Matches(new Entry{Title="初夏",Number="1"}) && index.Matches(new Entry{Title="初夏！！",Number="1"}),
            "punctuation-only sequels do not mix their tags");
        var film=SubjectTags.From(new Subject{id=130,type=2,name_cn="群山",platform="剧场版",meta_tags=new[]{"原创","音乐"}});
        var library=new[]{new Video{Series="群山",Season=1,Ep=1,FileName="movie.mp4"}};
        var work=Work.Build(library).Single();
        var films=new FacetIndex(set,new[]{film.ToEntry()});
        Assert(films.Matches(work,work.Sections.First()),"an exact film match can label a single-file library item");
        work.Rows.Add(new Video{Series="群山",Season=1,Ep=2,FileName="second.mp4"});
        Assert(!films.Matches(work,work.Sections.First()),"film tags do not bleed into a multi-episode season");
        var feature=SubjectTags.From(new Subject{id=131,type=2,name="星の5日",name_cn="星空五日",platform="剧场版",meta_tags=new[]{"原创","音乐"}});
        var single=Work.Build(new[]{new Video{Series="星空五日",Ep=5,FileName="film.mp4"}}).Single();
        var features=new FacetIndex(set,new[]{feature.ToEntry()});
        Assert(features.Matches(single,single.Sections.First()),"exact movie alias resolves a number from the release title");
        single.Rows[0].Ep=7;
        Assert(!features.Matches(single,single.Sections.First()),"unrelated episode numbers do not acquire movie tags");
        var collection=Work.Build(new[]{new Video{Series="群山",Extra="剧场版：初见",FileName="a.mp4"},
            new Video{Series="群山",Extra="剧场版：重逢",FileName="b.mp4"}}).Single();
        var sequelFilm=SubjectTags.From(new Subject{id=132,type=2,name="群山",name_cn="群山 重逢",platform="剧场版",meta_tags=new[]{"原创","音乐","推理"}});
        var multi=new FacetIndex(set,new[]{film.ToEntry(),sequelFilm.ToEntry()});
        var shared=multi.Find(collection,collection.Sections.Single());
        Assert(shared.SubjectId==0 && shared.Labels.Themes=="音乐" && shared.Labels.Origin=="原创" && shared.AirDate==null,
            "a multi-film collection shares only confirmed common labels");
    }
}
