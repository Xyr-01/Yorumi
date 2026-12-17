using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

partial class App {
    Popup TeamMenu {get{return UI<Popup>("TeamMenu");}}
    Hit teamRow;
    bool updatingTeam;
    void SetupTeamMenu(){
        Click("TeamOnly",()=>{
            if(!ValidTeamRow())return;
            var box=UI<ComboBox>("TeamFilter");
            ShowTeam(box.SelectedItem as string==teamRow.Group?0:box.Items.IndexOf(teamRow.Group));
        });
        Click("TeamFollow",FollowThisTeam);
        UI<ComboBox>("SwitchTeam").SelectionChanged+=delegate{
            if(!updatingTeam && ValidTeamRow())ShowTeam(UI<ComboBox>("SwitchTeam").SelectedIndex);
        };
        TeamMenu.Opened+=delegate{if(win.IsActive)Btn("TeamOnly").Focus();};
        TeamMenu.Closed+=delegate{
            teamRow=null;
            TeamMenu.PlacementTarget=null;
        };
        Hits.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler((sender,e)=>{
            if(TeamMenu.IsOpen && e.VerticalChange!=0)TeamMenu.IsOpen=false;
        }));
    }
    bool ValidTeamRow(){
        var anchor=TeamMenu.PlacementTarget as Button;
        return TeamMenu.IsOpen && teamRow!=null && teamRow==Chosen && results!=null && results.Hits.Contains(teamRow) &&
            anchor!=null && anchor.DataContext==teamRow;
    }
    void OpenTeamMenu(Button anchor,Hit row){
        try{
            if(TeamMenu.IsOpen && teamRow==row){DismissMenu(TeamMenu);return;}
            if(query==null || results==null || !results.Hits.Contains(row))return;
            TeamMenu.IsOpen=false;
            pinHit=true;Hits.SelectedItem=row;
            teamRow=row;
            TeamMenu.PlacementTarget=anchor;
            RefreshTeamMenu();
            TeamMenu.IsOpen=true;
        }catch(Exception ex){TeamMenu.IsOpen=false;Status(ex.Message);}
    }
    void ShowTeam(int index){
        var filter=UI<ComboBox>("TeamFilter");
        if(index<0 || index>=filter.Items.Count)return;
        DismissMenu(TeamMenu);
        clearingFilters=true;
        try{
            // Work-wide group selection exits a single episode, an alternative or the checked-only view.
            // Leave the exact checked releases and the other quality constraints alone.
            showMarked=false;alternativeTo=null;
            filter.SelectedIndex=index;
            UI<ComboBox>("EpisodeFilter").SelectedIndex=0;
            expandedEpisodes.Clear();
        }finally{clearingFilters=false;}
        Display();
        if(win.IsActive)Hits.Focus();
    }
    void RefreshTeamMenu(){
        var h=teamRow;
        if(h==null || query==null || results==null)return;
        var filter=UI<ComboBox>("TeamFilter");
        var jump=UI<ComboBox>("SwitchTeam");
        updatingTeam=true;
        try{
            if(!jump.IsDropDownOpen){
                jump.ItemsSource=filter.ItemsSource;
                jump.SelectedIndex=filter.SelectedIndex;
            }
        }finally{updatingTeam=false;}
        Text("TeamTitle").Text=h.RowTeam;
        Text("TeamScope").Text=Video.Join("  ·  ",query.DisplayTitle,query.Label,h.RowEpisode);
        Btn("TeamOnly").Content=filter.SelectedIndex>0 && filter.SelectedItem as string==h.Group?"显示全部字幕组":"只看这组";
        Btn("TeamOnly").IsEnabled=h.GroupText!="" && filter.Items.Contains(h.Group);
        var follow=Btn("TeamFollow");
        follow.IsEnabled=false;
        follow.Tag="\uE710";
        follow.Content="订阅本番";
        var note=Text("TeamFollowHint");
        if(busy || submittingBatch){note.Text="待本次搜索或提交结束后可订阅。";return;}
        if(!CanFollowTeam(h)){
            note.Text="仅可订阅能确认字幕组、季次、集数和中文字幕的 WEB 软字幕单集。";
            return;
        }
        try{
            var rule=Weekly.Create(query,h,results.Hits,DateTime.UtcNow);
            var item=db.FindSubscription(query);
            var old=item==null?null:item.Weekly;
            follow.IsEnabled=true;
            if(rule.SameRelease(old)){
                follow.Tag="\uE73E";
                follow.Content=old.Paused?"已暂停 · 管理订阅":"已订阅 · 管理订阅";
                note.Text=Video.Join("  ·  ",old.Site,old.Format,old.Summary);
            }else if(old!=null){
                follow.Tag="\uE8AB";
                follow.Content=old.Pending.Count>0?"核对原订阅":"更换追更版本…";
                note.Text=old.Pending.Count>0?"原订阅仍有任务等待客户端回执，核对前会保留原组。":
                    "正在追 "+old.Group+" 的 "+old.Format+"。更换前会请你确认。";
            }else{
                note.Text=rule.Site+" · "+rule.Format+"\n从第 "+(rule.Start+1)+" 集开始，不补旧集。"+
                    (client==null || !File.Exists(client)?"\n下载前需配置 qBittorrent。":db.Auto?"沿用后台检查。":"手动检查时下载。");
            }
        }catch(Exception ex){follow.IsEnabled=false;note.Text=ex.Message;}
    }
    bool CanFollowTeam(Hit h){
        return h!=null && !h.Inconsistent && (!h.Private || h.Torrent!=null) && Weekly.Read(query,h)!=null;
    }
    void UpdateFollowCaption(){
        var h=Chosen;
        var btn=Btn("Follow");
        btn.Visibility=CanFollowTeam(h)?Visibility.Visible:Visibility.Collapsed;
        btn.Content="追这组";
        if(btn.Visibility!=Visibility.Visible)return;
        try{
            var entry=db.FindSubscription(query);
            var old=entry==null?null:entry.Weekly;
            if(old!=null && old.Group==h.Group && old.Site==h.Source && Weekly.Read(query,h).Key==old.Signature)
                btn.Content=old.Paused?"已暂停":"已订阅";
        }catch(InvalidOperationException){btn.IsEnabled=false;return;}
        btn.IsEnabled=!busy && !submittingBatch;
    }
    void FollowThisTeam(){
        if(!ValidTeamRow() || busy || submittingBatch || !CanFollowTeam(teamRow))return;
        var rule=Weekly.Create(query,teamRow,results.Hits,DateTime.UtcNow);
        var old=db.FindSubscription(query);
        DismissMenu(TeamMenu);
        if(old!=null && old.Weekly!=null){
            if(rule.SameRelease(old.Weekly) || old.Weekly.Pending.Count>0){
                SelectSubscription(old);ShowWebState();return;
            }
            // Changing a pin is the only path here that can replace a user's existing rule.
            OpenFollow();return;
        }
        SaveWeekly(query,rule,false,true);
    }
}
