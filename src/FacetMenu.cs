using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Xml.Serialization;

// Public title metadata is separate from the library and the quarterly lists.
// Save only aliases, the subject ID, the season, the date and filter values.
public partial class Entry {
    internal long TagUpdatedUtc;
}
public sealed class SubjectTags {
    public long UpdatedUtc;
    public int Id;
    public string Title,Number,Date;
    public ShowLabels Labels;
    public Entry ToEntry(){return new Entry{Title=Title,Number=Number,SubjectId=Id,AirDate=Date,Labels=Labels,TagUpdatedUtc=UpdatedUtc};}
    public static SubjectTags From(Subject item){
        if(item==null || item.nsfw || item.type!=2 || item.id<=0)return null;
        var e=Airing.From(item).ToEntry();
        var aliases=item.Titles().Where(n=>!String.IsNullOrWhiteSpace(n) && n.Length<=100 && n.IndexOfAny(new[]{'|','｜'})<0).ToArray();
        var seasons=aliases.Select(Video.GetSeason).Where(n=>n>0).Distinct().ToArray();
        if(seasons.Length==1 && seasons[0]<=999)e.Number=seasons[0].ToString();
        e.Title=String.Join(" | ",e.Names.Concat(aliases).Distinct());
        e.TagUpdatedUtc=DateTime.UtcNow.Ticks;
        return From(e);
    }
    internal static SubjectTags From(Entry e){
        if(e==null || e.SubjectId<=0 || String.IsNullOrWhiteSpace(e.Title) || e.Labels==null || e.Labels.Summary=="" && e.Labels.Format!="剧场版")return null;
        return new SubjectTags{Id=e.SubjectId,Title=e.Title,Number=e.Number,Date=e.AirDate,Labels=e.Labels,UpdatedUtc=e.TagUpdatedUtc};
    }
    public static List<SubjectTags> Read(string dir){
        var file=new FileInfo(Path.Combine(dir,"SubjectTags.xml"));
        if(file.Exists && file.Length<8000000)try{
            using(var stream=file.OpenRead())
                return ((List<SubjectTags>)new XmlSerializer(typeof(List<SubjectTags>)).Deserialize(stream))
                    .Where(t=>t!=null && t.Id>0 && t.Labels!=null && !String.IsNullOrWhiteSpace(t.Title) &&
                        Regex.IsMatch(t.Number??"",@"^[1-9]\d{0,2}$")).ToList();
        }catch(InvalidOperationException){}catch(IOException){}catch(UnauthorizedAccessException){}
        return new List<SubjectTags>();
    }
    public static void Save(string dir,List<SubjectTags> tags){
        CacheFile.Write(Path.Combine(dir,"SubjectTags.xml"),s=>new XmlSerializer(typeof(List<SubjectTags>)).Serialize(s,tags));
    }
}

partial class App {
    readonly FacetSelection libraryFacets=new FacetSelection(),watchFacets=new FacetSelection();
    readonly Dictionary<Work,HashSet<int>> matchingSeasons=new Dictionary<Work,HashSet<int>>();
    readonly List<Entry> cachedLabels=new List<Entry>();
    readonly Dictionary<int,Entry> subjectLabels=new Dictionary<int,Entry>();
    bool facetsForWatch,loadingLabels,loadedLabels;
    FacetSelection OpenFacets{get{return facetsForWatch?watchFacets:libraryFacets;}}
    Popup FacetMenu{get{return UI<Popup>("FacetMenu");}}
    FacetIndex CatalogFor(FacetSelection set){
        bool watch=set==watchFacets;
        var items=(watch?db.Items:db.Items.Concat(db.Marks.Select(m=>m.Series))).Where(e=>!e.Novel).ToList();
        var ids=new HashSet<int>(items.Select(e=>e.SubjectId).Where(x=>x>0));
        var names=new HashSet<string>(items.SelectMany(e=>e.LocalKeys));
        if(!watch && works!=null)foreach(var work in works.Where(w=>!w.Novel && w.Rows.Count>0)){
            names.Add(work.Rows[0].Key);
            ids.UnionWith(work.Rows.Where(v=>v.CatalogId>0).Select(v=>v.CatalogId));
        }
        var candidates=libraryRatings.Values.Where(s=>s!=null);
        if(calendar!=null)candidates=candidates.Concat(calendar.Shows);
        return new FacetIndex(set,items.Concat(candidates.Select(s=>s.ToEntry()).Concat(cachedLabels).Concat(subjectLabels.Values)
            .Where(e=>ids.Contains(e.SubjectId) || names.Overlaps(e.LocalKeys))));
    }
    void SetupFacets(){
        Click("LibraryFacets",()=>ToggleFacets(false));
        Click("WatchFacets",()=>ToggleFacets(true));
        Click("FacetDone",()=>DismissMenu(FacetMenu));
        Click("FetchTags",FetchTags);
        Click("FacetReset",()=>{
            OpenFacets.Clear();
            if(!facetsForWatch)Kinds.SelectedIndex=0;
            foreach(var panel in UI<StackPanel>("FacetGroups").Children.OfType<WrapPanel>())
                foreach(var chip in panel.Children.OfType<ToggleButton>())chip.IsChecked=false;
            ApplyFacets();
        });
        Click("ClearWatchFilter",()=>{watchFacets.Clear();Refresh();Btn("WatchFacets").Focus();});
        FacetMenu.Opened+=delegate{
            if(win.IsActive)Btn("FacetDone").Focus();
        };
    }
    // A second visit should work offline. Read only local quarter metadata,
    // off the UI thread, once per session; never start a request per tile.
    async void LoadFacetCache(){
        if(loadingLabels || loadedLabels)return;
        if(!Directory.Exists(SeasonDir)){loadedLabels=true;return;}
        loadingLabels=true;string dir=SeasonDir;Btn("FetchTags").IsEnabled=false;
        var known=new Dictionary<int,Entry>();
        try{
            var entries=await Task.Run(()=>{
                var rows=new List<Entry>();
                foreach(var tag in SubjectTags.Read(dir)){
                    var entry=tag.ToEntry();
                    if(entry.LocalKeys.Count>0)known[tag.Id]=entry;
                }
                foreach(string file in Directory.EnumerateFiles(dir,"????-Q?.xml").OrderByDescending(x=>x).Take(80)){
                    if(closing)break;
                    var match=Regex.Match(Path.GetFileName(file),@"^([12]\d{3})-Q([1-4])\.xml$");
                    if(!match.Success || new FileInfo(file).Length>8000000)continue;
                    var quarter=AirQuarter.Load(dir,Int32.Parse(match.Groups[1].Value),Int32.Parse(match.Groups[2].Value));
                    if(quarter!=null)rows.AddRange(quarter.Shows.Select(s=>s.ToEntry()));
                }
                return rows;
            });
            if(closing)return;
            loadedLabels=true;
            foreach(var key in known.Keys)subjectLabels[key]=known[key];
            cachedLabels.AddRange(entries);
            if(!SyncMovies() && (libraryFacets.Active || Box("Filter").Text.Trim()!=""))FilterWorks(true);
            if(watchFacets.Active)Refresh();
            if(FacetMenu.IsOpen)BuildFacetGroups();
        }catch(IOException){}catch(UnauthorizedAccessException){}
        finally{loadingLabels=false;Btn("FetchTags").IsEnabled=!fetchingTags;}
    }
    void ToggleFacets(bool watch){
        if(FacetMenu.IsOpen && watch==facetsForWatch){DismissMenu(FacetMenu);return;}
        facetsForWatch=watch;
        Btn("FetchTags").Visibility=db.OfflineHints || db.OfflineCovers?Visibility.Collapsed:Visibility.Visible;
        FacetMenu.PlacementTarget=Btn(watch?"WatchFacets":"LibraryFacets");
        UI<DockPanel>("FacetKindRow").Visibility=watch?Visibility.Collapsed:Visibility.Visible;
        BuildFacetGroups();
        UI<ScrollViewer>("FacetScroll").ScrollToHome();
        FacetMenu.IsOpen=true;
        LoadFacetCache();
    }
    bool fetchingTags,stopTags;
    readonly Dictionary<string,long> triedTags=new Dictionary<string,long>();
    internal static bool TagsDue(Entry e,long now){
        return e==null || e.Labels==null || e.TagUpdatedUtc<=0 || e.TagUpdatedUtc>now ||
            now-e.TagUpdatedUtc>=7*TimeSpan.TicksPerDay;
    }
    static string TagKey(Entry e){
        return e.SubjectId>0?"#"+e.SubjectId:Entry.Norm(e.DisplayTitle)+"/"+e.Number+"/"+(e.Labels==null?"":e.Labels.Format);
    }
    IEnumerable<Entry> MissingTags(bool watch,bool automatic){
        var index=CatalogFor(watch?watchFacets:libraryFacets);
        long now=DateTime.UtcNow.Ticks;
        Func<Entry,bool> due=e=>automatic?TagsDue(e,now):e==null || e.Labels==null || e.Labels.Summary=="" || e.TagUpdatedUtc>0 && TagsDue(e,now);
        foreach(var e in (watch?db.Items:db.Marks.Select(m=>m.Series)).Where(e=>!e.Novel)){
            var found=index.Find(e);
            if(due(found))yield return found??e;
        }
        if(watch || works==null)yield break;
        foreach(var w in works.Where(w=>!w.Novel && w.Rows.Count>0))
            foreach(var section in w.Sections){
                if(section.Films){
                    foreach(var film in w.Rows.Where(v=>v.IsFilm)){
                        var lookup=new Entry{Title=LibraryMovies.Lookup(film),Number="1",SubjectId=film.CatalogId,Labels=new ShowLabels{Format="剧场版"}};
                        var match=index.Find(lookup);
                        if(match!=null && match.Labels!=null && match.Labels.Format=="剧场版"){
                            if(due(match))yield return match;
                        }else yield return lookup;
                    }
                    continue;
                }
                var found=index.Find(w,section);
                if(!due(found))continue;
                if(found!=null && found.SubjectId>0){yield return found;continue;}
                var ids=w.Rows.Where(v=>!v.IsFilm && Math.Max(1,v.Season)==section.Season && v.CatalogId>0).Select(v=>v.CatalogId).Distinct().ToArray();
                if(ids.Length<=1)yield return new Entry{Title=w.Title,Number=section.Season.ToString(),SubjectId=ids.FirstOrDefault()};
            }
    }
    void FetchTags(){RefreshTags(false);}
    async void RefreshTags(bool automatic){
        if(fetchingTags){if(!automatic)stopTags=true;return;}
        if(closing || loadingLabels || db.OfflineHints || db.OfflineCovers)return;
        if(!loadedLabels){LoadFacetCache();if(loadingLabels)return;}
        var button=Btn("FetchTags");
        int added=0,attempts=0,failed=0;
        fetchingTags=true;stopTags=false;
        try{
            long retry=DateTime.UtcNow.Ticks-TimeSpan.TicksPerDay;
            var candidates=automatic?MissingTags(true,true).Concat(MissingTags(false,true)):MissingTags(facetsForWatch,false);
            var todo=candidates.Where(e=>!String.IsNullOrWhiteSpace(e.Title)).GroupBy(TagKey)
                .Where(g=>!automatic || !triedTags.ContainsKey(g.Key) || triedTags[g.Key]<retry)
                .Select(g=>g.First()).Take(automatic?20:Int32.MaxValue).ToArray();
            foreach(var entry in todo){
                if(closing || stopTags || db.OfflineHints || db.OfflineCovers)break;
                button.Content="停止  "+(++attempts)+" / "+todo.Length;
                var lookup=new Entry{Title=entry.Title,Number=entry.Number,SubjectId=entry.SubjectId,Labels=entry.Labels};
                Airing row;
                try{row=await Task.Run(()=>scoreRequest(lookup));failed=0;triedTags[TagKey(entry)]=DateTime.UtcNow.Ticks;}
                catch(Exception){if(++failed>=2)break;row=null;}
                if(closing)return;
                if(row!=null && row.Id>0 && (lookup.SubjectId==0 || row.Id==lookup.SubjectId) && row.Labels!=null &&
                    (row.Labels.Summary!="" || row.Labels.Format=="剧场版") &&
                    (lookup.Labels==null || lookup.Labels.Format!="剧场版" || row.Labels.Format=="剧场版")){
                    var value=row.ToEntry();
                    Entry prior;
                    if(!subjectLabels.TryGetValue(row.Id,out prior))prior=entry;
                    value.Labels.KeepMissing(prior.Labels);
                    value.Title=String.Join(" | ",value.Names.Concat(lookup.Names).Concat(prior.Names).Distinct());
                    value.Number=lookup.Number;
                    value.TagUpdatedUtc=DateTime.UtcNow.Ticks;
                    subjectLabels[row.Id]=value;added++;
                }
                if(attempts<todo.Length)await Task.Delay(automatic?1200:550);
            }
            if(closing)return;
            if(added>0){
                if(!SyncMovies() && (libraryFacets.Active || Box("Filter").Text.Trim()!=""))FilterWorks(true);
                if(watchFacets.Active)Refresh();
                if(FacetMenu.IsOpen)BuildFacetGroups();
                string dir=SeasonDir;
                var tags=subjectLabels.Values.Select(SubjectTags.From).Where(x=>x!=null).ToList();
                await Task.Run(()=>SubjectTags.Save(dir,tags));
            }
            if(!automatic)Status(todo.Length==0?"现有作品已有可用标签。":"已更新 "+added+" 项标签。"+(failed>=2?"网络暂不可用，已停止。":"未匹配的作品保留原状。"));
        }catch(Exception ex){if(!automatic)Status("标签更新未完成。"+ex.Message);}
        finally{fetchingTags=false;button.Content="补全标签";}
    }
    internal void BuildFacetGroups(){
        var active=OpenFacets;
        var holder=UI<StackPanel>("FacetGroups");
        var index=CatalogFor(active);
        string focus=holder.Children.OfType<WrapPanel>().SelectMany(p=>p.Children.OfType<ToggleButton>())
            .Where(b=>b.IsKeyboardFocused).Select(b=>b.Tag as string).FirstOrDefault();
        holder.Children.Clear();
        foreach(var key in FacetSelection.Groups){
            var heading=new TextBlock{Text=key,FontSize=13,Margin=new Thickness(1,6,0,8)};
            heading.SetResourceReference(TextBlock.ForegroundProperty,"Muted");
            var panel=new WrapPanel();
            holder.Children.Add(heading);holder.Children.Add(panel);
            foreach(string value in active.Choices(key,index.Items,facetsForWatch)){
                var chip=new ToggleButton{Content=value,Tag=key+"/"+value,Style=(Style)win.FindResource("FacetChip"),
                    IsChecked=active.Selected[key].Contains(value)};
                System.Windows.Automation.AutomationProperties.SetName(chip,key+" "+value);
                chip.Click+=delegate{active.Choose(key,value,chip.IsChecked==true);ApplyFacets();};
                panel.Children.Add(chip);
                if(focus==(string)chip.Tag)chip.Focus();
            }
        }
        FacetCaption(facetsForWatch);
    }
    void ApplyFacets(){
        if(facetsForWatch)Refresh();else FilterWorks();
        FacetCaption(facetsForWatch);
    }
    void FacetCaption(bool watch){
        var values=(watch?watchFacets:libraryFacets).Values.ToList();
        if(!watch && Kinds.SelectedIndex>0)values.Insert(0,(string)((ComboBoxItem)Kinds.SelectedItem).Content);
        var name=watch?"Watch":"Library";
        var label=Text(name+"FacetCaption");
        label.Text=values.Count>0?"已选 "+values.Count:"筛选";
        label.SetResourceReference(TextBlock.ForegroundProperty,values.Count>0?"AccentInk":"Body");
        string choice=String.Join("、",values);
        Btn(name+"Facets").ToolTip=values.Count>0?choice:"按分类、来源、题材或年份筛选";
        if(watch!=facetsForWatch)return;
        Text("FacetHeading").Text=(watch?"追更清单  ·  "+Grid("List").Items.Count+" 项":"番剧库  ·  "+Works.Items.Count+" 部");
        Text("FacetSelectionText").Text=values.Count>0?choice:"可多选，同组符合任一项即可";
        Btn("FacetReset").IsEnabled=values.Count>0;
    }
    bool MatchesFacets(Work work,FacetIndex index,int kind){
        if(index==null)return true;
        var seasons=new HashSet<int>();
        foreach(var section in work.Sections){
            if(!index.Matches(work,section))continue;
            if(kind>0 && !work.Rows.Any(v=>SectionNumber(v)==section.Season && work.Matches(v,kind)))continue;
            seasons.Add(section.Season);
        }
        if(seasons.Count==0)return false;
        matchingSeasons[work]=seasons;return true;
    }
    static int SectionNumber(Video v){return v.IsFilm?0:Math.Max(1,v.Season);}
    bool WithinFacet(Work work,Video item){
        HashSet<int> seasons;
        return !matchingSeasons.TryGetValue(work,out seasons) || seasons.Contains(SectionNumber(item));
    }
    void RefreshWatchRows(){
        var list=Grid("List");
        var before=list.SelectedItem as Entry;
        var rows=watchFacets.Active?db.Items.Where(CatalogFor(watchFacets).Matches).ToList():db.Items;
        list.ItemsSource=rows;list.Items.Refresh();
        if(before!=null && rows.Contains(before))list.SelectedItem=before;
        UI<StackPanel>("WatchNoMatches").Visibility=rows.Count==0 && db.Items.Count>0?Visibility.Visible:Visibility.Collapsed;
        Text("Counter").Text=watchFacets.Active?rows.Count+" / "+db.Items.Count+" 项":
            "追 WEB  "+db.Items.Count(x=>x.Weekly!=null && !x.Weekly.Paused)+"     等 BD  "+db.Items.Count(x=>!x.Novel)+"     追卷  "+db.Items.Count(x=>x.Novel);
        FacetCaption(true);
    }
    void SelectSubscription(Entry entry){
        if(watchFacets.Active && !Grid("List").Items.Contains(entry)){watchFacets.Clear();Refresh();}
        Tab=WatchPage;Grid("List").SelectedItem=entry;Grid("List").ScrollIntoView(entry);
    }
}
