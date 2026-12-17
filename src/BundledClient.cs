using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

// Dedicated qBittorrent profile. No changes to the user's installed client or its Web UI.
internal sealed class BundledClient {
    internal static readonly string Profile=Path.Combine(BuildInfo.Root,"Data","Engine");
    internal static readonly string Ini=Path.Combine(Profile,"qBittorrent","config","qBittorrent.ini");
    static readonly string auth=Path.Combine(Profile,"session.bin");
    internal readonly int Port;
    readonly string password;
    internal BundledClient(){
        if(!BuildInfo.Full || !File.Exists(BuildInfo.ClientExe))throw new FileNotFoundException("未找到内置下载器。");
        if(!Directory.Exists(Profile))Create();
        if(!File.Exists(Ini) || !File.Exists(auth))throw new IOException("内置下载器配置不完整，请在下载设置中选择外部程序。");
        var pair=Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(auth),null,DataProtectionScope.CurrentUser)).Split('\n');
        Port=Int32.Parse(pair[0]);password=pair[1];
    }
    static void Create(){
        var listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start();int port=((IPEndPoint)listener.LocalEndpoint).Port;listener.Stop();
        string temp=Profile+"-"+Guid.NewGuid().ToString("N");
        var config=Directory.CreateDirectory(Path.Combine(temp,"qBittorrent","config"));
        var salt=new byte[16];var raw=new byte[32];
        using(var rng=RandomNumberGenerator.Create()){rng.GetBytes(raw);rng.GetBytes(salt);}
        string password=Convert.ToBase64String(raw);
        string hash;
        using(var proof=new Rfc2898DeriveBytes(password,salt,100000,HashAlgorithmName.SHA512))
            hash=Convert.ToBase64String(salt)+":"+Convert.ToBase64String(proof.GetBytes(64));
        var ini="[Meta]\r\nMigrationVersion=12\r\n[GUI]\r\nStartUpWindowState=Hidden\r\n"+
            "[Preferences]\r\nGeneral\\NoSplashScreen=true\r\nGeneral\\MinimizeToTray=true\r\n"+
            "[WebUI]\r\nEnabled=true\r\nAddress=127.0.0.1\r\nPort="+port+
            "\r\nUseUPnP=false\r\nUsername=Yorumi\r\nPassword_PBKDF2=\"@ByteArray("+hash+")\"\r\n";
        File.WriteAllText(Path.Combine(config.FullName,"qBittorrent.ini"),ini,new UTF8Encoding(false));
        File.WriteAllBytes(Path.Combine(temp,"session.bin"),ProtectedData.Protect(Encoding.UTF8.GetBytes(port+"\n"+password),null,DataProtectionScope.CurrentUser));
        Directory.Move(temp,Profile);
    }
    internal static bool Running(){
        foreach(var p in Process.GetProcessesByName("qbittorrent")){
            using(p)try{if(BuildInfo.Bundled(p.MainModule.FileName,BuildInfo.ClientExe))return true;}
            catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        }
        return false;
    }
    internal QB Connect(){
        if(!Running()){
            if(Array.Exists(System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners(),
                p=>p.Port==Port && (IPAddress.IsLoopback(p.Address) || p.Address.Equals(IPAddress.Any))))
                throw new IOException("下载端口使用中。若旧版内置 qBittorrent 仍在运行，请先从托盘退出旧版再连接。");
            using(var client=Process.Start(QB.Command(BuildInfo.ClientExe,null))){
                if(client==null)throw new IOException("无法启动内置下载器。");
            }
        }
        var api=new QB(Port);
        string user=Array.Exists(File.ReadAllLines(Ini),line=>line.Trim()=="Username=MediaTracker")?"MediaTracker":"Yorumi";
        for(int i=0;i<240;i++){
            try{
                if(Running()){
                    api.Login(user,password);
                    api.List();return api;
                }
                if(i>12)throw new IOException("下载器已退出。");
            }catch(WebException ex){if(ex.Status!=WebExceptionStatus.ConnectFailure)throw;}
            Thread.Sleep(250);
        }
        throw new TimeoutException("请完成 qBittorrent 的首次启动确认，再点「实时任务」。");
    }
}
partial class QB {
    internal void StopOrStart(string hash,bool start){
        string digest=Hit.Digest(hash);
        if(String.IsNullOrEmpty(digest))throw new ArgumentException("没有选中有效任务。");
        Request("torrents/"+(start?"start":"stop"),"hashes="+digest);
    }
}
partial class App {
    bool OwnClient{get{return BuildInfo.Bundled(client,BuildInfo.ClientExe);}}
    Task<QB> connectingClient;
    async Task EnsureClient(){
        if(!OwnClient || remote!=null)return;
        if(connectingClient==null)connectingClient=Task.Run(()=>new BundledClient().Connect());
        var attempt=connectingClient;
        Text("QBState").Text="正在连接内置下载器，首次使用请在 qBittorrent 确认提示。";
        try{
            var result=await attempt;
            if(closing || !OwnClient)throw new OperationCanceledException("下载器选择已改变。");
            remote=result;
            Text("QBState").Text="已连接内置下载器";
        }finally{if(connectingClient==attempt)connectingClient=null;}
    }
    async void ReconnectClient(){
        if(!OwnClient || remote!=null || !File.Exists(BundledClient.Ini) || !BundledClient.Running())return;
        try{await EnsureClient();CheckDeliveries();}catch(Exception ex){Text("QBState").Text="无法重连。"+ex.Message;}
    }
    async void OpenClient(bool showWindow){
        if(!OwnClient)return;
        try{
            await EnsureClient();
            if(showWindow)using(Process.Start(QB.Command(client,null))){}
            else RefreshRemote(false);
        }catch(Exception ex){Text("QBState").Text="未连接内置下载器。"+ex.Message;}
    }
    void UpdateTaskAction(){
        var row=Grid("Transfers").SelectedItem as Transfer;
        var button=Btn("ManageQB");
        button.Visibility=OwnClient && remote!=null && liveView && row!=null?Visibility.Visible:Visibility.Collapsed;
        if(row!=null)button.Content=row.Stopped?"继续":"暂停";
    }
    async void ChangeTask(){
        var row=Grid("Transfers").SelectedItem as Transfer;
        var api=remote;
        if(!OwnClient || !liveView || api==null || row==null)return;
        Btn("ManageQB").IsEnabled=false;
        try{
            await Task.Run(()=>api.StopOrStart(row.Hash,row.Stopped));
            await Task.Delay(300);
            if(remote==api && liveView && !closing)RefreshRemote(false);
        }catch(Exception ex){Text("QBState").Text=ex.Message;}
        finally{Btn("ManageQB").IsEnabled=true;}
    }
}
