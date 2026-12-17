using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Web.Script.Serialization;

public partial class QB {
    internal class FileRow {
        public string name {get;set;}
        public long size {get;set;}
        public double progress {get;set;}
        public int priority {get;set;}
    }
    internal FileRow[] Files(string digest){
        if(digest==null || digest!=Hit.Digest(digest))throw new ArgumentException("无效任务标识");
        return new JavaScriptSerializer{MaxJsonLength=16000000}.Deserialize<FileRow[]>(Request("torrents/files?hash="+digest));
    }
}

partial class App {
    readonly CancellationTokenSource intakeStop=new CancellationTokenSource();
    readonly DispatcherTimer intakeClock=new DispatcherTimer{Interval=TimeSpan.FromSeconds(9)};
    bool indexing;
    void SetupDeliveryMonitor(){
        intakeClock.Tick+=delegate{CheckDeliveries();WatchExternal();};
        win.Loaded+=delegate{intakeClock.Start();CheckDeliveries();WatchExternal();};
        win.Closed+=delegate{intakeClock.Stop();intakeStop.Cancel();DisposeExternal();};
        Click("CheckDownloads",()=>CheckDeliveries(true));
    }
    static bool ClientComplete(Transfer row){
        return row!=null && row.Complete && !String.IsNullOrWhiteSpace(row.Folder) &&
            System.Text.RegularExpressions.Regex.IsMatch(row.Folder,@"^[A-Za-z]:[\\/]");
    }
    internal static List<string> ClientFiles(string folder,QB.FileRow[] rows){
        var result=new List<string>();
        if(rows==null || rows.Length==0)return result;
        string root=NormalFolder(folder);
        foreach(var file in rows.Where(f=>f.priority>0 && f.size>0)){
            if(file.progress<1 || String.IsNullOrWhiteSpace(file.name) || Path.IsPathRooted(file.name) ||
                file.name.Contains(":") || file.name.Split('/','\\').Any(s=>s==".." || s=="" || s=="."))return new List<string>();
            var full=Path.GetFullPath(Path.Combine(root,file.name.Replace('/','\\')));
            if(!full.StartsWith(root,StringComparison.OrdinalIgnoreCase))return new List<string>();
            if(new Torrent.Part{Name=full}.Kind!="视频")continue;
            var info=new FileInfo(full);
            if(!info.Exists || info.Length!=file.size || (info.Attributes&FileAttributes.ReparsePoint)!=0)return new List<string>();
            Intake.CheckPath(info.DirectoryName);
            result.Add(full);
        }
        return result;
    }
    sealed class FoundDownload {
        public string Directory,Stamp,Message;
        public List<string> Files=new List<string>();
        public List<string> Names;
    }
    static FoundDownload ProbeDownload(Delivery task,string cache,QB api,Transfer live,CancellationToken token,bool force){
        var result=new FoundDownload{Directory=task.Directory,Message="等待下载完成"};
        if(live!=null && api!=null){
            result.Message=live.State;
            if(!ClientComplete(live))return result;
            var folder=Path.GetFullPath(live.Folder).TrimEnd('\\');
            var files=ClientFiles(folder,api.Files(task.Hash));
            if(files.Count!=0){
                result.Directory=folder;result.Files=files;return result;
            }
            result.Message="等待文件落盘";
        }
        if(!Directory.Exists(task.Directory))return result;
        var meta=Torrent.ReadDelivery(cache,task.Hash);
        if(meta==null){result.Message="等待种子信息 · 可连接 Web UI";return result;}
        result.Names=meta.Files.Where(p=>p.Kind=="视频").Select(p=>meta.Relative(p)).ToList();
        if(result.Names.Count==0){result.Message="无视频文件";return result;}
        var stamp=meta.Stamp(task.Directory);
        if(stamp==null)return result;
        result.Stamp=stamp;
        if(!force && stamp==task.LastProbe)return result;
        if(meta.VerifyPayload(task.Directory,token)){
            result.Files=result.Names.Select(n=>Path.Combine(task.Directory,n)).ToList();
        }
        return result;
    }
    internal async void CheckDeliveries(bool force=false){
        if(indexing || closing || scanning)return;
        var pending=db.Deliveries.Where(j=>!j.Imported).ToList();
        if(pending.Count==0){if(force)Status("没有等待入库的下载。");return;}
        indexing=true;Btn("CheckDownloads").IsEnabled=false;
        var api=remote;
        string cache=TorrentDir;
        var token=intakeStop.Token;
        int count=0;
        try{
            List<Transfer> active=null;
            if(force)Status("正在检查下载文件…");
            if(api!=null){
                try{active=await Task.Run(()=>api.List());}
                catch(Exception){api=null;}
            }
            foreach(var job in pending){
                if(closing || scanning || token.IsCancellationRequested)break;
                var live=active==null?null:active.FirstOrDefault(t=>Hit.Digest(t.Hash)==job.Hash);
                FoundDownload result;
                try{
                    result=await Task.Run(()=>ProbeDownload(job,cache,api,live,token,force),token);
                }catch(OperationCanceledException){break;}
                catch(Exception ex){job.Note="暂不能入库 · "+ex.Message;continue;}
                if(closing || scanning || token.IsCancellationRequested)break;
                if(!db.Deliveries.Contains(job) || job.Imported)continue;
                job.Note=result.Message;
                job.LastProbe=result.Stamp;
                if(result.Names!=null)job.Names=result.Names;
                if(result.Files.Count==0)continue;
                job.Directory=result.Directory;
                var incoming=result.Files.Select(job.Identify).Where(v=>v!=null).ToList();
                if(incoming.Count==0)continue;
                await Task.Run(()=>incoming.ForEach(LibraryTitles.CheckFilmHeader));
                if(closing || scanning || token.IsCancellationRequested || job.Imported || !db.Deliveries.Contains(job))continue;
                if(job.Episode>0 && incoming.Any(v=>String.IsNullOrEmpty(v.Extra) && (v.Season!=job.Season || v.Ep>0 && v.Ep!=job.Episode))){
                    job.Note="季集不符 · 已保留文件";continue;
                }
                count+=PublishDelivery(job,incoming);
            }
            if(!closing){
                if(!liveView)Grid("Transfers").Items.Refresh();
                if(count>0)Status("已入库 "+count+" 个视频，追番进度已同步。");
                else if(force)Status("暂无新完成的视频。"+(pending.Count==1?pending[0].Note:""));
            }
        }catch(Exception ex){if(!closing)Status("检查入库失败。"+ex.Message);}
        finally{
            indexing=false;
            Btn("CheckDownloads").IsEnabled=true;
            // A pending managed job otherwise occupies every timer tick.
            WatchExternal();
        }
    }
    internal int PublishDelivery(Delivery job,List<Video> rows){
        var names=new HashSet<string>(rows.Select(v=>v.FileName),Intake.Paths);
        var previous=files.Where(v=>names.Contains(v.FileName)).ToList();
        var completed=rows;
        rows=db.ApplyLibraryRules(rows);
        foreach(var row in rows){
            var before=previous.FirstOrDefault(v=>Intake.Paths.Equals(v.FileName,row.FileName));
            if(before!=null)row.LastOpen=before.LastOpen;
        }
        job.Indexed=names.ToList();job.Imported=true;job.Note=null;
        var selected=Current;
        var beforeVideo=SelectedVideo;
        var label=selected==null?null:selected.Title;
        files=db.Inventory=files.Where(v=>!names.Contains(v.FileName)).Concat(rows).ToList();
        LibraryMovies.Sync(db,subjectLabels.Values.Concat(cachedLabels));
        MediaRecognition.Normalize(db);
        foreach(var item in db.Items.Where(e=>!e.Novel)){
            item.Owned=Video.Summary(files,item);
            if(item.Weekly==null)continue;
            foreach(var p in item.Weekly.Pending.Where(p=>p.Hash==job.Hash && (Weekly.Local(item,p.No,files) || Weekly.Local(item,p.No,completed))).ToList())
                ResolveHandoff(item.Weekly,p,true,"已入库");
        }
        foreach(var t in db.History.Where(t=>Hit.Digest(t.Hash)==job.Hash && (AwaitingClient(t) || t.State==Acknowledged))){
            t.State=rows.Count>0?"已入库":"已完成 · 已移除";t.Percent="100%";t.Folder=job.Directory;
        }
        Save();
        RefreshLibraryRows(label,beforeVideo);
        if(!liveView)Grid("Transfers").Items.Refresh();
        return rows.Count;
    }
    void RefreshLibraryRows(string label,Video beforeVideo){
        var old=works.Where(w=>!w.Novel && w.Cover!=null).GroupBy(w=>w.Title).ToDictionary(g=>g.Key,g=>g.First().Cover);
        var updated=Work.Build(files.Where(v=>!v.IsBook),db.Items);
        foreach(var work in updated)if(old.ContainsKey(work.Title))work.Cover=old[work.Title];
        tried.Clear();works=updated.Concat(works.Where(w=>w.Novel)).ToList();
        FilterWorks(true,label,beforeVideo);
    }
    internal void RecordJob(Delivery job){
        db.Deliveries.RemoveAll(x=>x.Hash==job.Hash && !x.Imported);
        if(!db.Deliveries.Any(x=>x.Hash==job.Hash))db.Deliveries.Add(job);
    }
}
