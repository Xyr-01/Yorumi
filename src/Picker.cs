using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Threading;
using System.Windows.Input;
using System.Windows.Media;

public class Subject {
    public string name {get;set;}
    public string name_cn {get;set;}
    public string summary {get;set;}
    public BangumiScore rating {get;set;}
    public string ScoreText {get{return rating==null?"":rating.Value;}}
    public class Images {public string grid {get;set;} public string common {get;set;} public string large {get;set;}}
    public Images images {get;set;}
    public class Info {public string key {get;set;} public object value {get;set;}}
    public Info[] infobox {get;set;}
    public class Tag {public string name {get;set;}}
    public Tag[] tags {get;set;}
    public string[] meta_tags {get;set;}
    public IEnumerable<string> Titles(){
        yield return name_cn;yield return name;
        foreach(var field in (infobox??new Info[0]).Where(f=>f.key=="别名" || f.key=="別名")){
            if(field.value is string)yield return (string)field.value;
            var list=field.value as System.Collections.IEnumerable;
            if(list!=null)foreach(var record in list){
                var pair=record as IDictionary<string,object>;
                if(pair!=null && pair.ContainsKey("v"))yield return pair["v"] as string;
            }
        }
    }
    public string platform {get;set;}
    public string date {get;set;}
    public int eps {get;set;}
    public string EpisodeDisplay{get{return eps>0 && eps<=9999?eps.ToString():"—";}}
    public int id {get;set;}
    public bool series {get;set;}
    public string relation {get;set;}
    public bool nsfw {get;set;}
    public int type {get;set;}
    public int Season {get{return Math.Max(1,Video.GetSeason((name_cn??"")+" "+name));}}
    public class Page {public List<Subject> data {get;set;} public int total,limit,offset;}
    public static Entry ForJapaneseBooks(Entry item){
        var terms=item.Names;
        if(!item.Novel)return item;
        var kana=BookRef.Aliases(item).Where(x=>System.Text.RegularExpressions.Regex.IsMatch(x,@"[\u3040-\u30FF]")).ToArray();
        if(kana.Length>0)return new Entry{Novel=true,Title=String.Join(" | ",kana),Number=item.Number};
        if(terms.Length!=1)return item;
        try{
            string title=terms[0];
            var matches=Find(title,true).Where(s=>s.platform=="小说" &&
                !String.IsNullOrWhiteSpace(s.name) && s.Titles().Any(a=>!String.IsNullOrWhiteSpace(a) && Entry.Norm(a)==Entry.Norm(title)))
                .Select(s=>s.name).Distinct().ToList();
            if(matches.Count==1 && Entry.Norm(matches[0])!=Entry.Norm(title))return new Entry{Novel=true,Title=matches[0],Number=item.Number};
        }catch(Exception){return item;}
        return item;
    }
    public static List<Subject> Find(string input,bool book){return Find(input,book,CancellationToken.None);}
    public static List<Subject> Find(string input,bool book,CancellationToken cancel){
        var ser=new JavaScriptSerializer();
        var json=ser.Serialize(new {keyword=input,filter=new {type=new[]{book?1:2}}});
        var raw=Source.Bytes("https://api.bgm.tv/v0/search/subjects?limit=18",json,cancel);
        var options=ser.Deserialize<Page>(System.Text.Encoding.UTF8.GetString(raw).TrimStart('\uFEFF')).data??new List<Subject>();
        return book?options.Where(x=>x.platform!="漫画" && x.platform!="画集" && x.platform!="杂志").OrderByDescending(x=>x.platform=="小说").ToList():options;
    }
}
partial class App {
    internal Func<string,bool,CancellationToken,List<Subject>> findSubjects=Subject.Find;
    CancellationTokenSource subjectRequest;
    Work subjectWork;
    bool choosingSubject,subjectBook;
    FrameworkElement subjectAnchor;
    RectangleGeometry sheetShape;
    DataGrid Choices{get{return Grid("SubjectChoices");}}
    partial void SetupPicker(){
        Click("Picker",()=>SelectSubject(null));
        Click("Notice",delegate{
            string url=Selected().Notice;
            if(String.IsNullOrEmpty(url))Status("这项订阅还没有提醒。");else Open(url);
        });
        Click("SubjectClose",CloseSubject);
        Click("SubjectFind",FindSubjects);
        Box("SubjectQuery").TextChanged+=delegate{
            bool ready=!String.IsNullOrWhiteSpace(Box("SubjectQuery").Text);
            Btn("SubjectFind").IsEnabled=ready;
            if(!choosingSubject)return;
            CancelSubjectRequest();
            Choices.ItemsSource=null;Choices.Visibility=Visibility.Hidden;
            Text("SubjectNote").Text="";
            Text("SubjectMessage").Text=ready?"按 Enter 查询新关键词":"输入作品名或别名";
            Text("SubjectMessage").Visibility=Visibility.Visible;
        };
        Click("SubjectUse",UseSubject);
        Click("SubjectPage",delegate{
            var item=Choices.SelectedItem as Subject;
            if(item!=null)Open("https://bgm.tv/subject/"+item.id);
        });
        Choices.SelectionChanged+=delegate{Btn("SubjectUse").IsEnabled=Btn("SubjectPage").IsEnabled=Choices.SelectedItem!=null;};
        OnItemDoubleClick(Choices,UseSubject);
        UI<Border>("SubjectBackdrop").MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){CloseSubject();e.Handled=true;};
        win.SizeChanged+=delegate{if(sheetShape!=null)SettleSubject();};
        win.Closed+=delegate{CancelSubjectRequest();};
    }
    void SubjectKey(KeyEventArgs e){
        var box=Box("SubjectQuery");
        if(e.Key==Key.Escape || (e.SystemKey==Key.Left && Keyboard.Modifiers==ModifierKeys.Alt))CloseSubject();
        else if(Keyboard.Modifiers==ModifierKeys.Control && (e.Key==Key.F || e.Key==Key.K)){box.Focus();box.SelectAll();}
        else if(e.Key==Key.Enter && box.IsKeyboardFocused)FindSubjects();
        else if(e.Key==Key.Enter && Choices.IsKeyboardFocusWithin)UseSubject();
        else if(e.Key==Key.Down && box.IsKeyboardFocused && Choices.Items.Count>0){
            Choices.SelectedIndex=0;
            Choices.ScrollIntoView(Choices.SelectedItem);Choices.UpdateLayout();
            var row=Choices.ItemContainerGenerator.ContainerFromIndex(0) as DataGridRow;
            if(row!=null)row.Focus();
        }else return;
        e.Handled=true;
    }
    void SelectSubject(Work target){
        if(choosingSubject || closing)return;
        string text=target==null?Box("TitleBox").Text.Split('|','｜')[0].Trim():target.Title;
        if(String.IsNullOrWhiteSpace(text)){Status("输入作品名，再从 Bangumi 选择条目。");Box("TitleBox").Focus();return;}
        CloseHints();CloseShelfHints();CloseMenus();StopSearchMotion();CancelExpansion();ClearReturningMenu();
        if(sheetShape!=null)SettleSubject();
        subjectWork=target;subjectBook=target==null?Book:target.Novel;
        subjectAnchor=target==null?(FrameworkElement)UI<Border>("QuerySeason"):target.Novel?UI<Border>("BookHero"):(FrameworkElement)Btn("MoreWork");
        choosingSubject=true;
        Text("SubjectHeading").Text=target!=null?"为「"+target.Title+"」选择封面":subjectBook?"选择书目":"选择作品与季度";
        Btn("SubjectUse").Content=target!=null?"使用这张封面":"使用选中条目";
        Choices.Columns[4].Visibility=subjectBook?Visibility.Collapsed:Visibility.Visible;
        Box("SubjectQuery").Text=text;
        var layer=UI<Grid>("SubjectLayer");
        UI<Grid>("Workspace").IsHitTestVisible=false;
        layer.Visibility=Visibility.Visible;layer.IsHitTestVisible=true;
        FindSubjects();
        layer.UpdateLayout();AnimateSubject(true);
        if(win.IsActive){Box("SubjectQuery").Focus();Box("SubjectQuery").SelectAll();}
    }
    void CancelSubjectRequest(){
        var pending=subjectRequest;subjectRequest=null;
        if(pending!=null)pending.Cancel();
    }
    async void FindSubjects(){
        string text=Box("SubjectQuery").Text.Trim();
        if(!choosingSubject || text.Length==0)return;
        CancelSubjectRequest();
        var request=subjectRequest=new CancellationTokenSource();
        bool book=subjectBook;
        Choices.ItemsSource=null;Choices.Visibility=Visibility.Hidden;
        Btn("SubjectUse").IsEnabled=Btn("SubjectPage").IsEnabled=false;
        var message=Text("SubjectMessage");
        message.Text="正在查询 Bangumi…";message.Visibility=Visibility.Visible;
        Text("SubjectNote").Text="按 Esc 可取消";
        try{
            var rows=await Task.Run(()=>findSubjects(text,book,request.Token));
            if(request!=subjectRequest || closing)return;
            bool empty=rows==null || rows.Count==0;
            message.Text=empty?"没有找到相关条目，试试日文名或其他别名。":"";
            message.Visibility=empty?Visibility.Visible:Visibility.Collapsed;
            Choices.ItemsSource=rows;
            Choices.Visibility=empty?Visibility.Hidden:Visibility.Visible;
            Text("SubjectNote").Text=empty?"可修改上方关键词后重新查询":subjectWork==null?
                (book?"选择后填入中日文书名":"选择后填入作品名、季号和已知集数"):"只更换当前作品的封面";
        }catch(Exception){
            if(request!=subjectRequest || closing)return;
            message.Text="暂时连不上 Bangumi，请稍后重试。";
            Text("SubjectNote").Text="按 Enter 重新查询";
        }finally{
            if(request==subjectRequest)subjectRequest=null;
            request.Dispose();
        }
    }
    async void UseSubject(){
        var item=Choices.SelectedItem as Subject;
        if(item==null || !choosingSubject)return;
        var target=subjectWork;bool book=subjectBook;
        CloseSubject();
        try{
            if(target!=null){
                Status("正在获取封面…");
                var trigger=Btn(target.Novel?"ShelfCover":"ChangeCover");trigger.IsEnabled=false;
                try{
                    var cover=await Task.Run(()=>Posters.Get(CoverDirectory,target,true,item));
                    if(closing)return;
                    if(cover==null)throw new Exception("此条目没有可用的封面。");
                    triedDetails.Remove(target.Title);
                    target.Cover=cover;if(target==Current)TintHeader();
                }finally{trigger.IsEnabled=true;}
                Status("已更换「"+target.Title+"」的封面。");return;
            }
            UI<RadioButton>(book?"Book":"Anime").IsChecked=true;
            if(book)Box("TitleBox").Text=String.Join(" | ",new[]{item.name_cn,item.name}.Where(s=>!String.IsNullOrWhiteSpace(s)).Distinct());
            else Fill(Airing.From(item).ToEntry());
            Status("已填入中日文名称，请核对季卷再搜索。");
        }catch(Exception ex){if(!closing)Status(ex.Message);}
    }
    void CloseSubject(){
        if(!choosingSubject)return;
        choosingSubject=false;
        CancelSubjectRequest();
        UI<Grid>("SubjectLayer").IsHitTestVisible=false;
        UI<Grid>("Workspace").IsHitTestVisible=true;
        if(win.IsActive)Btn(subjectWork==null?"Picker":subjectWork.Novel?"ShelfCover":"MoreWork").Focus();
        AnimateSubject(false);
    }
    void AnimateSubject(bool opening){
        var mask=UI<Grid>("SubjectMask");
        var sheet=UI<Border>("SubjectSheet");
        if(!MotionAllowed || !OnScreen(subjectAnchor) || !OnScreen(sheet)){SettleSubject();return;}
        var root=UI<DockPanel>("Shell");
        var anchor=BoundsIn(subjectAnchor,root);
        var full=BoundsIn(sheet,root);
        var start=sheetShape!=null?sheetShape.Rect:opening?anchor:full;
        double opacity=sheetShape!=null?sheet.Opacity:opening?0:1;
        var shade=UI<Border>("SubjectBackdrop");
        double dim=sheetShape!=null?shade.Opacity:opening?0:1;
        int ms=opening?264:183;
        var shape=sheetShape=new RectangleGeometry(start,20,20);
        UI<System.Windows.Shapes.Path>("SubjectShape").Data=shape;
        mask.Clip=shape;
        FadeLayer(shade,dim,opening?1:0,ms-12);
        FadeLayer(sheet,opacity,opening?1:0,opening?155:94,opening?40:0);
        Morph(shape,start,opening?full:anchor,ms,delegate{if(sheetShape==shape)SettleSubject();});
    }
    void SettleSubject(){
        sheetShape=null;
        UI<System.Windows.Shapes.Path>("SubjectShape").Data=null;
        UI<Grid>("SubjectMask").Clip=null;
        ResetView(UI<Border>("SubjectSheet"));ResetView(UI<Border>("SubjectBackdrop"));
        if(choosingSubject)return;
        UI<Grid>("SubjectLayer").Visibility=Visibility.Collapsed;
        Choices.ItemsSource=null;subjectAnchor=null;subjectWork=null;
    }
}
