using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Linq;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

public class Transfer {
    public string Folder {get;set;}
    [System.Xml.Serialization.XmlIgnore] public bool Complete,Stopped;
    [System.Xml.Serialization.XmlIgnore] public Delivery Job;
    public string DisplayState {get{return Job!=null && !Job.Imported && Job.Note!=null?Job.Note:State;}}
    public string Hash {get;set;}
    public string Team {get;set;}
    public string Kind {get;set;}
    public string Format {get;set;}
    public string ListedEpisodes {get;set;}
    public bool WithoutRelease {get{return String.IsNullOrWhiteSpace(Team) && String.IsNullOrWhiteSpace(Kind);}}
    public string Series {get;set;}
    public string Heading {get{
        return String.IsNullOrWhiteSpace(Series)?Title:new Entry{Title=Series}.DisplayTitle;
    }}
    public string EpisodeLine {get{
        var hit=new Hit{Episode=String.IsNullOrEmpty(ListedEpisodes)?Episode:(Episode??"").Replace("集未知",ListedEpisodes)};
        string season=Hit.CleanField(Season);
        if(season!="" && hit.SeasonLabel=="" && System.Text.RegularExpressions.Regex.IsMatch(season,@"^\d+$"))
            return Video.Join("  ","第 "+season+" 季",hit.EpisodeLine);
        return hit.EpisodeLine;
    }}
    public string SeedLine {get{
        if(String.IsNullOrWhiteSpace(Seeds) || Seeds=="—" || Seeds=="— / —")return "";
        return "做种 "+Seeds.Replace("— / ","").Replace(" / —","");
    }}
    public string SeedHint {get{return SeedLine==""?null:Seeds.StartsWith("— / ")?"发布站上报的做种人数":Seeds.EndsWith(" / —")?"已连接的做种人数":"已连接 / 已知做种人数";}}
    public string Detail {get{
        return Video.Join("\n",Title,Video.Join("   ·   ",EpisodeLine,Team,Kind),Format,DisplayState,Folder);
    }}
    // Match by immutable info hash. Never infer the owner from a title that
    // another client may have changed. Keep live status and raw names intact.
    internal static void AttachHistory(IEnumerable<Transfer> live,IEnumerable<Transfer> history){
        var known=new Dictionary<string,Transfer>();
        foreach(var item in history){
            if(item.Private || String.IsNullOrWhiteSpace(item.Series))continue;
            string key=Hit.Digest(item.Hash);
            if(key!=null && !known.ContainsKey(key))known.Add(key,item);
        }
        foreach(var row in live){
            Transfer h;
            string key=Hit.Digest(row.Hash);
            if(row.Private || key==null || !known.TryGetValue(key,out h))continue;
            row.Series=h.Series;row.Season=h.Season;row.Episode=h.Episode;
            row.Team=h.Team;row.Kind=h.Kind;row.Format=h.Format;row.ListedEpisodes=h.ListedEpisodes;
        }
    }
    public string Season {get;set;}
    public string Episode {get;set;}
    public bool Private {get;set;}
    public string Seeds {get;set;}
    public string Title {get;set;}
    public string State {get;set;}
    public string Percent {get;set;}
    public string Speed {get;set;}
}
public partial class QB {
    public static string Locate(string file){
        string root=AppDomain.CurrentDomain.BaseDirectory;
        return new[]{file,BuildInfo.Full?BuildInfo.ClientExe:null,Path.Combine(root,"qBittorrent","qbittorrent.exe"),Path.Combine(root,"qbittorrent.exe"),
            Path.GetFullPath(Path.Combine(root,@"..\qBittorrent\qbittorrent.exe")),Path.Combine(Path.GetPathRoot(root),"qBittorrent","qbittorrent.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"qBittorrent","qbittorrent.exe")}.FirstOrDefault(x=>!String.IsNullOrEmpty(x) && File.Exists(x));
    }
    public static ProcessStartInfo Command(string exe,string target,string savePath=null,bool direct=false){
        if(exe==null || !File.Exists(exe) || !String.Equals(Path.GetFileName(exe),"qbittorrent.exe",StringComparison.OrdinalIgnoreCase))throw new Exception("请在「下载」选择 qbittorrent.exe。");
        bool embedded=BuildInfo.Bundled(exe,BuildInfo.ClientExe);
        string testProfile=embedded?BundledClient.Profile:null;
        string portable=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"QBProfile");
        if(testProfile==null && Directory.Exists(portable))testProfile=portable;
        string args=testProfile==null?"":"--profile=\""+testProfile+"\" ";
        if(embedded)args+="--no-splash ";
        if(target!=null){
            if(target.Contains("\"") || !(target.EndsWith(".torrent",StringComparison.OrdinalIgnoreCase) && File.Exists(target) || System.Text.RegularExpressions.Regex.IsMatch(target,@"^magnet:\?xt=urn:btih:[a-fA-F0-9]{40}$")))throw new Exception("无效下载项。");
            if(!String.IsNullOrWhiteSpace(savePath)){
                if(!RegexPath(savePath))throw new Exception("下载盘未连接或路径无效，请到「下载」更改目录。");
                args+="--save-path=\""+savePath.TrimEnd('\\')+"\" ";
            }
            args+="--skip-dialog="+(direct?"true --add-stopped=false":"false")+" \""+target+"\"";
        }
        return new ProcessStartInfo(exe,args){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe),
            WindowStyle=direct?ProcessWindowStyle.Hidden:ProcessWindowStyle.Normal};
    }
    static bool RegexPath(string path){
        return System.Text.RegularExpressions.Regex.IsMatch(path,@"^[A-Za-z]:\\[^""\r\n]+$") && Directory.Exists(Path.GetPathRoot(path)) && !File.Exists(path);
    }
    readonly CookieContainer session=new CookieContainer();
    readonly string host;
    public QB(int port){if(port<=0||port>65535)throw new Exception("端口无效");host="http://127.0.0.1:"+port;}
    string Request(string route,string body=null){
        var req=(HttpWebRequest)WebRequest.Create(host+"/api/v2/"+route);
        req.Proxy=null;req.AllowAutoRedirect=false;req.CookieContainer=session;req.Referer=host+"/";req.Timeout=4500;req.ReadWriteTimeout=4500;
        if(body!=null){
            req.Method="POST";req.ContentType="application/x-www-form-urlencoded";
            var data=Encoding.UTF8.GetBytes(body);
            using(var stream=req.GetRequestStream())stream.Write(data,0,data.Length);
        }
        using(var res=(HttpWebResponse)req.GetResponse())
        using(var reader=new StreamReader(res.GetResponseStream())){
            if(route=="auth/login" && res.StatusCode==HttpStatusCode.NoContent && res.Cookies.Count>0)return "Ok.";
            if(res.StatusCode!=HttpStatusCode.OK)throw new Exception("Web UI 未返回成功状态。");
            return reader.ReadToEnd();
        }
    }
    public void Login(string name,string pwd){
        if(pwd!="" && Request("auth/login","username="+Uri.EscapeDataString(name)+"&password="+Uri.EscapeDataString(pwd)).Trim()!="Ok.")throw new Exception("Web UI 登录失败，请检查账号密码。");
    }
    public void Logout(){
        try{Request("auth/logout","");}catch(WebException){}
    }
    public class Row {
        public string hash,name,state,save_path;
        public double progress;
        public long dlspeed;
        public int? num_seeds,num_complete;
        public bool isPrivate;
    }
    public static List<Transfer> Parse(string json){
        var labels=new Dictionary<string,string>{{"stalledDL","卡住 · 无下载速度"},{"metaDL","获取元数据"},{"downloading","下载中"},{"forcedDL","强制下载"},{"queuedDL","排队中"},{"pausedDL","暂停"},{"stoppedDL","已停止"},{"checkingDL","校验中"},{"error","错误"},{"missingFiles","文件丢失"},{"uploading","做种中"},{"stalledUP","已完成 · 等待上传"},{"stoppedUP","已完成"},{"pausedUP","已完成"}};
        return new JavaScriptSerializer{MaxJsonLength=16000000}.Deserialize<Row[]>(json).Select(x=>new Transfer{Hash=x.hash,Title=x.name,Private=x.isPrivate,Folder=x.save_path,
            Stopped=x.state.StartsWith("stopped") || x.state.StartsWith("paused"),
            Complete=x.progress>=1 && (x.state=="uploading" || x.state=="stalledUP" || x.state=="queuedUP" || x.state=="pausedUP" || x.state=="stoppedUP" || x.state=="forcedUP"),
            Seeds=(x.num_seeds>=0?x.num_seeds.ToString():"—")+" / "+(x.num_complete>=0?x.num_complete.ToString():"—"),State=labels.ContainsKey(x.state)?labels[x.state]:x.state,Percent=x.progress.ToString("P1"),Speed=Hit.FormatBytes(x.dlspeed)+"/s"}).OrderByDescending(x=>x.State.StartsWith("卡住")).ToList();
    }
    public List<Transfer> List(){return Parse(Request("torrents/info"));}
}
partial class App {
    QB remote;
    string client;
    bool loading,liveView;
    DispatcherTimer polling=new DispatcherTimer{Interval=TimeSpan.FromSeconds(10)};
    readonly Dictionary<string,Torrent> previews=new Dictionary<string,Torrent>();
    readonly Dictionary<string,Task<Torrent>> fetching=new Dictionary<string,Task<Torrent>>();
    async Task<Torrent> FetchFiles(Hit h){
        Torrent cached;
        string key=h.CacheKey;
        if(previews.TryGetValue(key,out cached))return Torrent.Matching(h,cached);
        Task<Torrent> request;
        if(!fetching.TryGetValue(h.Torrent,out request)){
            request=Task.Run(()=>{var t=Torrent.Fetch(h);var details=t.Details;return t;});
            fetching[h.Torrent]=request;
        }
        try{
            var meta=Torrent.Matching(h,await request);
            if(previews.Count>=12)previews.Clear();
            previews[key]=meta;return meta;
        }finally{
            Task<Torrent> active;
            if(fetching.TryGetValue(h.Torrent,out active) && active==request)fetching.Remove(h.Torrent);
        }
    }
    Torrent shownFiles;
    int previewId;
    string TorrentDir{get{return Path.Combine(Path.GetDirectoryName(path),"Torrents");}}
    void FitTransferEmpty(){
        var height=UI<Grid>("TransferContent").ActualHeight;
        bool actions=height>=96 && Grid("Transfers").Items.Count==0;
        UI<Border>("TransferMark").Visibility=height>=206?Visibility.Visible:Visibility.Collapsed;
        Text("TransferHint").Visibility=height>=133?Visibility.Visible:Visibility.Collapsed;
        UI<StackPanel>("TransferEmptyActions").Visibility=actions?Visibility.Visible:Visibility.Collapsed;
        Btn("NewDownload").Visibility=actions?Visibility.Collapsed:Visibility.Visible;
    }
    void TransferControls(){
        bool any=Grid("Transfers").Items.Count>0,pending=db.Deliveries.Any(item=>!item.Imported);
        UI<DockPanel>("TransferHeader").Visibility=any || pending || liveView?Visibility.Visible:Visibility.Collapsed;
        Btn("CheckDownloads").Visibility=pending?Visibility.Visible:Visibility.Collapsed;
        Btn("ClearHistory").Visibility=!liveView && any?Visibility.Visible:Visibility.Collapsed;
        Btn("RefreshQB").Content=liveView?"刷新任务":"实时任务";
        Text("TransferHint").Text=liveView?"已连接 qBittorrent，新任务会自动出现在这里":
            pending?"仍有下载等待入库，可点击「检查入库」核对":"在这里查看番剧下载和已保存的电子书";
        FitTransferEmpty();
    }
    void SetupTransferLayout(){
        var body=UI<DockPanel>("TransferBody");
        var route=UI<Expander>("TransferOptions");var login=UI<Expander>("WebOptions");
        // Preserve the task area on short windows. Opening one panel never clears the other panel's input.
        route.Expanded+=delegate{if(body.ActualHeight<650)login.IsExpanded=false;};
        login.Expanded+=delegate{if(body.ActualHeight<650)route.IsExpanded=false;};
        body.SizeChanged+=delegate{
            if(body.ActualHeight<650 && login.IsExpanded && route.IsExpanded)
                (login.IsKeyboardFocusWithin?route:login).IsExpanded=false;
        };
        body.IsVisibleChanged+=delegate{if(body.IsVisible)TransferControls();};
        Btn("CheckDownloads").IsEnabledChanged+=delegate{if(Btn("CheckDownloads").IsEnabled)TransferControls();};
        UI<Grid>("TransferContent").SizeChanged+=delegate{FitTransferEmpty();};
    }
    void SetupDownloads(){
        SetupRoutes();SetupDeliveryMonitor();SetupTransferLayout();
        Click("ToggleRaw",()=>ShowReleaseNotes(Box("Description").Visibility!=Visibility.Visible));
        Click("NewDownload",()=>{Tab=SearchPage;Box("TitleBox").Focus();Box("TitleBox").SelectAll();});
        Click("DownloadAnime",()=>Btn("NewDownload").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
        Click("DownloadNovel",()=>{Tab=ShelfPage;FocusShelfSearch();});
        Box("Destination").TextChanged+=delegate{Text("DestinationHint").Text=Box("Destination").Text;};
        Box("Destination").Text=db.DownloadPath;
        var confirm=UI<CheckBox>("ConfirmDownload");
        confirm.IsChecked=db.ConfirmDownload;
        confirm.Click+=delegate{
            try{db.ConfirmDownload=confirm.IsChecked==true;Save();Status(db.ConfirmDownload?"下载前会在 qBittorrent 确认。":"点击下载会直接提交给 qBittorrent。");}
            catch(Exception ex){Status(ex.Message);}
        };
        Click("PickDest",delegate{
            using(var picker=new System.Windows.Forms.FolderBrowserDialog{Description="选择下载根目录，程序会按番名和季度归档",ShowNewFolderButton=false}){
                if(picker.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
                string dest=picker.SelectedPath;
                Intake.CheckPath(dest);
                Box("Destination").Text=db.DownloadPath=dest;Save();Status("下载位置已更新。");
            }
        });
        client=QB.Locate(db.QB);Box("Port").Text=db.Port.ToString();
        Action displayClient=()=>{
            bool ready=!String.IsNullOrWhiteSpace(client) && File.Exists(client);
            Btn("UseBuiltinQB").Visibility=BuildInfo.Full && !OwnClient && File.Exists(BuildInfo.ClientExe)?Visibility.Visible:Visibility.Collapsed;
            UI<Expander>("WebOptions").Visibility=OwnClient?Visibility.Collapsed:Visibility.Visible;
            Text("QBState").Text=OwnClient?"点击「实时任务」连接内置下载器，退出 Yorumi 后下载仍可继续。":"连接本机 Web UI 可查看实时进度。";
            Text("QBPath").Text=OwnClient?"内置 qBittorrent":ready?client:"尚未选择 qBittorrent，可用网盘或其他应用";
            Btn("StartQB").Content=ready?"打开 qBittorrent":"获取 qBittorrent";
            Btn("StartQB").ToolTip=ready?client:"打开 qBittorrent 官方下载页面";
        };
        displayClient();
        win.Loaded+=delegate{ReconnectClient();};
        Click("UseBuiltinQB",()=>{DisconnectRemote();db.QB=null;Save();client=QB.Locate(null);displayClient();});
        Click("ManageQB",ChangeTask);
        Grid("Transfers").SelectionChanged+=delegate{UpdateTaskAction();};
        Click("BrowseQB",delegate{
            var picker=new OpenFileDialog{Title="选择 qBittorrent",Filter="qBittorrent|qbittorrent.exe"};
            if(picker.ShowDialog(win)!=true)return;
            QB.Command(picker.FileName,null);
            DisconnectRemote();db.QB=picker.FileName;Save();client=picker.FileName;displayClient();
        });
        Click("StartQB",()=>{
            if(OwnClient){OpenClient(true);return;}
            if(File.Exists(client))using(Process.Start(QB.Command(client,null))){}
            else Open("https://www.qbittorrent.org/download");
        });
        Click("History",History);
        Click("Preview",Preview);
        Click("SaveTorrent",()=>ActionFor("save"));
        Click("CopyMagnet",()=>ActionFor("copy"));
        Click("Magnet",()=>ActionFor("quark"));
        Click("Connect",()=>RefreshRemote(true));
        Click("RefreshQB",()=>{
            if(remote!=null){RefreshRemote(false);return;}
            if(OwnClient){OpenClient(false);return;}
            UI<Expander>("WebOptions").IsExpanded=true;
            Text("QBState").Text="连接本机 Web UI 后可查看实时进度。";
            UI<PasswordBox>("Password").Focus();
        });
        Click("Disconnect",DisconnectRemote);
        polling.Tick+=delegate{if(liveView && remote!=null && UI<TabControl>("Tabs").SelectedIndex==DownloadPage)RefreshRemote(false);};
        win.Closed+=delegate{DisconnectRemote();};
        UI<ComboBox>("PartsFilter").SelectionChanged+=delegate{FilterParts();};
        Grid("Parts").SelectionChanged+=delegate{
            var part=Grid("Parts").SelectedItem as Torrent.Part;
            if(part!=null){Text("FileStatus").Text=part.Label+"  ·  "+part.Size;Text("FileStatus").ToolTip=part.Name;}
        };
        History();
    }
    async void DisconnectRemote(){
        var current=remote;remote=null;History();UI<PasswordBox>("Password").Clear();
        Text("QBState").Text="已断开，不再读取任务。";
        if(current!=null){try{await Task.Run(()=>current.Logout());}catch(Exception){}}
    }
    void History(){
        liveView=false;polling.Stop();UpdateTaskAction();
        Btn("History").Visibility=Visibility.Collapsed;
        Btn("ClearHistory").IsEnabled=db.History.Count>0;
        Text("TransferEmpty").Text="还没有下载记录";
        var byHash=db.Deliveries.Where(j=>!String.IsNullOrEmpty(j.Hash)).ToLookup(j=>j.Hash);
        foreach(var t in db.History)t.Job=byHash[Hit.Digest(t.Hash)].FirstOrDefault();
        Grid("Transfers").ItemsSource=db.History;Grid("Transfers").Items.Refresh();
        Text("TransferTitle").Text="下载记录  ·  "+db.History.Count+" 项";
        TransferControls();
    }
    async void RefreshRemote(bool login){
        if(loading)return;
        loading=true;Btn("Connect").IsEnabled=Btn("RefreshQB").IsEnabled=false;
        try{
            Btn("History").Visibility=Visibility.Visible;
            liveView=true;Text("QBState").Text="正在读取本机 qBittorrent…";
            if(Grid("Transfers").Items.Count==0){
                Text("TransferEmpty").Text="正在读取实时任务…";
                Text("TransferTitle").Text="qBittorrent";
            }
            TransferControls();
            if(Grid("Transfers").Items.Count==0)Text("TransferHint").Text="可随时返回本地下载记录";
            if(login){
                int port;if(!int.TryParse(Box("Port").Text,out port))throw new Exception("请填写端口");
                var api=new QB(port);string account=Box("Account").Text;
                var field=UI<PasswordBox>("Password");string password=field.Password;field.Clear();
                await Task.Run(()=>api.Login(account,password));password=null;
                if(!liveView || closing)return;
                remote=api;db.Port=port;
            }
            var current=remote;var rows=await Task.Run(()=>current.List());
            if(!liveView || remote!=current || closing)return;
            var previous=Grid("Transfers").SelectedItem as Transfer;
            Transfer.AttachHistory(rows,db.History);
            Grid("Transfers").ItemsSource=rows;
            var selected=previous==null?null:Hit.Digest(previous.Hash);
            if(selected!=null)Grid("Transfers").SelectedItem=rows.FirstOrDefault(r=>Hit.Digest(r.Hash)==selected);
            Text("TransferTitle").Text="qBittorrent  ·  "+rows.Count+" 项";
            Text("TransferEmpty").Text="qBittorrent 当前没有任务";
            TransferControls();
            Text("QBState").Text=(OwnClient?"内置下载器":"已连接")+" · 每 10 秒刷新　"+DateTime.Now.ToString("HH:mm:ss");
            UpdateTaskAction();
            var acknowledged=ReconcileWeekly(rows);
            if(login && acknowledged==0)Save();
            if(acknowledged>0)Status("已按资源标识核对 "+acknowledged+" 个追更任务。");
            polling.Start();
        }catch(Exception ex){
            remote=null;polling.Stop();History();
            Text("QBState").Text=(OwnClient?"内置下载器已断开，点击「实时任务」重新连接。":"未连接。请在 qBittorrent 开启本机 Web UI 并核对端口及密码。")+ex.Message;
        }finally{loading=false;Btn("Connect").IsEnabled=Btn("RefreshQB").IsEnabled=true;}
    }
    void ResetPreview(){
        ++previewId;
        var h=Chosen;
        bool can=h.Torrent!=null;
        foreach(string action in new[]{"CopyMagnet","Magnet","SystemMagnet","PikPak","UseTorBox"})
            Btn(action).IsEnabled=h.CanDownload && !h.Private && !h.Inconsistent;
        Btn("SendQB").IsEnabled=h.CanDownload && !h.Inconsistent;
        Btn("SaveTorrent").IsEnabled=Btn("Preview").IsEnabled=can;
        Btn("Preview").Visibility=can && !query.Novel?Visibility.Visible:Visibility.Collapsed;
        CloseParts();
        Btn("Preview").Content="预览文件清单";
        Text("FileStatus").Text=DownloadTip(h);
        Text("FileStatus").ToolTip=Text("FileStatus").Text;
        if(can && h.Manifest!=null)Btn("Preview").ToolTip="已核对 · "+h.Manifest.MainCount+" 个正片文件，"+h.Manifest.SubtitleCount+" 个字幕文件";
        else Btn("Preview").ToolTip=null;
    }
    void CloseParts(){
        shownFiles=null;Grid("Parts").ItemsSource=null;
        UI<ComboBox>("PartsFilter").Visibility=Text("PartsEmpty").Visibility=Grid("Parts").Visibility=Visibility.Collapsed;
        ShowReleaseNotes(query!=null && query.Novel);
    }
    void ShowReleaseNotes(bool original){
        bool novel=query!=null && query.Novel;
        Btn("ToggleRaw").Visibility=novel?Visibility.Collapsed:Visibility.Visible;
        Btn("ToggleRaw").Content=original?"返回摘要":"原始发布信息";
        Text("FileHeading").Text=novel?"本卷预览":original?"原始发布信息":"版本说明";
        Text("FileHeading").ToolTip=null;
        Box("Description").Visibility=original?Visibility.Visible:Visibility.Collapsed;
        var notes=UI<ScrollViewer>("ReleaseNotes");
        notes.Visibility=original?Visibility.Collapsed:Visibility.Visible;
        if(original)Box("Description").ScrollToHome();else notes.ScrollToHome();
    }
    void ShowParts(Torrent t){
        Btn("ToggleRaw").Visibility=UI<ScrollViewer>("ReleaseNotes").Visibility=Box("Description").Visibility=Visibility.Collapsed;
        Grid("Parts").Visibility=Visibility.Visible;
        var selector=UI<ComboBox>("PartsFilter");
        selector.Visibility=Visibility.Visible;
        if(shownFiles!=t)selector.SelectedIndex=0;
        shownFiles=t;FitInfo(true);FilterParts();
        Btn("Preview").Content="返回版本说明";
    }
    void FilterParts(){
        if(shownFiles==null)return;
        int n=UI<ComboBox>("PartsFilter").SelectedIndex;
        var t=shownFiles;
        var parts=t.Files.Where(p=>n==0 || n==1 && p.Main || n==2 && p.Kind=="字幕" ||
            n==3 && p.Kind=="视频" && !p.Main || n==4 && p.Kind=="其他")
            .OrderBy(p=>p.Main?0:p.Kind=="字幕"?1:p.Kind=="视频"?2:3).ToList();
        Grid("Parts").ItemsSource=parts;
        if(parts.Count>0)Grid("Parts").ScrollIntoView(parts[0]);
        Text("PartsEmpty").Visibility=parts.Count==0?Visibility.Visible:Visibility.Collapsed;
        Text("FileHeading").Text=(n==0?"文件清单":"已筛选")+"  "+parts.Count+
            " 个  ·  "+Hit.FormatBytes(parts.Sum(x=>x.Length))+(n==2 && t.Details.Caption!=null?"  ·  "+t.Details.Caption:"");
        Text("FileHeading").ToolTip=Text("FileHeading").Text;
        Text("FileStatus").Text=t.Files.Count+" 个文件  ·  正片 "+t.Details.MainCount+"  ·  字幕 "+t.Details.SubtitleCount;
        Text("FileStatus").ToolTip=t.Details.Coverage+"\n"+t.Report+"\n"+db.DownloadPath;
    }
    void Preview(){
        pinHit=true;
        if(Grid("Parts").Visibility==Visibility.Visible){
            CloseParts();FitInfo(true);
            Btn("Preview").Content="预览文件清单";
            Text("FileStatus").Text=DownloadTip(Chosen);Text("FileStatus").ToolTip=Text("FileStatus").Text;
        }else ActionFor("preview");
    }
    async void ActionFor(string action){
        var h=Chosen;if(h==null)return;
        int id=++previewId;
        try{
            Torrent meta=null;
            if(h.Torrent!=null){
                Text("FileStatus").Text="正在读取种子文件表…";Btn("Preview").IsEnabled=Btn("SaveTorrent").IsEnabled=false;
                meta=await FetchFiles(h);
                if(closing || Chosen!=h || id!=previewId)return;
                h.Magnet=meta.Magnet;
                h.ApplyFiles(query,meta);
                if(!h.Passed && UI<ComboBox>("Quality").SelectedIndex==1){
                    UI<ComboBox>("Quality").SelectedIndex=0;
                    Status("文件清单未满足规格，已切回全部候选。");
                }
                Display();
                if(Chosen==h && action!="preview")ShowParts(meta);
            }
            if(action=="preview"){if(meta!=null && Chosen==h)ShowParts(meta);return;}
            if(action=="save"){
                string saved=meta.Save(TorrentDir);
                Text("FileStatus").Text="已保存 "+saved;Status("种子已保存，未下载媒体。");Reveal(saved);return;
            }
            HandleMagnet(h,action);
        }catch(Exception ex){
            if(closing || Chosen!=h || id!=previewId)return;
            Text("FileStatus").Text="操作失败："+ex.Message;Status(Text("FileStatus").Text);
        }finally{
            if(Chosen==h && id==previewId){
                Btn("Preview").IsEnabled=Btn("SaveTorrent").IsEnabled=h.Torrent!=null;
            }
        }
    }
    readonly HashSet<string> submitting=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    static string NormalFolder(string dir){return Path.GetFullPath(dir).TrimEnd('\\')+"\\";}
    internal static string Destination(Library data,Hit h){
        var season=System.Text.RegularExpressions.Regex.Match(h.SeasonLabel,@"^S(\d+)$");
        return Intake.Folder(data,new Entry{Title=h.SeriesName,Number=season.Success?season.Groups[1].Value:"1"});
    }
    void DownloadStatus(Hit h,string text){
        if(Chosen==h){Text("FileStatus").Text=text;Text("FileStatus").ToolTip=text;}
        Status(text);
    }
    async void Download(Hit h){
        if(submittingBatch){Status("正在提交所选任务。");return;}
        await SubmitDownload(h,query,alternativeTo,false);
        if(!closing){
            if(showMarked)Display();
            else UpdateBatchBar();
        }
    }
    async Task SubmitDownload(Hit h,Entry activeQuery,Hit replacing,bool batch){
        if(h==null || !h.CanDownload || h.Sending || h.Sent)return;
        if(client==null || !File.Exists(client)){Tab=DownloadPage;UI<Expander>("TransferOptions").IsExpanded=true;Status("请先选择 qbittorrent.exe。");return;}
        string key=h.HashKey;
        if(!submitting.Add(key)){Status("正在提交这个任务，请稍候。");return;}
        bool confirm=db.ConfirmDownload;
        string targetRoot=db.DownloadPath;bool matched=h.Passed;
        h.Sending=true;h.Notify();pinHit=true;
        try{
            Torrent meta=null;
            if(h.Torrent!=null){
                DownloadStatus(h,"正在核对种子与文件清单…");
                try{meta=await FetchFiles(h);}
                catch(WebException){if(h.Magnet==null)throw;}
                if(closing)return;
            }
            if(meta!=null){
                h.Magnet=meta.Magnet;
                h.ApplyFiles(activeQuery,meta);
                if(query==activeQuery){
                    if(matched && !h.Passed && UI<ComboBox>("Quality").SelectedIndex==1)UI<ComboBox>("Quality").SelectedIndex=0;
                    Display();
                }
                if(matched && !h.Passed){
                    if(Chosen==h)ShowParts(meta);
                    DownloadStatus(h,"文件清单与发布标注不符，已暂停提交。请核对后再点下载。");
                    return;
                }
            }
            if(batch && (stopBatch || query!=activeQuery || !Intake.Paths.Equals(db.DownloadPath,targetRoot))){
                DownloadStatus(h,"停止提交，保存位置或搜索条件已更改。");return;
            }
            ValidateChoice(h,replacing);
            if(h.Private && meta==null)throw new InvalidDataException("私有资源必须使用原种子，未交给磁力应用。");
            string digest=Hit.Digest(h.Magnet);
            if(InRecentQueue(digest)){
                DownloadStatus(h,"qBittorrent 队列中已有这个版本，已跳过。");return;
            }
            if(digest!=null && db.Deliveries.Any(j=>j.Hash==digest)){
                DownloadStatus(h,"该任务已提交，未重复添加。可在下载页查看入库状态。");return;
            }
            if(WasHandedOff(h.Magnet)){
                if(batch){DownloadStatus(h,"已有记录，已跳过。");return;}
                if(MessageBox.Show(win,"这条资源已经提交过。要再次打开客户端确认窗口吗？","已有任务",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes){
                    DownloadStatus(h,"已有提交记录，本次未重复添加。");return;
                }
                confirm=true;
            }
            if(OwnClient){
                if(remote==null)DownloadStatus(h,"连接内置下载器，首次使用请确认 qBittorrent 提示…");
                await EnsureClient();
                if(closing || (batch && (stopBatch || query!=activeQuery || !Intake.Paths.Equals(db.DownloadPath,targetRoot))))return;
            }
            var job=Intake.Plan(db,activeQuery,h,meta);
            string folder=job.Directory;
            string target=meta==null?h.Magnet:meta.Save(TorrentDir);
            var start=QB.Command(client,target,folder,!confirm);
            using(var launched=Process.Start(start)){
                if(launched==null)throw new Exception("未能启动 qBittorrent。");
            }
            h.Sent=true;h.Marked=false;RecordJob(job);
            LogTransfer(h,confirm?"已发送 · 等待确认":"已提交 · qBittorrent",activeQuery);
            DownloadStatus(h,(confirm?"请在 qBittorrent 确认文件和位置。":"已提交至 qBittorrent，实际进度以客户端为准。")+"  "+folder);
        }catch(Exception ex){DownloadStatus(h,(h.Sent?"已发送，记录失败。":"未提交。")+ex.Message);}
        finally{h.Sending=false;submitting.Remove(key);h.Notify();}
    }
    void LogTransfer(Hit h,string state,Entry owner=null){
        var hash=Hit.Digest(h.Magnet);
        db.History.Insert(0,new Transfer{Title=h.ShortTitle==null?h.Title:Video.Join("  ·  ",h.ShortTitle,h.Episode,h.MediaKind,h.Group),Hash=h.Magnet,State=state,Private=h.Private,
            Folder=hash==null?null:db.Deliveries.Where(j=>j.Hash==hash).Select(j=>j.Directory).FirstOrDefault(),
            Series=owner==null?null:owner.Title,Season=owner==null?null:owner.Number,Episode=h.Episode,Team=h.CreditedTeam,Kind=h.KindText,ListedEpisodes=h.ManifestRange,
            Format=Video.Join("   ·   ",Hit.CleanField(h.Resolution),Hit.CleanField(h.Codec),Video.AudioLabel(Hit.CleanField(h.Audio)),Hit.CleanField(h.Language),h.CaptionText),
            Seeds=h.Seeders.HasValue?"— / "+h.SeedText:null,Speed=DateTime.Now.ToString("yyyy-MM-dd HH:mm")});
        Save();if(!liveView)History();
    }
}
