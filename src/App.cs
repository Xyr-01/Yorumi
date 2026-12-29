using System;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Collections.Generic;
using System.Threading.Tasks;
using Forms=System.Windows.Forms;

partial class App {
    internal Window win;
    internal Library db;
    internal List<Video> files=new List<Video>();
    string path;
    internal T UI<T>(string name) where T:class{return (T)win.FindName(name);}
    TextBox Box(string name){return UI<TextBox>(name);}
    TextBlock Text(string name){return UI<TextBlock>(name);}
    DataGrid Grid(string name){return UI<DataGrid>(name);}
    Button Btn(string name){return UI<Button>(name);}
    bool Book{get{return UI<RadioButton>("Book").IsChecked==true;}}
    internal const int LibraryPage=0,CalendarPage=1,SearchPage=2,ShelfPage=3,WatchPage=4,DownloadPage=5,SettingsPage=6;
    Entry selectedSubject;
    int Tab{set{UI<TabControl>("Tabs").SelectedIndex=value;}}
    void Status(string s){Text("Status").Text=s;}
    void Click(string name,Action act){Btn(name).Click+=delegate{try{act();}catch(Exception ex){Status(ex.Message);}};}
    internal App(string file){
        path=file;db=Library.Read(path);
        int removed=Work.Migrate(db);
        var changed=Intake.Restore(db);
        changed|=MediaRecognition.Repair(db);
        db.Inventory=db.ApplyLibraryRules(db.Inventory);
        changed|=LibraryMovies.Sync(db,Enumerable.Empty<Entry>());
        changed|=MediaRecognition.Normalize(db);
        if(changed && File.Exists(path)){
            foreach(var item in db.Items)item.Owned=Video.Summary(db.Inventory,item);
            db.Save(path);
        }
        files=db.Inventory;
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))win=(Window)XamlReader.Load(stream);
        win.Title="Yorumi   ·   "+BuildInfo.Version;
        foreach(string name in new[]{"Works","Shelf","SeasonGrid"})PosterWall.Install(UI<ListBox>(name));
        SetupMark();
        var bounds=SystemParameters.WorkArea;
        win.MinWidth=Math.Min(win.MinWidth,bounds.Width);
        win.MinHeight=Math.Min(win.MinHeight,bounds.Height);
        win.Width=Math.Min(bounds.Width,Math.Max(win.MinWidth,bounds.Width*.91));
        win.Height=Math.Min(bounds.Height,Math.Max(win.MinHeight,bounds.Height*.92));
        win.WindowState=WindowState.Maximized;
        SetupLayout();
        UI<RadioButton>("Book").Checked+=delegate{Mode();};
        UI<RadioButton>("Anime").Checked+=delegate{Mode();};
        Click("Add",Add); Click("Scan",Scan); Click("Choose",Choose);
        Click("Load",()=>{var item=Selected();if(item.Novel){OpenShelfSearch(item,false);return;}Fill(item);Tab=SearchPage;Box("TitleBox").Focus();Box("TitleBox").SelectAll();});
        Click("Remove",delegate{
            var e=Selected();
            if(MessageBox.Show(win,"将「"+e.Title+"」"+e.Label+" 移出追更清单？媒体文件会保留。","移出清单",MessageBoxButton.YesNo)==MessageBoxResult.Yes){
                db.Items.Remove(e);Save();Status("已移出清单。");
            }
        });
        OnItemDoubleClick(Grid("List"),()=>Btn("Find").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
        SetupTheme();StartFeatures();SetupUpdates();SetupFacets();Refresh();InitLibrary();SetupCovers();SetupSuggestions();SetupCalendar();SetupDiscovery();SetupShelf();
        Click("AddWatch",()=>{Tab=SearchPage;Btn("ClearQuery").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));});
        SetupMetadata();
        Status(removed>0?"已用旧索引整理媒体库，隐藏 "+removed+" 条附属文件记录。没有修改原文件。":"");
    }
    partial void StartFeatures();
    void Refresh(){
        RefreshWatchRows();
        ShowWebState();
        if(query!=null && Chosen!=null)UpdateFollowCaption();
        Text("AutoState").Text=db.Auto?"自动检查已开启":"自动检查已关闭";
        UI<StackPanel>("Empty").Visibility=db.Items.Count==0?Visibility.Visible:Visibility.Collapsed;
    }
    void Save(){
        // Critical saves also include any pending preferences.
        preferenceTimer.Stop();
        try{db.Save(path);}catch{db=Library.Read(path);files=db.Inventory;Rebuild();Refresh();throw;}
        Refresh();
        RefreshSubscriptions();
    }
    void Mode(){
        CloseHints();ClearMatches();
        Text("NumberLabel").Text=Book?"卷":"季";
        Text("TitleLabel").Text=Book?"书名　·　可直接输入「书名 第7卷」，别名用 | 分隔":"番剧名　·　中日文名或别名用 | 分隔";
        Btn("Add").Content=Book?"＋ 订阅此卷":"＋ 加入等 BD";
        UI<StackPanel>("TotalBox").Visibility=UI<CheckBox>("Soft").Visibility=Book?Visibility.Collapsed:Visibility.Visible;
        UI<DockPanel>("CatalogBox").Visibility=Visibility.Collapsed;
        Box("Catalog").Clear();
        Text("QueryHint").Text=Book?"输入书名或书名和卷号":"输入番剧名、轻小说名或别名";
        Btn("Picker").ToolTip=Book?"从 Bangumi 选择书目":"从 Bangumi 选季并填入集数";
        Box("TitleBox").Clear();Box("Number").Text="1";Box("Total").Clear();
    }
    internal Entry Input(){
        string title=Box("TitleBox").Text.Trim(),number=Box("Number").Text;
        string normalized=title.Normalize(System.Text.NormalizationForm.FormKC);
        var chosen=selectedSubject;
        if(!Book && chosen!=null && title==chosen.DisplayTitle && number==chosen.Number)title=chosen.Title;
        string bookTitle;
        string volume=BookNumber.Split(normalized,Book,out bookTitle);
        if(volume!=null){
            number=volume;
            title=bookTitle;
            if(!Book)UI<RadioButton>("Book").IsChecked=true;
            Box("Number").Text=number;Box("TitleBox").Text=title;
        }else if(!Book && !title.Contains("|") && !title.Contains("｜")){
            var named=System.Text.RegularExpressions.Regex.Match(normalized,@"(?i)(?:\s+S(?:eason\s*)?\d{1,2}|第\s*[一二三四五六七八九十\d]+\s*[季期])$");
            if(named.Success && named.Index>0){
                number=Video.GetSeason(named.Value).ToString();
                title=normalized.Substring(0,named.Index).Trim();Box("Number").Text=number;Box("TitleBox").Text=title;
            }
        }
        if(Entry.Norm(title)=="")throw new Exception("请先输入作品名。");
        int total=0;
        if(!Book && Box("Total").Text!="" && (!int.TryParse(Box("Total").Text,out total)||total<1||total>9999))throw new Exception("总集数请填 1 到 9999。");
        var e=new Entry{Title=title,Number=Entry.Num(number,Book),Total=total,Novel=Book,Soft=!Book && UI<CheckBox>("Soft").IsChecked==true};
        if(!Book && selectedSubject!=null && selectedSubject.SubjectId>0 && e.Title==selectedSubject.Title && e.Number==selectedSubject.Number){
            e.SubjectId=selectedSubject.SubjectId;e.AirDate=selectedSubject.AirDate;e.Labels=selectedSubject.Labels;
        }
        if(Book)e.Catalog=Bili.Clean(Box("Catalog").Text);
        e.Owned=Video.Summary(files,e);
        return e;
    }
    internal void Add(){
        var item=db.Put(Input());Save();SelectSubscription(item);Status("已保存「"+item.Title+"」"+item.Label+" · "+item.Want+"　"+item.Owned);
    }
    Entry Selected(){var e=Grid("List").SelectedItem as Entry;if(e==null)throw new Exception("请先在清单中选中作品。");return e;}
    void Fill(Entry e){
        UI<RadioButton>(e.Novel?"Book":"Anime").IsChecked=true;
        applying=true;
        try{
            selectedSubject=e;
            Box("Catalog").Text=e.Catalog??"";
            Box("Number").Text=e.Number;Box("TitleBox").Text=e.DisplayTitle;
            Box("TitleBox").ToolTip=e.Title==e.DisplayTitle?null:e.Title;
            Box("Total").Text=e.Total==0?"":e.Total.ToString();
            UI<CheckBox>("Soft").IsChecked=e.Soft;
        }finally{applying=false;}
        Status("");
    }
    internal void Import(string folder,List<Video> found,int skipped){
        string prefix=folder.TrimEnd('\\')+"\\";
        found=db.ApplyLibraryRules(Intake.ClassifyScan(db,found),skipped==0?prefix:null);
        var opened=files.Where(v=>v.LastOpen>0).GroupBy(v=>v.FileName,StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g=>g.Key,g=>g.Max(v=>v.LastOpen),StringComparer.OrdinalIgnoreCase);
        foreach(var row in found){
            long ticks;if(opened.TryGetValue(row.FileName,out ticks))row.LastOpen=ticks;
        }
        var keep=files.Where(v=>skipped>0 || !v.FileName.StartsWith(prefix,StringComparison.OrdinalIgnoreCase));
        db.Inventory=files=found.Concat(keep).GroupBy(x=>x.FileName,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).ToList();
        LibraryMovies.Sync(db,subjectLabels.Values.Concat(cachedLabels));
        MediaRecognition.Normalize(db);
        if(!db.Folders.Any(r=>prefix.StartsWith(r.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase)))db.Folders.Add(folder);
        foreach(var item in db.Items)item.Owned=Video.Summary(files,item);
        Save();Rebuild();
    }
    [STAThread] public static int Main(string[] args){
        try{
            if(args.Length>0 && args[0]=="--apply")return Upgrade.Apply(args);
            using(var single=new System.Threading.Mutex(false,"Local\\Yorumi-"+System.IO.Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory).ToUpperInvariant().GetHashCode())){
                try{if(!single.WaitOne(0)){MessageBox.Show("此目录下的 Yorumi 已在运行。");return 1;}}
                catch(System.Threading.AbandonedMutexException){ /* ownership transferred after a crash */ }
                var application=new Application();
                var database=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Data","library.xml");
                if(!Library.Prepare(database,message=>MessageBox.Show(message,"恢复本地媒体库",
                    MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes))return 0;
                var a=new App(database);
                a.win.ContentRendered+=delegate{Upgrade.Ready(args);};
                return application.Run(a.win);
            }
        }catch(Exception ex){MessageBox.Show(ex.Message,"Yorumi 启动错误");return 1;}
    }
}
