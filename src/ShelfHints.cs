using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

partial class App {
    Popup ShelfHints {get{return UI<Popup>("ShelfHints");}}
    ListBox ShelfOptions {get{return UI<ListBox>("ShelfOptions");}}
    int shelfHintId;
    internal Func<string,List<Subject>> findBookHints=word=>Subject.Find(word,true);
    internal Func<string,List<EpubIndex.Record>> findFileHints=word=>EpubIndex.Suggestions(word,true).ToList();
    void CloseShelfHints(){
        shelfHintId++;
        ShelfHints.IsOpen=false;
    }
    void SyncInlineVolume(){
        string title;
        try{
            var number=BookNumber.Split(Box("ShelfQuery").Text,true,out title);
            if(number!=null){changingBook=true;Box("ShelfNumber").Text=number;}
        }catch(Exception){/* incomplete input: validate when searching */}
        finally{changingBook=false;}
    }
    void RemoveInlineVolume(){
        string title;
        try{
            if(BookNumber.Split(Box("ShelfQuery").Text,true,out title)!=null){
                changingBook=true;Box("ShelfQuery").Text=title;
            }
        }catch(Exception){}
        finally{changingBook=false;}
    }
    void SetupShelfHints(){
        var field=Box("ShelfQuery");
        field.PreviewKeyDown+=delegate(object sender,KeyEventArgs args){
            if(args.Key==Key.Escape || args.Key==Key.Tab){
                if(args.Key==Key.Escape && ShelfHints.IsOpen)args.Handled=true;
                CloseShelfHints();
            }else if(args.Key==Key.Down || args.Key==Key.Up){
                if(!ShelfHints.IsOpen)SuggestShelf();
                var list=ShelfOptions;
                if(list.Items.Count>0){
                    int i=list.SelectedIndex,n=list.Items.Count;
                    list.SelectedIndex=args.Key==Key.Down?(i+1)%n:i<=0?n-1:i-1;
                    list.ScrollIntoView(list.SelectedItem);
                }
                args.Handled=true;
            }else if(args.Key==Key.Enter){
                args.Handled=true;
                if(ShelfHints.IsOpen && ShelfOptions.SelectedItem!=null)PickShelfHint(ShelfOptions.SelectedItem as Suggestion);
                else Btn("FindBook").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
        };
        ShelfOptions.PreviewMouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs args){
            var child=args.OriginalSource as DependencyObject;
            var row=child==null?null:ItemsControl.ContainerFromElement(ShelfOptions,child) as ListBoxItem;
            if(row==null)return;
            args.Handled=true;PickShelfHint(row.DataContext as Suggestion);
        };
        field.PreviewMouseLeftButtonDown+=delegate{if(field.Text!="" && !ShelfHints.IsOpen)SuggestShelf();};
        field.LostKeyboardFocus+=delegate{if(!ShelfOptions.IsMouseOver)CloseShelfHints();};
        win.PreviewMouseDown+=delegate{if(!field.IsMouseOver)CloseShelfHints();};
        win.LocationChanged+=delegate{CloseShelfHints();};
        win.SizeChanged+=delegate{CloseShelfHints();};
        win.Deactivated+=delegate{CloseShelfHints();};
        win.Closed+=delegate{CloseShelfHints();};
    }
    internal void PickShelfHint(Suggestion row){
        if(row==null)return;
        try{
            string title;
            string number=BookNumber.Split(Box("ShelfQuery").Text,true,out title)??Box("ShelfNumber").Text;
            var request=new Entry{Title=row.Names,Novel=true,Number=Entry.Num(number,true)};
            OpenShelfSearch(request,true,null,row.Subject);
        }catch(Exception ex){Status(ex.Message);}
    }
    static void MergeBookHint(List<Suggestion> rows,Suggestion next){
        if(String.IsNullOrWhiteSpace(next.Label))return;
        var found=rows.FirstOrDefault(r=>BookRef.Equal(r.Label,next.Label));
        if(found==null){rows.Add(next);return;}
        if(found.Subject==null)found.Subject=next.Subject;
        if(found.Art==null)found.Art=next.Art;
        if(next.Info==EpubIndex.Site && found.Info!=EpubIndex.Site)found.Info=EpubIndex.Site;
        found.Names=String.Join(" | ",new Entry{Title=found.Names+" | "+next.Names}.Names);
    }
    async void SuggestShelf(){
        try{await UpdateShelfHints();}
        catch(Exception ex){if(!closing){CloseShelfHints();Status("联想暂不可用。"+ex.Message);}}
    }
    internal async Task UpdateShelfHints(){
        int id=++shelfHintId;
        var field=Box("ShelfQuery");var list=ShelfOptions;
        string word=QueryWord(field.Text,true);string key=Entry.Norm(word);
        if(key.Length==0 || !field.IsVisible){CloseShelfHints();return;}
        var rows=new List<Suggestion>();
        foreach(var local in LocalHints(word,true))MergeBookHint(rows,local);
        foreach(var alias in BookRef.Registry.Where(r=>r.Names.Any(n=>Entry.Norm(n).Contains(key))).Take(4))
            MergeBookHint(rows,new Suggestion{Label=alias.Names[0],Names=String.Join(" | ",alias.Names),Info="常用别名",Sub=alias.Names.Last()});
        bool online=!db.OfflineHints && key.Length>=2;
        bool epub=online && !db.Disabled.Contains(EpubIndex.Site);
        bool bangumi=online && !db.Disabled.Contains("Bangumi 书目");
        bool active=epub || bangumi;
        var status=Text("ShelfHintStatus");
        list.ItemsSource=rows.Take(10).ToList();list.SelectedIndex=-1;
        status.Text=active?"正在匹配书名和别名…":"↑ ↓ 选择    Enter 查找    Esc 收起";
        ShelfHints.IsOpen=active || rows.Count>0;
        if(!active)return;
        Func<bool> stale=()=>id!=shelfHintId || closing || db.OfflineHints || !field.IsVisible ||
            word!=QueryWord(field.Text,true) || (epub && db.Disabled.Contains(EpubIndex.Site)) || (bangumi && db.Disabled.Contains("Bangumi 书目"));
        await Task.Delay(480);
        if(stale())return;
        var requests=new List<Task<List<Suggestion>>>();
        if(epub)requests.Add(Task.Run(()=>findFileHints(word).Select(r=>new Suggestion{
            Label=r.t,Names=String.Join(" | ",r.Names),Info=EpubIndex.Site,Sub=Video.Join(" · ",r.au,r.a)??"文库书目"}).ToList()));
        if(bangumi)requests.Add(SuggestBookTitles(word));
        bool failed=false;
        while(requests.Count>0){
            var task=await Task.WhenAny(requests);
            requests.Remove(task);
            if(stale()){
                foreach(var rest in requests.Concat(new[]{task}))ObserveBookHint(rest);
                return;
            }
            try{foreach(var row in await task)MergeBookHint(rows,row);}catch(Exception){failed=true;}
            var previous=list.SelectedItem;
            list.ItemsSource=rows.Take(10).ToList();
            if(previous!=null && list.Items.Contains(previous))list.SelectedItem=previous;
            status.Text=requests.Count>0?"正在匹配其他书目…":rows.Count>0?"↑ ↓ 选择    Enter 查找    Esc 收起":
                failed?"部分联想来源不可用，按 Enter 直接查找":"未找到建议，按 Enter 直接查找";
        }
    }
    static async void ObserveBookHint(Task<List<Suggestion>> task){
        try{await task;}catch(Exception){}
    }
    async Task<List<Suggestion>> SuggestBookTitles(string word){
        string key="book:"+word;List<Subject> titles;
        if(!lookup.TryGetValue(key,out titles)){
            titles=await Task.Run(()=>findBookHints(word));
            if(lookup.Count>=40)lookup.Clear();
            lookup[key]=titles;
        }
        var result=new List<Suggestion>();
        foreach(var item in titles.Where(s=>s!=null && !s.nsfw && s.type==1 && s.platform=="小说" && s.id>0).OrderByDescending(s=>s.series).Take(7)){
            var names=new[]{item.name_cn,item.name}.Where(x=>!String.IsNullOrWhiteSpace(x)).Distinct().ToArray();
            if(names.Length>0)result.Add(new Suggestion{Label=names[0],Names=String.Join(" | ",names),
                Info="Bangumi",Sub=names.Length==1?"小说书目":names[1],Subject=item});
        }
        return result;
    }
}
