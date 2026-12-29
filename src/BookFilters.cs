using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

public partial class BookSlot {
    public bool Following,Gap;
    // Only flag internal gaps between observed integer volumes. A collection
    // table of contents, a split volume and 7.5 do not prove ownership of 7.
    internal static IEnumerable<string> Missing(Work work){
        int[] numbers=work.Rows.Select(v=>{
            int n;return Int32.TryParse(v.Volume,out n) && n>0 && n<=9999?n:0;
        }).Where(n=>n>0).Distinct().OrderBy(n=>n).ToArray();
        int remaining=80;
        for(int i=1;i<numbers.Length && remaining>0;i++){
            if(numbers[i]-numbers[i-1]>80)continue;
            for(int n=numbers[i-1]+1;n<numbers[i] && remaining>0;n++,remaining--)yield return n.ToString();
        }
    }
    internal static void CompleteSlots(Work work,Dictionary<string,BookSlot> indexed,IEnumerable<Entry> follows){
        foreach(string number in Missing(work)){
            if(!indexed.ContainsKey(number))indexed[number]=new BookSlot{Number=number};
            indexed[number].Gap=true;
        }
        foreach(var item in follows??Enumerable.Empty<Entry>()){
            string number;
            try{number=Entry.Num(item.Number,true);}catch(Exception){continue;}
            if(!indexed.ContainsKey(number))indexed[number]=new BookSlot{Number=number};
            indexed[number].Following=true;
        }
    }
}
partial class App {
    readonly HashSet<string> shelfStatus=new HashSet<string>(),shelfFormat=new HashSet<string>();
    string bookSubscriptions;
    bool HasBookFilters {get{return shelfStatus.Count+shelfFormat.Count>0;}}
    string SubscriptionKeys(){
        return String.Join("\n",db.Items.Where(e=>e.Novel).Select(e=>e.Title+"|"+e.Number));
    }
    IEnumerable<Entry> TrackedVolumes(Work work){
        return db.Items.Where(e=>e.Novel && e.Names.Any(n=>BookRef.Equal(n,work.Title)));
    }
    // Subscription-only rows belong to the bookshelf, never to the file index.
    void GatherSeries(){
        bookArtChecked.Clear();
        bookSubscriptions=SubscriptionKeys();
        bookRows=works.Where(w=>w.Novel).ToList();
        var titles=new HashSet<string>(bookRows.Select(w=>Entry.Norm(w.Title)));
        foreach(var entry in db.Items.Where(e=>e.Novel)){
            var names=BookRef.Aliases(entry).Select(Entry.Norm).ToArray();
            if(db.RemovedWorks.Any(w=>w.Novel && w.Scope==null && w.Keys.Intersect(names).Any()))continue;
            bool present=titles.Overlaps(names);titles.UnionWith(names);
            if(present)continue;
            bookRows.Add(new Work{Title=entry.DisplayTitle,Novel=true,Rows=new List<Video>(),CountText="已订阅"});
        }
    }
    bool IncludeBook(Work work){
        if(shelfFormat.Count>0 && !work.Rows.Any(v=>shelfFormat.Contains(v.Version)))return false;
        if(shelfStatus.Count==0)return true;
        return shelfStatus.Contains("已订阅") && TrackedVolumes(work).Any() ||
            shelfStatus.Contains("有缺卷") && BookSlot.Missing(work).Any() ||
            shelfStatus.Contains("含合集") && work.Rows.Any(v=>v.Extra=="合集") ||
            shelfStatus.Contains("最近打开") && work.Rows.Any(v=>v.LastOpen>0);
    }
    List<Work> FilterBooks(IEnumerable<Work> rows){
        if(!HasBookFilters && rows==bookRows)return bookRows;
        var list=rows.Where(IncludeBook);
        if(shelfStatus.Contains("最近打开"))list=list.OrderByDescending(w=>w.Rows.Select(v=>v.LastOpen).DefaultIfEmpty().Max());
        return list.ToList();
    }
    void BookFilterCaption(){
        int count=shelfStatus.Count+shelfFormat.Count;
        Text("ShelfFacetCaption").Text=count>0?"已选 "+count:"筛选";
        Text("ShelfFacetCaption").SetResourceReference(TextBlock.ForegroundProperty,count>0?"AccentInk":"Body");
        Btn("ShelfFacets").ToolTip=count>0?String.Join("、",shelfStatus.Concat(shelfFormat)):"按订阅、缺卷、合集或文件格式筛选";
        Btn("ResetBookFilters").IsEnabled=count>0;
        Text("BookMatches").Text=Shelf.Items.Count+" / "+bookRows.Count+" 部";
    }
    void SetupBookFilters(){
        Click("ShelfFacets",()=>{BookFilterCaption();ToggleMenu("BookFilterMenu");});
        var popup=UI<Popup>("BookFilterMenu");
        popup.Opened+=delegate{if(win.IsActive)Btn("BookFilterDone").Focus();};
        Click("BookFilterDone",()=>DismissMenu(popup));
        Click("ResetBookFilters",ClearBookFilters);
        Click("ResetShelfFilters",ClearBookFilters);
        BindBookFilters("BookStatusFilters",shelfStatus,new[]{"已订阅","有缺卷","含合集","最近打开"});
        BindBookFilters("BookTypeFilters",shelfFormat,new[]{"EPUB","TXT","PDF","AZW3","MOBI"});
    }
    void BindBookFilters(string panel,HashSet<string> selected,string[] options){
        var row=UI<WrapPanel>(panel);
        foreach(string value in options){
            var button=new ToggleButton{Content=value,Style=(Style)win.FindResource("FacetChip")};
            if(value=="有缺卷")button.ToolTip="只检查已有整数卷之间的空缺，合集目录不等于已核实单卷。";
            row.Children.Add(button);
            button.Click+=delegate{
                if(button.IsChecked==true)selected.Add(value);else selected.Remove(value);
                ShowLocalBooks();BookFilterCaption();
            };
        }
    }
    void ClearBookFilters(){
        shelfStatus.Clear();shelfFormat.Clear();
        foreach(var name in new[]{"BookStatusFilters","BookTypeFilters"})
            foreach(ToggleButton chip in UI<WrapPanel>(name).Children)chip.IsChecked=false;
        ShowLocalBooks();BookFilterCaption();
    }
    void ShelfViewState(int count,bool query){
        bool welcome=bookRows.Count==0 && !HasBookFilters && !(query && editingOnlineTitle);
        ArrangeShelf(false,welcome,count>0);
        Text("ShelfCount").Text=count+" 部";
        Btn("ShelfLocal").Visibility=Visibility.Collapsed;
        Btn("ShelfFacets").Visibility=bookRows.Count>0?Visibility.Visible:Visibility.Collapsed;
        Text("ShelfEmpty").Visibility=count==0?Visibility.Visible:Visibility.Collapsed;
        Text("ShelfEmpty").Text=welcome?"想读哪本轻小说？":HasBookFilters?"没有符合筛选的书":
            bookRows.Count==0?"继续在线找书":"书架上没有这本书";
        Text("ShelfHelp").Text=welcome?"在线查找单卷或合集，也可以添加本地文件夹。":
            query?"保留书名和卷号，继续在线查找。":"清除筛选后可查看全部藏书。";
        Btn("ShelfSearchOnline").Visibility=!welcome && count==0 && query?Visibility.Visible:Visibility.Collapsed;
        Btn("ResetShelfFilters").Margin=new Thickness(query?10:0,0,0,0);
        Btn("ResetShelfFilters").Visibility=count==0 && HasBookFilters?Visibility.Visible:Visibility.Collapsed;
        BookFilterCaption();
    }
}
