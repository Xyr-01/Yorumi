using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;
using System.Diagnostics;
using Forms=System.Windows.Forms;

partial class App {
    internal List<Work> works;
    ListBox Works{get{return UI<ListBox>("Works");}}
    Work Current{get{return Works.SelectedItem as Work;}}
    ComboBox Seasons{get{return UI<ComboBox>("SeasonList");}}
    ComboBox Kinds{get{return UI<ComboBox>("Kinds");}}
    CheckBox Extras{get{return UI<CheckBox>("Extras");}}
    bool scanning;
    void InitLibrary(){
        Box("Filter").TextChanged+=delegate{
            Text("FilterHint").Visibility=Box("Filter").Text==""?Visibility.Visible:Visibility.Collapsed;
            FilterWorks();
        };
        Works.SizeChanged+=delegate{ResizePosters();};
        ConfigureLook();SetupMarks();SetupRecords();SetupRatings();
        SetupLocalClear("Filter","ClearFilter");
        Kinds.SelectionChanged+=delegate{FilterWorks();};
        Works.SelectionChanged+=delegate{
            var w=Current;if(w==null)return;
            Text("WorkTitle").Text=w.PosterTitle;Text("WorkTitle").ToolTip=w.PosterTitle;
            TintHeader();UI<Expander>("MoreInfo").IsExpanded=false;
            Text("SectionTitle").Text=w.Novel?"选卷":"选集";
            Btn("Inspect").IsEnabled=Btn("ShowDir").IsEnabled=w.Bookmark==null;
            Btn("WorkSearch").Content=w.Novel?"找本卷":"找资源";
            Btn("WorkWait").Content=w.Novel?"订阅下一卷":"＋ 等 BD";
            Extras.Visibility=w.Novel?Visibility.Collapsed:Visibility.Visible;
            Extras.IsChecked=w.Rows.All(v=>!v.IsFilm && !String.IsNullOrEmpty(v.Extra));
            Seasons.ItemsSource=w.Novel?new[]{"已有卷"}:w.Sections.Select(x=>x.ToString()).ToArray();
            int kind=Kinds.SelectedIndex;
            var candidates=w.Rows.Where(v=>WithinFacet(w,v) && (kind>0?w.Matches(v,kind):!db.ForgetPlay && v.LastOpen>0));
            Video focus=db.ForgetPlay?candidates.FirstOrDefault():candidates.OrderByDescending(v=>v.LastOpen).FirstOrDefault();
            if(kind==0 && !w.Novel && UI<RadioButton>("LibraryAll").IsChecked!=true){
                bool want=UI<RadioButton>("WishList").IsChecked==true;
                var matchingMark=db.Marks.FirstOrDefault(m=>m.Want==want && m.Local(w));
                if(matchingMark!=null)focus=w.Rows.FirstOrDefault(v=>WithinFacet(w,v) && Math.Max(1,v.Season).ToString()==matchingMark.Series.Number)??focus;
            }
            if(focus==null && libraryFacets.Active)focus=w.Rows.FirstOrDefault(v=>WithinFacet(w,v));
            int section=w.SectionFor(focus);
            if(focus!=null && !String.IsNullOrEmpty(focus.Extra))Extras.IsChecked=true;
            Seasons.SelectedIndex=Math.Max(0,section);
            Seasons.Visibility=w.Novel || w.Sections.Count<2 && w.Sections.All(s=>String.IsNullOrEmpty(s.Name))?Visibility.Collapsed:Visibility.Visible;
            ShowSeason();
        };
        Seasons.SelectionChanged+=delegate{ShowSeason();};
        Extras.Click+=delegate{ShowSeason();};
        Episodes.SelectionChanged+=delegate{EpisodeChanged();};
        OnItemDoubleClick(Works,()=>Btn("WorkSearch").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
        OnItemDoubleClick(Episodes,()=>{if(!db.SinglePlay)Btn("Play").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));});
        Click("WorkSearch",()=>FromPoster(LibraryPage,Current,delegate{Choose();Search(Input());}));
        Click("WorkWait",()=>{
            Choose();
            if(Current.Novel){
                var numbers=Current.Rows.Select(v=>v.Volume).Where(x=>!String.IsNullOrEmpty(x)).Select(s=>decimal.Parse(s,System.Globalization.CultureInfo.InvariantCulture));
                if(!numbers.Any()){Status("未能识别已有卷号，请在上方填入希望订阅的卷号。");return;}
                Box("Number").Text=((int)numbers.Max()+1).ToString();
            }
            Add();
        });
        SetupPlayback();
        Click("ShowDir",()=>Reveal((Episodes.SelectedItem as Video).FileName));
        Click("Rescan",()=>ScanPaths(db.Folders.ToArray()));
        Click("ImportFolder",Scan);
        Click("EmptyCalendar",()=>Tab=CalendarPage);
        Click("ResetLibrary",()=>{
            libraryFacets.Clear();
            UI<RadioButton>("LibraryAll").IsChecked=true;Kinds.SelectedIndex=0;
            Box("Filter").Clear();FilterWorks();Box("Filter").Focus();
        });
        UI<DockPanel>("DropZone").Drop+=delegate(object sender,DragEventArgs e){
            if(e.Data.GetDataPresent(DataFormats.FileDrop))ScanPaths(((string[])e.Data.GetData(DataFormats.FileDrop)).Where(Directory.Exists).ToArray());
        };
        Rebuild();
    }
    static void Reveal(string file){
        if(!File.Exists(file))throw new Exception("找不到文件，请检查磁盘是否连接或刷新媒体库。");
        Process.Start("explorer.exe","/select,\""+file+"\"");
    }
    void Rebuild(){
        watched=SubscriptionSnapshot();
        tried.Clear();works=Work.Build(files,db.Items);Btn("Rescan").IsEnabled=db.Folders.Count>0;
        foreach(var work in works.Where(w=>w.MatchedMovie!=null))
            if(db.Renamed.Any(r=>!r.Novel && r.Title==work.Title) ||
                db.Edits.Any(e=>e.Title==work.Title && work.Rows.Any(v=>Intake.Paths.Equals(v.FileName,e.FileName))))
                work.MatchedMovie=null;
        libraryFacets.Clear();Box("Filter").Clear();Kinds.SelectedIndex=0;FilterWorks();ResetShelf();
    }
    Dictionary<string,string> watched;
    Dictionary<string,string> SubscriptionSnapshot(){
        return db.Items.Where(x=>!x.Novel).GroupBy(x=>x.Title)
            .ToDictionary(g=>g.Key,g=>String.Join(";",g.Select(x=>x.Number+"/"+x.Total).OrderBy(x=>x)));
    }
    void RefreshSubscriptions(){
        if(watched==null || works==null)return;
        var current=SubscriptionSnapshot();
        var changed=watched.Keys.Union(current.Keys).Where(k=>!watched.ContainsKey(k) || !current.ContainsKey(k) || watched[k]!=current[k]).ToArray();
        if(changed.Length==0)return;
        watched=current;
        var names=new HashSet<string>(changed.SelectMany(title=>new Entry{Title=title}.Names).Select(Entry.Norm));
        foreach(var work in works.Where(x=>!x.Novel && names.Contains(x.Rows[0].Key)))work.UpdateGaps(db.Items);
        if(libraryFacets.Active || Kinds.SelectedIndex==6 || UI<RadioButton>("Waiting").IsChecked==true || Box("Filter").Text.Trim()!="")FilterWorks(true);
        if(Current!=null && Current.Rows.Count>0 && names.Contains(Current.Rows[0].Key))ShowSeason();
    }
    void FilterWorks(bool preserve=false,string focusTitle=null,Video focusFile=null){
        if(works==null)return;
        string filter=Box("Filter").Text.Trim();int kind=Kinds.SelectedIndex;
        bool wish=UI<RadioButton>("WishList").IsChecked==true,waiting=UI<RadioButton>("Waiting").IsChecked==true;
        var local=works.Where(w=>!w.Novel).ToList();
        var all=local.Concat(db.Marks.Where(m=>!local.Any(m.Local)).Select(Card)).ToList();
        int animeCount=all.Count;
        matchingSeasons.Clear();
        bool byTag=filter!="" && (ShowLabels.Topics.Contains(filter) || ShowLabels.Origins.Contains(filter) ||
            ShowLabels.Formats.Contains(filter.ToUpperInvariant()));
        if(byTag)LoadFacetCache();
        var metadata=libraryFacets.Active || byTag?CatalogFor(libraryFacets):null;
        var index=libraryFacets.Active?metadata:null;
        var rows=all.Where(x=>(!wish && !waiting || (x.Bookmark!=null?x.Bookmark.Want==wish:
            db.Marks.Any(m=>m.Want==wish && m.Local(x)) || waiting && !db.Marks.Any(m=>m.Local(x)) && db.Items.Any(e=>!e.Novel && x.MatchesSeries(e)))) &&
            (!db.HideExtras || x.Bookmark!=null || !x.Rows.All(v=>v.Extra=="特典")) &&
            (kind==0 || x.Rows.Any(v=>x.Matches(v,kind))) && MatchesFacets(x,index,kind) &&
            (filter=="" || x.Title.IndexOf(filter,StringComparison.OrdinalIgnoreCase)>=0 ||
             x.PosterTitle.IndexOf(filter,StringComparison.OrdinalIgnoreCase)>=0 ||
             byTag && x.Sections.Where(s=>index==null || matchingSeasons[x].Contains(s.Season)).Select(s=>metadata.Find(x,s))
                .Any(e=>e!=null && e.Labels!=null && (e.Labels.Format==filter.ToUpperInvariant() || e.Labels.Summary.Contains(filter))) ||
             x.Rows.Any(f=>f.FileName.IndexOf(filter,StringComparison.OrdinalIgnoreCase)>=0 ||
                (f.CustomName??"").IndexOf(filter,StringComparison.OrdinalIgnoreCase)>=0 ||
                (f.SeasonName??"").IndexOf(filter,StringComparison.OrdinalIgnoreCase)>=0) ||
             x.Bookmark!=null && x.Bookmark.Series.Title.IndexOf(filter,StringComparison.OrdinalIgnoreCase)>=0 ||
             x.Rows.Count>0 && db.Items.Any(e=>e.Novel==x.Novel && e.Title.IndexOf(filter,StringComparison.OrdinalIgnoreCase)>=0 && x.MatchesSeries(e)))).ToList();
        if(kind==7)rows=rows.OrderByDescending(x=>x.Rows.Max(v=>v.LastOpen)).ToList();
        var previous=Current;
        var target=preserve?rows.FirstOrDefault(w=>w.Title==(focusTitle??(previous==null?null:previous.Title))):null;
        bool keep=target!=null && (kind!=6 || focusTitle!=null || SelectedVideo!=null && target.Gaps.Contains(SelectedVideo));
        if(keep && target==previous && focusFile==null && rows.SequenceEqual(Works.Items.Cast<Work>())){FacetCaption(false);return;}
        var before=focusFile??SelectedVideo;int season=Seasons.SelectedIndex;
        int previousIndex=Works.SelectedIndex;
        bool? extras=Extras.IsChecked;bool more=UI<Expander>("MoreInfo").IsExpanded;
        var scroll=preserve?FindScroll(Works):null;
        double offset=scroll==null?0:scroll.VerticalOffset;
        Works.SelectedIndex=-1;
        Works.ItemsSource=rows;Text("Count").Text=(rows.Count==animeCount?"":rows.Count+" / ")+animeCount+" 部";
        UI<StackPanel>("LibraryEmpty").Visibility=rows.Count==0?Visibility.Visible:Visibility.Collapsed;
        UI<Border>("Inspector").Visibility=rows.Count==0?Visibility.Hidden:Visibility.Visible;
        FacetCaption(false);
        Text("LibraryHint").Text=animeCount==0?"把喜欢的作品放进番剧库":"没有匹配的作品";
        var empty=animeCount==0?Visibility.Visible:Visibility.Collapsed;
        UI<DockPanel>("LibraryTools").Visibility=animeCount==0?Visibility.Collapsed:Visibility.Visible;
        Text("LibraryGuide").Visibility=Btn("EmptyCalendar").Visibility=empty;
        Btn("ResetLibrary").Visibility=animeCount==0?Visibility.Collapsed:Visibility.Visible;
        if(animeCount!=0)UI<Viewbox>("SeasonStrip").Visibility=Visibility.Collapsed;
        if(rows.Count>0){
            Works.SelectedItem=keep?target:preserve?rows[Math.Max(0,Math.Min(previousIndex,rows.Count-1))]:
                kind!=7 && rows.Contains(previous)?previous:rows[0];
            if(keep){
                var match=before==null?null:target.Rows.FirstOrDefault(v=>Intake.Paths.Equals(v.FileName,before.FileName));
                int section=match==null?season:target.SectionFor(match);
                Extras.IsChecked=match!=null && !match.IsFilm && !String.IsNullOrEmpty(match.Extra)?true:extras;
                if(section>=0 && section<Seasons.Items.Count)Seasons.SelectedIndex=section;
                ShowSeason();
                if(match!=null && Episodes.Items.Contains(match))Episodes.SelectedItem=match;
                UI<Expander>("MoreInfo").IsExpanded=more;
            }
            if(scroll!=null){
                // Replacing ItemsSource also resets the virtualizing panel on its next layout.
                scroll.ScrollToVerticalOffset(offset);
                var selected=Current;
                win.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(delegate{
                    if(!closing && Works.ItemsSource==rows && Current==selected)scroll.ScrollToVerticalOffset(offset);
                }));
            }else if(!preserve)Works.ScrollIntoView(Current);
        }
        Btn("ImportFolder").Visibility=animeCount==0?Visibility.Visible:Visibility.Collapsed;
    }
    internal static ScrollViewer FindScroll(DependencyObject root){
        var view=root as ScrollViewer;if(view!=null)return view;
        for(int i=0;i<System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);i++){
            var result=FindScroll(System.Windows.Media.VisualTreeHelper.GetChild(root,i));
            if(result!=null)return result;
        }
        return null;
    }
    Entry CurrentEntry(){
        var w=Current;if(w==null)throw new Exception("请先选择作品。");
        if(w.Bookmark!=null)return w.Bookmark.Series;
        var selected=Episodes.SelectedItem as Video;
        if(!w.Novel && Seasons.SelectedIndex>=0 && Seasons.SelectedIndex<w.Sections.Count && w.Sections[Seasons.SelectedIndex].Films){
            var film=selected!=null && selected.IsFilm && w.Rows.Contains(selected)?selected:null;
            string movie=film==null?w.Title+" 剧场版":film.CatalogId>0 && film.MovieName!=""?film.MovieName:LibraryMovies.Lookup(film);
            return new Entry{Title=movie,SubjectId=film==null?0:film.CatalogId,Number="1",Labels=new ShowLabels{Format="剧场版"}};
        }
        string number=w.Novel?(selected!=null && !String.IsNullOrEmpty(selected.Volume)?selected.Volume:"1"):w.Sections[Math.Max(0,Seasons.SelectedIndex)].Season.ToString();
        var item=db.Items.FirstOrDefault(x=>x.Novel==w.Novel && x.Number==number && w.MatchesSeries(x));
        var mark=db.Marks.FirstOrDefault(m=>m.Series.Number==number && m.Local(w));
        return item??(mark==null?new Entry{Title=w.Title,Number=number,Novel=w.Novel}:mark.Series);
    }
    void ShowSeason(){
        var w=Current;if(w==null || Seasons.SelectedIndex<0 || Seasons.SelectedIndex>=w.Sections.Count)return;
        var item=CurrentEntry();string arc=w.Sections[Seasons.SelectedIndex].Arc;
        bool films=w.Sections[Seasons.SelectedIndex].Films;
        Btn("LocalWant").Visibility=Btn("LocalWatch").Visibility=Btn("WorkWait").Visibility=films?Visibility.Collapsed:Visibility.Visible;
        MarkLabels("Local",item);ShowRating(films?null:item);
        var vis=w.Bookmark==null?Visibility.Visible:Visibility.Collapsed;
        Btn("Play").Visibility=UI<Expander>("MoreInfo").Visibility=Text("SectionTitle").Visibility=vis;
        UI<DockPanel>("SectionTools").Visibility=Episodes.Visibility=vis;
        UI<ScrollViewer>("WatchNotes").Visibility=w.Bookmark==null?Visibility.Collapsed:Visibility.Visible;
        if(w.Bookmark!=null){
            Episodes.ItemsSource=null;EpisodeChanged();Extras.Visibility=Visibility.Collapsed;
            Text("Inventory").Text=w.CountText;Text("Inventory").ToolTip=null;
            Btn("WorkWait").IsEnabled=true;return;
        }
        Seasons.ToolTip=Seasons.SelectedItem;
        var main=w.Rows.Where(v=>films?v.IsFilm:(arc==null || (v.Arc??"")==arc) && String.IsNullOrEmpty(v.Extra) && (w.Novel || Math.Max(1,v.Season).ToString()==item.Number)).ToList();
        var extra=w.Rows.Where(v=>!v.IsFilm && !String.IsNullOrEmpty(v.Extra) &&
            (films?w.Seasons.Length==0:v.Season==0 || v.Season.ToString()==item.Number)).ToList();
        var eps=main.Where(v=>v.Ep>0).Select(v=>v.Ep).Distinct().OrderBy(e=>e).ToList();
        var missing=Video.Missing(eps,arc==null?item.Total:0,int.Parse(item.Number)).ToArray();
        var summary=w.Novel?w.CountText:films?"剧场版":eps.Count>0?eps.Count+" 集":main.Count==0?"特典":"正片";
        Text("Inventory").Text=summary;
        Text("Inventory").ToolTip=missing.Length>0?"待补集数  "+String.Join("、",missing.Take(40)):summary;
        Text("SectionTitle").Text=w.Novel?"选卷":films?"选片":"选集";
        UI<Expander>("MoreInfo").Header=!films && main.Any(w.Upgrades.Contains)?"文件与轨道  ·  可升级":"文件与轨道";
        Extras.Visibility=!w.Novel && extra.Count>0 && main.Count>0?Visibility.Visible:Visibility.Collapsed;
        if(w.Novel)main=main.OrderBy(v=>String.IsNullOrEmpty(v.Volume)?Decimal.MaxValue:Decimal.Parse(v.Volume,System.Globalization.CultureInfo.InvariantCulture)).ThenBy(v=>v.Version).ToList();
        if(Extras.IsChecked==true || main.Count==0)main.AddRange(extra);
        int idx=0;
        foreach(var v in main)v.Chip=v.ChipName(++idx);
        foreach(var dup in main.GroupBy(v=>v.Chip).Where(g=>g.Count()>1).ToList()){
            if(!dup.First().IsBook && dup.Select(v=>v.SourceMark).Distinct().Count()>1)
                foreach(var v in dup)v.Chip+=" · "+v.SourceMark;
        }
        foreach(var dup in main.GroupBy(v=>v.Chip).Where(g=>g.Count()>1).ToList()){
            int i=0;
            foreach(var v in dup)v.Chip+=" · "+(++i);
        }
        var old=SelectedVideo;
        int kind=Kinds.SelectedIndex;
        var selected=main.Contains(old) && (kind<=0 || w.Matches(old,kind))?old:null;
        if(selected==null && kind>0){
            var matching=main.Where(v=>w.Matches(v,kind));
            selected=db.ForgetPlay?matching.FirstOrDefault():matching.OrderByDescending(v=>v.LastOpen).FirstOrDefault();
        }
        if(selected==null && !db.ForgetPlay)selected=main.Where(v=>v.LastOpen>0).OrderByDescending(v=>v.LastOpen).FirstOrDefault();
        if(Episodes.ItemsSource==null || !main.SequenceEqual(Episodes.Items.Cast<Video>()))Episodes.ItemsSource=main;
        Episodes.SelectedItem=selected??main.FirstOrDefault();
        if(SelectedVideo!=null && old!=SelectedVideo)Episodes.ScrollIntoView(SelectedVideo);
        EpisodeChanged();
        Btn("WorkWait").IsEnabled=main.Count>0;
        Btn("Inspect").IsEnabled=main.Count>0 && !w.Novel;
    }
    void Choose(){
        var item=CurrentEntry();Fill(item);Tab=SearchPage;Box("Number").Focus();Box("Number").SelectAll();
        Status("已填入「"+item.Title+"」"+item.Label+"。可直接改季号，通过「⋯」调整总集数。");
    }
    void Scan(){
        using(var picker=new Forms.FolderBrowserDialog{ShowNewFolderButton=false,Description="选择媒体库根目录（包含子目录）。也可以直接拖入文件夹。"}){
            if(picker.ShowDialog()==Forms.DialogResult.OK)ScanPaths(new[]{picker.SelectedPath});
            else Status("已取消扫描。也可以将文件夹拖入媒体库。");
        }
    }
    internal async void ScanPaths(string[] roots){
        if(scanning)return;
        if(roots.Length==0){Status("请拖入文件夹。");return;}
        scanning=true;Btn("Scan").IsEnabled=Btn("ImportFolder").IsEnabled=Btn("Rescan").IsEnabled=false;
        int n=0,skip=0,books=0;string last="";
        try{
            foreach(string root in roots){
                if(!Directory.Exists(root)){last="无法访问 "+root+"，已保留原记录。";continue;}
                int failed=0;Status("只读扫描中　"+root);Btn("Scan").Content="正在扫描…";
                var rows=await Task.Run(()=>Video.Scan(root,out failed));
                if(closing)return;
                n+=rows.Count;books+=rows.Count(v=>v.IsBook);skip+=failed;
                if(rows.Count==0 && failed>0){last="读取失败，保留原记录。";continue;}
                Import(root,rows,failed);
            }
            Tab=books==n && n>0?ShelfPage:LibraryPage;Status("扫描完成，本次识别 "+n+" 个文件。库中有 "+works.Count(x=>!x.Novel)+" 部番剧、"+works.Count(x=>x.Novel)+" 部轻小说。"+(skip==0?"":"跳过 "+skip+" 项。")+last);
        }catch(Exception ex){Status("扫描失败："+ex.Message);}
        finally{scanning=false;Btn("Scan").Content="＋  添加文件夹";Btn("Scan").IsEnabled=Btn("ImportFolder").IsEnabled=true;Btn("Rescan").IsEnabled=db.Folders.Count>0;}
    }
}
