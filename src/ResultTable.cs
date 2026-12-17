using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Controls;

public partial class Hit {
    int displaySeason;
    internal void SetDisplaySeason(int season){
        if(displaySeason==season)return;
        displaySeason=season;
        if(PropertyChanged!=null)PropertyChanged(this,new PropertyChangedEventArgs("RowEpisode"));
    }
    static string Listed(string text){return CleanField(text)==""?"未标注":text;}
    public string RowEpisode {get{
        if(SingleNo>=0 && (SeasonLabel=="S"+displaySeason || CleanField(SeasonLabel)==""))return "第 "+SingleNo+" 集";
        if(SingleNo>=0)return SeasonLabel+" · "+SingleNo;
        var line=EpisodeLine;
        if(displaySeason>0 && SeasonLabel=="S"+displaySeason && line.StartsWith("第 "+displaySeason+" 季  "))
            return line.Substring(("第 "+displaySeason+" 季  ").Length);
        return String.IsNullOrWhiteSpace(line)?"未标集数":line;
    }}
    public string RowTeam {get{return Listed(CreditedTeam);}}
    public string RowKind {get{return Medium!=null && Medium.Contains("冲突")?"来源冲突":Listed(KindText);}}
    public string RowPixels {get{return Listed(Resolution);}}
    public string RowCodec {get{return Listed(Codec);}}
    public string RowSubtitle {get{return Subtitle=="未知 · 图形字幕"?"图形字幕":Listed(Subtitle);}}
    public string RowSize {get{return Bytes>1?Size:DirectorySize??"未标注";}}
    public string RowSource {get{return Listed(Source);}}
    public string SizeHint {get{return Bytes>1?Size:DirectorySize!=null?"动漫花园列表标注约 "+DirectorySize:"来源未提供文件大小";}}
    public string GroupHint {get{return Video.Join("\n",CreditHint,"只看这组、切换字幕组或订阅本番");}}
    public string TeamActionLabel {get{return RowTeam+" · 字幕组操作";}}
    public string DownloadLabel {get{return ActionLabel+"  "+ChosenLabel;}}
    internal IComparable ColumnValue(string key){
        switch(key){
            case "EpisodeLine":return SingleNo<0?null:(IComparable)SingleNo;
            case "Bytes":return SizeForSort<=1?null:(IComparable)SizeForSort;
            case "Date":return Date==default(DateTime)?null:(IComparable)Date;
            case "Pixels":
                int n;
                if(Pixels.IndexOf("4K",StringComparison.OrdinalIgnoreCase)>=0)return 2160;
                return Int32.TryParse(Pixels.TrimEnd('p','P','i','I'),out n)?(IComparable)n:null;
            case "CreditedTeam":return CleanField(CreditedTeam)==""?null:CreditedTeam;
            case "KindText":return KindText==""?null:KindText;
            case "Encoding":return CleanField(Codec)==""?null:Codec;
            case "CaptionText":return RowSubtitle=="未标注"?null:RowSubtitle;
            case "Source":return CleanField(Source)==""?null:Source;
            default:return null;
        }
    }
}
partial class App {
    DataGridColumn sortedRelease;
    ListSortDirection? releaseDirection;
    void ResetReleaseSort(){
        if(sortedRelease!=null)sortedRelease.SortDirection=null;
        sortedRelease=null;releaseDirection=null;
    }
    void SortReleases(object sender,DataGridSortingEventArgs e){
        // Sorting the grid's CollectionView directly would detach expanded alternatives from their episode.
        e.Handled=true;
        if(String.IsNullOrEmpty(e.Column.SortMemberPath) || results==null)return;
        bool same=sortedRelease==e.Column;
        var previous=releaseDirection;
        ResetReleaseSort();
        if(!same || previous==ListSortDirection.Ascending){
            sortedRelease=e.Column;
            releaseDirection=same?ListSortDirection.Descending:ListSortDirection.Ascending;
        }
        pinHit=true;
        Display();
        if(sortedRelease!=null)sortedRelease.SortDirection=releaseDirection;
        if(Hits.Items.Count>0)Hits.ScrollIntoView(Hits.Items[0]);
    }
    List<Hit> SortReleaseGroups(List<Hit> rows){
        if(sortedRelease==null)return rows;
        var blocks=new List<List<Hit>>();
        foreach(var h in rows){
            if(!h.IsAlternativeRow || blocks.Count==0)blocks.Add(new List<Hit>());
            blocks[blocks.Count-1].Add(h);
        }
        var ordered=blocks.Select(block=>new{Rows=block,Value=block[0].ColumnValue(sortedRelease.SortMemberPath)})
            .OrderBy(block=>block.Value==null);
        return (releaseDirection==ListSortDirection.Descending?ordered.ThenByDescending(x=>x.Value):ordered.ThenBy(x=>x.Value))
            .SelectMany(block=>block.Rows).ToList();
    }
}
