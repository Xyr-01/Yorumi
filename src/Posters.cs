using System;
using System.IO;
using System.Linq;
using System.ComponentModel;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading;
using System.Threading.Tasks;

public partial class Work : INotifyPropertyChanged {
    public event PropertyChangedEventHandler PropertyChanged;
    BitmapImage cover,detail;
    public BitmapImage Detail {get{return detail??cover;}set{
        detail=value;
        if(PropertyChanged!=null)PropertyChanged(this,new PropertyChangedEventArgs("Detail"));
    }}
    public BitmapImage Cover {get{return cover;}set{cover=value;Detail=null;if(PropertyChanged!=null)PropertyChanged(this,new PropertyChangedEventArgs("Cover"));}}
    public string Flag {get{return Gap?"缺集":"";}}
    public string Badge {get{return Novel?"轻小说":Web && BD?"BD / WEB":BD?"BD":Web?"WEB":Rows.Any(x=>x.Version=="DVD")?"DVD":"";}}
    public string Shade {get{
        var colors=new[]{"#2F4760","#315354","#4A4868","#63465A","#554B47","#465A50","#405368"};
        uint index=0;
        foreach(char c in Title??"")index=unchecked(index*31+c);
        return colors[index%colors.Length];
    }}
}
public static partial class Posters {
    internal static string Location(string dir,Work w){
        return CacheFile.Keyed(dir,(w.Novel?"book":"anime")+Entry.Norm(w.Title),".jpg");
    }
    static BitmapImage Decode(byte[] bytes,int width=350){
        using(var stream=new MemoryStream(bytes)){
            var photo=new BitmapImage();
            photo.BeginInit();photo.CacheOption=BitmapCacheOption.OnLoad;photo.DecodePixelWidth=width;
            photo.StreamSource=stream;photo.EndInit();photo.Freeze();return photo;
        }
    }
    static readonly Regex PublicCover=new Regex(@"\Ahttps://lain\.bgm\.tv/(?:r/[0-9]{1,4}/)?pic/cover/(?:[a-zA-Z0-9_-]+/)*[a-zA-Z0-9_-]+\.(?:jpg|jpeg|png)\z");
    internal static string Original(string url){
        return PublicCover.IsMatch(url??"")?Regex.Replace(url,@"/r/\d+/pic/","/pic/"):null;
    }
    internal static string CoverUrl(Subject.Images images,bool preview=false){
        if(images==null)return null;
        var urls=preview?new[]{images.grid,images.common,images.large}:new[]{images.common,images.large,images.grid};
        return urls.FirstOrDefault(url=>Original(url)!=null);
    }
    static int NativeWidth(byte[] data){
        using(var stream=new MemoryStream(data)){
            var frame=BitmapDecoder.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None).Frames[0];
            if(frame.PixelWidth<=0 || frame.PixelHeight<=0 || frame.PixelWidth>24000 || frame.PixelHeight>24000 ||
                frame.PixelHeight>frame.PixelWidth*6)throw new InvalidDataException();
            return frame.PixelWidth;
        }
    }
    static byte[] Sample(byte[] bytes){
        var image=Decode(bytes,16);
        var rgb=new System.Windows.Media.Imaging.FormatConvertedBitmap(image,System.Windows.Media.PixelFormats.Bgr24,null,0);
        int stride=rgb.PixelWidth*3;
        var data=new byte[rgb.PixelHeight*stride];rgb.CopyPixels(data,stride,0);return data;
    }
    internal static bool SameArt(byte[] first,byte[] second){
        var a=Sample(first);var b=Sample(second);
        if(a.Length!=b.Length || a.Length==0)return false;
        long diff=0;
        for(int i=0;i<a.Length;i++)diff+=Math.Abs(a[i]-b[i]);
        return diff<=a.Length*8;
    }
    // Key the large image by the actual thumbnail. Changing the chosen cover never revives the last one.
    internal static BitmapImage Detail(string dir,Work w,bool network,CancellationToken cancel){
        var path=Location(dir,w);
        if(!File.Exists(path))return null;
        byte[] thumb=File.ReadAllBytes(path);
        string hash;
        using(var sha=System.Security.Cryptography.SHA256.Create())hash=Convert.ToBase64String(sha.ComputeHash(thumb));
        string hd=CacheFile.Keyed(dir,"detail/"+hash,".jpg");
        if(File.Exists(hd)){
            try{
                var stored=File.ReadAllBytes(hd);
                return Decode(stored,Math.Min(1536,NativeWidth(stored)));
            }catch(Exception){}
        }
        int width=NativeWidth(thumb);
        if(!network || width>=1200 || w.Title.Length>64 || Regex.IsMatch(w.Title,@"[\\/@]|(?i)\b(?:mkv|mp4|x265|FLAC|BDRip)\b"))
            return Decode(thumb,Math.Min(width,1536));
        cancel.ThrowIfCancellationRequested();
        string link=CacheFile.Keyed(dir,"source/"+hash,".txt");
        string url=File.Exists(link)?Original(File.ReadAllText(link)):null;
        if(url==null){
            var match=Match(w.Title,Subject.Find(w.Title,false));
            if(match!=null)url=Original(match.images.large)??Original(CoverUrl(match.images));
        }
        if(url!=null){
            var data=Source.Bytes(url,null,cancel);
            cancel.ThrowIfCancellationRequested();
            int larger=NativeWidth(data);
            if(larger>width && SameArt(thumb,data)){
                var result=Decode(data,Math.Min(larger,1536));
                CacheFile.Write(hd,stream=>stream.Write(data,0,data.Length),cancel);
                return result;
            }
        }
        return Decode(thumb,Math.Min(width,1536));
    }
    public static BitmapImage Thumbnail(Subject row){
        if(row==null || row.images==null)return null;
        byte[] data;
        return ReadCover(CoverUrl(row.images,true),85,CancellationToken.None,ReadBytes,out data);
    }
    public static Subject Match(string title,IEnumerable<Subject> options){
        string wanted=Entry.Norm(title);
        if(wanted.Length==0 || options==null)return null;
        var rows=options.Where(x=>x.images!=null && x.id>0).ToList();
        var exact=rows.Where(x=>new[]{x.name_cn,x.name}.Any(y=>!String.IsNullOrEmpty(y) && Entry.Norm(y)==wanted)).ToList();
        if(exact.Count==1)return exact[0];
        if(exact.Count>1)return exact.Count(x=>x.platform=="TV")==1?exact.First(x=>x.platform=="TV"):null;
        var aliases=rows.Where(x=>x.Season==1 && x.Titles().Any(y=>!String.IsNullOrEmpty(y) && Entry.Norm(y)==wanted)).ToList();
        if(aliases.Count==1)return aliases[0];
        var extended=rows.Where(x=>x.platform=="TV" && x.Season==1 && wanted.Length>=4 &&
            Entry.Norm(Regex.Replace(x.name_cn??"",@"\s+[A-Z][A-Z ]+$",""))==wanted).ToList();
        return extended.Count==1?extended[0]:null;
    }
    internal static BitmapImage CachedCover(string file){
        if(File.Exists(file)){
            try{return Decode(File.ReadAllBytes(file));}catch(Exception){}
        }
        return null;
    }
    public static BitmapImage Get(string dir,Work w,bool network,Subject chosen=null,bool useExisting=false,CancellationToken cancel=default(CancellationToken)){
        string file=Location(dir,w);
        if(chosen==null || useExisting){
            var cached=CachedCover(file);
            if(cached!=null)return cached;
        }
        if(!network || w.Novel && chosen==null)return null;
        if(chosen==null){
            if(w.Title.Length>64 || Regex.IsMatch(w.Title,@"[\\/@]|(?i)\b(?:mkv|mp4|x265|FLAC|BDRip)\b"))return null;
            chosen=Match(w.Title,Subject.Find(w.Title,false));
        }
        if(chosen==null || chosen.images==null)return null;
        string url=CoverUrl(chosen.images);
        byte[] data;
        var result=DownloadCover(file,url,cancel,out data);
        if(result!=null && !w.Novel && !useExisting){
            string hash;
            using(var sha=System.Security.Cryptography.SHA256.Create())hash=Convert.ToBase64String(sha.ComputeHash(data));
            var source=System.Text.Encoding.UTF8.GetBytes(Original(chosen.images.large??url)??url);
            CacheFile.Write(CacheFile.Keyed(dir,"source/"+hash,".txt"),stream=>stream.Write(source,0,source.Length),cancel);
        }
        return result;
    }
    internal static BitmapImage DownloadCover(string file,string url,CancellationToken cancel,out byte[] bytes){
        var result=ReadCover(url,350,cancel,ReadBytes,out bytes);
        if(result==null)return null;
        cancel.ThrowIfCancellationRequested();
        var data=bytes;
        CacheFile.Write(file,stream=>stream.Write(data,0,data.Length),cancel);
        return result;
    }
}
partial class App {
    string CoverDirectory {get{return Path.Combine(Path.GetDirectoryName(path),"Covers");}}
    readonly HashSet<Work> tried=new HashSet<Work>();
    bool getting;
    Work enlarged;
    CancellationTokenSource detailRequest;
    readonly HashSet<string> triedDetails=new HashSet<string>();
    void ClearDetail(){
        if(detailRequest!=null){detailRequest.Cancel();detailRequest=null;}
        if(enlarged!=null){enlarged.Detail=null;enlarged=null;}
    }
    async void ShowDetail(Work work){
        ClearDetail();
        if(work==null || work.Novel || work.Cover==null || db.PlainHeader || closing || !Works.IsVisible)return;
        enlarged=work;
        using(var request=new CancellationTokenSource()){
            detailRequest=request;
            var photo=work.Cover;
            try{
                await Task.Delay(320,request.Token);
                if(closing || work!=Current || work.Cover!=photo || !Works.IsVisible)return;
                bool online=!db.OfflineCovers && !triedDetails.Contains(work.Title);
                string dir=CoverDirectory;
                var result=await Task.Run(()=>Posters.Detail(dir,work,online,request.Token));
                if(closing || request.IsCancellationRequested || work!=Current || work.Cover!=photo)return;
                if(online)triedDetails.Add(work.Title);
                work.Detail=result;
            }catch(Exception){ /* Retain the original tile on cancellation or a CDN error. */ }
            finally{if(detailRequest==request)detailRequest=null;}
        }
    }
    void SetupCovers(){
        Works.IsVisibleChanged+=delegate{ShowDetail(Current);};
        var online=UI<CheckBox>("OnlineCovers");
        online.IsChecked=!db.OfflineCovers;
        online.Click+=delegate{db.OfflineCovers=online.IsChecked!=true;tried.Clear();bookArtTried.Clear();triedDetails.Clear();ShowDetail(Current);
            if(calendar!=null)foreach(var row in calendar.Shows)row.ClearArtAttempt();
            QueueCalendarArt();
            Save();Status(db.OfflineCovers?"仅使用已缓存的封面。":"浏览时会按番剧名匹配 Bangumi 封面。");};
        Click("ChangeCover",()=>{if(Current!=null)SelectSubject(Current);});
        var tick=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(450)};
        tick.Tick+=delegate{FillCovers();};
        win.Loaded+=delegate{tick.Start();FillCovers();};
        win.Closed+=delegate{tick.Stop();ClearDetail();};
    }
    async void FillCovers(){
        if(getting || closing || !Works.IsVisible || win.WindowState==WindowState.Minimized)return;
        var visible=PosterWall.Visible<Work>(Works).Where(x=>x.Cover==null && !tried.Contains(x)).ToList();
        if(visible.Count==0)return;
        getting=true;
        try{
            foreach(var w in visible){
                if(closing)return;
                var local=await Task.Run(()=>Posters.Get(CoverDirectory,w,false));
                if(local!=null){w.Cover=local;if(w==Current)TintHeader();}
                if(w.Novel || db.OfflineCovers || local!=null)tried.Add(w);
            }
            foreach(var w in visible.Where(w=>!tried.Contains(w)).Take(2)){
                if(closing || db.OfflineCovers || !Works.IsVisible)return;
                tried.Add(w);
                var image=await Task.Run(()=>Posters.Get(CoverDirectory,w,true));
                if(w.Cover==null){w.Cover=image;if(w==Current)TintHeader();}
                await Task.Delay(240);
            }
        }catch(Exception ex){Btn("ChangeCover").ToolTip="自动加载失败，可手动选择。"+ex.Message;}
        finally{getting=false;}
    }
}
