using System;
using System.ComponentModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

public partial class Hit : INotifyPropertyChanged {
    public event PropertyChangedEventHandler PropertyChanged;
    public void Notify(){if(PropertyChanged!=null)PropertyChanged(this,new PropertyChangedEventArgs(""));}
    public string Medium {get;set;}
    public string Resolution {get;set;}
    public string Codec {get;set;}
    public string Audio {get;set;}
    public string Language {get;set;}
    public string Subtitle {get;set;}
    public bool Lossless,External;
    public string MediaKind {get{return Known(Medium);}}
    public string Pixels {get{return Known(Resolution);}}
    public string Encoding {get{return Known(Codec);}}
    public string Sound {get{return Known(Audio);}}
    public string Voice {get{return Known(Language)=="未知"?"":Language;}}
    public string Captions {get{return Known(Subtitle);}}
    public bool CanDownload {get{return Magnet!=null || Torrent!=null;}}
    public string ActionLabel {get{
        if(HasBookShare)return "复制码打开";
        if(HasBookFile)return Sending?"保存中":Sent?"已保存":BookFile.IsCollection?"下载合集":HasOpds?"下载本卷":"下载";
        if(Source=="哔哩轻小说")return Passed?"在线阅读":"打开卷页";
        return Sending?"提交中":Sent?"已提交":CanDownload?"下载":"打开原页";
    }}
    public string ActionHint {get{return CanDownload?"只下载这一行的版本\n"+ChosenLabel:"当前来源仅提供公开页面";}}
    public Torrent.Facts Manifest;
    public string EvidenceLabel {get{return (Manifest!=null?"文件清单":ReadPage?"发布页":"标题")+(Passed?" · 符合":"");}}
    public bool Sending,Sent;
    public static string Known(string text){return String.IsNullOrWhiteSpace(text)?"未知":text;}
    public string SeriesName {get{return ShortTitle??Title;}}
    public static string EpisodeText(string s,string claims,int season){
        string seasonName=season==0?"季未知":"S"+season;
        var seasons=Regex.Match(s,@"(?i)(?:\bS(?:eason)?\s*(\d{1,2})\s*[-~～–]\s*S(?:eason)?\s*(\d{1,2})\b|第\s*(\d{1,2})\s*[-~～–]\s*(\d{1,2})\s*季)");
        if(seasons.Success){
            int start=seasons.Groups[1].Success?1:3;
            seasonName="S"+seasons.Groups[start].Value+"–S"+seasons.Groups[start+1].Value;
        }
        string epLine=Regex.Match(claims,@"(?im)^集[数數]\s*[:：].*").Value;
        string text=s+" "+epLine;
        var m=Video.MarkedEpisode(text);
        if(!m.Success)m=Regex.Match(text,@"(?i)(?:S\d{1,2}[ ._-]*E|(?<![a-z])EP?\.?\s*|第|[\[【(]| - |集[数數]\s*[:：]\s*)(\d{1,3}(?:\.\d{1,2})?)(?:\s*[-~～–]\s*E?(\d{1,3}))?(?=[\]】() _+]|TV|v\d|END|全集|[话話集]|$)");
        if(!m.Success)m=Regex.Match(text,@"(?i)(?:\s|^)(\d{1,3})\s*[-~～–]\s*(\d{1,3})(?=[\]】() _+]|TV|v\d|END|全集|[话話集]|$)");
        bool valid=m.Success && m.Groups[1].Value!="720" && m.Groups[1].Value!="480";
        string range=valid?m.Groups[1].Value+(m.Groups[2].Success?"–"+m.Groups[2].Value:""):"集未知";
        return seasonName+" · "+range;
    }
    public void ApplyFiles(Entry e,Torrent t){
        if(t.Private)Private=true;
        if(Bytes<=1 && t.Files.Count>0){Bytes=t.Files.Sum(x=>x.Length);Notify();}
        if(ShortTitle==null || e==null || e.Novel || Manifest==t.Details)return;
        var check=Anime(e,Title,Url,Source,Evidence,t.Details);
        if(check!=null){Manifest=t.Details;ApplyFields(check);}
    }
    public void ApplyPage(Entry e,Hit improved){
        Description=improved.Description;Evidence=improved.Evidence;ReadPage=true;
        ApplyFields(Manifest==null?improved:(Anime(e,Title,Url,Source,Evidence,Manifest)??improved));
    }
    void ApplyFields(Hit improved){
        Passed=improved.Passed;Eligible=improved.Eligible;Reason=improved.Reason;Spec=improved.Spec;Rank=improved.Rank;
        Subtitle=improved.Subtitle;External=improved.External;Lossless=improved.Lossless;Language=improved.Language;
        Audio=improved.Audio;Episode=improved.Episode;Medium=improved.Medium;Resolution=improved.Resolution;Codec=improved.Codec;
        Notify();
    }
}
partial class App {
    bool pinHit,changingRows;
    bool? previewExpanded;
    void SetupComparison(){
        SetupBatch();
        SetupTeamMenu();
        Hits.Sorting+=SortReleases;
        Hits.AddHandler(Button.ClickEvent,new RoutedEventHandler((sender,args)=>{
            var button=args.OriginalSource as Button;
            var h=button==null?null:button.DataContext as Hit;
            if(h==null || h.Sending || !Hits.Items.Contains(h))return;
            args.Handled=true;
            if((string)button.Tag=="versions"){ToggleVersions(h);return;}
            if((string)button.Tag=="team"){OpenTeamMenu(button,h);return;}
            if((string)button.Tag=="details"){
                bool collapse=Chosen==h && previewExpanded==true;
                pinHit=true;Hits.SelectedItem=h;FitInfo(!collapse);return;
            }
            if((string)button.Tag!="download" || submittingBatch)return;
            try{
                pinHit=true;Hits.SelectedItem=h;
                if(h.HasBookShare)OpenBookShare(h);
                else if(h.HasBookFile)SaveBook(h);
                else if(h.CanDownload)RouteDownload(h);
                else Open(h.Url);
            }catch(Exception ex){Status(ex.Message);}
        }));
        Hits.PreviewMouseLeftButtonDown+=delegate{pinHit=true;};
        Hits.PreviewKeyDown+=delegate(object sender,KeyEventArgs args){
            if(args.Key==Key.Down || args.Key==Key.Up)pinHit=true;
        };
        releaseWeights=Hits.Columns.Select(c=>c.Width.IsStar?c.Width.Value:0).ToArray();
        Hits.SizeChanged+=delegate{LayoutColumns(query==null?Book:query.Novel);};
        Click("ToggleInfo",()=>FitInfo(previewExpanded!=true));
        UI<Grid>("CompareArea").SizeChanged+=delegate{FitInfo(null);};
        LayoutColumns(false);
    }
    void FitInfo(bool? expanded){
        var grid=UI<Grid>("CompareArea");bool present=Chosen!=null;
        double height=grid.ActualHeight;
        bool previous=previewExpanded==true;
        if(!present)previewExpanded=null;
        else if(expanded.HasValue)previewExpanded=expanded;
        bool show=present && (previewExpanded??false);
        var section=grid.RowDefinitions[2];
        bool compact=UI<Border>("BatchBar").Visibility==Visibility.Visible && !show;
        UI<DockPanel>("PreviewPane").Opacity=compact?0:1;
        UI<DockPanel>("PreviewPane").IsEnabled=!compact;
        if(!show && previous && shownFiles==null)ShowReleaseNotes(query!=null && query.Novel);
        double min=show?Math.Min(159,Math.Max(110,height-104)):present && !compact?43:0;
        double target=show?Math.Min(shownFiles==null?180:224,Math.Max(min,height*.345)):min;
        SizeDetails(section,show,present && expanded.HasValue && previous!=show,target,min,show?Math.Max(min,height-94):min);
        grid.RowDefinitions[1].Height=new GridLength(show?9:present && !compact?5:0);
        var handle=UI<GridSplitter>("ResizeInfo");
        handle.IsEnabled=show;
        handle.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        Btn("ToggleInfo").Content=show?"收起详情":"展开详情";
        // 48 DIPs at 125% is a 60-pixel row. Keep the same density at desktop scale.
        Hits.RowHeight=Math.Max(46,Math.Min(56,60/screenScale.ScaleY));
    }
    double[] releaseWeights;
    void LayoutColumns(bool books){
        var columns=Hits.Columns;
        double width=Math.Floor(Hits.ActualWidth);
        if(width<=0 || releaseWeights==null)return;
        // WPF can keep stale star widths when several columns collapse in the same layout pass.
        // Reserve the gutter even with short lists so filtering never shifts the columns.
        double free=width-SystemParameters.VerticalScrollBarWidth-2,weight=0;
        for(int i=0;i<columns.Count;i++){
            var col=columns[i];
            switch(col.SortMemberPath){
                case "Date":col.Visibility=width>=1220?Visibility.Visible:Visibility.Collapsed;break;
                case "Source":col.Visibility=width>=1010?Visibility.Visible:Visibility.Collapsed;break;
                case "KindText":col.Visibility=width>=835 && !books?Visibility.Visible:Visibility.Collapsed;break;
                case "Encoding":col.Visibility=width>=775 && !books?Visibility.Visible:Visibility.Collapsed;break;
            }
            if(col.Visibility!=Visibility.Visible)continue;
            if(i==columns.Count-1)col.Width=new DataGridLength(width>=1030 || books?150:134);
            free-=releaseWeights[i]>0?col.MinWidth:col.Width.Value;
            weight+=releaseWeights[i];
        }
        double excess=0;
        for(int i=0;i<columns.Count;i++){
            var col=columns[i];
            if(col.Visibility!=Visibility.Visible || releaseWeights[i]<=0)continue;
            excess+=Math.Max(0,free)*releaseWeights[i]/weight;
            double pixels=col.MinWidth+Math.Floor(excess);
            excess-=Math.Floor(excess);
            if(!col.Width.IsAbsolute || col.Width.Value!=pixels)col.Width=new DataGridLength(pixels);
        }
    }
}
