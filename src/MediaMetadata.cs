using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Threading;

public partial class Video {
    internal Video CopyForProbe(){return (Video)MemberwiseClone();}
}

internal static class LibraryMovies {
    static bool Feature(Entry title){
        return title!=null && title.Labels!=null && title.Labels.Format=="剧场版";
    }
    static string Key(string title){
        return Entry.Norm(Regex.Replace(title??"",@"(?i)[剧劇][场場]版|映画版?|(?<![a-z])(?:the[ ._-]+movie|movie|gekijou?ban)(?![a-z])",""));
    }
    internal static string Lookup(Video row){
        string title=row.MovieName;
        if(String.IsNullOrEmpty(title) || Key(title)==Key(row.Series))return row.Series;
        return Key(title).StartsWith(Key(row.Series),StringComparison.Ordinal)?title:row.Series+" "+title;
    }
    // A matching public movie must be unique, and must not turn an entire TV season into one film.
    internal static bool Sync(Library db,IEnumerable<Entry> cache){
        var all=db.Items.Concat(db.Marks.Select(m=>m.Series)).Concat(cache)
            .Where(e=>e!=null && !e.Novel && !String.IsNullOrWhiteSpace(e.Title) && e.Labels!=null)
            .OrderByDescending(e=>e.TagUpdatedUtc).ToList();
        if(!all.Any(Feature))return false;
        var ids=all.Where(e=>e.SubjectId>0).GroupBy(e=>e.SubjectId).ToDictionary(g=>g.Key,g=>g.First());
        var byName=all.SelectMany(e=>e.Names.Select(n=>new {Key=Key(n),Item=e})).Where(x=>x.Key!="").ToLookup(x=>x.Key,x=>x.Item);
        var fixedPaths=new HashSet<string>(db.Edits.Where(e=>e.Detached || e.Episode>0 || e.Film!=null || !String.IsNullOrEmpty(e.Name))
            .Select(e=>e.FileName),Intake.Paths);
        bool changed=false;
        foreach(var group in db.Inventory.Where(v=>!v.IsBook && (v.IsFilm || String.IsNullOrEmpty(v.Extra))).GroupBy(v=>v.Key)){
            int numbered=group.Count(v=>!v.IsFilm && v.Ep>0);
            foreach(var row in group){
                if(fixedPaths.Contains(row.FileName) || !row.IsFilm && row.Ep>0 && numbered>1)continue;
                Entry match=null;
                if(row.CatalogId>0){
                    if(!ids.TryGetValue(row.CatalogId,out match) || !Feature(match))continue;
                }else{
                    var keys=new List<string>();
                    if(row.IsFilm)keys.Add(Key(Lookup(row)));
                    if(!String.IsNullOrWhiteSpace(row.Arc) && row.Arc.Length<=80)keys.Add(Key(row.Arc));
                    if(!row.IsFilm && numbered<=1)keys.Add(Key(row.Series));
                    foreach(var key in keys.Distinct()){
                        var candidates=byName[key].GroupBy(e=>e.SubjectId).Select(g=>g.First()).ToList();
                        if(!row.IsFilm && candidates.Any(e=>e.Labels.Format=="TV" || e.Labels.Format=="WEB"))continue;
                        var films=candidates.Where(Feature).Take(2).ToList();
                        if(films.Count==1){match=films[0];break;}
                    }
                    if(match==null)continue;
                    if(!row.IsFilm && row.Ep>0 && (Regex.IsMatch(row.Leaf,@"(?i)S\d+E\d+|第\d+[话話集]") ||
                        row.Ep>1 && !match.Names.Any(t=>Regex.IsMatch(t,@"(?<!\d)"+row.Ep+@"(?!\d)"))))continue;
                }
                if(row.CatalogId==match.SubjectId && row.MovieName==match.DisplayTitle)continue;
                if(match.SubjectId>0)row.CatalogId=match.SubjectId;
                LibraryTitles.SetFilm(row,match.DisplayTitle);
                changed=true;
            }
        }
        return changed;
    }
}

partial class App {
    readonly HashSet<string> inspectedMovies=new HashSet<string>(Intake.Paths);
    bool probingMovies;
    void SetupMetadata(){
        if(!IsInstalledApp())return;
        var tick=new DispatcherTimer{Interval=TimeSpan.FromMinutes(15)};
        tick.Tick+=delegate{RefreshTags(true);};
        win.Loaded+=async delegate{
            await Task.Delay(1100);
            if(closing)return;
            LoadFacetCache();
            ProbeMovies();
            await Task.Delay(6000);
            if(!closing){tick.Start();RefreshTags(true);}
        };
        win.Closed+=delegate{tick.Stop();};
    }
    bool SyncMovies(){
        if(LibraryMovies.Sync(db,subjectLabels.Values.Concat(cachedLabels))){
            SaveLibraryMetadata();
            return true;
        }
        return false;
    }
    void SaveLibraryMetadata(){
        foreach(var e in db.Items.Where(e=>!e.Novel))e.Owned=Video.Summary(files,e);
        Save();RefreshLibraryRows(Current==null?null:Current.Title,SelectedVideo);
    }
    async void ProbeMovies(){
        if(probingMovies || closing || !IsInstalledApp())return;
        probingMovies=true;
        try{
            var todo=files.Where(v=>LibraryTitles.ProbeCandidate(v) && inspectedMovies.Add(v.FileName)).ToList();
            if(todo.Count==0)return;
            var copies=todo.Select(v=>v.CopyForProbe()).ToArray();
            await Task.Run(()=>{
                foreach(var row in copies){
                    if(closing)return;
                    LibraryTitles.CheckFilmHeader(row);
                }
            });
            if(closing)return;
            var edits=new HashSet<string>(db.Edits.Select(e=>e.FileName),Intake.Paths);
            bool changed=false;
            for(int i=0;i<copies.Length;i++){
                var row=todo[i];var found=copies[i];
                if(found.DurationSeconds<=0 || !files.Contains(row))continue;
                row.DurationSeconds=found.DurationSeconds;changed=true;
                if(found.IsFilm && !row.IsFilm && !edits.Contains(row.FileName) && row.Extra==null && row.Ep==0)
                    LibraryTitles.SetFilm(row,found.MovieName);
            }
            if(changed && !SyncMovies())SaveLibraryMetadata();
        }catch(Exception ex){if(!closing)Status("片长信息未能保存。"+ex.Message);}
        finally{probingMovies=false;}
    }
}