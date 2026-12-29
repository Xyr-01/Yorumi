using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

partial class App {
    int settingsPage;
    int sourceReturn=-1;
    void OpenSourceSettings(bool novel){
        sourceReturn=novel?ShelfPage:SearchPage;
        Tab=SettingsPage;
        UI<RadioButton>("SettingsTab2").IsChecked=true;
        Box("SettingQuery").Text=novel?"轻小说来源":"番剧来源";
        var back=Btn("BackFromSources");
        back.Content=novel?"返回找书":"返回搜索";
        back.Visibility=Visibility.Visible;
        win.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input,new Action(()=>{
            if(sourceReturn<0 || closing)return;
            var first=SourceGrid(novel).Children.OfType<CheckBox>().FirstOrDefault(c=>c.IsVisible);
            if(first!=null)first.Focus();
        }));
    }
    void LeaveSourceSettings(){
        int from=sourceReturn;
        sourceReturn=-1;Btn("BackFromSources").Visibility=Visibility.Collapsed;
        if(from>=0)Box("SettingQuery").Clear();
    }
    static readonly string[][] areas={
        new[]{"FrequentSettings","ViewOptions"},
        new[]{"PlaybackOptions","DownloadOptions","TrackOptions"},
        new[]{"SearchOptions","AnimeSources","NovelSources"},
        new[]{"SoftwareOptions"}
    };
    void SetupSettingPages(){
        Click("ResetSettingsSearch",()=>{Box("SettingQuery").Clear();Box("SettingQuery").Focus();});
        Click("BackFromSources",()=>{
            int from=sourceReturn;
            if(from<0)return;
            Tab=from;
            if(from==ShelfPage)FocusShelfSearch();else Box("TitleBox").Focus();
        });
        var pages=UI<TabControl>("Tabs");
        pages.SelectionChanged+=delegate(object sender,SelectionChangedEventArgs e){
            if(e.OriginalSource==pages && pages.SelectedIndex!=SettingsPage && sourceReturn>=0)LeaveSourceSettings();
        };
        var preferences=UI<UniformGrid>("SearchPreferences");
        preferences.SizeChanged+=delegate{preferences.Columns=preferences.ActualWidth<550?1:2;};
        for(int i=0;i<areas.Length;i++){
            int index=i;
            var tab=UI<RadioButton>("SettingsTab"+i);
            tab.Checked+=delegate{settingsPage=index;Box("SettingQuery").Clear();FilterSettingPages();};
            tab.Click+=delegate{Box("SettingQuery").Clear();};
        }
        Box("SettingQuery").TextChanged+=delegate{FilterSettingPages();};
        UI<RadioButton>("SettingsTab0").IsChecked=true;
    }
    void FilterSettingPages(){
        string q=Box("SettingQuery").Text.Trim();
        int shown=0;
        foreach(var panel in UI<StackPanel>("SettingGroups").Children.OfType<Border>()){
            bool match=q.Length==0?areas[settingsPage].Contains(panel.Name):
                ((string)panel.Tag).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0;
            if(panel.Name=="SearchOptions" && q.Length>0 && Box("PreferredTeam").Text.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0)match=true;
            if(panel.Name=="AnimeSources" || panel.Name=="NovelSources"){
                bool group=match;int index=0;
                foreach(var item in SourceGrid(panel.Name=="NovelSources").Children.OfType<CheckBox>()){
                    bool visible=group || (q.Length>0 && ((string)item.Tag).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0);
                    item.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
                    if(visible)item.Margin=index++%2==0?new Thickness(0,0,21,0):new Thickness(21,0,0,0);
                    match|=visible;
                }
            }
            panel.Visibility=match?Visibility.Visible:Visibility.Collapsed;
            if(match)shown++;
        }
        Text("NoSettings").Visibility=shown==0?Visibility.Visible:Visibility.Collapsed;
        UI<ScrollViewer>("SettingScroll").ScrollToTop();
    }
    UniformGrid SourceGrid(bool books){return UI<UniformGrid>(books?"BookProviders":"Providers");}
    IEnumerable<CheckBox> ProviderSwitches(){
        return SourceGrid(false).Children.OfType<CheckBox>().Concat(SourceGrid(true).Children.OfType<CheckBox>());
    }
    void SetupProviderSwitches(){
        foreach(var site in Source.All){
            var grid=SourceGrid(site.Novel);
            var label=new TextBlock{Text=site.Name,TextTrimming=TextTrimming.CharacterEllipsis};
            var c=new CheckBox{Tag=site.Name,Content=label,ToolTip=site.Name,IsChecked=!db.Disabled.Contains(site.Name),
                Style=(Style)win.FindResource("SettingSwitch"),MinHeight=35};
            AutomationProperties.SetName(c,site.Name);
            c.Click+=delegate{
                bool previous=!db.Disabled.Contains(site.Name);
                try{
                    db.Disabled.Remove(site.Name);
                    if(c.IsChecked!=true)db.Disabled.Add(site.Name);
                    Save();Status("来源偏好已保存。");
                }catch(Exception ex){
                    db.Disabled.Remove(site.Name);if(!previous)db.Disabled.Add(site.Name);
                    c.IsChecked=previous;Status(ex.Message);
                }
                UpdateSourceCounts();
            };
            grid.Children.Add(c);
        }
        UpdateSourceCounts();FilterSettingPages();
    }
    void UpdateSourceCounts(){
        foreach(var novel in new[]{false,true}){
            var children=SourceGrid(novel).Children;
            Text(novel?"BookEnabled":"AnimeEnabled").Text="已启用 "+children.OfType<CheckBox>().Count(c=>c.IsChecked==true)+" / "+children.Count;
        }
    }
}
