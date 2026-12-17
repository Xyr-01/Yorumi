using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

public class Weekly {
    public string Group,Site,Signature,Format;
    public int Start;
    public long Since;
    public bool Paused;
    public List<int> Done=new List<int>();
    public class Handoff {
        public int No;
        public string Hash;
    }
    public List<Handoff> Pending=new List<Handoff>();
    public string State;
    public string Summary {get{return Pending.Count==0?State:Pending.Count+" 集未收到客户端回执";}}
    public int Latest {get{return Done.Concat(new[]{Start}).Max();}}
    static readonly Regex One=new Regex(@"(?ix)(?<before> S\d{1,2}[\ ._-]*E | (?<![a-z])EP?\.?\s* | 第 \s* | \[ \s* | 【 \s* | \s[-–]\s* )
        (?<n>\d{1,3})(?:v[1-9]\d*)?(?= [\]】\ ._\(]| [话話集] | END | $ )");
    static readonly Regex Other=new Regex(@"(?i)(?<![a-z])(?:OP|ED|NCOP|NCED|CM|PV|OVA|OAD|SP|OST|trailer|bonus|movie|extras?)(?![a-z])|预告|預告|合集|全[集話话]|剧场|劇場|外传|外傳|总集|總集|特别篇|特別篇|特典|前导|前導|先行|招募|番外|无字幕|無字幕|\d+\s*[-~～+&–]\s*\d+\s*(?:[话話集\]】]|$)|\d+\.\d+\s*(?:[话話集\]】]|$)");
    public class Episode {
        public Hit Hit;
        public int No;
        public string Key;
    }
    public static Episode Read(Entry e,Hit h){
        if(e==null || e.Novel || h==null || String.IsNullOrWhiteSpace(h.Title) || !h.CanDownload || h.Date==default(DateTime) ||
            string.IsNullOrEmpty(h.Group) || h.Group=="未知" || h.Medium==null || !h.Medium.StartsWith("WEB"))return null;
        string title=h.Title.Normalize(NormalizationForm.FormKC);
        if(Video.MiniTheater.IsMatch(title) || Other.IsMatch(title) || Video.Format(title)!="WEB / TV")return null;
        if(!Regex.IsMatch(title,@"(?i)简[日繁体中]|簡[日繁體中]|繁[日中体體]|中文|中字|CH[ST]|zh[-_](?:cn|tw|hans|hant)") ||
            Regex.IsMatch(title,@"(?i)硬字|内嵌|內嵌|烧录|燒錄|hard[ ._-]?sub|hardsubbed|(?:无|無|未附|不含)(?:中文|中字)"))return null;
        int season=Video.GetSeason(title);
        if(season==0?e.Number!="1" || !Hit.PlainTitle(e,title):season.ToString()!=e.Number)return null;
        var ms=One.Matches(title).Cast<Match>().Where(m=>{
            int n=int.Parse(m.Groups["n"].Value);
            if(n<1 || n==720 || n==480 || n==264 || n==265)return false;
            var tail=title.Substring(m.Index+m.Length);
            return !Regex.IsMatch(tail,@"^(?:\.\d|[ _]*[-~～+&–][ _]*(?:E)?\d)",RegexOptions.IgnoreCase);
        }).ToList();
        if(ms.Count>1){
            var numbered=Video.MarkedEpisode(title);
            if(numbered.Success && !numbered.Groups[2].Success)
                ms.RemoveAll(m=>m.Groups["n"].Index<numbered.Groups[1].Index &&
                    e.Names.Any(n=>Entry.Norm(n)==m.Groups["n"].Value));
        }
        if(ms.Count!=1)return null;
        var ep=ms[0];
        if(!e.Names.Any(x=>Entry.Norm(x)!="" && Entry.Norm(title.Substring(0,ep.Index)).Contains(Entry.Norm(x))))return null;
        string token=title.Substring(0,ep.Groups["n"].Index)+"#"+title.Substring(ep.Index+ep.Length);
        token=Regex.Replace(token,@"(?i)(?<![a-z])(?:END|FIN)(?![a-z])|完结|完結|最终话|最終話","");
        var pieces=token.Split('#');
        if(pieces.Length!=2)return null;
        string key=Entry.Norm(pieces[0])+"|"+Entry.Norm(pieces[1]);
        return new Episode{Hit=h,No=int.Parse(ep.Groups["n"].Value),Key=key};
    }
    public static Weekly Create(Entry e,Hit chosen,IEnumerable<Hit> list,DateTime now){
        var ep=Read(e,chosen);
        if(ep==null)throw new Exception("请选择标有字幕组、WEB 和中文字幕的单集。");
        var rule=new Weekly{Group=chosen.Group,Site=chosen.Source,Signature=ep.Key,Start=ep.No,Since=now.ToUniversalTime().Ticks,
            Format=Video.Join(" · ",chosen.Medium,chosen.Resolution=="未知"?"":chosen.Resolution,chosen.Subtitle=="未知"?"中字":chosen.Subtitle)};
        rule.Start=rule.Matched(e,list).Select(x=>x.No).Concat(new[]{ep.No}).Max();
        rule.State="从第 "+(rule.Start+1)+" 集开始";
        return rule;
    }
    internal bool SameRelease(Weekly other){
        return other!=null && Site==other.Site && Group==other.Group && Signature==other.Signature;
    }
    internal IEnumerable<Episode> Matched(Entry e,IEnumerable<Hit> rows){
        return rows.Where(h=>h.Source==Site && h.Group==Group).Select(h=>Read(e,h)).Where(ep=>ep!=null && ep.Key==Signature);
    }
    public List<Episode> Updates(Entry e,IEnumerable<Hit> rows,DateTime now){
        if(Paused || Since<=0 || Start<1)return new List<Episode>();
        long cutoff=now.ToUniversalTime().AddHours(1).Ticks;
        return Matched(e,rows).Where(ep=>ep.No>Start && !Done.Contains(ep.No) && !Pending.Any(p=>p.No==ep.No) && ep.Hit.Date.ToUniversalTime().Ticks>Since && ep.Hit.Date.ToUniversalTime().Ticks<=cutoff)
            .GroupBy(ep=>ep.No).Select(g=>g.OrderByDescending(ep=>ep.Hit.Date).First()).OrderBy(ep=>ep.No).ToList();
    }
    public static bool Local(Entry item,int n,IEnumerable<Video> files){
        return files.Any(v=>!v.IsBook && (v.Ep==n || v.OriginalEp==n && n>0) && String.IsNullOrEmpty(v.Extra) && Math.Max(1,v.Season).ToString()==item.Number && v.MatchesSeries(item));
    }
    public static void Verify(Torrent t,int number=0,string season=null){
        if(t.Details.MainCount!=1 || t.Files.Any(p=>Regex.IsMatch(p.Name,@"(?i)\.(exe|js|jse|vbs|vbe|bat|cmd|com|msi|lnk|pif|url|scr|ps1|hta|dll|iso|chm|reg|wsf|cpl|sys|sct|jar|msp|html?)$")))
            throw new InvalidDataException("文件清单不适合自动下载，请查看原页。");
        if(number<=0)return;
        string leaf=Path.GetFileNameWithoutExtension(t.Files.Single(f=>f.Main).Name);
        int seasonId=Video.GetSeason(leaf);
        var marked=Regex.Matches(leaf,@"(?i)(?:S\d{1,3}E|(?<![A-Z])EP?\.?\s*|第\s*|\[|【)(\d{1,3}(?:\.\d+)?)(?=$|[\]】话話集 ._-]|v\d)")
            .Cast<Match>().Select(m=>m.Groups[1].Value.TrimStart('0')).Where(x=>!new[]{"","480","720","264","265"}.Contains(x)).Distinct().ToArray();
        var explicitNo=Video.MarkedEpisode(leaf);
        if(explicitNo.Success && !explicitNo.Groups[2].Success)marked=new[]{explicitNo.Groups[1].Value.TrimStart('0')};
        if((seasonId>0 && season!=null && seasonId.ToString()!=season) || (marked.Length>0 && !marked.Contains(number.ToString())))
            throw new InvalidDataException("正片的季或集数与订阅不符，请手动核对。");
    }
}
partial class App {
    Weekly pendingRule;
    Weekly priorRule;
    Hit pendingWeb;
    CheckBox autoOption;
    void SetupWeekly(){
        Click("Follow",OpenFollow);
        Click("CancelFollow",()=>UI<Popup>("FollowBox").IsOpen=false);
        Click("ConfirmFollow",AcceptFollow);
        Click("ResolveFollow",ResolveNext);
        Click("PauseFollow",()=>{
            var e=Selected();if(e.Weekly==null)return;
            e.Weekly.Paused=!e.Weekly.Paused;
            Save();Grid("List").SelectedItem=e;
            Status((e.Weekly.Paused?"已暂停 WEB 下载":"已恢复 WEB 下载")+"，BD 仍单独提醒。");
        });
        Click("StopFollow",()=>{
            var e=Selected();if(e.Weekly==null)return;
            if(MessageBox.Show(win,"停止「"+e.Names[0]+"」的 WEB 自动下载？仍会等 BD，已下载文件全部保留。","停止追番",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            e.Weekly=null;Save();Grid("List").SelectedItem=e;Status("已停止 WEB 自动下载。");
        });
        Grid("List").SelectionChanged+=delegate{ShowWebState();};
        ShowWebState();
    }
    void ShowWebState(){
        var item=Grid("List").SelectedItem as Entry;
        Btn("Load").IsEnabled=Btn("Remove").IsEnabled=item!=null;
        Btn("Notice").IsEnabled=item!=null && !String.IsNullOrEmpty(item.Notice);
        Btn("Find").IsEnabled=item!=null && !busy;
        var r=item==null?null:item.Weekly;
        Btn("PauseFollow").Visibility=Btn("StopFollow").Visibility=r==null?Visibility.Collapsed:Visibility.Visible;
        Btn("ResolveFollow").Visibility=r!=null && r.Pending.Count>0?Visibility.Visible:Visibility.Collapsed;
        Btn("PauseFollow").Content=r!=null && r.Paused?"恢复 WEB":"暂停 WEB";
        if(r!=null)Status(Video.Join("    ",r.Group,r.Site,r.Format,r.State,item.News));
    }
    void OpenFollow(){
        if(query==null || results==null || Chosen==null)return;
        if(busy || submittingBatch){Status("请在搜索或批量提交完成后订阅。");return;}
        if(!CanFollowTeam(Chosen)){Status("这个版本暂时无法订阅。");return;}
        pendingWeb=Chosen;
        pendingRule=Weekly.Create(query,pendingWeb,results.Hits,DateTime.UtcNow);
        var r=pendingRule;
        Text("WebTitle").Text=query.Names[0]+"  ·  "+query.Label;
        Text("WebVersion").Text=r.Group+"   /   "+r.Site+"\n"+r.Format;
        Text("WebPolicy").Text="从第 "+(r.Start+1)+" 集起自动交给 qBittorrent。只追这个来源、组和版本，不补旧集。BD 另行提醒。";
        var old=db.FindSubscription(query);
        priorRule=old==null?null:old.Weekly;
        bool replace=old!=null && old.Weekly!=null && !r.SameRelease(old.Weekly);
        if(old!=null && r.SameRelease(old.Weekly)){
            pendingWeb=null;pendingRule=null;
            SelectSubscription(old);
            Status("已订阅 "+old.Weekly.Group+"，追更起点和下载记录保持不变。");
            return;
        }
        if(replace && old.Weekly.Pending.Count!=0){
            pendingWeb=null;pendingRule=null;
            SelectSubscription(old);
            Status("原订阅还有任务等待客户端回执，请先在追更清单核对。");
            return;
        }
        if(replace)Text("WebPolicy").Text+=" 将替换原订阅 "+old.Weekly.Group+"，旧文件保留。";
        Btn("ConfirmFollow").Content=replace?"更换版本并自动下载新集":"订阅并自动下载新集";
        Text("WebFolder").Text=Intake.Folder(db,query);
        UI<CheckBox>("WebBackground").IsChecked=db.Auto;
        UI<CheckBox>("WebBackground").IsEnabled=!db.Auto;
        UI<Popup>("FollowBox").IsOpen=true;
    }
    void AcceptFollow(){
        if(query==null || pendingWeb!=Chosen || pendingRule==null){UI<Popup>("FollowBox").IsOpen=false;return;}
        var current=db.FindSubscription(query);
        if(busy || submittingBatch || !CanFollowTeam(Chosen) || (current==null?null:current.Weekly)!=priorRule ||
            priorRule!=null && priorRule.Pending.Count>0){
            UI<Popup>("FollowBox").IsOpen=false;
            Status("任务或订阅状态已变化，请核对追更清单后再试。");return;
        }
        if(client==null || !File.Exists(client)){
            UI<Popup>("FollowBox").IsOpen=false;Tab=DownloadPage;Status("请先选择 qBittorrent，再订阅本组。");return;
        }
        bool startAuto=UI<CheckBox>("WebBackground").IsChecked==true;
        UI<Popup>("FollowBox").IsOpen=false;
        SaveWeekly(query,pendingRule,startAuto);
        pendingWeb=null;pendingRule=null;
    }
    internal void SaveWeekly(Entry e,Weekly rule,bool automatic,bool stayOnResults=false){
        var previous=db.FindSubscription(e);
        if(previous!=null && previous.Weekly!=null && !rule.SameRelease(previous.Weekly) && previous.Weekly.Pending.Count>0)
            throw new InvalidOperationException("请先核对原订阅中等待客户端回执的任务。");
        var item=db.Put(new Entry{Title=e.Title,Number=e.Number,Total=e.Total,Owned=Video.Summary(files,e),SubjectId=e.SubjectId,AirDate=e.AirDate,Labels=e.Labels,Soft=e.Soft});
        var old=item.Weekly;
        // Re-subscribing uses the baseline the confirmation dialog just showed.
        if(rule.SameRelease(old)){
            rule.Done=old.Done.ToList();
            rule.Pending=old.Pending.ToList();
        }
        rule.Paused=false;
        item.Weekly=rule;
        if(automatic)db.Auto=true;
        Save();autoOption.IsChecked=timer.IsEnabled=db.Auto;
        if(!stayOnResults){SelectSubscription(item);ShowWebState();}
        Status("已订阅 "+rule.Group+"，"+rule.State+"。"+(client==null || !File.Exists(client)?"请在下载页配置 qBittorrent。":
            db.Auto?"运行时每 3 小时检查。":"点「一键检查更新」时下载新集，可在设置开启后台追更。"));
    }
    bool SkipKnownEpisode(Entry e,Weekly rule,Weekly.Episode ep){
        int number=ep.No;
        if(rule.Done.Contains(number) || rule.Pending.Any(p=>p.No==number))return true;
        string hash=Hit.Digest(ep.Hit.Magnet);
        if(Weekly.Local(e,number,files) || InRecentQueue(hash) ||
            db.Deliveries.Any(j=>j.Imported && j.Episode==number && j.Matches(e))){
            rule.Done.Add(number);
            rule.State="第 "+number+" 集"+(InRecentQueue(hash)?"已在客户端":"已在本地或曾入库");
            return true;
        }
        if(db.Deliveries.Any(j=>!j.Imported && j.Episode==number && j.Matches(e) && (hash==null || Hit.Digest(j.Hash)!=hash))){
            rule.State="第 "+number+" 集已有下载任务";
            return true;
        }
        return false;
    }
    internal async Task<int> RunWeekly(Entry e,Batch batch,bool background){
        var rule=e.Weekly;
        if(rule==null || rule.Paused)return 0;
        if(db.Disabled.Contains(rule.Site)){rule.State="来源已关闭";return 0;}
        foreach(var p in rule.Pending.Where(x=>Weekly.Local(e,x.No,files)).ToList())ResolveHandoff(rule,p,true,"本地已有");
        var rows=rule.Updates(e,batch.Hits,DateTime.UtcNow);
        int added=0;
        rule.State=batch.Hits.Any(x=>x.Source==rule.Site)?"暂无新集":"本站暂无匹配，请查看来源状态";
        Func<bool> stopped=()=>closing || e.Weekly!=rule || rule.Paused || !db.Items.Contains(e) || (background && !db.Auto) || db.Disabled.Contains(rule.Site);
        foreach(var ep in rows){
            if(stopped())break;
            Hit h=ep.Hit;string id=h.HashKey;
            if(!submitting.Add(id))continue;
            try{
                if(SkipKnownEpisode(e,rule,ep))continue;
                if(client==null || !File.Exists(client))throw new IOException("找不到 qBittorrent");
                Torrent meta=null;
                if(h.Torrent!=null){
                    meta=await FetchFiles(h);if(stopped())break;
                    Weekly.Verify(meta,ep.No,e.Number);h.Magnet=meta.Magnet;if(meta.Private)h.Private=true;
                    // A manual handoff or another check may have completed while the manifest was loading.
                    if(SkipKnownEpisode(e,rule,ep))continue;
                }
                if(stopped())break;
                if(h.Inconsistent || (h.Private && meta==null))throw new InvalidDataException("无法核对原种子，请手动确认。");
                var pending=new Weekly.Handoff{No=ep.No,Hash=Hit.Digest(h.Magnet)};
                if(pending.Hash==null)throw new InvalidDataException("资源标识无效。");
                if(WasHandedOff(h.Magnet)){
                    if(IsConfirmed(h.Magnet)){
                        rule.Done.Add(ep.No);rule.State="第 "+ep.No+" 集已核对";
                    }else{
                        rule.Pending.Add(pending);rule.State="第 "+ep.No+" 集有交接记录，请核对客户端。";
                    }
                    continue;
                }
                if(OwnClient){
                    if(background && !File.Exists(BundledClient.Ini)){rule.State="请先在下载页启动一次内置下载器。";break;}
                    await EnsureClient();
                    if(stopped())break;
                }
                var job=Intake.Plan(db,e,h,meta,ep.No);
                string folder=job.Directory;
                string target=meta==null?h.Magnet:meta.Save(TorrentDir);
                var command=QB.Command(client,target,folder,true);
                // Durable before launch. A crash in the uncertain window must never enqueue it again.
                rule.Pending.Add(pending);rule.State="第 "+ep.No+" 集等待客户端回执";Save();
                try{launchWeekly(command);}
                catch{
                    rule.Pending.Remove(pending);
                    rule.State="第 "+ep.No+" 集未启动，下一次检查可重试";
                    Save();throw;
                }
                added++;RecordJob(job);LogTransfer(h,PendingTransfer,e);
            }catch(Exception ex){
                rule.State="第 "+ep.No+" 集未完成交接。"+ex.Message;
                if(rule.Pending.Any(p=>p.No==ep.No))rule.State+=" 请在客户端核对，不会重复添加。";
                else rule.State+=" 可重试。";
                break;
            }finally{submitting.Remove(id);}
        }
        return added;
    }
}
