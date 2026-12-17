using System;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

public partial class Library {
    // Applies only to interactive recommendations. Weekly.Group remains an exact lock.
    public string PreferredTeam="VCB-Studio";
    public bool DisableTeamPriority;
    internal string TeamKey {get{return DisableTeamPriority?"":Hit.TeamKey(PreferredTeam);}}
}
public partial class Hit {
    static readonly Regex Credits=new Regex(@"^(?:\s*[\[【]([^\]】]{1,85})[\]】]){1,5}");
    static readonly Regex Collaboration=new Regex(@"[&＆＋+×✕/／、|｜@,，]|(?i:\s+(?:x|and)\s+)");
    internal static string TeamKey(string value){
        if(Regex.IsMatch((value??"").Trim(),@"(?i)^(?:https?://)?(?:www\.)?vcb-s\.com/?$"))return "vcbstudio";
        var key=Entry.Norm(value??"");
        return key=="vcbs" || key=="vcb"?"vcbstudio":key;
    }
    static bool TeamMatch(string credit,string key){
        return TeamKey(credit)==key || Collaboration.Split(credit).Any(x=>TeamKey(x)==key);
    }
    string preferenceKey,additionalCredit;
    bool isPriority;
    internal void SetPreference(string key){
        if(preferenceKey==key)return;
        preferenceKey=key;
        bool match=false;string joint=null;
        if(!String.IsNullOrEmpty(key)){
            match=TeamMatch(GroupText,key);
            // Some collaborations have two separate credits. Never match ordinary
            // words in the release title, a description or a download URL.
            if(!match && !String.IsNullOrEmpty(Title)){
                var credits=Credits.Match(Title.Normalize(NormalizationForm.FormKC));
                joint=credits.Groups[1].Captures.Cast<Capture>().Select(c=>c.Value).FirstOrDefault(c=>TeamMatch(c,key) &&
                    (ShortTitle==null || TeamKey(ShortTitle)!=TeamKey(c)));
                match=joint!=null;
            }
        }
        if(isPriority!=match || additionalCredit!=joint){isPriority=match;additionalCredit=joint;Notify();}
    }
    public string CreditedTeam {get{return Video.Join(" × ",GroupText,additionalCredit);}}
    internal bool PriorityCredit {get{return isPriority;}}
    // Complete BD releases often omit the episode range entirely. Surface the
    // preferred encode, without claiming that it is complete or verified.
    internal bool PriorityDisc {get{return PreferredRelease && KindText=="BD" &&
        (RangeLabel=="集未知" || Regex.IsMatch(RangeLabel,@"^\d+–\d+$")) &&
        !Regex.IsMatch(Reason??"","衍生作|跨季|季未注明|未标明篇名|小剧场|非正片|核对发布内容|未见正片");}}
    public Visibility PriorityVisible {get{return isPriority?Visibility.Visible:Visibility.Collapsed;}}
    public string CreditHint {get{return isPriority?Video.Join("\n","优先发布组",Title):GroupText;}}
    internal bool PreferredRelease {get{return isPriority && CanDownload && !Inconsistent;}}
}

partial class App {
    string PreferredChoice {get{return "★  "+db.PreferredTeam+" · 含联名";}}
    void SetupTeamPriority(){
        var edit=Box("PreferredTeam");
        ShowPrioritySummary();
        edit.Text=db.PreferredTeam??"";
        edit.IsEnabled=!db.DisableTeamPriority;
        Toggle("UseTeamPriority",!db.DisableTeamPriority,on=>{
            db.DisableTeamPriority=!on;
            edit.IsEnabled=on;
            if(on && String.IsNullOrWhiteSpace(edit.Text))edit.Text="VCB-Studio";
            ApplyTeamPriority();
        });
        edit.LostKeyboardFocus+=delegate{CommitTeamName();};
        edit.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
            if(e.Key==Key.Enter){CommitTeamName();e.Handled=true;}
            if(e.Key==Key.Escape){edit.Text=db.PreferredTeam;e.Handled=true;}
        };
        Click("TeamDefault",()=>{
            edit.IsEnabled=true;edit.Text="VCB-Studio";
            UI<CheckBox>("UseTeamPriority").IsChecked=true;
            db.DisableTeamPriority=false;db.PreferredTeam=edit.Text;
            ApplyTeamPriority();SaveOptions();
        });
    }
    void CommitTeamName(){
        var edit=Box("PreferredTeam");
        var name=edit.Text.Trim();
        if(Hit.TeamKey(name)==""){edit.Text=db.PreferredTeam;return;}
        edit.Text=name;
        if(name==db.PreferredTeam)return;
        db.PreferredTeam=name;ApplyTeamPriority();SaveOptions();
    }
    void ShowPrioritySummary(){
        Text("TeamSummary").Text=db.TeamKey==""?"联想、别名、版本识别":"优先 "+db.PreferredTeam;
    }
    void ApplyTeamPriority(){
        ShowPrioritySummary();
        if(results!=null && !submittingBatch)Display();
    }
}
