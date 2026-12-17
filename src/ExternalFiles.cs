using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

// Only monitor an explicitly indexed download directory. A drive root, link or hidden
// system folder must not turn into an implicit, unbounded library scan.
internal static class ExternalFiles {
    internal static string Folder(Library db){
        if(String.IsNullOrWhiteSpace(db.DownloadPath))return null;
        string dir=db.DownloadPath.TrimEnd('\\');
        if(!Regex.IsMatch(dir,@"^[a-zA-Z]:\\.+") || MediaRecognition.SystemFolder(dir))return null;
        return db.Folders.Any(root=>(dir+"\\").StartsWith(root.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase))?dir:null;
    }
    static readonly Regex VideoFile=new Regex(@"(?i)\.(mkv|mp4|m4v|avi|ts|m2ts|mov|webm|wmv)$");
    static bool Ignored(FileSystemInfo item){
        return (item.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Hidden|FileAttributes.Offline|FileAttributes.System|FileAttributes.Temporary))!=0 ||
            MediaRecognition.SystemFolder(item.FullName) || item.Name.StartsWith(".") || item.Name.EndsWith(".!qB",StringComparison.OrdinalIgnoreCase);
    }
    internal static List<Video> Ready(string root,HashSet<string> known,Dictionary<string,string> previous,
        Dictionary<string,string> pending,CancellationToken token){
        var found=new List<Video>();
        var folders=new Stack<DirectoryInfo>();
        folders.Push(new DirectoryInfo(root));
        while(folders.Count>0){
            token.ThrowIfCancellationRequested();
            var directory=folders.Pop();
            try{
                if(!directory.Exists || Ignored(directory))continue;
                foreach(var file in directory.EnumerateFileSystemInfos()){
                    token.ThrowIfCancellationRequested();
                    if(Ignored(file))continue;
                    var sub=file as DirectoryInfo;
                    if(sub!=null){folders.Push(sub);continue;}
                    var info=(FileInfo)file;
                    string path=info.FullName;
                    if(!VideoFile.IsMatch(path) || known.Contains(path) || info.Length==0)continue;
                    string stamp=info.Length+"/"+info.LastWriteTimeUtc.Ticks,old;
                    if(!previous.TryGetValue(path,out old) || old!=stamp || DateTime.UtcNow-info.LastWriteTimeUtc<TimeSpan.FromSeconds(20)){
                        pending[path]=stamp;continue;
                    }
                    // Reject a preallocated file still held open for writing by another downloader.
                    try{
                        using(var handle=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                            if(handle.Length!=info.Length){pending[path]=stamp;continue;}
                            var row=Video.Describe(path,root);
                            if(row!=null){LibraryTitles.CheckFilmHeader(row);found.Add(row);}
                        }
                    }catch(IOException){pending[path]=stamp;}catch(UnauthorizedAccessException){}
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        return found;
    }
}

partial class App {
    FileSystemWatcher externalWatcher;
    volatile bool externalDirty;
    bool readingExternal;
    Dictionary<string,string> externalPending=new Dictionary<string,string>(Intake.Paths);
    DateTime lastExternal;
    void DisposeExternal(){
        if(externalWatcher!=null){externalWatcher.Dispose();externalWatcher=null;}
        externalPending.Clear();
    }
    async void WatchExternal(){
        if(!IsInstalledApp() || closing || scanning || indexing || readingExternal)return;
        string root=ExternalFiles.Folder(db);
        if(externalWatcher!=null && !Intake.Paths.Equals(externalWatcher.Path,root))DisposeExternal();
        if(root==null)return;
        readingExternal=true;
        try{
            if(externalWatcher==null){
                if(!await Task.Run(()=>Directory.Exists(root)) || closing)return;
                var watcher=new FileSystemWatcher(root){IncludeSubdirectories=true,NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.LastWrite};
                watcher.Created+=delegate{externalDirty=true;};
                watcher.Renamed+=delegate{externalDirty=true;};
                watcher.Changed+=delegate{externalDirty=true;};
                watcher.Error+=delegate{externalDirty=true;};
                watcher.EnableRaisingEvents=true;
                externalWatcher=watcher;externalDirty=true;
            }
            if(!externalDirty && externalPending.Count==0 && DateTime.UtcNow-lastExternal<TimeSpan.FromMinutes(15))return;
            lastExternal=DateTime.UtcNow;externalDirty=false;
            var known=new HashSet<string>(files.Concat(db.RemovedWorks.SelectMany(x=>x.Rows)).Select(v=>v.FileName),Intake.Paths);
            var pending=new Dictionary<string,string>(Intake.Paths);
            var result=await Task.Run(()=>ExternalFiles.Ready(root,known,externalPending,pending,intakeStop.Token));
            if(closing || scanning || indexing || !Intake.Paths.Equals(root,ExternalFiles.Folder(db))){externalDirty=true;return;}
            externalPending=pending;
            if(result.Count==0)return;
            known.UnionWith(files.Select(v=>v.FileName));
            var rows=db.ApplyLibraryRules(Intake.ClassifyScan(db,result.Where(v=>!known.Contains(v.FileName))));
            if(rows.Count==0)return;
            files.AddRange(rows);
            MediaRecognition.Normalize(db);
            LibraryMovies.Sync(db,subjectLabels.Values.Concat(cachedLabels));
            SaveLibraryMetadata();
            Status("已从下载目录识别 "+rows.Count+" 个新视频。");
        }catch(OperationCanceledException){}
        catch(Exception){if(!closing)DisposeExternal();}
        finally{readingExternal=false;}
    }
}