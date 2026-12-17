using System;
using System.IO;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

public static class Player {
    public static bool IsMpv(string path){
        return String.Equals(Path.GetFileName(path),"mpv.exe",StringComparison.OrdinalIgnoreCase);
    }
    public static string Name(string path){
        if(String.IsNullOrEmpty(path))return "播放器";
        return Regex.IsMatch(Path.GetFileName(path),@"(?i)^PotPlayer(?:Mini)?(?:64)?\.exe$")?"PotPlayer":Path.GetFileNameWithoutExtension(path);
    }
    internal static bool Supported(string path){
        return !String.IsNullOrWhiteSpace(path) && Regex.IsMatch(path,@"(?i)^[a-z]:\\") &&
            String.Equals(Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase) && File.Exists(path);
    }
    public static string Locate(string selected){
        if(Supported(selected))return selected;
        if(BuildInfo.Full && Supported(BuildInfo.Mpv))return BuildInfo.Mpv;
        foreach(var exe in new[]{"PotPlayerMini64.exe","PotPlayerMini.exe","PotPlayer64.exe","PotPlayer.exe"}){
            foreach(var key in new[]{
                @"HKEY_CLASSES_ROOT\Applications\"+exe+@"\shell\open\command",
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\App Paths\"+exe,
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\"+exe}){
                try{
                    string cmd=Registry.GetValue(key,"",null) as string;
                    if(cmd==null)continue;
                    string value=Regex.Match(cmd,@"(?i)^\s*""?([^""]+?\.exe)(?:""|\s|$)").Groups[1].Value;
                    if(Supported(value) && String.Equals(Path.GetFileName(value),exe,StringComparison.OrdinalIgnoreCase))return value;
                }catch(System.Security.SecurityException){}catch(UnauthorizedAccessException){}
            }
            foreach(var prefix in new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)}){
                string file=Path.Combine(prefix,"DAUM","PotPlayer",exe);
                if(Supported(file))return file;
            }
        }
        // Do not search PATH, the media folder or the working directory.
        string portable=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"mpv","mpv.exe");
        return Supported(portable)?portable:null;
    }
    public static ProcessStartInfo Command(Video v,string exe,bool preferOriginal=false){
        if(v==null || !File.Exists(v.FileName))throw new IOException("找不到本地文件，请确认移动硬盘已连接。");
        string file=Path.GetFullPath(v.FileName);
        if(!Regex.IsMatch(file,@"(?i)^[a-z]:\\") || file.IndexOfAny(new[]{'"','\r','\n'})>=0)throw new Exception("不支持此文件路径。");
        if(v.IsBook && Regex.IsMatch(file,@"(?i)\.(epub|txt|azw3|pdf|mobi)$"))
            return new ProcessStartInfo(file){UseShellExecute=true};
        if(!Regex.IsMatch(file,@"(?i)\.(mkv|mp4|m4v|mov|ts|m2ts|webm|wmv|avi)$"))throw new Exception("请选择可播放的视频。");
        if(!Supported(exe))throw new Exception("请在设置中选择已安装的播放器程序（.exe）。");
        string options=IsMpv(exe)?(preferOriginal?"--alang=ja --slang=zh-Hans,zh-Hant,zh --sub-auto=exact ":"")+"-- ":"";
        return new ProcessStartInfo(exe,options+"\""+file+"\""){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe)};
    }
}
partial class App {
    string player;
    Process playback;
    static string PlaybackProfile(){
        string dir=Path.Combine(BuildInfo.Root,"Data","mpv");
        Directory.CreateDirectory(Path.Combine(dir,"Screenshots"));
        foreach(string name in new[]{"mpv.conf","input.conf","scripts/osc.lua","scripts/thumbfast.lua","scripts/prefer_chs.lua","script-opts/thumbfast.conf"}){
            string path=Path.Combine(dir,name);
            if(File.Exists(path))continue;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using(var input=typeof(App).Assembly.GetManifestResourceStream(Path.GetFileName(name)))
            using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write))input.CopyTo(output);

        }
        return dir;
    }
    void SetupPlayback(){
        player=Player.Locate(db.PlayerPath);
        Toggle("MpvOriginal",db.MpvOriginal,v=>db.MpvOriginal=v);
        UpdatePlayer();
        Click("PickPlayer",()=>SelectPlayer());
        Click("UseBuiltinPlayer",()=>{db.PlayerPath=null;Save();player=Player.Locate(null);UpdatePlayer();});
        Click("Play",()=>{
            var v=Episodes.SelectedItem as Video;
            if(v==null)throw new Exception("请选择一集或一卷。");
            if(!v.IsBook && !File.Exists(player) && !SelectPlayer())return;
            var command=Player.Command(v,player,db.MpvOriginal);
            if(!v.IsBook && BuildInfo.Bundled(player,BuildInfo.Mpv)){
                if(playback!=null && !playback.HasExited)playback.CloseMainWindow();
                command.EnvironmentVariables["PATH"]=Path.GetDirectoryName(BuildInfo.Mpv)+";"+Environment.GetEnvironmentVariable("PATH");
                command.Arguments="--config-dir=\""+PlaybackProfile()+"\" --idle=no --no-terminal -- \""+Path.GetFullPath(v.FileName)+"\"";
                var current=Process.Start(command);
                playback=current;
                current.Exited+=delegate{win.Dispatcher.BeginInvoke(new Action(delegate{
                    if(playback==current)playback=null;
                    current.Dispose();
                }));};
                current.EnableRaisingEvents=true;
            }else using(Process.Start(command)){}
            if(!db.ForgetPlay){v.LastOpen=DateTime.UtcNow.Ticks;Save();}
            Status((v.IsBook?"已请求打开书籍":"已用 "+Player.Name(player)+" 打开")+"  "+v.Series+" · "+v.DisplaySlot);
        });
    }
    bool SelectPlayer(){
        var chooser=new OpenFileDialog{Title="选择本地播放器",Filter="应用程序 (*.exe)|*.exe|所有文件 (*.*)|*.*",CheckFileExists=true,
            RestoreDirectory=true,InitialDirectory=File.Exists(player)?Path.GetDirectoryName(player):Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)};
        if(chooser.ShowDialog(win)!=true)return false;
        if(!Player.Supported(chooser.FileName))throw new Exception("请选择本地播放器的 .exe 程序。");
        player=db.PlayerPath=chooser.FileName;Save();UpdatePlayer();Status("播放器已更新。");return true;
    }
    void UpdatePlayer(){
        bool builtin=BuildInfo.Bundled(player,BuildInfo.Mpv);
        Btn("UseBuiltinPlayer").Visibility=BuildInfo.Full && !builtin && File.Exists(BuildInfo.Mpv)?Visibility.Visible:Visibility.Collapsed;
        Text("SelectedPlayer").Text=builtin?"内置 mpv":player==null?"本地播放器":Player.Name(player);
        Text("PlayerPath").Text=builtin?"原文件播放 · 自动加载同名字幕":player??"选择本地播放器的 .exe 程序";
        Text("PlayerPath").ToolTip=player;
        UI<CheckBox>("MpvOriginal").Visibility=Player.IsMpv(player)?Visibility.Visible:Visibility.Collapsed;
        Btn("Play").ToolTip="用"+Player.Name(player)+"播放选中集，或双击分集";
    }
}
