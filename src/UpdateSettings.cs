using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

public partial class Library {
    public bool DisableUpdateChecks;
    public long LastReleaseCheck;
}
partial class App {
    ReleaseClient offer;
    bool checkingRelease;
    readonly CancellationTokenSource releaseCancel=new CancellationTokenSource();
    void SetupUpdates(){
        Text("VersionLine").Text="Yorumi  "+BuildInfo.Version+(BuildInfo.Full?"   ·   内置版":"   ·   便携版");
        Toggle("AutoRelease",!db.DisableUpdateChecks,value=>db.DisableUpdateChecks=!value);
        Click("ReleasePage",()=>Open(ReleaseClient.Releases));
        Click("CheckRelease",CheckRelease);
        Click("InstallRelease",InstallRelease);
        Click("JumpRelease",()=>{Tab=SettingsPage;Box("SettingQuery").Clear();UI<RadioButton>("SettingsTab3").IsChecked=true;});
        UpdateButtons();
        win.Closed+=delegate{releaseCancel.Cancel();};
        win.Loaded+=async delegate{
            if(db.DisableUpdateChecks || !IsInstalledApp())return;
            await Task.Delay(3500);
            if(!closing && !db.DisableUpdateChecks && DateTime.UtcNow.Ticks-db.LastReleaseCheck>TimeSpan.TicksPerDay)
                CheckRelease();
        };
    }
    static bool IsInstalledApp(){
        return String.Equals(Path.GetFileName(System.Reflection.Assembly.GetExecutingAssembly().Location),"Yorumi.exe",StringComparison.OrdinalIgnoreCase);
    }
    void UpdateButtons(){
        Btn("InstallRelease").Visibility=Btn("JumpRelease").Visibility=offer==null?Visibility.Collapsed:Visibility.Visible;
        if(offer!=null)Btn("JumpRelease").Content="更新至 "+offer.VersionName;
        Btn("CheckRelease").IsEnabled=Btn("InstallRelease").IsEnabled=!checkingRelease;
    }
    async void CheckRelease(){
        if(checkingRelease)return;
        offer=null;checkingRelease=true;UpdateButtons();
        Text("ReleaseState").Text="正在检查 GitHub 正式版…";
        var cancel=releaseCancel.Token;
        try{
            var next=await Task.Run(()=>ReleaseClient.Latest(cancel));
            if(closing)return;
            offer=next;
            db.LastReleaseCheck=DateTime.UtcNow.Ticks;
            SaveOptions();
            Text("ReleaseState").Text=offer==null?"已是最新正式版。":"可更新至 "+offer.VersionName+"，保留媒体库和个人设置。";
            if(offer!=null)Status("Yorumi "+offer.VersionName+" 已发布，可在「更多」中更新。");
        }catch(Exception e){if(!closing)Text("ReleaseState").Text=ReleaseError(e);}
        finally{checkingRelease=false;UpdateButtons();}
    }
    static string ReleaseError(Exception e){
        if(e is InvalidDataException || e is InvalidOperationException || e.GetType()==typeof(IOException))return e.Message;
        if(e is UnauthorizedAccessException)return "没有写入权限，请将应用解压到可写目录。";
        return "更新未完成。请检查网络和可用空间后重试。";
    }
    bool UpdateBusy(){return submittingBatch || submitting.Count!=0 || scanning || indexing || bookDownload!=null;}
    async void InstallRelease(){
        if(offer==null || checkingRelease)return;
        if(UpdateBusy()){Text("ReleaseState").Text="正在处理下载或扫描任务，请完成后再更新。";return;}
        if(playback!=null){Text("ReleaseState").Text="请先关闭内置播放窗口。";return;}
        var next=offer;
        var cancel=releaseCancel.Token;
        var progress=UI<ProgressBar>("ReleaseProgress");
        progress.Value=0;progress.Visibility=Visibility.Visible;
        checkingRelease=true;UpdateButtons();
        string folder=null;
        try{
            folder=Upgrade.CreateFolder();
            var archive=Path.Combine(folder,"package.zip");
            Text("ReleaseState").Text="正在下载并校验 "+next.VersionName+"…";
            var callback=new Progress<int>(n=>progress.Value=n);
            await Task.Run(()=>next.Download(archive,n=>((IProgress<int>)callback).Report(n),cancel));
            if(closing)return;
            if(UpdateBusy() || playback!=null)throw new InvalidOperationException("请在扫描、播放和提交任务结束后重试。");
            Save();
            Upgrade.Begin(folder,next);
            folder=null;
            win.Close();
        }catch(Exception ex){if(!closing)Text("ReleaseState").Text=ReleaseError(ex);}
        finally{
            if(folder!=null)Upgrade.Clean(folder);
            progress.Visibility=Visibility.Collapsed;checkingRelease=false;UpdateButtons();
        }
    }
}
