using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Controls;

// Read EBML metadata only. Skip media clusters and attachments.
public static class Tracks {
    static long Vint(Stream f,bool size){
        int b=f.ReadByte();if(b<=0)throw new InvalidDataException();
        int mask=128,len=1;while((b&mask)==0){mask>>=1;len++;}
        if(!size && len>4)throw new InvalidDataException();
        long n=size?b&(mask-1):b;
        for(int i=1;i<len;i++){int next=f.ReadByte();if(next<0)throw new EndOfStreamException();n=n*256+next;}
        return size && n==((1L<<(7*len))-1)?-1:n;
    }
    static long Element(Stream f,long bound,out long end){
        long id=Vint(f,false),n=Vint(f,true);
        end=n<0?bound:f.Position+n;if(end>bound || end<f.Position)throw new InvalidDataException();
        return id;
    }
    // Matroska Segment / Info / Title. Never use track or chapter titles.
    // Stop at media data, an oversized header, or a conflicting second title.
    internal static string SegmentTitle(Stream f){
        int seconds;
        return SegmentInfo(f,out seconds);
    }
    static ulong ReadUnsigned(Stream f,long length){
        if(length<=0 || length>8)throw new InvalidDataException();
        ulong n=0;
        for(int i=0;i<length;i++){
            int b=f.ReadByte();
            if(b<0)throw new EndOfStreamException();
            n=(n<<8)|(byte)b;
        }
        return n;
    }
    static int Duration(double value){
        return value>0 && value<=86400?(int)Math.Round(value):0;
    }
    internal static string SegmentInfo(Stream f,out int seconds){
        seconds=0;
        const long limit=262144;
        long stop,end;
        if(Element(f,f.Length,out end)!=0x1A45DFA3 || end>limit)return null;
        f.Position=end;
        int budget=256;
        while(f.Position<f.Length && f.Position<limit && budget-->0){
            if(Element(f,f.Length,out stop)==0x18538067){
                while(f.Position<stop && f.Position<limit && budget-->0){
                    long section=Element(f,stop,out end);
                    if(section==0x1F43B675 || end>limit)return null;
                    if(section==0x1549A966){
                        string name=null;
                        double duration=0,scale=1000000;
                        while(f.Position<end && budget-->0){
                            long next;
                            var id=Element(f,end,out next);
                            if(id==0x7BA9){
                                if(next-f.Position>1024 || name!=null)return null;
                                var data=new byte[next-f.Position];
                                if(f.Read(data,0,data.Length)!=data.Length)return null;
                                name=Encoding.UTF8.GetString(data).TrimEnd('\0');
                            }else if(id==0x2AD7B1)scale=ReadUnsigned(f,next-f.Position);
                            else if(id==0x4489 && (next-f.Position==4 || next-f.Position==8)){
                                var data=new byte[next-f.Position];
                                if(f.Read(data,0,data.Length)!=data.Length)return null;
                                if(BitConverter.IsLittleEndian)Array.Reverse(data);
                                duration=data.Length==4?BitConverter.ToSingle(data,0):BitConverter.ToDouble(data,0);
                            }
                            f.Position=next;
                        }
                        if(f.Position==end)seconds=Duration(duration*scale/1000000000);
                        return f.Position==end?name:null;
                    }
                    f.Position=end;
                }
                return null;
            }
            if(stop>limit)return null;
            f.Position=stop;
        }
        return null;
    }
    // ISO BMFF. Skip 'mdat' using its declared length, including extended-size atoms.
    internal static int MovieSeconds(Stream f){
        long limit=f.Length;
        bool movie=false;
        for(int i=0;i<256 && f.Position<=limit-8;i++){
            long start=f.Position;
            ulong size=ReadUnsigned(f,4),type=ReadUnsigned(f,4);
            if(size==1)size=ReadUnsigned(f,8);
            if(size==0)size=(ulong)(limit-start);
            if(size>(ulong)(limit-start) || size<(ulong)(f.Position-start))return 0;
            long end=start+(long)size;
            if(!movie && type==0x6D6F6F76){movie=true;limit=end;continue;} // moov
            if(movie && type==0x6D766864 && end-f.Position>=20){ // mvhd
                int version=f.ReadByte();
                if(version!=0 && version!=1 || version==1 && end-f.Position<31)return 0;
                f.Position+=version==1?19:11;
                ulong scale=ReadUnsigned(f,4),duration=ReadUnsigned(f,version==1?8:4);
                return scale==0 || duration==UInt32.MaxValue?0:Duration(duration/(double)scale);
            }
            f.Position=end;
        }
        return 0;
    }
    sealed class Track {
        public string Language,Codec;
        public bool Sound,Soft;
        public string Description {get{return Language+(Sound?"音轨":Soft?"软字幕（可提取）":"字幕")+" "+Codec;}}
        public string WithNumber(int n){
            string label=Codec.StartsWith("A_",StringComparison.Ordinal)?Codec.Substring(2):Codec;
            return "音轨 "+n+"  ·  "+Language+"  ·  "+(label.Length>0?label:"编码未标");
        }
    }
    static Track EntryInfo(Stream f,long stop){
        string codec="",lang="",ietf="";int kind=0;
        while(f.Position<stop){
            long end;var id=Element(f,stop,out end);
            if(id==0x83 && end-f.Position==1)kind=f.ReadByte();
            if((id==0x86 || id==0x22B59C || id==0x22B59D) && end-f.Position<=128){
                var bytes=new byte[end-f.Position];if(f.Read(bytes,0,bytes.Length)!=bytes.Length)throw new EndOfStreamException();
                string str=Encoding.UTF8.GetString(bytes).TrimEnd('\0');
                if(id==0x86)codec=str;else if(id==0x22B59C)lang=str;else ietf=str;
            }
            f.Position=end;
        }
        if(kind!=2 && kind!=17)return null;
        string l=ietf!=""?ietf:lang;
        bool zh=Regex.IsMatch(l,"^(zh|zho|chi|cmn)(-|$)",RegexOptions.IgnoreCase);
        bool ja=Regex.IsMatch(l,"^(ja|jpn)(-|$)",RegexOptions.IgnoreCase);
        bool soft=kind==17 && Regex.IsMatch(codec,"^S_TEXT/(ASS|SSA|UTF8|WEBVTT)$");
        string language=ja?"日语":zh?"中文":Regex.IsMatch(l,"^(en|eng)(-|$)",RegexOptions.IgnoreCase)?"英语":
            Regex.IsMatch(l,"^(ko|kor)(-|$)",RegexOptions.IgnoreCase)?"韩语":
            Regex.IsMatch(l,"^yue(-|$)",RegexOptions.IgnoreCase)?"粤语":
            String.IsNullOrWhiteSpace(l) || l=="und"?"语种未标":l;
        return new Track{Language=language,Codec=codec,Sound=kind==2,Soft=soft};
    }
    public static string Read(Stream f){
        var tracks=new List<Track>();long stop,end;
        if(Element(f,f.Length,out end)!=0x1A45DFA3)throw new InvalidDataException("非有效 MKV 头");
        f.Position=end;int budget=10000;
        while(f.Position<f.Length && budget-->0){
            long id=Element(f,f.Length,out stop);
            if(id==0x18538067){
                while(f.Position<stop && budget-->0){
                    long section=Element(f,stop,out end);
                    if(section==0x1654AE6B){
                        while(f.Position<end && budget-->0){
                            long t;
                            if(Element(f,end,out t)==0xAE && t-f.Position<1000000){
                                var track=EntryInfo(f,t);
                                if(track!=null)tracks.Add(track);
                            }
                            f.Position=t;
                        }
                        var audio=tracks.Where(t=>t.Sound).ToList();
                        var subs=tracks.Where(t=>!t.Sound).Select(t=>t.Description);
                        if(audio.Count>1)return "已核对 "+audio.Count+" 条音轨\n"+
                            String.Join("\n",audio.Select((t,i)=>t.WithNumber(i+1)).Concat(subs));
                        return tracks.Count==0?"未识别音轨或字幕":"轨道标签确认："+String.Join(" / ",audio.Select(t=>t.Description).Concat(subs));
                    }
                    f.Position=end;
                }
            }
            f.Position=stop;
        }
        return "未找到可读轨道表";
    }
    public static string Inspect(string file){
        string stem=Path.GetFileNameWithoutExtension(file);
        var subs=Directory.EnumerateFiles(Path.GetDirectoryName(file)).Select(Path.GetFileName).Where(n=>
            n.StartsWith(stem,StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(n.Substring(stem.Length),@"(?i)^(?:[. _-].*)?\.(ass|srt)$")).ToList();
        string info="仅检查 MKV 轨道";
        if(file.EndsWith(".mkv",StringComparison.OrdinalIgnoreCase)){
            try{using(var f=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))info=Read(f);}
            catch(Exception ex){info="轨道读取失败："+ex.Message;}
        }
        return info+(subs.Count>0?"\n同名外挂文件："+String.Join(" / ",subs):"\n未见同名 ASS/SRT");
    }
}
partial class App {
    partial void InspectSetup(){
        Click("Inspect",Inspect);
        SetupPicker();
    }
    partial void SetupPicker();
    async void Inspect(){
        var v=Episodes.SelectedItem as Video;
        if(v==null || v.IsBook){Status("请选择一个视频文件。");return;}
        Btn("Inspect").IsEnabled=false;
        try{
            v.Check=await Task.Run(()=>Tracks.Inspect(v.FileName));Episodes.Items.Refresh();Save();
            if(Episodes.SelectedItem==v){
                EpisodeChanged();UI<Expander>("MoreInfo").IsExpanded=true;Box("Summary").ScrollToHome();
            }
            Status("已读取本地文件，结果见文件与轨道。");
        }catch(Exception ex){Status(ex.Message);}finally{var row=Episodes.SelectedItem as Video;Btn("Inspect").IsEnabled=row!=null && !row.IsBook;}
    }
}
