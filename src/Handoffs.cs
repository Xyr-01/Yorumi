using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Collections.Generic;

partial class App {
    const string PendingTransfer="等待客户端回执 · WEB 追更";
    const string Acknowledged="已核对 · qBittorrent";
    HashSet<string> clientQueue=new HashSet<string>();
    DateTime queueUpdated;
    bool InRecentQueue(string hash){
        return hash!=null && DateTime.UtcNow-queueUpdated<TimeSpan.FromSeconds(30) && clientQueue.Contains(hash);
    }
    internal Action<ProcessStartInfo> launchWeekly=delegate(ProcessStartInfo info){
        // Some single-instance clients forward to an existing process and return null.
        using(var launched=Process.Start(info)){}
    };
    static bool AwaitingClient(Transfer t){
        var state=t.State??"";
        return state.StartsWith("已发送") || state.StartsWith("已提交") || state=="待核对 · WEB 追更" || state==PendingTransfer;
    }
    bool WasHandedOff(string magnet){
        var hash=Hit.Digest(magnet);
        return hash!=null && (InRecentQueue(hash) || db.Deliveries.Any(j=>j.Hash==hash) || db.Items.Any(e=>e.Weekly!=null && e.Weekly.Pending.Any(p=>p.Hash==hash)) ||
            db.History.Any(t=>(AwaitingClient(t) || t.State==Acknowledged) && Hit.Digest(t.Hash)==hash));
    }
    bool IsConfirmed(string magnet){
        var hash=Hit.Digest(magnet);
        return hash!=null && (db.Deliveries.Any(j=>j.Hash==hash && j.Imported) || db.History.Any(t=>t.State==Acknowledged && Hit.Digest(t.Hash)==hash));
    }
    void ResolveHandoff(Weekly rule,Weekly.Handoff task,bool found,string detail){
        if(!rule.Pending.Remove(task))return;
        if(!found)db.Deliveries.RemoveAll(x=>!x.Imported && x.Hash==task.Hash);
        if(found && !rule.Done.Contains(task.No))rule.Done.Add(task.No);
        rule.State="第 "+task.No+" 集"+detail;
        foreach(var t in db.History.Where(t=>AwaitingClient(t) && task.Hash!=null && Hit.Digest(t.Hash)==task.Hash))
            t.State=found?Acknowledged:"未加入 · 已解除占位";
    }
    internal int ReconcileWeekly(IEnumerable<Transfer> rows){
        var hashes=new HashSet<string>(rows.Select(t=>Hit.Digest(t.Hash)).Where(h=>h!=null));
        clientQueue=hashes;queueUpdated=DateTime.UtcNow;
        int count=0;
        bool changed=false;
        foreach(var item in db.Items.Where(e=>e.Weekly!=null)){
            var rule=item.Weekly;
            foreach(var task in rule.Pending.Where(p=>hashes.Contains(p.Hash)).ToList()){
                ResolveHandoff(rule,task,true,"已在客户端核对");
                count++;
            }
        }
        foreach(var row in db.History.Where(t=>AwaitingClient(t) && hashes.Contains(Hit.Digest(t.Hash)))){
            row.State=Acknowledged;changed=true;
        }
        if(count>0 || changed)Save();
        return count;
    }
    internal void ResolveOne(Entry item,Weekly.Handoff task,bool found){
        if(item==null || item.Weekly==null || !db.Items.Contains(item) || !item.Weekly.Pending.Contains(task))return;
        var rule=item.Weekly;
        ResolveHandoff(rule,task,found,found?"已手动核对":task.No<=rule.Start?"早于当前起追点，不补旧集":"可在下次检查时重试");
        Save();Grid("List").SelectedItem=item;ShowWebState();
        if(!liveView)History();
        Status(rule.State);
    }
    void ResolveNext(){
        var item=Selected();var rule=item.Weekly;
        if(rule==null || rule.Pending.Count==0)return;
        var task=rule.Pending.OrderBy(p=>p.No).First();
        var result=MessageBox.Show(win,item.DisplayTitle+"  ·  "+item.Label+"  ·  第 "+task.No+" 集\n"+
            rule.Group+"  /  "+rule.Site+"\nBTIH  "+task.Hash+
            "\n\n请在 qBittorrent 或本地目录核对。已经有这一集吗？\n"+
            "是　记为已核对，不再重试\n否　解除占位，下次检查仍符合订阅规则时可重试\n取消　保留当前状态，不会重新提交",
            "核对任务（剩余 "+rule.Pending.Count+" 项）",MessageBoxButton.YesNoCancel,MessageBoxImage.Question,MessageBoxResult.Cancel);
        if(result!=MessageBoxResult.Cancel && item.Weekly==rule)ResolveOne(item,task,result==MessageBoxResult.Yes);
    }
}
