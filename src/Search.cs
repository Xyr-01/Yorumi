using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Net;

partial class App {
    Batch results;
    Entry query;
    bool busy,clearingFilters;
    static readonly string[] resultFilters={"TeamFilter","SiteFilter","Quality","SubFilter","PixelFilter","EpisodeFilter"};
    Source[] Enabled(){return Source.All.Where(s=>!db.Disabled.Contains(s.Name)).ToArray();}
    partial void MoreFeatures();
    partial void StartFeatures(){
        SetupTeamPriority();
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        SetupProviderSwitches();
        Click("Search",()=>Search(Input()));
        Click("FilterApply",()=>{CloseMenus();Search(Input());});
        Box("Total").TextChanged+=delegate{Text("TotalHint").ToolTip=null;Text("TotalHint").Visibility=Box("Total").Text==""?Visibility.Collapsed:Visibility.Visible;};
        Text("TotalHint").Visibility=Visibility.Collapsed;
        UI<ComboBox>("TeamFilter").ItemsSource=new[]{"全部字幕组"};UI<ComboBox>("TeamFilter").SelectedIndex=0;
        Click("Find",()=>{var item=Selected();if(!item.Novel)Fill(item);Search(item);});
        UI<ComboBox>("SiteFilter").ItemsSource=new[]{"全部来源"};UI<ComboBox>("SiteFilter").SelectedIndex=0;
        Hits.SelectionChanged+=delegate{if(!changingRows)SelectedHit();};
        OnItemDoubleClick(Hits,()=>{
            var row=Chosen;
            if(row!=null){if(row.Torrent==null)Open(row.Url);else Preview();}
        });
        ReleaseChoices("SubFilter",new[]{"全部字幕","外挂中文","内封中文","硬字幕","无字幕","图形字幕","未知"});
        ReleaseChoices("PixelFilter",new[]{"全部分辨率","2160p","1080p","720p","其他"});
        ReleaseChoices("EpisodeFilter",new[]{"全部集数"});
        foreach(string filter in resultFilters)UI<ComboBox>(filter).SelectionChanged+=delegate{
            if(!clearingFilters){ShowActiveFilters();Display();}
        };
        foreach(var key in new[]{"TeamFilter","EpisodeFilter"})
            UI<ComboBox>(key).DropDownClosed+=delegate{if(results!=null)RefreshReleaseChoices();};
        UI<ComboBox>("Order").SelectionChanged+=delegate{ResetReleaseSort();Display();};
        Click("ResetFilters",ClearFilters);
        Click("ClearFilters",ClearFilters);
        ShowActiveFilters();
        Click("Open",()=>Open(Chosen.Url));
        Click("Stop",()=>{searchId++;StopSizes();SetBusy(false);Text("Notes").Text+="    已停止等待，保留已到达的结果。";Display();});
        win.Closed+=delegate{StopSizes();};
        SetupDownloads();SetupComparison();
        MoreFeatures();
    }
    void ShowActiveFilters(){
        var active=resultFilters.Where(name=>name!="EpisodeFilter").Select(name=>UI<ComboBox>(name)).Where(box=>box.SelectedIndex>0)
            .Select(box=>box.SelectedItem is ComboBoxItem?((ComboBoxItem)box.SelectedItem).Content:box.SelectedItem);
        var summary=String.Join("  ·  ",active);
        Text("FilterSummary").Text=summary;
        UI<StackPanel>("ActiveFilters").Visibility=summary.Length>0?Visibility.Visible:Visibility.Collapsed;
        Btn("ResetFilters").IsEnabled=summary.Length>0 || UI<ComboBox>("EpisodeFilter").SelectedIndex>0;
    }
    void ClearFilters(){
        clearingFilters=true;
        try{foreach(string key in resultFilters)UI<ComboBox>(key).SelectedIndex=0;}
        finally{clearingFilters=false;}
        ShowActiveFilters();Display();
    }
    static void Open(string url){
        if(new Uri(url).Scheme!="https")throw new Exception("仅允许打开 HTTPS 来源。");
        Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
    }
    DataGrid Hits{get{return Grid("Results");}}
    Hit Chosen{get{return Hits.SelectedItem as Hit;}}
    int searchId;
    void SelectedHit(){
        var h=Chosen;
        TeamMenu.IsOpen=false;
        UI<System.Windows.Controls.Primitives.Popup>("CloudMenu").IsOpen=false;
        UI<System.Windows.Controls.Primitives.Popup>("DownloadMenu").IsOpen=false;
        UI<System.Windows.Controls.Primitives.Popup>("FollowBox").IsOpen=false;
        UpdateFollowCaption();
        bool was=UI<DockPanel>("PreviewPane").Visibility==Visibility.Visible;
        UI<DockPanel>("PreviewPane").Visibility=h==null?Visibility.Hidden:Visibility.Visible;
        if(!was || h==null)FitInfo(null);
        if(h==null || query==null)return;
        ShowIntro(h);if(!query.Novel)LoadIntro(h);
        UI<StackPanel>("TorrentActions").Visibility=Btn("Preview").Visibility=query.Novel?Visibility.Collapsed:Visibility.Visible;
        ResetPreview();
        if(query.Novel)Text("FileStatus").Text=h.Reason;
    }
    void Display(){
        if(results==null)return;
        var preference=query.Novel?"":db.TeamKey;
        foreach(var hit in results.Hits)hit.SetPreference(preference);
        SetSearchPage(true);
        var old=Chosen;
        var site=UI<ComboBox>("SiteFilter");
        int quality=UI<ComboBox>("Quality").SelectedIndex;
        var team=UI<ComboBox>("TeamFilter");
        RefreshReleaseChoices();ShowActiveFilters();
        var filtered=results.Hits.Where(h=>(team.SelectedIndex<=0 || ((string)team.SelectedItem==PreferredChoice?h.PriorityCredit:(string)team.SelectedItem==h.Group)) && (site.SelectedIndex<=0 || h.Source==(string)site.SelectedItem) &&
            (query.Novel || quality==0 || quality==1 && h.Passed || quality==2 && h.Spec.StartsWith("BD") || quality==3 && (h.Spec.StartsWith("WEB") || h.Spec.StartsWith("TV")) || quality==4 && Weekly.Read(query,h)!=null));
        Btn("AllReleases").Visibility=alternativeTo==null?Visibility.Collapsed:Visibility.Visible;
        if(alternativeTo!=null)filtered=filtered.Where(h=>Hit.IsAlternative(alternativeTo,h));
        var epChoice=UI<ComboBox>("EpisodeFilter").SelectedItem as string;
        int sub=UI<ComboBox>("SubFilter").SelectedIndex,px=UI<ComboBox>("PixelFilter").SelectedIndex;
        filtered=filtered.Where(h=>h.MatchesRelease(epChoice,sub,px));
        int order=UI<ComboBox>("Order").SelectedIndex;
        switch(order){
            case 1:filtered=filtered.OrderByDescending(x=>x.Date);break;
            case 2:filtered=filtered.OrderBy(x=>x.SizeForSort<=1?long.MaxValue:x.SizeForSort);break;
            case 3:filtered=filtered.OrderByDescending(x=>x.SizeForSort);break;
            case 4:filtered=Hit.ActiveFirst(filtered);break;
            default:filtered=filtered.OrderByDescending(x=>x.Passed).ThenByDescending(x=>x.PreferredRelease).ThenByDescending(x=>x.Rank).ThenByDescending(x=>x.Date);break;
        }
        var rows=filtered.GroupBy(h=>h.HashKey).Select(g=>g.FirstOrDefault(h=>h.Marked)??(pinHit && old!=null && g.Contains(old)?old:g.First())).ToList();
        if(showMarked)rows=CheckedDownloads();
        int versions=rows.Count;
        bool grouped=!showMarked && order==5 && alternativeTo==null && epChoice=="全部集数";
        if(grouped)rows=Hit.ByEpisode(rows,pinHit?old:null,expandedEpisodes,QuerySeason);
        else foreach(var h in rows)h.SetVersions(1);
        rows=SortReleaseGroups(rows);
        foreach(var row in rows)row.SetDisplaySeason(QuerySeason);
        int matches=rows.Count(h=>h.Passed);
        string report=busy && results.Successful==0?"正在搜索…":matches>0?(query.Novel?"卷号匹配":"符合规格 "+matches+" 条"):results.Hits.Any(h=>h.Passed)?"按条件筛选":results.Report(query);
        if(!query.Novel && quality==4 && rows.Count>0)report=rows.Select(x=>x.Group).Distinct().Count()+" 个发布组";
        if(!query.Novel && quality==3 && rows.Count>0)report="WEB / TV";
        var summary=grouped && rows.Any(h=>h.SingleNo>=0)?rows.Count(h=>!h.IsAlternativeRow && h.SingleNo>=0)+" 集   ·   "+versions+" 个版本":rows.Count+" 条  ·  "+report;
        if(!query.Novel && matches==0 && rows.Any(h=>h.PriorityDisc) && (order==0 || order==5))
            summary=versions+" 个版本  ·  优先组的 BD 仍需核对";
        Text("ResultTitle").Text=query.Names.First();
        if(alternativeTo!=null)summary=alternativeTo.RowEpisode+"   ·   其他版本 "+rows.Count+" 条";
        if(showMarked)summary="已选版本";
        Text("Report").Text=Video.Join("   ·   ",query.Label,summary);
        Text("Report").ToolTip=Text("Report").Text;
        Text("NoHits").Text=rows.Count>0?"":busy?"正在读取公开来源…":results.Hits.Count>0?"当前条件下没有匹配结果，请清除筛选后重试。":report+"\n请检查来源提示，尝试别名或调整季号。";
        if(rows.Count==0 && !busy && alternativeTo!=null)Text("NoHits").Text="暂时没有相同集数的其他版本。请返回全部候选查看合集或调整筛选。";
        Text("NoHits").Visibility=rows.Count==0?Visibility.Visible:Visibility.Collapsed;
        if(Hits.Items.Cast<Hit>().SequenceEqual(rows) && old!=null){
            if(TeamMenu.IsOpen)RefreshTeamMenu();
            ShowIntro(old);UpdateBatchBar();return;
        }
        TeamMenu.IsOpen=false;
        changingRows=true;
        try{
            Hits.ItemsSource=rows;
            if(sortedRelease!=null)sortedRelease.SortDirection=releaseDirection;
            if(rows.Count>0){
                Hits.SelectedItem=pinHit && old!=null && rows.Contains(old)?old:rows[0];
                if(Chosen!=old)Hits.ScrollIntoView(Chosen);
            }
        }finally{changingRows=false;}
        if(old!=Chosen || Chosen==null)SelectedHit();
        else ShowIntro(old);
        UpdateBatchBar();
    }
    internal static Subject ExactSeason(Entry entry,IEnumerable<Subject> options){
        var keys=entry.Names.Select(Entry.Norm).Where(s=>s.Length>0).ToArray();
        var rows=options.Where(x=>x.id>0 && !x.nsfw && x.Season.ToString()==entry.Number &&
            (x.platform=="TV" || x.platform=="WEB") && !String.IsNullOrWhiteSpace(x.name) &&
            Airing.From(x).ToEntry().Names.Any(n=>keys.Contains(Entry.Norm(n))))
            .GroupBy(x=>x.id).Select(x=>x.First()).ToArray();
        return rows.Length==1 && rows[0].eps>0 && rows[0].eps<=9999?rows[0]:null;
    }
    async void ResolveSeason(Entry e,int id){
        if(e.Novel || e.Total>0 || e.SubjectId>0 || db.OfflineHints || Enabled().All(s=>s.Novel))return;
        string word=e.DisplayTitle;
        if(word.Length>64 || word.Contains("\\") || word.Contains("/"))return;
        try{
            List<Subject> subjects;
            if(!lookup.TryGetValue("anime:"+word,out subjects)){
                subjects=await Task.Run(()=>Subject.Find(word,false));
                if(id!=searchId || closing)return;
                if(lookup.Count>=40)lookup.Clear();
                lookup["anime:"+word]=subjects;
            }
            var match=ExactSeason(e,subjects);
            if(match==null || id!=searchId || closing || query!=e || Book || Box("Total").Text!="" ||
                (Box("TitleBox").Text.Trim()!=e.Title && Box("TitleBox").Text.Trim()!=e.DisplayTitle) || Box("Number").Text!=e.Number)return;
            // Leave saved subscriptions untouched until the user explicitly saves.
            selectedSubject=new Entry{Title=e.Title,Number=e.Number,Total=match.eps,SubjectId=match.id,AirDate=match.date,Labels=ShowLabels.From(match)};
            Box("Total").Text=match.eps.ToString();
            Text("TotalHint").ToolTip=match.name+" · Bangumi #"+match.id;
        }catch(Exception){/* Lookup is optional. Resource sites remain independent. */}
    }
    void SetBusy(bool value){busy=value;Btn("Follow").IsEnabled=!busy;Btn("Update").IsEnabled=!busy;Btn("Find").IsEnabled=!busy && Grid("List").SelectedItem!=null;Btn("Stop").Visibility=value?Visibility.Visible:Visibility.Collapsed;}
    internal async void Search(Entry e,Hit avoid=null){
        if(e.Novel){OpenShelfSearch(e,true);return;}
        if(busy && Btn("Stop").Visibility!=Visibility.Visible){Status("正在检查清单，请稍后再搜索。");return;}
        if(!connectedNavigation && avoid==null && query!=null && (e.Title!=query.Title || e.Number!=query.Number)){
            posterLink=null;CancelExpansion();
        }
        if(submittingBatch){Status("请先完成或停止批量提交。");return;}
        ResetDownloadSelection();
        StopSizes();
        int id=++searchId;alternativeTo=avoid;pinHit=false;ResetReleaseSort();LayoutColumns(e.Novel);
        CloseHints();SetBusy(true);Tab=SearchPage;Status("正在并行读取公开来源…");results=null;query=e;ClearFilters();
        UI<ComboBox>("TeamFilter").ItemsSource=new[]{"全部字幕组"};UI<ComboBox>("TeamFilter").SelectedIndex=0;
        var sites=Enabled().Where(x=>x.Novel==e.Novel).ToList();
        UI<ComboBox>("Quality").Visibility=e.Novel?Visibility.Collapsed:Visibility.Visible;
        UI<ComboBox>("Quality").SelectedIndex=0;
        UI<ComboBox>("SiteFilter").ItemsSource=new[]{"全部来源"}.Concat(sites.Select(s=>s.Name)).ToList();
        UI<ComboBox>("SiteFilter").SelectedIndex=0;
        UI<ComboBox>("Order").SelectedIndex=avoid==null?5:4;
        results=new Batch();Display();
        ResolveSeason(e,id);
        Text("Notes").Text=sites.Count==0?"没有启用来源，请到「设置 → 搜索来源」开启。":String.Join("   ",sites.Select(s=>s.Name+" 查询中"));
        try{
            var jp=sites.Any(x=>x.Japanese) && !db.OfflineHints?Task.Run(()=>Subject.ForJapaneseBooks(e)):Task.FromResult(e);
            var pending=sites.Select(async src=>{
                var target=src.Japanese?await jp:e;
                if(id!=searchId || closing)return new Batch();
                return await Task.Run(()=>Source.Run(target,new[]{src},Source.Get));
            }).ToList();
            while(pending.Count>0){
                var done=await Task.WhenAny(pending);pending.Remove(done);
                if(id!=searchId || closing)return;
                var batch=await done;results.Successful+=batch.Successful;results.Hits.AddRange(batch.Hits);Hit.MergeHealth(results.Hits);results.Notes.AddRange(batch.Notes);
                releaseSizes.Apply(batch.Hits);
                if(batch.Hits.Any(h=>h.Source==GardenSizes.Site && h.SizeForSort<=1))CompleteSizes(id,e,batch);
                Text("Notes").Text=String.Join("    /    ",results.Notes)+(pending.Count==0?"":"    等待另外 "+pending.Count+" 个来源…");
                Display();
                if(!e.Novel)ReadTopPages(batch);
            }
            if(e.Novel && jp.IsCompleted && jp.Result.Title!=e.Title){
                Text("Notes").Text="日文名  "+jp.Result.Title+"   /   "+Text("Notes").Text;
            }
            RefreshReleaseChoices();
            var found=results.Hits.FirstOrDefault(h=>h.Source=="哔哩轻小说");
            if(found!=null && Book && Box("Catalog").Text=="" && Box("TitleBox").Text==e.Title)
                Box("Catalog").Text=found.Url.Substring(0,found.Url.LastIndexOf('/'))+"/catalog";
            Status("");
        }catch(Exception ex){if(id==searchId)Status(ex.Message);}finally{if(id==searchId){SetBusy(false);Display();}}
    }
}
