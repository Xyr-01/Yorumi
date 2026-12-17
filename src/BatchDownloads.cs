using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;

partial class App {
    readonly HashSet<string> expandedEpisodes=new HashSet<string>();
    bool submittingBatch,stopBatch,showMarked;
    readonly HashSet<Hit> CheckedSnapshot=new HashSet<Hit>();
    int QuerySeason {
        get{int n;return query!=null && int.TryParse(query.Number,out n)?n:0;}
    }
    void ToggleVersions(Hit item){
        var key=item.FoldKey(QuerySeason);
        if(key==null)return;
        var scroll=FindScroll(Hits);
        double offset=scroll==null?0:scroll.VerticalOffset;
        pinHit=true;Hits.SelectedItem=item;
        if(!expandedEpisodes.Remove(key))expandedEpisodes.Add(key);
        Display();
        if(scroll!=null)scroll.ScrollToVerticalOffset(offset);
    }
    List<Hit> CheckedDownloads(){
        return results==null?new List<Hit>():results.Hits.Where(x=>x.Marked && !x.Sent)
            .GroupBy(h=>h.HashKey).Select(g=>g.First())
            .OrderBy(h=>h.SingleNo<0?int.MaxValue:h.SingleNo).ToList();
    }
    void ResetDownloadSelection(){
        if(submittingBatch)stopBatch=true;
        if(results!=null)foreach(var h in results.Hits)h.Marked=false;
        expandedEpisodes.Clear();showMarked=false;UpdateBatchBar();
    }
    void SetupBatch(){
        Hits.AddHandler(CheckBox.ClickEvent,new RoutedEventHandler((s,e)=>{
            var box=e.OriginalSource as CheckBox;
            var row=box==null?null:box.DataContext as Hit;
            if(row==null || results==null)return;
            e.Handled=true;
            if(submittingBatch){row.Marked=CheckedSnapshot.Contains(row);return;}
            bool take=box.IsChecked==true && row.Selectable;
            foreach(var h in results.Hits.Where(x=>x!=row && x.HashKey==row.HashKey))h.Marked=false;
            row.Marked=take;
            if(showMarked && !row.Marked){if(!CheckedDownloads().Any())showMarked=false;Display();}
            else UpdateBatchBar();
        }),true);
        Click("ClearBatch",()=>{
            if(submittingBatch){stopBatch=true;Btn("ClearBatch").Content="正在停止";return;}
            if(results!=null)foreach(var row in results.Hits)row.Marked=false;
            showMarked=false;Display();
        });
        Click("ReviewBatch",()=>{
            if(!submittingBatch){showMarked=!showMarked;Display();}
        });
        Click("BatchDownload",SendChecked);
        UpdateBatchBar();
    }
    void UpdateBatchBar(){
        var rows=CheckedDownloads();
        // A single download can finish while "查看已选" is open.
        if(!submittingBatch && showMarked && rows.Count==0){
            showMarked=false;Display();return;
        }
        var bar=UI<Border>("BatchBar");
        var before=bar.Visibility;
        bar.Visibility=rows.Count>0 || submittingBatch?Visibility.Visible:Visibility.Collapsed;
        if(before!=bar.Visibility)FitInfo(null);
        if(bar.Visibility!=Visibility.Visible)return;
        var summary=Text("BatchSummary");
        int hidden=rows.Count(h=>!Hits.Items.Contains(h));
        summary.Text="已选 "+rows.Count+" 项"+(hidden>0?"（含 "+hidden+" 项未显示）":"");
        summary.ToolTip=String.Join("\n",rows.Select(x=>x.ChosenLabel));
        Btn("ReviewBatch").Content=showMarked?"返回列表":"查看已选";
        Btn("ReviewBatch").IsEnabled=!submittingBatch;
        Btn("ClearBatch").Content=submittingBatch?"停止提交":"取消选择";
        Btn("BatchDownload").IsEnabled=!submittingBatch && rows.Count>0;
        if(!submittingBatch)Btn("BatchDownload").Content="下载所选  ·  "+rows.Count;
        Btn("BatchDownload").ToolTip="用 qBittorrent 下载勾选的版本"+(db.ConfirmDownload?"，请在客户端确认":"");
    }
    async void SendChecked(){
        if(submittingBatch || query==null)return;
        var rows=CheckedDownloads();
        if(rows.Count==0)return;
        if(client==null || !File.Exists(client)){
            Tab=DownloadPage;UI<Expander>("TransferOptions").IsExpanded=true;
            Status("批量下载使用 qBittorrent，请先选择程序。勾选的版本已保留。");return;
        }
        var owner=query;
        var replacing=alternativeTo;
        string root=db.DownloadPath;
        if(rows.Any(h=>h.Sending)){Status("所选任务正在提交，请稍候。");return;}
        // Preserve the submitted set while resolving a manifest asynchronously.
        // The stop control remains available outside the list.
        var locked=results.Hits.ToArray();
        submittingBatch=true;stopBatch=false;CheckedSnapshot.UnionWith(rows);
        foreach(var row in locked)row.BatchLocked=true;
        UpdateBatchBar();
        int sent=0,existing=0,attempts=0;
        var errors=new List<string>();
        try{
            foreach(var h in rows){
                if(stopBatch || closing || owner!=query || !Intake.Paths.Equals(root,db.DownloadPath))break;
                Btn("BatchDownload").Content="提交中  "+(++attempts)+" / "+rows.Count;
                if(!WasHandedOff(h.Magnet))await SubmitDownload(h,owner,replacing,true);
                if(closing)return;
                if(h.Sent)sent++;
                else if(WasHandedOff(h.Magnet))existing++;
                else{errors.Add(h.EpisodeLine+"  "+Text("Status").Text);continue;}
                if(results!=null)foreach(var mirror in results.Hits.Where(x=>x.HashKey==h.HashKey))mirror.Marked=false;
            }
        }catch(Exception ex){errors.Add(ex.Message);}
        finally{
            submittingBatch=false;CheckedSnapshot.Clear();
            foreach(var row in locked)row.BatchLocked=false;
            if(!closing){
                if(!CheckedDownloads().Any())showMarked=false;
                if(query==owner)Display();
                UpdateBatchBar();
                Btn("ClearBatch").Content="取消选择";
                Text("Status").ToolTip=errors.Count>0?String.Join("\n",errors):null;
                Status("已提交 "+sent+" 项"+(existing>0?"，跳过已有 "+existing+" 项":"")+
                    (attempts<rows.Count?"，已停止后续提交":"")+
                    (errors.Count>0?"，"+errors.Count+" 项未提交，保留勾选。"+errors[0]:"。"));
            }
        }
    }
}
