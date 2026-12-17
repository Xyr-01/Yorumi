using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Shell;

public class WatchMark {
    public Entry Series;
    public bool Want;
    public bool Matches(Entry e){
        return Series.SameSeason(e);
    }
    public bool Local(Work w){
        return w.MatchesSeries(Series)
            && w.Sections.Any(s=>s.Season.ToString()==Series.Number);
    }
}
public partial class Library {
    public List<WatchMark> Marks=new List<WatchMark>();
    public bool Frameless;
}
public partial class Work {public WatchMark Bookmark;}
partial class App {
    readonly Dictionary<WatchMark,Work> cards=new Dictionary<WatchMark,Work>();
    Work Card(WatchMark m){
        Work w;
        if(cards.TryGetValue(m,out w))return w;
        var e=m.Series;
        int season=int.Parse(e.Number);
        w=new Work{Title=e.Names.First(),Bookmark=m,CountText=(m.Want?"想看":"在追")+" · "+e.Label,
            Rows=new List<Video>(),Seasons=new[]{season}};
        w.Sections.Add(new Work.Section{Season=season});
        if(e.SubjectId>0)try{w.Cover=new Airing{Id=e.SubjectId}.LoadArt(SeasonDir,false);}catch(System.IO.IOException){}
        return cards[m]=w;
    }
    void MarkLabels(string prefix,Entry e){
        var mark=e==null?null:db.Marks.FirstOrDefault(m=>m.Matches(e));
        Btn(prefix+"Watch").Content=mark!=null && !mark.Want?"✓ 在追":"＋ 追番";
        Btn(prefix+"Want").Content=mark!=null && mark.Want?"✓ 想看":"＋ 想看";
    }
    void ToggleMark(string prefix,bool want){
        var air=prefix=="Air" && airDetail!=null?airDetail:SeasonGrid.SelectedItem as Airing;
        var e=prefix=="Air"?(air==null?null:air.ToEntry()):prefix=="Query"?Input():Current==null?null:CurrentEntry();
        if(e==null || e.Novel)return;
        var hidden=db.RemovedWorks.FirstOrDefault(x=>!x.Novel && x.Scope==null && e.LocalKeys.Overlaps(x.Keys));
        if(hidden!=null){
            Status("这部番已移除。请在设置的「媒体库与外观」中恢复。");
            return;
        }
        var old=db.Marks.FirstOrDefault(m=>m.Matches(e));
        bool remove=old!=null && old.Want==want;
        if(old!=null){db.Marks.Remove(old);cards.Remove(old);}
        if(!remove){
            var entry=old==null || e.SubjectId>0?e:old.Series;
            var mark=new WatchMark{Want=want,Series=new Entry{Title=entry.Title,Number=entry.Number,Total=entry.Total,SubjectId=entry.SubjectId,AirDate=entry.AirDate,Labels=entry.Labels}};
            db.Marks.Add(mark);
            if(prefix=="Air" && air.Cover!=null && !works.Any(w=>!w.Novel && mark.Local(w)))Card(mark).Cover=air.Cover;
        }
        Save();FilterWorks(true);CalendarMarks();
        if(air!=null)MarkLabels("Air",air.ToEntry());
        if(Current!=null)MarkLabels("Local",CurrentEntry());
        MarkLabels("Query",e);
        Status(e.Names.First()+" · "+(remove?"已取消标记":want?"已加入想看":"已加入在追"));
    }
    void SetupMarks(){
        foreach(string prefix in new[]{"Air","Local","Query"}){
            Click(prefix+"Watch",()=>ToggleMark(prefix,false));
            Click(prefix+"Want",()=>ToggleMark(prefix,true));
        }
        UI<System.Windows.Controls.Primitives.Popup>("SearchMenu").Opened+=delegate{
            var title=Box("TitleBox").Text.Trim();
            var number=Box("Number").Text;
            MarkLabels("Query",selectedSubject!=null && selectedSubject.DisplayTitle==title && selectedSubject.Number==number?
                selectedSubject:new Entry{Title=title,Number=number});
        };
        SetupFrame();
        var toggle=UI<CheckBox>("Frameless");
        Action update=()=>{
            var active=toggle.IsChecked==true;
            WindowChrome.SetWindowChrome(win,active?new WindowChrome{CaptionHeight=34,ResizeBorderThickness=new Thickness(6),GlassFrameThickness=new Thickness(0),CornerRadius=new CornerRadius(0),UseAeroCaptionButtons=false}:null);
            UI<DockPanel>("WindowBar").Visibility=active?Visibility.Visible:Visibility.Collapsed;
            db.Frameless=active;UpdateFrame();
        };
        toggle.IsChecked=db.Frameless;update();
        toggle.Click+=delegate{update();SaveOptions();};
        win.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
            if(e.Key!=Key.F11 || e.IsRepeat)return;
            toggle.IsChecked=!db.Frameless;update();SaveOptions();e.Handled=true;
        };
        foreach(var name in new[]{"MinWin","MaxWin","CloseWin"})WindowChrome.SetIsHitTestVisibleInChrome(Btn(name),true);
        Click("MinWin",()=>win.WindowState=WindowState.Minimized);
        Click("MaxWin",()=>win.WindowState=win.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized);
        Click("CloseWin",()=>win.Close());
    }
}
