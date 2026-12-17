using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

public partial class Hit {
    int versionCount,hiddenChecked;
    bool expanded,child;
    bool marked,batchLocked;
    internal bool BatchLocked {
        get{return batchLocked;}
        set{if(batchLocked!=value){batchLocked=value;Notify();}}
    }
    public bool Marked {get{return marked;} set{if(marked!=value){marked=value;Notify();}}}
    public bool Selectable {get{return CanDownload && CanAct;}}
    public bool CanAct {get{return !BatchLocked && !Sending && !Sent && !Inconsistent;}}
    public bool IsExpanded {get{return expanded;}}
    internal bool IsAlternativeRow {get{return child;}}
    public string VersionHint {get{return expanded?"收起其他版本":hiddenChecked>0?"已勾选其他 "+hiddenChecked+" 个版本":"展开这一集的 "+versionCount+" 个版本";}}
    public Visibility CheckedDot {get{return hiddenChecked>0 && !expanded?Visibility.Visible:Visibility.Collapsed;}}
    public Visibility ChildMarker {get{return child?Visibility.Visible:Visibility.Collapsed;}}
    public Visibility VersionVisibility {get{return versionCount>1?Visibility.Visible:Visibility.Collapsed;}}
    public void SetVersions(int n,bool open=false,bool nested=false,int hidden=0){
        if(versionCount==n && open==expanded && nested==child && hidden==hiddenChecked)return;
        versionCount=n;expanded=open;child=nested;hiddenChecked=hidden;Notify();
    }
    internal static string CleanField(string value){
        return String.IsNullOrWhiteSpace(value) || value.Contains("未知") || value=="未标注" || value=="—"?"":value;
    }
    public string GroupText {get{return CleanField(Group);}}
    public string KindText {get{
        string kind=CleanField(Medium);
        return kind.StartsWith("BD")?"BD":kind.StartsWith("WEB")?"WEB":kind;
    }}
    public string CaptionText {get{return CleanField(Subtitle);}}
    public string SeedLabel {get{return Seeders.HasValue?Seeders.ToString()+" 做种":"";}}
    internal string ManifestRange {get{
        return RangeLabel=="集未知" && Manifest!=null && !String.IsNullOrEmpty(Manifest.EpisodeRange) &&
            (Manifest.NamedSeason==0 || SeasonLabel=="S"+Manifest.NamedSeason || SeasonLabel=="季未知" && Manifest.NamedSeason==1)
            ?Manifest.EpisodeRange:null;
    }}
    public string EpisodeLine {get{
        string s=CleanField(SeasonLabel);
        if(Regex.IsMatch(s,@"^S\d+(?:–S\d+)?$"))s="第 "+Regex.Replace(s,@"S0*(?=\d)","")+" 季";
        string ep=SingleNo>=0?"第 "+SingleNo+" 集":ManifestRange??CleanField(RangeLabel);
        if(SingleNo<0 && Regex.IsMatch(ep,@"^\d+(?:\.\d+|–\d+)?$"))ep="第 "+Regex.Replace(ep,@"(?<![\d.])0+(?=\d)","")+" 集";
        if(ep=="" && RangeLabel=="集未知" && (KindText=="BD" || s==""))ep="未标集数";
        return Video.Join("  ",s,ep);
    }}
    static string[] AudioLines(string evidence){
        if(String.IsNullOrEmpty(evidence))return new string[0];
        var claims=evidence.Split('\n').Select(x=>Regex.Match(x,@"(?i)^(?:音轨|音軌|音频|音頻|Audio)\s*[\[\(#]?(\d{1,2})[\]\)]?\s*[:：]\s*(.+)$"))
            .Where(m=>m.Success).GroupBy(m=>Int32.Parse(m.Groups[1].Value)).OrderBy(g=>g.Key).ToList();
        if(claims.Count<2 || claims.Any(g=>g.Count()!=1))return new string[0];
        return claims.Select(g=>"音轨 "+g.Key+"  ·  "+g.Single().Groups[2].Value.Trim()).ToArray();
    }
    public string Technical {get{
        var rows=AudioLines(Evidence);
        if(rows.Length>0){
            return Video.Join("\n",Video.Join("   ·   ",new[]{Medium,Resolution,Codec,Subtitle}.Select(CleanField).ToArray()),
                String.Join("\n",rows));
        }
        string sound=Video.AudioLabel(CleanField(Audio));
        return Video.Join("   ·   ",new[]{Medium,Resolution,Codec,sound,Language,Subtitle}.Select(CleanField).ToArray());
    }}
    public string ChosenLabel {get{return Video.Join("  ",EpisodeLine,CreditedTeam,KindText,CleanField(Resolution),
        CleanField(Codec),CaptionText,SizeForSort>1?RowSize:"");}}
    public int SingleNo {get{int n;return int.TryParse(RangeLabel,out n)?n:-1;}}
    public string EpisodeChoice {get{return SingleNo>=0?"第 "+SingleNo+" 集":RangeLabel.Contains("–") || ManifestRange!=null?"合集":"其他";}}
    public string EpisodeTitle {get{return EpisodeLine;}}
    public bool MatchesRelease(string ep,int sub,int pixels){
        if(ep!=null && ep!="全部集数" && ep!=EpisodeChoice)return false;
        int p=Pixels.Contains("2160") || Pixels.Contains("4K")?1:Pixels.Contains("1080")?2:Pixels.Contains("720")?3:4;
        int c=External?1:Captions.Contains("内封")?2:Captions=="硬字幕"?3:Captions=="无"?4:Captions.Contains("图形")?5:6;
        return (sub<=0 || sub==c) && (pixels<=0 || pixels==p);
    }
    public string FoldKey(int season){
        var label=SeasonLabel;
        if((label=="季未知" || label=="") && season==1)label="S1";
        if(SingleNo>=0)return label+":"+SingleNo;
        if(!RangeLabel.Contains("–") || GroupText=="")return null;
        return label+":"+RangeLabel+":"+GroupText+":"+KindText+":"+CaptionText;
    }
    public static List<Hit> ByEpisode(List<Hit> rows,Hit selected,HashSet<string> expandedKeys=null,int season=0){
        var sorted=new List<Hit>();
        var preferred=new List<Hit>();
        var teamPacks=new List<Hit>();
        var others=new List<Hit>();
        foreach(var group in rows.GroupBy(h=>h.FoldKey(season)).OrderBy(g=>g.First().SingleNo).ThenBy(g=>g.First().SeasonLabel)){
            if(group.Key==null){
                foreach(var item in group){item.SetVersions(1);(item.Passed?preferred:item.PriorityDisc?teamPacks:others).Add(item);}
                continue;
            }
            var ordered=group.OrderByDescending(h=>h==selected && !h.child).ThenByDescending(h=>h.CanDownload)
                .ThenByDescending(h=>h.Passed).ThenByDescending(h=>h.PreferredRelease).ThenByDescending(h=>h.KindText=="BD")
                .ThenByDescending(h=>h.External).ThenByDescending(h=>h.Lossless)
                .ThenByDescending(h=>h.Captions.Contains("内封")).ThenByDescending(h=>h.AvailabilityRank)
                .ThenByDescending(h=>h.Seeders).ThenByDescending(h=>h.Rank).ToList();
            var first=ordered[0];
            var target=first.SingleNo>=0?sorted:first.Passed?preferred:first.PriorityDisc?teamPacks:others;
            var open=ordered.Count>1 && expandedKeys!=null && expandedKeys.Contains(group.Key);
            first.SetVersions(ordered.Count,open,false,ordered.Skip(1).Count(h=>h.Marked));
            target.Add(first);
            foreach(var alt in ordered.Skip(1)){
                alt.SetVersions(1,false,open);
                if(open)target.Add(alt);
            }
        }
        // Promote matching disc packs without changing Passed / Eligible. In
        // particular, unverified subtitle and audio claims remain unverified.
        return preferred.Concat(teamPacks).Concat(sorted).Concat(others).ToList();
    }
}
partial class App {
    void ReleaseChoices(string key,IEnumerable<string> items){
        var box=UI<ComboBox>(key);
        var options=items.ToArray();
        if(box.Items.Cast<string>().SequenceEqual(options))return;
        if(box.IsDropDownOpen)return;
        var previous=box.SelectedItem as string;
        bool before=clearingFilters;
        clearingFilters=true;
        try{box.ItemsSource=options;box.SelectedIndex=Math.Max(0,Array.IndexOf(options,previous));}
        finally{clearingFilters=before;}
    }
    void RefreshReleaseChoices(){
        var first=results.Hits.Any(h=>h.PriorityCredit)?new[]{"全部字幕组",PreferredChoice}:new[]{"全部字幕组"};
        ReleaseChoices("TeamFilter",first.Concat(results.Hits.Select(x=>x.Group).Distinct().OrderBy(x=>x)));
        ReleaseChoices("EpisodeFilter",new[]{"全部集数"}.Concat(results.Hits.OrderBy(h=>h.SingleNo<0?int.MaxValue:h.SingleNo).Select(h=>h.EpisodeChoice).Distinct()));
    }
}
