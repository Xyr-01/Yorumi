using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

partial class App {
    const string SeriesFormats="TV / WEB",AllAirValues="全部";
    readonly FacetSelection airFacets=new FacetSelection();
    bool clearingCalendar;

    void SetupAirFilters(){
        var menu=UI<Popup>("AirFilterMenu");
        SetAirFormat(SeriesFormats);
        BindAirChips("AirFormats",FacetSelection.Form,new[]{SeriesFormats}.Concat(ShowLabels.Formats.Where(x=>x!="轻小说")));
        BindAirChips("AirOrigins",FacetSelection.Origin,ShowLabels.Origins.Concat(new[]{FacetSelection.Unknown}));
        BindAirChips("AirThemes",FacetSelection.Theme,ShowLabels.Topics.Concat(new[]{FacetSelection.Unknown}));
        Click("AirFacets",()=>ToggleMenu("AirFilterMenu"));
        Click("AirFilterClear",ClearAirFilters);
        Click("ResetCalendar",()=>{ClearAirFilters();if(win.IsActive)Btn("AirFacets").Focus();});
        Click("AirFilterDone",()=>DismissMenu(menu));
        menu.Opened+=delegate{
            UpdateAirChips(AirCandidates());
            UI<ScrollViewer>("AirFilterScroll").ScrollToTop();
            if(win.IsActive)Btn("AirFilterDone").Focus();
        };
    }
    List<Airing> AirCandidates(){
        string word=Entry.Norm(Box("SeasonQuery").Text);
        return (calendar==null?Enumerable.Empty<Airing>():calendar.Shows).Where(r=>
            (airDay==0 || r.Weekday==airDay) && (word=="" || Entry.Norm(r.Title+" "+r.Native+" "+r.Platform+" "+r.CalendarLabels.Summary).Contains(word))).ToList();
    }
    void SetAirFormat(string value){
        var formats=airFacets.Selected[FacetSelection.Form];
        formats.Clear();
        if(value==SeriesFormats)formats.UnionWith(new[]{"TV","WEB"});
        else if(value!=AllAirValues)formats.Add(value);
    }
    void BindAirChips(string name,string group,IEnumerable<string> choices){
        var panel=UI<WrapPanel>(name);
        foreach(string value in new[]{AllAirValues}.Concat(choices)){
            var chip=new ToggleButton{Tag=value,Content=value,Style=(Style)win.FindResource("FacetChip"),
                Padding=new Thickness(9,5,9,5),Margin=new Thickness(0,0,6,6)};
            AutomationProperties.SetName(chip,group+" "+value);
            chip.Click+=delegate{
                if(group==FacetSelection.Form)SetAirFormat(value);
                else if(value==AllAirValues)airFacets.Selected[group].Clear();
                else airFacets.Choose(group,value,chip.IsChecked==true);
                ShowCalendar();
            };
            panel.Children.Add(chip);
        }
    }
    void ClearAirFilters(){
        clearingCalendar=true;
        try{
            airFacets.Clear();
            Box("SeasonQuery").Clear();
            UI<RadioButton>("AirDay0").IsChecked=true;
        }finally{clearingCalendar=false;}
        ShowCalendar();
    }
    void UpdateAirFilters(List<Airing> candidates,int count){
        var values=airFacets.Values.ToList();
        bool series=airFacets.Selected[FacetSelection.Form].Count==2;
        if(series){values.RemoveRange(0,2);values.Insert(0,SeriesFormats);}
        var label=Text("AirFacetCaption");
        label.Text=values.Count==0?"筛选":values.Count==1?"筛选 · "+values[0]:"筛选 · "+values.Count;
        label.SetResourceReference(TextBlock.ForegroundProperty,values.Count>(series?1:0)?"AccentInk":"Body");
        Btn("AirFacets").ToolTip=values.Count>0?String.Join("、",values):"按分类、来源、题材和时间筛选";
        if(airDay!=0)values.Add("周"+"一二三四五六日"[airDay-1]);
        string query=Box("SeasonQuery").Text.Trim();
        if(query!="")values.Insert(0,"“"+query+"”");
        Btn("AirFilterClear").IsEnabled=values.Count>0;
        Btn("ResetCalendar").Visibility=count==0 && calendar!=null && calendar.Shows.Count>0 && values.Count>0?
            Visibility.Visible:Visibility.Collapsed;
        Text("AirFilterCount").Text=calendar==null?(loadingQuarter>0?"正在读取…":"暂不可用"):count+" 部";
        Text("AirFilterSummary").Text=values.Count==0 || series && values.Count==1?
            "来源和题材可多选，同组符合任一项即可":String.Join("   ·   ",values);
        if(UI<Popup>("AirFilterMenu").IsOpen)UpdateAirChips(candidates);
    }
    // Count each option against the other groups, retaining the title and weekday.
    // Keep chips in place as pages arrive so the target never moves under the mouse.
    void UpdateAirChips(List<Airing> candidates){
        var labels=candidates.Select(r=>r.CalendarLabels).ToList();
        UpdateAirGroup("AirFormats",FacetSelection.Form,labels);
        UpdateAirGroup("AirOrigins",FacetSelection.Origin,labels);
        UpdateAirGroup("AirThemes",FacetSelection.Theme,labels);
    }
    void UpdateAirGroup(string name,string key,List<ShowLabels> labels){
        var selected=airFacets.Selected[key];
        var matches=labels.Where(l=>airFacets.Accept(l,null,key)).ToList();
        var counts=matches.SelectMany(l=>FacetSelection.Options(key,l,null).Distinct()).ToLookup(x=>x);
        foreach(ToggleButton chip in UI<WrapPanel>(name).Children){
            string value=(string)chip.Tag;
            int count=value==AllAirValues?matches.Count:value==SeriesFormats?counts["TV"].Count()+counts["WEB"].Count():counts[value].Count();
            bool on=value==AllAirValues?selected.Count==0:key==FacetSelection.Form && selected.Count==2?value==SeriesFormats:selected.Contains(value);
            chip.IsChecked=on;
            chip.Opacity=on || count>0 || calendar==null?1:.60;
            chip.ToolTip=calendar==null?(loadingQuarter>0?"正在读取番表…":"番表暂不可用，可刷新重试"):value+"  ·  "+count+" 部";
        }
    }
}
