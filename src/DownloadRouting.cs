using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

partial class App {
    Hit alternativeTo;
    void SetupRoutes(){
        SetupCloud();
        var route=UI<ComboBox>("ManualRoute");
        route.SelectedIndex=Math.Max(0,Math.Min(db.ManualRoute,route.Items.Count-1));
        route.SelectionChanged+=delegate{
            db.ManualRoute=route.SelectedIndex;
            SaveOptions();
            if(Chosen!=null)ResetPreview();
        };
        Click("ChooseRoute",()=>{Tab=DownloadPage;UI<Expander>("TransferOptions").IsExpanded=true;route.Focus();});
        Click("SystemMagnet",()=>ActionFor("system"));
        Click("PikPak",()=>ActionFor("pikpak"));
        Click("SendQB",()=>Download(Chosen));
        Click("SwapRelease",()=>FindAlternative(Chosen));
        Click("AllReleases",()=>{
            alternativeTo=null;
            UI<ComboBox>("Order").SelectedIndex=0;
            Display();Status("已显示全部版本。");
        });
        Click("RetrySearch",RetrySearch);
        Grid("Transfers").SelectionChanged+=delegate{
            var chosen=Grid("Transfers").SelectedItem as Transfer;
            Btn("RetrySearch").IsEnabled=Tracked(chosen)!=null;
        };
    }
    Transfer Tracked(Transfer row){
        if(row==null || row.Private || row.Hash==null)return null;
        string hash=Hit.Digest(row.Hash);
        if(hash==null)return null;
        return db.History.FirstOrDefault(x=>!x.Private && Hit.Digest(x.Hash)==hash && !String.IsNullOrWhiteSpace(x.Series) && !String.IsNullOrWhiteSpace(x.Season));
    }
    void RetrySearch(){
        var source=Tracked(Grid("Transfers").SelectedItem as Transfer);
        if(source==null){Status("这条任务没有关联的搜索记录。");return;}
        var entry=new Entry{Title=source.Series,Number=source.Season};
        Fill(entry);
        Search(entry,new Hit{Magnet=Hit.Link(source.Hash),Title=source.Title,Episode=source.Episode});
    }
    void FindAlternative(Hit selected){
        if(selected==null || query==null || query.Novel)return;
        alternativeTo=selected;pinHit=false;
        ClearFilters();
        UI<ComboBox>("SiteFilter").SelectedIndex=0;
        UI<ComboBox>("Quality").SelectedIndex=0;
        UI<ComboBox>("Order").SelectedIndex=4;
        Display();
        Status("仅筛选其他候选，原任务和已下载文件保留。提交前请确认字幕、片源和集数。");
    }
    void RouteDownload(Hit hit){
        if(hit==null || hit.Sending)return;
        if(hit.Inconsistent){Status("资源标识不一致，请换一个版本。");return;}
        if(db.ManualRoute==0 && File.Exists(client)){Download(hit);return;}
        if(!hit.Private)switch(db.ManualRoute){
            case 2:ActionFor("copy");return;
            case 3:ActionFor("pikpak");return;
            case 4:ActionFor("quark");return;
            case 5:Btn("UseTorBox").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));return;
            case 6:ActionFor("system");return;
        }
        UI<Popup>("DownloadMenu").IsOpen=true;
        Status("请选择下载方式，自动追更仍使用 qBittorrent。");
    }
    internal static void ValidateChoice(Hit hit,Hit original){
        if(hit==null || hit.Inconsistent)throw new InvalidDataException("资源标识异常，已停止提交。");
        if(original!=null && !Hit.IsAlternative(original,hit))throw new InvalidDataException("核对后发现是同一资源或集数不符，请另选版本。");
    }
    void HandleMagnet(Hit hit,string action){
        ValidateChoice(hit,alternativeTo);
        string link=Hit.Link(hit.Magnet);
        if(link==null || hit.Private || hit.Inconsistent)throw new InvalidDataException("资源为私有、标识缺失或校验失败，已停止磁力交接。");
        if(action=="system"){
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(link){UseShellExecute=true});
            LogTransfer(hit,"已打开默认应用 · 待确认",query);
            DownloadStatus(hit,"已交给系统默认磁力应用，请在客户端确认。");
            return;
        }
        Clipboard.SetText(link);
        if(action=="copy"){DownloadStatus(hit,"磁力已复制。");return;}
        string service=action=="quark"?"夸克":"PikPak";
        Open(action=="quark"?"https://pan.quark.cn/":"https://mypikpak.com/drive/all");
        LogTransfer(hit,"已复制 · "+service+" 待确认",query);
        DownloadStatus(hit,"磁力已复制。请在 "+service+" 新建下载任务，粘贴后确认。");
    }
    string DownloadTip(Hit row){
        if(!row.CanDownload)return "当前来源只提供网页。";
        if(row.Inconsistent)return "资源标识不一致，不能提交。";
        if(row.Private)return "私有资源仅使用原种子。";
        if(db.ManualRoute==0 && File.Exists(client)){
            try{return (db.ConfirmDownload?"确认后下载":"qBittorrent")+"  →  "+Intake.Folder(db,query);}
            catch(IOException ex){return ex.Message;}
        }
        if(db.ManualRoute==0 || db.ManualRoute==1)return "点「下载」可选择应用或网盘。";
        return "下载方式  ·  "+((ComboBoxItem)UI<ComboBox>("ManualRoute").SelectedItem).Content;
    }
}

public partial class Hit {
    public bool Inconsistent;
    static string RangeKey(string label){
        var m=Regex.Match((label??"").Trim(),@"^0*(\d+(?:\.\d+)?)(?:[–~-]0*(\d+(?:\.\d+)?))?$");
        if(!m.Success)return "";
        return m.Groups[1].Value+(m.Groups[2].Success?"-"+m.Groups[2].Value:"");
    }
    public static bool IsAlternative(Hit original,Hit row){
        if(original==null || row==null || original==row || !row.CanDownload || row.Inconsistent || original.HashKey==row.HashKey)return false;
        if(!String.IsNullOrEmpty(original.Torrent) && original.Torrent==row.Torrent)return false;
        string a=RangeKey(original.RangeLabel),b=RangeKey(row.RangeLabel);
        if(a!="" && a!=b)return false;
        if(original.SeasonLabel.StartsWith("S") && row.SeasonLabel.StartsWith("S") && original.SeasonLabel!=row.SeasonLabel)return false;
        if(Regex.IsMatch(row.Reason??"",@"跨季合集|衍生作|小剧场|非正片标签|需核对发布内容"))return false;
        return true;
    }
}
