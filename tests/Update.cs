using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;

partial class Tests {
    static void UpdateTests(){
        var current=new Version(BuildInfo.Version.Split('-')[0]);
        string next=new Version(current.Major,current.Minor,current.Build+1).ToString(3);
        string asset="Yorumi-"+next+"-"+BuildInfo.Edition+"-Windows-x64.zip";
        string json="{\"tag_name\":\"v"+next+"\",\"assets\":[{\"name\":\""+asset+"\",\"size\":999,\"state\":\"uploaded\",\"id\":123,\"digest\":\"sha256:"+new string('a',64)+"\"}]}";
        var offer=ReleaseClient.Parse(json);
        Assert(offer!=null && offer.VersionName==next && ReleaseClient.Parse(json.Replace(next,current.ToString(3)))==null &&
            ReleaseClient.Parse(json.Replace(next,"4.2.99"))==null && ReleaseClient.Newer(new Version(current.Major,current.Minor+10,0).ToString(3)),
            "select only a newer stable release");
        foreach(var invalid in new[]{json.Replace("sha256:",""),json.Replace(asset,"other.zip"),json.Replace(BuildInfo.Edition,BuildInfo.Full?"Portable":"Full"),
            json.Replace("\"tag_name\"","\"prerelease\":true,\"tag_name\"")}){
            bool rejected=false;try{ReleaseClient.Parse(invalid);}catch(InvalidDataException){rejected=true;}
            Assert(rejected,"refuse incorrect channel, hash, or release");
        }
        Assert(ReleaseClient.Allowed(new Uri("https://release-assets.githubusercontent.com/path")) &&
            !ReleaseClient.Allowed(new Uri("https://release-assets.githubusercontent.com.example.org/path")) &&
            !ReleaseClient.Allowed(new Uri("http://objects.githubusercontent.com/path")),"allow only HTTPS GitHub asset storage");
        var sandbox=Directory.CreateDirectory("build/update-test-"+Guid.NewGuid().ToString("N")).FullName;
        var zip=Path.Combine(sandbox,"package.zip");var root=Path.Combine(sandbox,"app");
        var fresh=Path.Combine(sandbox,"fresh");var old=Path.Combine(sandbox,"old");
        var exe=Assembly.GetExecutingAssembly().Location;
        using(var stream=File.Create(zip))
        using(var archive=new ZipArchive(stream,ZipArchiveMode.Create)){
            foreach(var name in Upgrade.Files)using(var writer=archive.CreateEntry(name).Open()){
                if(name=="Yorumi.exe")using(var input=File.OpenRead(exe))input.CopyTo(writer);
                else writer.WriteByte(13);
            }
        }
        string digest=Upgrade.Hash(zip);
        bool wrongHash=false;
        try{Upgrade.Extract(zip,fresh,new string('c',64),BuildInfo.Version);}catch(InvalidDataException){wrongHash=true;}
        Assert(wrongHash && !Directory.Exists(fresh),"tampered download is rejected before extraction");
        Upgrade.Extract(zip,fresh,digest,BuildInfo.Version);
        var data=Directory.CreateDirectory(Path.Combine(root,"Data")).FullName;
        string config=Path.Combine(data,"library.xml");
        File.WriteAllText(config,"keep");
        foreach(var name in Upgrade.Files){
            string file=Path.Combine(root,name);Directory.CreateDirectory(Path.GetDirectoryName(file));File.WriteAllText(file,"old");
        }
        bool locked=false;
        using(var handle=new FileStream(Path.Combine(root,"Yorumi.exe"),FileMode.Open,FileAccess.Read,FileShare.None)){
            try{Upgrade.Install(root,fresh,old,()=>{});}catch(IOException){locked=true;}
        }
        Assert(locked && Upgrade.Files.All(name=>File.ReadAllText(Path.Combine(root,name))=="old") && File.ReadAllText(config)=="keep","restore replaced files when a target is locked");
        var second=Path.Combine(sandbox,"install2");
        Upgrade.Extract(zip,second,digest,BuildInfo.Version);
        bool failedLaunch=false;
        try{Upgrade.Install(root,second,old,()=>{throw new InvalidOperationException();});}catch(InvalidOperationException){failedLaunch=true;}
        Assert(failedLaunch && Upgrade.Files.All(name=>File.ReadAllText(Path.Combine(root,name))=="old"),"restore original binaries on failed restart");
        var third=Path.Combine(sandbox,"install3");
        Upgrade.Extract(zip,third,digest,BuildInfo.Version);
        Upgrade.Install(root,third,old,()=>{});
        Assert(Upgrade.Hash(Path.Combine(root,"Yorumi.exe"))==Upgrade.Hash(exe) && File.ReadAllText(config)=="keep","successful upgrade leaves library unchanged");
        foreach(var name in new[]{"../escape.exe","Data/library.xml","README.md"}){
            var attack=Path.Combine(sandbox,Guid.NewGuid()+".zip");File.Copy(zip,attack);
            using(var stream=File.Open(attack,FileMode.Open,FileAccess.ReadWrite))
            using(var archive=new ZipArchive(stream,ZipArchiveMode.Update))
            using(var content=archive.CreateEntry(name).Open())content.WriteByte(1);
            bool rejected=false;
            try{Upgrade.Extract(attack,Path.Combine(sandbox,Guid.NewGuid().ToString()),Upgrade.Hash(attack),BuildInfo.Version);}catch(InvalidDataException){rejected=true;}
            Assert(rejected && !File.Exists(Path.Combine(sandbox,"escape.exe")),"refuse unknown or duplicate path "+name);
        }
        var app=Isolated();
        app.UI<System.Windows.Controls.RadioButton>("SettingsTab3").IsChecked=true;
        Assert(app.UI<System.Windows.Controls.TextBlock>("VersionLine").Text.Contains(BuildInfo.Version) &&
            app.win.FindName("ReleaseToken")==null && ReleaseClient.Repository=="Xyr-01/Yorumi","public updates need no personal token");
    }
}
