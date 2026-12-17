using System;
using System.Text.RegularExpressions;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows.Controls;

public partial class Hit {
    public string ShortTitle,Evidence,DetailError;
    public bool Reading,ReadPage,Priority,CheckFiles;
    public string FileError;
    public string DisplayName {get{return ShortTitle==null?Title:Group+"    "+Spec;}}
    public bool HasPage {get{return Regex.IsMatch(Url??"", @"^https://(?:mikanani\.me/Home/Episode/[0-9a-fA-F]{40}|acg\.rip/t/\d+)$");}}
    static string Fields(string details){
        return String.Join("\n",(details??"").Split('\n').Select(x=>x.Trim()).Where(x=>x.Length<=180 &&
            Regex.IsMatch(x,@"(?i)^(?:片源|视频来源|視頻來源|视频|視頻|Video(?: source)?|Source|音轨|音軌|音频|音頻|Audio|字幕|Subtitles?|集数|集數|压制|壓制|字幕组|字幕組|文件发布|文件發佈)(?:\s*(?:[\[\(]\d+[\]\)]|#?\d{1,2}))?\s*[:：]")).Distinct().Take(14));
    }
    public static string Intro(string html,bool mikan){
        string begin=mikan?"class=\"episode-desc\"":"class=\"panel-body post-content\"";
        string end=mikan?"class=\"cd-top":"class=\"panel-footer";
        int start=html.IndexOf(begin,StringComparison.Ordinal);
        if(start<0)return "";
        start=html.IndexOf('>',start)+1;
        int stop=html.IndexOf(end,start,StringComparison.Ordinal);
        if(stop<start || start==0)return "";
        string text=html.Substring(start,Math.Min(stop-start,150000));
        text=Regex.Replace(text,@"(?is)<(script|style)\b[^>]*>.*?</\1>"," ");
        text=Regex.Replace(text,@"(?i)<(?:br\b[^>]*|/p|/div|/li|/tr)>","\n");
        text=WebUtility.HtmlDecode(Regex.Replace(text,@"<[^>]*(?:>|$)",""));
        return String.Join("\n",text.Split('\n').Select(l=>l.Trim()).Where(l=>l!="" && !l.Contains("http") &&
            !Regex.IsMatch(l,@"(?i)招募|QQ群|交流群|聊天群|爱发电|邮箱|联系本组|\.mkv|\.mp4|\.torrent")).Take(50));
    }
    public Hit Enrich(Entry e,Func<string,string> read){
        if(!HasPage)return this;
        string body=Intro(read(Url),Url.Contains("mikanani.me"));
        if(String.IsNullOrEmpty(body))throw new Exception("未读到发布说明");
        var h=Anime(e,Title,Url,Source,(Evidence??"")+"\n"+body);
        if(h==null)return this;
        h.Seeders=Seeders;h.Leechers=Leechers;h.SeedSource=SeedSource;h.Private=Private;
        h.Description=body;h.Torrent=Torrent;h.Magnet=Magnet;h.Bytes=Bytes;h.Date=Date;h.ReadPage=true;
        return h;
    }
    public static void CheckPages(Entry e,Batch batch,Func<string,string> read){
        if(e.Novel)return;
        foreach(var h in batch.Hits.Where(x=>x.HasPage && x.Spec.StartsWith("BD")).Take(3).ToArray()){
            try{batch.Hits[batch.Hits.IndexOf(h)]=h.Enrich(e,read);}
            catch(Exception){batch.Notes.Add(h.Source+" 简介未读到");}
        }
    }
}
partial class App {
    void ReadTopPages(Batch arrivals){
        var top=arrivals.Hits.Where(x=>x.HasPage && x.Spec.StartsWith("BD")).OrderByDescending(x=>x.PreferredRelease).ThenByDescending(x=>x.Rank).Take(3).ToArray();
        var first=top.FirstOrDefault(x=>x.Torrent!=null);
        if(first!=null && !db.ManualPreview)first.CheckFiles=true;
        foreach(var h in top)LoadIntro(h,true);
    }
    async void LoadIntro(Hit h,bool important=false){
        if(!h.HasPage || h.ReadPage || h.DetailError!=null)return;
        if(important)h.Priority=true;
        if(h.Reading)return;
        h.Reading=true;
        var search=results;var e=query;int id=searchId;
        await Task.Delay(380);
        if(closing || (!h.Priority && Chosen!=h) || search!=results || id!=searchId){h.Reading=false;return;}
        try{
            var improved=await Task.Run(()=>h.Enrich(e,Source.Get));
            if(search!=results || id!=searchId || closing)return;
            h.ApplyPage(e,improved);
            Display();
        }catch(Exception ex){h.DetailError="简介读取失败，保留原有信息。"+ex.Message;}
        finally{
            if(!closing && search==results && id==searchId && h.CheckFiles && h.Manifest==null && !db.ManualPreview)
                VerifyFiles(e,search,id,h);
            else h.Reading=false;
            if(!closing && Chosen==h && query!=null)ShowIntro(h);
        }
    }
    async void VerifyFiles(Entry e,Batch batch,int id,Hit h){
        try{
            var t=await FetchFiles(h);
            if(closing || id!=searchId || results!=batch || db.ManualPreview)return;
            h.Magnet=t.Magnet;
            h.ApplyFiles(e,t);
            Display();
        }catch(Exception ex){h.FileError="清单未读到，保留发布标注。"+ex.Message;}
        finally{h.Reading=false;if(!closing && Chosen==h && query==e)ShowIntro(h);}
    }
    string VersionReason(Hit h){
        if(h.Inconsistent)return "文件与原始发布信息不一致，已暂停下载。";
        if(h.IsAlternativeRow)return "正在预览本集的其他版本。行内下载只使用这个版本。";
        if(h.VersionVisibility!=System.Windows.Visibility.Visible)
            return h.Passed?"通过当前规格检查。":h.PriorityDisc?"优先发布组的 BD，仍需核对集数与规格。":"当前版本的规格来自"+h.EvidenceLabel+"。";
        var signals=Video.Join("、",h.Passed?"符合规格":"",h.PreferredRelease?"优先发布组":"",
            h.KindText=="BD"?"BD 片源":"",h.External?"外挂字幕":"",h.Lossless?"无损音轨":"",
            h.Captions.Contains("内封")?"内封字幕":"");
        return signals!=""?"推荐依据　"+signals+"。点集数旁的箭头可比较同集版本。":
            "同集按可下载性、规格和做种情况排序，可展开集数比较。";
    }
    void ShowIntro(Hit h){
        Text("HitName").Text=Video.Join("  ·  ",h.RowTeam,h.RowEpisode,h.SizeForSort>1?h.RowSize:"大小未标注");
        Text("HitName").ToolTip=Video.Join("\n",Text("HitName").Text,h.SeedInfo);
        Text("ReleaseMeta").Text=Video.Join("  ·  ",h.Source,Hit.CleanField(h.When),
            query.Novel?"":h.Seeders.HasValue?h.SeedLabel:"做种未上报");
        var tags=new[]{h.Medium,h.Resolution,h.Codec,h.Language,Video.AudioLabel(Hit.CleanField(h.Audio)),h.Subtitle}
            .Select(Hit.CleanField).Where(x=>x!="").Distinct().ToArray();
        UI<ItemsControl>("SpecTags").ItemsSource=tags;
        string technical=h.Technical;
        Box("Detail").Text=query.Novel?(h.ShortTitle??h.Title)+"   "+h.Episode+"\n"+h.Spec:
            technical.Contains("\n")?String.Join("\n",technical.Split('\n').Skip(1)):tags.Length==0?"来源未标注详细规格":"";
        Box("Detail").Visibility=Box("Detail").Text==""?System.Windows.Visibility.Collapsed:System.Windows.Visibility.Visible;
        Box("Detail").ToolTip=h.Title;
        Text("Why").Text=h.Manifest!=null || h.PriorityDisc && !h.Passed?h.Reason:"";
        Text("Why").Visibility=String.IsNullOrEmpty(Text("Why").Text)?System.Windows.Visibility.Collapsed:System.Windows.Visibility.Visible;
        Text("Why").ToolTip=h.Reason;
        Text("Why").SetResourceReference(TextBlock.ForegroundProperty,h.Passed?"Muted":"Signal");
        var desc=(h.Description??"").Trim();
        if(query.Novel){
            Box("Description").Text=desc==""?"请在原页查看发售、试读和购买信息。":desc+"\n完整性请以原页为准。";
        }else{
            string data=desc==""?h.Evidence:desc;
            string note=h.DetailError??(h.HasPage && !h.ReadPage?"正在读取发布页…":"");
            if(h.Manifest!=null)note+="  ·  正片 "+h.Manifest.MainCount+"  /  字幕 "+h.Manifest.SubtitleCount+"  /  "+h.Manifest.Coverage;
            else if(h.FileError!=null)note+="  ·  "+h.FileError;
            Text("ReleaseReason").Text=VersionReason(h);
            string evidence=h.Manifest!=null?"已核对文件清单":h.ReadPage || !String.IsNullOrEmpty(h.Evidence)?"规格来自标题和发布说明":"规格来自发布标题";
            Text("ReleaseEvidence").Text=Video.Join("  ·  ",evidence,note);
            string digest=h.Private?null:Hit.Digest(h.Magnet);
            Box("Description").Text=Video.Join("\n\n",h.Title,data,
                digest!=null && (data??"").IndexOf(digest,StringComparison.OrdinalIgnoreCase)<0?"文件标识  "+digest:"");
        }
    }
}
