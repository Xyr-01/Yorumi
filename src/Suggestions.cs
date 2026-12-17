using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Imaging;

public class Suggestion : INotifyPropertyChanged {
    public string Label {get;set;}
    public string Sub {get;set;}
    public string Info {get;set;}
    public string Names,Number;
    public int Count;
    public Subject Subject;
    public event PropertyChangedEventHandler PropertyChanged;
    BitmapImage art;
    public BitmapImage Art {get{return art;}set{art=value;if(PropertyChanged!=null)PropertyChanged(this,new PropertyChangedEventArgs("Art"));}}
}
partial class App {
    Popup HintPanel {get{return UI<Popup>("SuggestPopup");}}
    ListBox Suggestions {get{return UI<ListBox>("Suggestions");}}
    int hintId;
    bool applying;
    readonly Dictionary<string,List<Subject>> lookup=new Dictionary<string,List<Subject>>();
    readonly Dictionary<int,BitmapImage> thumbs=new Dictionary<int,BitmapImage>();
    void SetupSuggestions(){
        var box=Box("TitleBox");
        var online=UI<CheckBox>("OnlineHints");online.IsChecked=!db.OfflineHints;
        online.Click+=delegate{try{db.OfflineHints=online.IsChecked!=true;Save();Status(db.OfflineHints?"仅提示本地作品。":"已开启在线作品建议。");}catch(Exception ex){Status(ex.Message);}};
        TextChangedEventHandler changed=delegate(object sender,TextChangedEventArgs args){
            if(applying || Book)return;
            selectedSubject=null;box.ToolTip=null;
            Box("Total").Clear();
            if(sender==box && box.IsKeyboardFocused && String.IsNullOrWhiteSpace(box.Text))Box("Number").Text="1";
        };
        box.TextChanged+=changed;Box("Number").TextChanged+=changed;
        box.TextChanged+=delegate{
            Text("QueryHint").Visibility=box.Text==""?Visibility.Visible:Visibility.Collapsed;
            if(!applying && box.IsKeyboardFocused)Suggest();
        };
        box.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
            if(e.Key==Key.Escape){CloseHints();e.Handled=true;}
            else if(e.Key==Key.Down || e.Key==Key.Up){
                if(!HintPanel.IsOpen)Suggest();
                int size=Suggestions.Items.Count;
                if(size>0){
                    int old=Suggestions.SelectedIndex;
                    Suggestions.SelectedIndex=e.Key==Key.Down?(old+1)%size:old<=0?size-1:old-1;
                    Suggestions.ScrollIntoView(Suggestions.SelectedItem);
                }
                e.Handled=true;
            }else if(e.Key==Key.Enter){
                if(HintPanel.IsOpen && Suggestions.SelectedItem!=null)UseHint((Suggestion)Suggestions.SelectedItem);
                else Btn("Search").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                e.Handled=true;
            }else if(e.Key==Key.Tab && HintPanel.IsOpen)CloseHints();
        };
        Box("Number").PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
            if(e.Key==Key.Enter){Btn("Search").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));e.Handled=true;}
        };
        Suggestions.PreviewMouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
            var element=e.OriginalSource as DependencyObject;
            var row=element==null?null:ItemsControl.ContainerFromElement(Suggestions,element) as ListBoxItem;
            if(row!=null){e.Handled=true;UseHint(row.DataContext as Suggestion);}
        };
        box.LostKeyboardFocus+=delegate{if(!Suggestions.IsMouseOver)CloseHints();};
        box.PreviewMouseLeftButtonDown+=delegate{if(!HintPanel.IsOpen && box.Text!="")Suggest();};
        win.Deactivated+=delegate{CloseHints();};
        win.LocationChanged+=delegate{CloseHints();};
        win.SizeChanged+=delegate{CloseHints();};
        win.PreviewMouseDown+=delegate{if(!box.IsMouseOver)CloseHints();};
        UI<TabControl>("Tabs").SelectionChanged+=delegate{if(!box.IsVisible)CloseHints();};
        Click("ClearQuery",()=>{
            CloseHints();Box("TitleBox").Clear();Box("Catalog").Clear();Box("Total").Clear();Box("Number").Text="1";
            UI<CheckBox>("Soft").IsChecked=false;
            ClearMatches();UI<ComboBox>("TeamFilter").ItemsSource=new[]{"全部字幕组"};UI<ComboBox>("TeamFilter").SelectedIndex=0;Status("");box.Focus();
        });
    }
    void CloseHints(){hintId++;HintPanel.IsOpen=false;}
    void ClearMatches(){
        StopSizes();
        ResetDownloadSelection();
        if(busy && Btn("Stop").Visibility==Visibility.Visible){searchId++;SetBusy(false);}
        SetSearchPage(false);
        LayoutColumns(Book);results=null;query=null;Hits.ItemsSource=null;Text("Report").Text="搜索结果";Text("Report").ToolTip=null;
        Text("NoHits").Text="输入作品名，选择季或卷，再搜索公开来源。";
        Text("NoHits").Visibility=Visibility.Visible;Text("Notes").Text="";
        UI<ComboBox>("Quality").Visibility=Book?Visibility.Collapsed:Visibility.Visible;
        UI<ComboBox>("SiteFilter").ItemsSource=new[]{"全部来源"};UI<ComboBox>("SiteFilter").SelectedIndex=0;
    }
    internal List<Suggestion> LocalHints(string word,bool book){
        string key=Entry.Norm(word);
        var items=new List<Suggestion>();
        foreach(var e in db.Items.Where(e=>e.Novel==book && e.Names.Any(n=>Entry.Norm(n).Contains(key))).Take(3))
            items.Add(new Suggestion{Label=e.Names[0],Names=e.Title,Info=e.Label,Sub="追更清单  ·  "+e.Want,Number=e.Number,Count=e.Total});
        foreach(var w in works.Where(w=>w.Novel==book && Entry.Norm(w.Title).Contains(key)).OrderByDescending(w=>Entry.Norm(w.Title).StartsWith(key)).Take(4)){
            items.Add(new Suggestion{Label=w.Title,Names=w.Title,Info="媒体库",Sub=w.CountText+"  ·  "+w.Info,Art=w.Cover,
                Number=book || w.Seasons.Length!=1?null:w.Seasons[0].ToString()});
        }
        return items.Take(5).ToList();
    }
    static string QueryWord(string text,bool book){
        text=text.Trim();
        if(text.Contains("|") || text.Contains("｜") || text.Contains("\\") || text.Contains("/") || text.Length>64)return "";
        if(!book)return text;
        string title;
        try{BookNumber.Split(text,true,out title);return title;}catch(Exception){return text;}
    }
    async void Suggest(){
        int id=++hintId;bool book=Book;
        string word=QueryWord(Box("TitleBox").Text,book);
        if(Entry.Norm(word)=="" || !Box("TitleBox").IsVisible){CloseHints();return;}
        var local=LocalHints(word,book);bool online=!db.OfflineHints && Entry.Norm(word).Length>=2;
        Suggestions.ItemsSource=local;Suggestions.SelectedIndex=-1;
        Text("SuggestStatus").Text=online?"正在匹配 Bangumi 条目…":local.Count==0?"未找到本地作品，按 Enter 直接搜索":"↑ ↓ 选择作品    Enter 确认    Esc 收起";
        HintPanel.IsOpen=local.Count>0 || online;
        if(!online)return;
        try{
            await Task.Delay(480);
            if(id!=hintId || closing)return;
            string key=(book?"book:":"anime:")+word;
            List<Subject> subjects;
            if(!lookup.TryGetValue(key,out subjects)){
                subjects=await Task.Run(()=>Subject.Find(word,book));
                if(id!=hintId || closing)return;
                if(lookup.Count>=40)lookup.Clear();
                lookup[key]=subjects;
            }
            var merged=local.ToList();
            foreach(var item in (subjects??new List<Subject>()).Take(8)){
                var names=new[]{item.name_cn,item.name}.Where(x=>!String.IsNullOrWhiteSpace(x)).Distinct().ToArray();
                if(names.Length==0)continue;
                merged.Add(new Suggestion{
                    Label=names[0],Names=String.Join(" | ",names),Number=book?null:item.Season.ToString(),
                    Count=book?0:item.eps,Subject=item,
                    Info=Video.Join(" · ",(item.date??"").Split('-')[0],item.platform,book?"":item.eps>0?item.eps+" 集":"",item.rating==null?"":item.rating.Stars),
                    Sub=names.Length>1?names[1]:book?"Bangumi 书目":"Bangumi  ·  第 "+item.Season+" 季"});
            }
            var previous=Suggestions.SelectedItem;
            Suggestions.ItemsSource=merged;Suggestions.SelectedItem=previous;
            Text("SuggestStatus").Text=merged.Count==0?"无匹配建议，按 Enter 直接搜索":"↑ ↓ 选择    Enter 填入    Esc 收起";
            foreach(var row in merged.Where(r=>r.Subject!=null).Take(5)){
                if(id!=hintId || closing)return;
                BitmapImage img;
                if(!thumbs.TryGetValue(row.Subject.id,out img)){
                    try{img=await Task.Run(()=>Posters.Thumbnail(row.Subject));}catch(Exception){continue;}
                    if(thumbs.Count>=64)thumbs.Clear();
                    thumbs[row.Subject.id]=img;
                }
                row.Art=img;
            }
        }catch(Exception ex){
            if(id==hintId && !closing){Text("SuggestStatus").Text="在线建议不可用，可按 Enter 直接搜索。"+ex.Message;}
        }
    }
    internal void UseHint(Suggestion row){
        if(row==null)return;
        var box=Box("TitleBox");
        string volume=null,unused;
        if(Book)try{volume=BookNumber.Split(box.Text,true,out unused);}catch(Exception){}
        CloseHints();applying=true;
        try{
            selectedSubject=Book || row.Subject==null?null:Airing.From(row.Subject).ToEntry();
            if(!Book && selectedSubject==null)selectedSubject=new Entry{Title=row.Names,Number=row.Number??"1",Total=row.Count};
            box.Text=selectedSubject==null?row.Names:selectedSubject.DisplayTitle;
            box.ToolTip=selectedSubject!=null && selectedSubject.Title!=box.Text?selectedSubject.Title:null;
            box.CaretIndex=box.Text.Length;
            if(Book && volume!=null)Box("Number").Text=volume;
            else if(!Book)Box("Number").Text=row.Number??"1";
            Box("Total").Text=row.Count>0?row.Count.ToString():"";
            Box("Catalog").Clear();box.Focus();
            Status(Book?"请确认卷号，再搜索或订阅。":"已填入作品名，请核对季号后再搜索或加入等 BD。");
        }finally{applying=false;}
    }
}
