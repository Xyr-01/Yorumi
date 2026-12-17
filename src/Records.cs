using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

// The index is a projection of read-only scans and verified deliveries. User
// corrections and exclusions must apply to both, including a single-folder scan.
public class RemovedWork {
    public string Title {get;set;}
    public bool Novel;
    public string Scope;
    public int Season;
    public string Label {get{return Video.Join("  ·  ",Novel?"轻小说":"",Title,Scope);}}
    public override string ToString(){return Label;}
    public List<string> Keys=new List<string>();
    public List<Video> Rows=new List<Video>();
    public List<WatchMark> Marks=new List<WatchMark>();
}
public class NamedSeries {
    public string Key,Title;
    public bool Novel;
}
public class FileEdit {
    public string FileName,Title,Film,Name,SeasonName,Volume,Source,Picture,Audio;
    public bool Detached;
    public int Season,Episode;
    internal void Apply(Video row){
        if(!String.IsNullOrEmpty(Title))row.SetSeries(Title);
        row.CustomName=Name;
        if(row.IsBook){
            if(Volume!=null){row.Volume=Volume;row.Extra=null;row.VolumeHints=null;}
            return;
        }
        row.SeasonName=SeasonName;
        if(Detached){row.CatalogId=0;row.OfferedAs=null;}
        if(Season>0)row.Season=Season;
        if(!String.IsNullOrWhiteSpace(Film)){row.Ep=row.OriginalEp=0;row.Extra="剧场版："+Film;}
        else if(Episode>0){if(row.Ep!=Episode)row.OriginalEp=0;row.Ep=Episode;row.Extra=null;}
        if(Source!=null)row.Version=Source;
        row.PictureLabel=Picture;row.AudioOverride=Audio;
    }
}
public partial class Video {
    internal string CustomName,SeasonName,PictureLabel,AudioOverride;
}
public partial class Library {
    public List<RemovedWork> RemovedWorks=new List<RemovedWork>();
    public List<NamedSeries> Renamed=new List<NamedSeries>();
    public List<FileEdit> Edits=new List<FileEdit>();
    internal HashSet<string> SeriesKeys(Entry entry){
        var keys=new HashSet<string>(entry.LocalKeys);
        foreach(var link in Renamed.Where(r=>r.Novel==entry.Novel)){
            var final=Entry.Norm(link.Title);
            if(keys.Contains(link.Key))keys.Add(final);
        }
        foreach(var link in Renamed)if(link.Novel==entry.Novel && keys.Contains(Entry.Norm(link.Title)))keys.Add(link.Key);
        return keys;
    }
    internal List<Video> ApplyLibraryRules(List<Video> rows,string scannedPrefix=null){
        LibraryTitles.Resolve(this,rows);
        if(RemovedWorks.Count==0 && Renamed.Count==0 && Edits.Count==0)return rows;
        var corrections=Edits.ToDictionary(x=>x.FileName,Intake.Paths);
        var names=Renamed.ToDictionary(x=>new{x.Novel,x.Key},x=>x.Title);
        var excluded=new Dictionary<string,RemovedWork>(Intake.Paths);
        foreach(var item in RemovedWorks){
            foreach(var row in item.Rows)excluded[row.FileName]=item;
        }
        var keep=new List<Video>();
        foreach(var row in rows){
            FileEdit fix;string name;
            if(corrections.TryGetValue(row.FileName,out fix))fix.Apply(row);
            if(names.TryGetValue(new{Novel=row.IsBook,row.Key},out name))row.SetSeries(name);
            RemovedWork hidden;
            if(!excluded.TryGetValue(row.FileName,out hidden))
                hidden=RemovedWorks.FirstOrDefault(x=>x.Novel==row.IsBook && x.Keys.Contains(row.Key) &&
                    (x.Scope==null || x.Season>0 && !row.IsFilm && x.Season==Math.Max(1,row.Season)));
            if(hidden!=null){
                if(hidden.Scope==null)row.SetSeries(hidden.Title);
                hidden.Rows.RemoveAll(v=>Intake.Paths.Equals(v.FileName,row.FileName));
                hidden.Rows.Add(row);
            }else keep.Add(row);
        }
        return keep;
    }
}
partial class App {
    Action recordAction;
    bool editingRecord;
    ComboBox RemovedList{get{return UI<ComboBox>("RemovedWorks");}}
    void UpdateRemoved(){
        RemovedList.ItemsSource=db.RemovedWorks;
        RemovedList.Items.Refresh();
        RemovedList.SelectedIndex=db.RemovedWorks.Count-1;
        UI<DockPanel>("RemovedPanel").Visibility=db.RemovedWorks.Count==0?Visibility.Collapsed:Visibility.Visible;
    }
    void SetupRecords(){
        UpdateRemoved();
        Click("EditWork",()=>StartRecord(false,true));
        Click("RemoveWork",()=>StartRecord(false,false));
        Click("EditBook",()=>StartRecord(true,true));
        Click("RemoveBook",()=>StartRecord(true,false));
        BindRecordMenu(Episodes);BindRecordMenu(Volumes);
        Seasons.PreviewMouseRightButtonDown+=(s,e)=>{
            if(Current==null || Current.Rows.Count==0 || Seasons.SelectedIndex<0 || Current.Sections[Seasons.SelectedIndex].Films)return;
            PartMenu(Seasons,true);e.Handled=true;
        };
        Click("EditPart",()=>StartRecord(partBook,true,partSeason?1:2));
        Click("RemovePart",()=>StartRecord(partBook,false,partSeason?1:2));
        UI<ComboBox>("RecordScope").SelectionChanged+=delegate{if(showScope!=null)showScope();};
        UI<CheckBox>("EditAsFilm").Checked+=delegate{EditFilmFields(true);};
        UI<CheckBox>("EditAsFilm").Unchecked+=delegate{EditFilmFields(false);};
        Click("RestoreWork",()=>{
            var saved=RemovedList.SelectedItem as RemovedWork;
            if(saved==null)return;
            RestoreWork(saved);
            FinishRecords(saved.Title,saved.Rows.FirstOrDefault(),saved.Novel);
            if(saved.Novel){Tab=ShelfPage;Status("已恢复「"+saved.Title+"」。");return;}
            UI<RadioButton>("LibraryAll").IsChecked=true;
            Kinds.SelectedIndex=0;Box("Filter").Clear();Tab=LibraryPage;
            FocusWork(saved.Title);
            Status("已恢复「"+saved.Title+"」。"+(saved.Rows.Count+saved.Marks.Count==0?"重新扫描文件夹即可显示现有视频。":""));
        });
        Click("ClearHistory",()=>{
            if(liveView || db.History.Count==0)return;
            var snapshot=new HashSet<Transfer>(db.History);
            OpenRecord("清除下载记录","清除这 "+snapshot.Count+" 条本地记录？文件、qBittorrent 任务和自动入库进度都会保留。","清除记录",false,()=>{
                db.History.RemoveAll(snapshot.Contains);
                Save();if(!liveView)History();
                Status("已清除本地记录，下载任务和文件已保留。");
            });
        });
        Click("RecordCancel",CloseRecord);
        Click("RecordApply",()=>{
            if(recordAction==null)return;
            try{recordAction();CloseRecord();}
            catch(Exception ex){
                Text("RecordError").Text=ex.Message;Text("RecordError").Visibility=Visibility.Visible;
            }
        });
        UI<Border>("RecordBackdrop").MouseLeftButtonDown+=(s,e)=>{CloseRecord();e.Handled=true;};
    }
    bool partBook,partSeason;
    void BindRecordMenu(ListBox list){
        list.PreviewMouseRightButtonDown+=(s,e)=>{
            var item=ItemsControl.ContainerFromElement(list,e.OriginalSource as DependencyObject) as ListBoxItem;
            if(item==null || list==Volumes && ((BookSlot)item.DataContext).Files.Count==0)return;
            list.SelectedItem=item.DataContext;
            PartMenu(item,false);e.Handled=true;
        };
    }
    void PartMenu(FrameworkElement anchor,bool season){
        var menu=UI<Popup>("RecordMenu");
        partBook=UI<TabControl>("Tabs").SelectedIndex==ShelfPage;partSeason=season;
        Btn("EditPart").Content=season?"编辑本季":partBook?"编辑本卷":"编辑当前文件";
        Btn("RemovePart").Content=season?"移除本季":"移除当前文件";
        menu.PlacementTarget=anchor;
        menu.IsOpen=true;
    }
    void OpenRecord(string heading,string message,string apply,bool edit,Action action){
        if(recordAction!=null || choosingSubject)return;
        CloseMenus();CloseHints();
        editingRecord=edit;recordAction=action;
        Text("RecordHeading").Text=heading;
        Text("RecordHint").Text=message;
        Btn("RecordApply").Content=apply;
        Text("RecordError").Visibility=Visibility.Collapsed;
        UI<StackPanel>("EditFields").Visibility=edit?Visibility.Visible:Visibility.Collapsed;
        UI<Grid>("Workspace").IsHitTestVisible=false;
        UI<Grid>("RecordLayer").Visibility=Visibility.Visible;
        UI<ScrollViewer>("RecordScroll").ScrollToHome();
        if(edit){Box("EditTitle").Focus();Box("EditTitle").SelectAll();}
        else Btn("RecordCancel").Focus();
    }
    void RecordKey(KeyEventArgs e){
        if(UI<ComboBox>("RecordScope").IsDropDownOpen || UI<ComboBox>("EditSource").IsDropDownOpen)return;
        if(e.Key==Key.Escape){CloseRecord();e.Handled=true;}
        else if(e.Key==Key.Enter && editingRecord && !Btn("RecordCancel").IsKeyboardFocused){
            Btn("RecordApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));e.Handled=true;
        }
    }
    void CloseRecord(){
        showScope=null;
        UI<ComboBox>("RecordScope").Visibility=Visibility.Collapsed;
        recordAction=null;
        UI<Grid>("RecordLayer").Visibility=Visibility.Collapsed;
        UI<Grid>("Workspace").IsHitTestVisible=true;
        if(win.IsActive){
            if(UI<TabControl>("Tabs").SelectedIndex==LibraryPage && Current!=null)Btn("MoreWork").Focus();
            else UI<TabControl>("Tabs").Focus();
        }
    }
    void FocusWork(string title){
        var target=Works.Items.Cast<Work>().FirstOrDefault(x=>x.Title==title);
        if(target!=null){Works.SelectedItem=target;Works.ScrollIntoView(target);}
    }
    void FinishRecords(string title,Video focus,bool novel=false){
        if(!novel)MediaRecognition.Normalize(db);
        foreach(var e in db.Items.Where(x=>x.Novel==novel))e.Owned=Video.Summary(files,e);
        watched=SubscriptionSnapshot();cards.Clear();
        Save();UpdateRemoved();
        if(novel){
            works=works.Where(w=>!w.Novel).Concat(Work.Build(files.Where(v=>v.IsBook))).ToList();
            ResetShelf();
            var book=Shelf.Items.Cast<Work>().FirstOrDefault(w=>w.Title==title);
            if(book!=null){
                Shelf.SelectedItem=book;Shelf.ScrollIntoView(book);
                if(focus!=null){
                    var slot=Volumes.Items.Cast<BookSlot>().FirstOrDefault(s=>s.Files.Contains(focus));
                    if(slot!=null){Volumes.SelectedItem=slot;UI<ComboBox>("BookFormat").SelectedIndex=slot.Files.IndexOf(focus);}
                }
            }
            return;
        }
        RefreshLibraryRows(title,focus);
        if(SeasonGrid.SelectedItem!=null)MarkLabels("Air",((Airing)SeasonGrid.SelectedItem).ToEntry());
    }
    void RestoreWork(RemovedWork removed){
        if(!db.RemovedWorks.Remove(removed))return;
        var known=new HashSet<string>(files.Select(v=>v.FileName),Intake.Paths);
        files.AddRange(db.ApplyLibraryRules(removed.Rows.Where(v=>known.Add(v.FileName)).ToList()));
        foreach(var mark in removed.Marks)
            if(!db.Marks.Any(m=>m.Matches(mark.Series)))db.Marks.Add(mark);
    }
    Action showScope;
    void EditFilmFields(bool film){
        UI<StackPanel>("EditTv").Visibility=film?Visibility.Collapsed:Visibility.Visible;
        Box("EditFilm").Visibility=film?Visibility.Visible:Visibility.Collapsed;
    }
    void StartRecord(bool novel,bool edit,int requested=0){
        var work=novel?ShelfBook:Current;
        if(work==null || recordAction!=null || choosingSubject)return;
        var selected=novel?(ShelfVolume==null?null:ShelfVolume.Files.ElementAtOrDefault(Math.Max(0,UI<ComboBox>("BookFormat").SelectedIndex))):SelectedVideo;
        if(!work.Rows.Contains(selected))selected=null;
        var section=novel || Seasons.SelectedIndex<0?null:work.Sections.ElementAtOrDefault(Seasons.SelectedIndex);
        var scope=UI<ComboBox>("RecordScope");
        var choices=new List<string>{novel?"整套轻小说":"整部番剧"};
        bool hasSeason=section!=null && !section.Films && work.Rows.Any(v=>!v.IsFilm && Math.Max(1,v.Season)==section.Season);
        if(requested==1 && !hasSeason || requested==2 && selected==null)return;
        if(hasSeason)choices.Add("本季 · 第 "+section.Season+" 季");
        if(selected!=null)choices.Add("当前文件 · "+(novel?ShelfVolume.Chip:selected.DisplaySlot));
        scope.ItemsSource=choices;
        scope.SelectedIndex=requested==1?1:requested==2 || edit && selected!=null && work.Rows.Count>1?choices.Count-1:0;
        scope.Visibility=choices.Count>1?Visibility.Visible:Visibility.Collapsed;
        bool whole=false,batch=false;
        List<Video> rows=null;
        Video file=null;
        showScope=()=>{
            if(scope.SelectedIndex<0)return;
            whole=scope.SelectedIndex==0;
            batch=hasSeason && scope.SelectedIndex==1;
            file=whole?(edit && work.Rows.Count==1?selected:null):batch?null:selected;
            rows=work.Rows.Where(v=>whole || (batch?!v.IsFilm && Math.Max(1,v.Season)==section.Season:v==file)).ToList();
            var what=whole?work.Title:batch?work.Title+" · 第 "+section.Season+" 季":Path.GetFileName(file.FileName);
            Text("RecordHint").Text=edit?(file!=null?Path.GetFileName(file.FileName)+"\n":"")+
                (whole?"仅修改库内记录，保留原文件。":batch?"本季共 "+rows.Count+" 个文件。画面和音频留空时保留各集原值。":"只改当前文件的库内信息。修改作品名可将它归入其他作品。"):
                "「"+what+"」将从库中移除。保留 "+rows.Count+" 个本地文件，后续扫描会忽略已移除项。可在设置中恢复。";
            Btn("RecordApply").Content=edit?"保存":whole?(novel?"移除整套":"移除整部"):batch?"移除本季":"移除当前文件";
            Text("RecordError").Visibility=Visibility.Collapsed;
            UI<ScrollViewer>("RecordScroll").ScrollToHome();
            if(!edit)return;
            Box("EditTitle").Text=work.Title;
            UI<StackPanel>("EpisodeFields").Visibility=file!=null && !novel?Visibility.Visible:Visibility.Collapsed;
            UI<StackPanel>("BookFields").Visibility=file!=null && novel?Visibility.Visible:Visibility.Collapsed;
            UI<StackPanel>("SeasonFields").Visibility=batch?Visibility.Visible:Visibility.Collapsed;
            UI<Grid>("SpecFields").Visibility=(file!=null || batch) && !novel?Visibility.Visible:Visibility.Collapsed;
            var source=UI<ComboBox>("EditSource");
            if(batch){
                Box("BatchSeason").Text=section.Season.ToString();
                Box("SeasonName").Text=section.Name??"";
                Box("EditPicture").Clear();Box("EditAudio").Clear();
                source.ItemsSource=new[]{"不更改","BD","WEB","DVD"};source.SelectedIndex=0;
            }
            if(file==null)return;
            if(novel){
                Box("EditVolume").Text=file.Volume??"";
                Box("VolumeName").Text=file.CustomName??"";
                return;
            }
            UI<CheckBox>("EditAsFilm").IsChecked=file.IsFilm;
            EditFilmFields(file.IsFilm);
            Box("EditFilm").Text=file.IsFilm && file.Extra.StartsWith("剧场版：")?file.Extra.Substring(4):"";
            Box("EditSeason").Text=Math.Max(1,file.Season).ToString();
            Box("EditEpisode").Text=file.Ep>0?file.Ep.ToString():"";
            Box("EpisodeName").Text=file.CustomName??"";
            Box("EditPicture").Text=file.PictureLabel??Video.Picture(file.Leaf);
            Box("EditAudio").Text=file.AudioOverride??file.ShortAudio;
            source.ItemsSource=new[]{"自动","BD","WEB","DVD"};
            source.SelectedIndex=Array.IndexOf(new[]{"BD","WEB","DVD"},file.SourceMark)+1;
        };
        showScope();
        OpenRecord(edit?(novel?"编辑轻小说":"编辑番剧"):"从资源库移除",Text("RecordHint").Text,(string)Btn("RecordApply").Content,edit,()=>{
            if(scope.SelectedIndex<0)throw new Exception("请选择操作范围。");
            if(rows.Any(v=>!files.Contains(v)) || !(novel?bookRows:works).Contains(work) && work.Rows.Count>0)
                throw new Exception("媒体库已更新，请重新选择。");
            if(edit)SaveRecord(work,rows,file,whole,batch);
            else RemoveRows(work,rows,whole,batch?section.Season:0);
        });
    }
    void RemoveRows(Work work,List<Video> rows,bool whole,int season){
        string key=Entry.Norm(work.Title);
        var saved=new RemovedWork{Title=work.Title,Novel=work.Novel,Rows=rows,Season=season,
            Scope=whole?null:season>0?"第 "+season+" 季":Path.GetFileName(rows.Single().FileName)};
        var keys=new HashSet<string>();
        if(whole || season>0)keys.Add(key);
        if(whole && !work.Novel){
            foreach(var mark in db.Marks.Where(m=>m==work.Bookmark || work.MatchesSeries(m.Series) || m.Series.LocalKeys.Contains(key)).ToList()){
                keys.UnionWith(mark.Series.LocalKeys);
                db.Marks.Remove(mark);saved.Marks.Add(mark);
            }
            foreach(var j in db.Deliveries.Where(x=>Entry.Norm(x.Series)==key))keys.UnionWith(j.Owner.LocalKeys);
        }
        saved.Keys=keys.ToList();
        var targets=new HashSet<Video>(rows);
        files.RemoveAll(targets.Contains);
        db.RemovedWorks.Add(saved);
        FinishRecords(whole?null:work.Title,null,work.Novel);
        Status("已移除「"+saved.Label+"」，本地文件已保留。");
    }
    static string RenameAliases(Entry item,string title){
        return String.Join(" | ",new[]{title}.Concat(item.Names).Distinct());
    }
    void SaveRecord(Work work,List<Video> rows,Video file,bool whole,bool batch){
        string title=Box("EditTitle").Text.Trim(),key=Entry.Norm(title),oldKey=Entry.Norm(work.Title);
        if(key=="" || title.Contains("|") || title.Contains("｜"))throw new Exception("请填写一个作品名。");
        bool novel=work.Novel;
        if(key!=oldKey && (db.RemovedWorks.Any(x=>x.Novel==novel && x.Scope==null && x.Keys.Contains(key)) ||
            whole && (files.Any(v=>v.IsBook==novel && v.Key==key) ||
            !novel && db.Marks.Any(m=>m.Series.LocalKeys.Contains(key) && !m.Series.LocalKeys.Contains(oldKey)))))
            throw new Exception("已有同名作品，请换一个名称，避免合并。");
        int season=0,episode=0;
        string film=null,volume=null;
        if(batch)season=int.Parse(Entry.Num(Box("BatchSeason").Text,false));
        if(file!=null){
            if(novel){
                string number=Box("EditVolume").Text.Trim();
                if(number!=(file.Volume??""))volume=number==""?"":Entry.Num(number,true);
            }else if(UI<CheckBox>("EditAsFilm").IsChecked==true){
                film=Box("EditFilm").Text.Trim();
                if(Entry.Norm(film)=="" || film.Contains("|") || film.Contains("｜"))throw new Exception("请填写剧场版片名。");
            }else{
                season=int.Parse(Entry.Num(Box("EditSeason").Text,false));
                var value=Box("EditEpisode").Text.Trim();
                if((value!="" || file.Ep>0 || file.IsFilm) && (!int.TryParse(value,out episode) || episode<=0 || episode>9999))throw new Exception("集数请填 1 到 9999。");
            }
        }
        if(whole && title!=work.Title){
            foreach(var link in db.Renamed.Where(x=>x.Novel==novel && Entry.Norm(x.Title)==oldKey))link.Title=title;
            db.Renamed.RemoveAll(x=>x.Novel==novel && x.Key==oldKey);
            db.Renamed.Add(new NamedSeries{Key=oldKey,Title=title,Novel=novel});
            foreach(var removed in db.RemovedWorks.Where(x=>x.Novel==novel && x.Scope!=null && Entry.Norm(x.Title)==oldKey)){
                removed.Title=title;if(removed.Season>0)removed.Keys.Add(key);
            }
            foreach(var item in db.Items.Concat(db.Marks.Select(m=>m.Series)).Where(e=>e.Novel==novel && e.Names.Select(Entry.Norm).Contains(oldKey)))
                item.Title=RenameAliases(item,title);
            if(!novel)foreach(var job in db.Deliveries.Where(j=>Entry.Norm(j.Series)==oldKey)){
                job.Aliases=RenameAliases(new Entry{Title=job.Aliases??job.Series},title);
                job.Series=title;
            }
        }
        foreach(var row in rows){
            var change=db.Edits.FirstOrDefault(x=>Intake.Paths.Equals(x.FileName,row.FileName));
            if(change==null){change=new FileEdit{FileName=row.FileName};db.Edits.Add(change);}
            change.Title=title;
            if(!novel && (!whole && key!=oldKey || season>0 && season!=Math.Max(1,row.Season) || file==row && (film!=null)!=row.IsFilm))
                change.Detached=true;
            if(batch){change.Season=season;change.SeasonName=Box("SeasonName").Text.Trim();}
            if(row==file && novel){
                change.Name=Box("VolumeName").Text.Trim();
                if(volume!=null)change.Volume=volume;
            }else if(row==file){
                if(season!=Math.Max(1,row.Season))change.SeasonName=null;
                change.Season=season;change.Episode=episode;change.Film=film;
                change.Name=film==null?Box("EpisodeName").Text.Trim():null;
            }
            if(!novel && (batch || row==file)){
                string picture=Box("EditPicture").Text.Trim(),audio=Box("EditAudio").Text.Trim();
                if(!batch || picture!="")change.Picture=picture==Video.Picture(row.Leaf)?null:picture;
                if(!batch || audio!="")change.Audio=audio==row.ShortAudio?null:audio;
                var source=UI<ComboBox>("EditSource").SelectedIndex;
                if(source>0){
                    var label=new[]{"","BD","WEB / TV","DVD"}[source];
                    if(row.Version!=label)change.Source=label;
                }else if(!batch && change.Source!=null){
                    change.Source=null;row.Version=Video.LocalMedium(row.Leaf,row.Arc);
                }
            }
            change.Apply(row);
        }
        FinishRecords(title,file??rows.FirstOrDefault(),novel);
        Status("已更新「"+title+"」的库内信息。");
    }
}
