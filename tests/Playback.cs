using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Controls;

partial class Tests {
    static void Chunk(BinaryWriter w,string name,Action data){
        w.Write(Encoding.ASCII.GetBytes(name));w.Write(0);
        long begin=w.BaseStream.Position;
        data();
        long end=w.BaseStream.Position;
        w.BaseStream.Position=begin-4;w.Write((int)(end-begin));w.BaseStream.Position=end;
        if((end-begin)%2>0)w.Write((byte)0);
    }
    // A short silent uncompressed AVI. No media from the user's library is opened.
    static void SampleClip(string file){
        const int width=160,height=90,frames=36,size=width*height*3;
        using(var w=new BinaryWriter(File.Create(file))){
            Action<string> tag=text=>w.Write(Encoding.ASCII.GetBytes(text));
            Action<int[]> ints=ns=>{foreach(var n in ns)w.Write(n);};
            Chunk(w,"RIFF",()=>{
                tag("AVI ");
                Chunk(w,"LIST",()=>{
                    tag("hdrl");
                    Chunk(w,"avih",()=>ints(new[]{100000,size*10,0,16,frames,0,1,size,width,height,0,0,0,0}));
                    Chunk(w,"LIST",()=>{
                        tag("strl");
                        Chunk(w,"strh",()=>{
                            tag("vidsDIB ");ints(new[]{0,0,0,1,10,0,frames,size,-1,0,0,width|(height<<16)});
                        });
                        Chunk(w,"strf",()=>ints(new[]{40,width,height,1|(24<<16),0,size,0,0,0,0}));
                    });
                });
                Chunk(w,"LIST",()=>{
                    tag("movi");var pixels=new byte[size];
                    for(int n=0;n<frames;n++){
                        for(int i=0;i<size;i+=3){pixels[i]=174;pixels[i+1]=(byte)(40+n*5);pixels[i+2]=90;}
                        Chunk(w,"00db",()=>w.Write(pixels));
                    }
                });
                Chunk(w,"idx1",()=>{
                    for(int n=0;n<frames;n++){tag("00db");ints(new[]{16,4+n*(size+8),size});}
                });
            });
        }
    }
    static void Playback(){
        var folder=Directory.CreateDirectory("build/video-"+Guid.NewGuid().ToString("N")).FullName;
        var video=Path.Combine(folder,"星河 片段 S01E01.avi");
        var exe=Player.Locate(null);
        var book=Path.Combine(folder,"图书 01.epub");File.WriteAllText(book,"test");
        var b=Player.Command(new Video{FileName=book,IsBook=true},null);
        Assert(b.UseShellExecute && b.FileName==book,"local book opens in default reader");
        bool refused=false;
        try{Player.Command(new Video{FileName=book},exe);}catch(Exception){refused=true;}
        Assert(refused,"refuse nonvideo as player input");
        var portable=Path.Combine(folder,"mpv.exe");var pot=Path.Combine(folder,"PotPlayerMini64.exe");
        File.WriteAllText(portable,"fixture only");File.WriteAllText(pot,"fixture only");
        var clip=Path.Combine(folder,"片名 & 空格 - 01 [字幕].mkv");File.WriteAllText(clip,"fixture");
        var entry=Video.Parse(clip);
        string other=Path.Combine(folder,"自选播放器 64.exe");File.WriteAllText(other,"fixture only");
        var custom=Player.Command(entry,other,true);
        Assert(Player.Locate(other)==other && Player.Name(other)=="自选播放器 64" && custom.FileName==other &&
            !custom.UseShellExecute && custom.Arguments=="\""+clip+"\"" && !Player.Supported(book),
            "custom player accepts any local EXE, only passes the quoted media file");
        var settings=Path.Combine(folder,"settings.xml");
        new Library{PlayerPath=other}.Save(settings);
        Assert(Player.Locate(Library.Read(settings).PlayerPath)==other,"custom player retained on restart");
        var options=Player.Command(entry,portable,true);
        Assert(Player.Locate(portable)==portable && !options.UseShellExecute && options.WorkingDirectory==folder &&
            options.Arguments=="--alang=ja --slang=zh-Hans,zh-Hant,zh --sub-auto=exact -- \""+clip+"\"",
            "explicit mpv selection passes the original path and optional language hints");
        Assert(Player.Command(entry,portable).Arguments=="-- \""+clip+"\"" &&
            Player.Command(entry,pot,true).Arguments=="\""+clip+"\"","respect custom mpv settings and preserve the exact PotPlayer command");
        if(!Environment.GetCommandLineArgs().Contains("--play"))return;
        Assert(exe!=null && File.Exists(exe),"detect existing PotPlayer");
        string player=Path.GetFileNameWithoutExtension(exe);
        if(Process.GetProcessesByName(player).Length>0)throw new InvalidOperationException("player already running, skip external playback");
        SampleClip(video);
        var before=File.GetLastWriteTimeUtc(video);
        var app=Isolated();
        app.Import(folder,new[]{Video.Parse(video)}.ToList(),0);
        app.UI<TabControl>("Tabs").SelectedIndex=0;
        Assert(Player.Command(Video.Parse(video),exe).Arguments=="\""+video+"\"","player receives exact quoted path");
        Press(app,"Play");
        WaitFor(()=>Process.GetProcessesByName(player).Any(p=>p.MainWindowTitle.Contains("星河")),10);
        var running=Process.GetProcessesByName(player).FirstOrDefault(p=>p.MainWindowTitle.Contains("星河"));
        Console.WriteLine(app.UI<TextBlock>("Status").Text);
        if(running!=null)Console.WriteLine(running.Id+" "+running.MainWindowTitle);
        Assert(running!=null && running.Responding && File.GetLastWriteTimeUtc(video)==before,"actual PotPlayer sample opens without modifying source");
        // The title is set before the renderer is ready. Closing on that first event
        // can race video initialization. Let the 36 frame / 10 fps clip play first.
        var elapsed=Stopwatch.StartNew();
        WaitFor(()=>running.HasExited || elapsed.ElapsedMilliseconds>=4000,6);
        if(!running.HasExited){
            running.Refresh();
            if(running.MainWindowTitle.Contains(Path.GetFileName(video)))running.CloseMainWindow();
        }
        Assert(running.WaitForExit(10000) && File.GetLastWriteTimeUtc(video)==before,
            "sample player exits cleanly without editing the clip");
    }
}
