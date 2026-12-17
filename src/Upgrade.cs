using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;

internal static class Upgrade {
    const string Prefix=".mt-update-";
    internal static readonly string[] Files=BuildInfo.Full?new[]{
        "README.md","ThirdParty/NOTICE.md","ThirdParty/GPL-3.0.txt","ThirdParty/mpv-Copyright.txt",
        "ThirdParty/qBittorrent-COPYING.txt","ThirdParty/mpv-LICENSE.GPL.txt","ThirdParty/qBittorrent-AUTHORS.txt",
        "Tools/mpv/mpv/fonts.conf","Tools/qBittorrent/qt.conf","Tools/mpv/mpv.exe","Tools/qBittorrent/qbittorrent.exe","Yorumi.exe"
    }:new[]{"README.md","Yorumi.exe"};
    internal static string Hash(string file){
        using(var stream=File.OpenRead(file))return Hash(stream);
    }
    static string Hash(Stream stream){
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
    }
    internal static string CreateFolder(){
        var folder=Directory.CreateDirectory(Path.Combine(BuildInfo.Root,Prefix+Guid.NewGuid().ToString("N")));
        folder.Attributes|=FileAttributes.Hidden;
        return folder.FullName;
    }
    static string Target(string root,string name){
        string path=root;
        foreach(var part in name.Split('/')){
            path=Path.Combine(path,part);
            if((File.Exists(path) || Directory.Exists(path)) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                throw new InvalidDataException("更新路径包含链接，已停止。");
        }
        return path;
    }
    // The release is a strict allowlist. No arbitrary ZIP paths, scripts, library or profile entries.
    internal static void Extract(string zip,string destination,string digest,string version){
        using(var stream=File.OpenRead(zip)){
            if(!String.Equals(Hash(stream),digest,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("更新包校验失败。");
            stream.Position=0;
            using(var archive=new ZipArchive(stream,ZipArchiveMode.Read)){
                var expected=new HashSet<string>(Files,StringComparer.Ordinal);
                long total=0;
                foreach(var e in archive.Entries){
                    var key=e.FullName.Replace('\\','/');
                    if(!expected.Remove(key) || e.Length==0 || e.Length>275L*1024*1024 || (total+=e.Length)>420L*1024*1024)
                        throw new InvalidDataException("更新包包含非预期文件。");
                    var file=Target(destination,key);
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    using(var input=e.Open())
                    using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                        var bytes=new byte[81920];int n;
                        while((n=input.Read(bytes,0,bytes.Length))>0){
                            if(output.Length+n>e.Length)throw new InvalidDataException("解压长度不符。");
                            output.Write(bytes,0,n);
                        }
                        if(output.Length!=e.Length)throw new InvalidDataException("更新文件不完整。");
                    }
                }
                if(expected.Count!=0)throw new InvalidDataException("更新包缺少必要文件。");
            }
        }
        var info=FileVersionInfo.GetVersionInfo(Path.Combine(destination,"Yorumi.exe"));
        if(info.ProductName!="Yorumi" || info.FileDescription!="Yorumi "+BuildInfo.Edition || info.ProductVersion!=version)
            throw new InvalidDataException("更新版本与当前安装类型不匹配。");
    }
    internal static void Install(string root,string fresh,string previous,Action restart){
        var changes=new Stack<string>();
        try{
            foreach(string name in Files){
                var target=Target(root,name);
                var source=Target(fresh,name);
                var backup=Target(previous,name);
                if(File.Exists(target) && Hash(target)==Hash(source))continue;
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                Directory.CreateDirectory(Path.GetDirectoryName(backup));
                if(File.Exists(target))File.Replace(source,target,backup);
                else File.Move(source,target);
                changes.Push(name);
            }
            restart();
        }catch{
            while(changes.Count>0){
                string name=changes.Pop();
                var target=Target(root,name);var backup=Target(previous,name);
                if(File.Exists(backup))File.Replace(backup,target,null);
                else File.Move(target,Target(fresh,name));
            }
            throw;
        }
    }
    internal static void Begin(string folder,ReleaseClient offer){
        string app=Assembly.GetExecutingAssembly().Location;
        if(!String.Equals(app,Path.Combine(BuildInfo.Root,"Yorumi.exe"),StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("请保留原程序名 Yorumi.exe。");
        string helper=Path.Combine(folder,"Apply.exe");
        File.Copy(app,helper);
        var info=new ProcessStartInfo(helper,"--apply "+Process.GetCurrentProcess().Id+" "+offer.VersionName+" "+offer.Hash){
            WorkingDirectory=folder,UseShellExecute=false,CreateNoWindow=true};
        using(var process=Process.Start(info)){if(process==null)throw new IOException("无法启动更新程序。");}
    }
    static bool Stage(string name){return Regex.IsMatch(name,@"^\.mt-update-[0-9a-f]{32}$");}
    static Process Launch(string root,string args){
        return Process.Start(new ProcessStartInfo(Path.Combine(root,"Yorumi.exe"),args){WorkingDirectory=root,UseShellExecute=false});
    }
    internal static int Apply(string[] args){
        var folder=new DirectoryInfo(BuildInfo.Root);
        int pid;
        if(args.Length!=4 || !Int32.TryParse(args[1],out pid) || !ReleaseClient.Newer(args[2]) ||
            !Stage(folder.Name) || (folder.Attributes&FileAttributes.ReparsePoint)!=0 ||
            !Regex.IsMatch(args[3],@"^[A-Fa-f0-9]{64}$") || Path.GetFileName(Assembly.GetExecutingAssembly().Location)!="Apply.exe")return 2;
        string root=folder.Parent.FullName;
        var app=Target(root,"Yorumi.exe");
        if(Hash(app)!=Hash(Assembly.GetExecutingAssembly().Location))return 2;
        try{
            using(var parent=Process.GetProcessById(pid)){
                if(!parent.HasExited && (!String.Equals(parent.MainModule.FileName,app,StringComparison.OrdinalIgnoreCase) || !parent.WaitForExit(45000)))return 2;
            }
        }catch(ArgumentException){}catch(InvalidOperationException){}
        string fresh=Path.Combine(folder.FullName,"new"),backup=Path.Combine(folder.FullName,"previous");
        try{
            if(Directory.Exists(fresh) || Directory.Exists(backup))throw new IOException("更新目录已被使用。");
            Extract(Target(folder.FullName,"package.zip"),fresh,args[3],args[2]);
            Install(root,fresh,backup,()=>{
                using(var child=Launch(root,"--updated "+folder.Name)){
                    if(child==null)throw new IOException("启动失败。");
                    for(int n=0;n<150;n++){
                        if(File.Exists(Path.Combine(folder.FullName,"ready")))break;
                        if(child.WaitForExit(200) && !File.Exists(Path.Combine(folder.FullName,"ready")))throw new IOException("新版未能正常启动。");
                    }
                }
            });
            return 0;
        }catch(Exception ex){
            MessageBox.Show("更新未完成。请关闭正在使用的播放器或下载器后重试。\n"+ex.Message,"Yorumi",MessageBoxButton.OK,MessageBoxImage.Warning);
            if(File.Exists(app) && Hash(app)==Hash(Assembly.GetExecutingAssembly().Location))using(Launch(root,"")){}
            return 1;
        }
    }
    internal static void Ready(string[] args){
        if(args.Length!=2 || args[0]!="--updated" || !Stage(args[1]))return;
        try{
            string folder=Target(BuildInfo.Root,args[1]);
            if(!File.Exists(Target(folder,"Apply.exe")))return;
            File.WriteAllText(Target(folder,"ready"),BuildInfo.Version);
            Task.Run(async delegate{
                for(int i=0;i<30;i++){
                    await Task.Delay(500);
                    try{File.Delete(Target(folder,"Apply.exe"));Clean(folder);return;}
                    catch(IOException){}catch(UnauthorizedAccessException){}
                }
            });
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal static void Clean(string folder){
        var dir=new DirectoryInfo(folder);
        if(!dir.Exists || !Stage(dir.Name) || (dir.Attributes&FileAttributes.ReparsePoint)!=0 ||
            !String.Equals(dir.Parent.FullName,BuildInfo.Root.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))return;
        try{
            var children=new HashSet<string>();
            foreach(var section in new[]{"new/","previous/"})foreach(var item in Files){
                string file=Target(folder,section+item);
                if(File.Exists(file))File.Delete(file);
                for(string path=Path.GetDirectoryName(file);path!=folder;path=Path.GetDirectoryName(path))children.Add(path);
            }
            foreach(var sub in children.OrderByDescending(x=>x.Length))if(Directory.Exists(sub))Directory.Delete(sub,false);
            foreach(var item in new[]{"package.zip","ready","Apply.exe"})File.Delete(Target(folder,item));
            Directory.Delete(folder,false);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
}
