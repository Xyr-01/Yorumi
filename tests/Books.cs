using System;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Collections.Generic;

partial class Tests {
    static void BookSourceLayout(){
        var app=Isolated();
        app.db.OfflineHints=app.db.OfflineCovers=app.db.ReduceMotion=true;
        var root=FixturePath("书架排版");
        app.Import(root,Enumerable.Range(1,10).Select(i=>Video.Parse(Path.Combine(root,"星河","第"+i+"卷.epub"))).ToList(),0);
        app.UI<TabControl>("Tabs").SelectedIndex=App.ShelfPage;
        var panel=(FrameworkElement)app.win.Content;
        var hits=Enumerable.Range(1,6).Select(i=>new Hit{Title="书目",Spec="中文目录",Source="测试 "+i,Episode="第 1 卷"}).ToList();
        var results=app.UI<DataGrid>("BookResults");
        var offers=app.UI<DockPanel>("ShelfOffers");
        results.ItemsSource=hits;results.Visibility=Visibility.Visible;results.SelectedIndex=1;
        app.UI<TextBlock>("BookSignalHint").Visibility=Visibility.Collapsed;
        app.ShowAvailability(hits,"1",0);
        app.UI<TextBlock>("BookSiteNotes").Text=String.Join("\n",Enumerable.Repeat("系列目录已更新",15));
        var options=app.UI<Expander>("BookOptions");
        var volumes=app.UI<ListBox>("Volumes");
        var find=app.UI<Button>("FindEdition");
        Func<FrameworkElement,double> top=element=>element.TransformToAncestor(panel).Transform(new Point()).Y;
        Draw(panel,1000,620,"book-sources-closed");
        double y=top(find),height=volumes.ActualHeight;
        Assert(volumes.Items.Count==10 && height>=92 && results.ActualHeight>=results.ColumnHeaderHeight+2*results.RowHeight,
            "at minimum width the shelf has two complete rows of volumes and two complete offers");
        options.IsExpanded=true;
        Draw(panel,1000,620,"book-sources-open");
        var scroll=app.UI<ScrollViewer>("BookSourceScroll");
        Assert(top(find)==y && volumes.ActualHeight==height && offers.Visibility==Visibility.Hidden &&
            top(options)>=y+find.ActualHeight && scroll.ScrollableHeight>0,"opening sources retains both volume rows and the actions, with no clipped tab stops");
        scroll.ScrollToBottom();panel.UpdateLayout();
        var catalog=app.UI<TextBox>("Catalog");
        Assert(top(catalog)+catalog.ActualHeight<=top(options)+options.ActualHeight+1 && top(catalog)>=top(scroll)-1,
            "the source input is reachable at the bottom of a long notes list");
        Draw(panel,1490,910,"book-sources-wide");
        Assert(offers.Visibility==Visibility.Visible && volumes.ActualHeight<=100 && results.ActualHeight>=results.RowHeight+results.ColumnHeaderHeight &&
            top(results)+results.ActualHeight<=top(options),"a tall layout leaves room for both sources and matches");
        options.IsExpanded=false;
        Draw(panel,1000,620,"book-sources-return");
        Assert(offers.Visibility==Visibility.Visible && results.SelectedItem==hits[1] && top(find)==y,
            "closing sources restores the selected offer without moving actions");
        app.win.Close();
    }
    static void BookTests(){
        Assert(BookCatalog.NumberOf("86―エイティシックス―Ep.2 ―副題","86―エイティシックス―")=="2" &&
            BookCatalog.NumberOf("サイレント・ウィッチ IV.5 秘密","サイレント・ウィッチ 秘密")=="4.5" &&
            BookCatalog.NumberOf("星河 (7) 副题","星河")=="7" &&
            BookCatalog.NumberOf("星河 外传 (7)","星河")==null,"single volumes, dot numbers, Roman numbers, no spinoffs");
        Assert(new[]{"星河 7 外传","星河 第7卷 下","星河 第7卷(上)","星河 7.5","星河 (7) 试读","星河 7 Progressive"}.All(s=>!Hit.Volume(s,"星河","7")) &&
            Hit.Volume("86 エイティシックス 第7巻","86 エイティシックス","7") &&
            Hit.Volume("星河 第一百零一卷","星河","101") && App.BookInput("星河 第一百零一卷","1","").Number=="101","same exact volume rules for numeric titles, specials and CJK numbers");
        Assert(Video.Parse(FixturePath(@"轻小说\星河\第7卷 下.epub")).Volume=="" &&
            Video.Parse(FixturePath(@"轻小说\86 エイティシックス\86 エイティシックス 第7巻.epub")).Volume=="7","partial local volumes and numeric series");
        Assert(BookRef.Equal("败犬女主太多了","敗北女角太多了！") && !BookRef.Equal("刀剑神域","刀剑神域 Progressive"),"licensed title variants and unrelated series");
        Assert(App.BookInput("星河 第七卷","1","").Number=="7" && App.BookInput("星河 7.5","1","").Number=="7.5","book search accepts typed number");
        var rows=new[]{FixturePath(@"轻小说\星河\01.epub"),FixturePath(@"轻小说\星河\01.txt"),FixturePath(@"轻小说\星河\短篇 - 01.epub"),FixturePath(@"轻小说\星河\外传\01.epub")}.Select(Video.Parse).ToList();
        var works=Work.Build(rows);
        var slots=BookSlot.Build(works.Single(x=>x.Title=="星河"),null);
        Assert(works.Count==2 && slots.Count==2 && slots[0].Number=="1" && slots[0].Files.Count==2 && slots[1].Number==null,"group formats and separate side stories");
        var a=Isolated();a.Import(FixturePath(@"轻小说"),rows,0);
        a.UI<TabControl>("Tabs").SelectedIndex=App.ShelfPage;
        Assert(a.UI<ListBox>("Works").Items.Count==0 && a.UI<ListBox>("Shelf").Items.Count==2,"no novels in anime gallery");
        a.UI<TextBox>("ShelfNumber").Text="7";
        Assert(a.UI<Button>("FindEdition").Content.ToString().Contains("7") && a.UI<ListBox>("Volumes").SelectedItem==null,
            "volume edits align search, subscription and selection");
        Press(a,"TrackBook");
        Assert(a.db.Items.Single().Number=="7" && a.db.Items[0].Novel,"subscription directly from shelf");
        var args=Environment.GetCommandLineArgs();
        if(args.Contains("--render"))BookSourceLayout();
        ShelfSuggestionTests();
        OpdsVolumeTests();
        OpdsTransferTests();
        OpdsCatalogTests();
        if(args.Contains("--render"))OpdsShelfTests(false);
        EpubTests(args);
        var fallback=Bili.SavedPage(new Entry{Title="这里是终局停滞委员会。",Number="5",Novel=true});
        Assert(fallback!=null && !fallback.Eligible && !fallback.HasBookFile && !fallback.Passed && Bili.SavedPage(new Entry{Title="这里是终局停滞委员会。",Number="7"})==null,"saved catalog pages never substitute for files, alerts or other volumes");
        if(args.Contains("--focus"))FocusTests();
        if(!args.Contains("--books"))return;
        System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var data=ReviewSample("build/novel-test/Data");
        var app=new App(data);
        app.db.Disabled.Add("日本国会图书馆");
        app.UI<TabControl>("Tabs").SelectedIndex=App.ShelfPage;
        var panel=(FrameworkElement)app.win.Content;
        foreach(var w in app.works.Where(x=>x.Novel)){
            w.Cover=Posters.Get(Path.GetFullPath("build/novel-test/Data/Covers"),w,false);
        }
        Console.WriteLine("Local novel covers: "+app.works.Count(x=>x.Novel && x.Cover!=null));
        var shelf=app.UI<ListBox>("Shelf");
        shelf.SelectedItem=app.works.First(w=>w.Novel && w.Title.Contains("败犬"));
        Draw(panel,1490,910,"shelf");
        Draw(panel,1000,620,"shelfSmall");
        foreach(string name in new[]{"败犬女主太多了","刀剑神域"}){
            app.UI<TextBox>("ShelfQuery").Text=name+" 第7卷";
            Press(app,"FindBook");WaitFor(()=>!app.bookBusy,65);
            var hits=app.UI<DataGrid>("BookResults").Items.Cast<Hit>().ToList();
            Console.WriteLine(app.UI<TextBlock>("BookSiteNotes").Text);
            foreach(var h in hits)Console.WriteLine(h.Source+" "+h.Title+" "+h.Episode);
            Assert(hits.Any(x=>x.Source=="Bangumi 书目") && hits.All(ValidSeventhVolume),"live shelf edition by volume "+name);
            Assert(hits.Any(x=>x.Source=="金石堂" || x.Source=="哔哩轻小说"),"live Chinese source "+name);
            Assert(hits.All(x=>!x.HasBookFile || !x.BookFile.IsCollection) && (!hits.Any(x=>x.HasBookFile) || hits.First().HasBookFile),"only exact EPUBs before store links "+name);
            Draw(panel,1490,910,name.StartsWith("刀")?"saoBook":"makeBook");
            Draw(panel,1000,620,name.StartsWith("刀")?"saoBookSmall":"makeBookSmall");
            if(name.StartsWith("败犬")){
                var sources=app.UI<Expander>("BookOptions");sources.IsExpanded=true;
                Draw(panel,1000,620,"makeBookSources");
                sources.IsExpanded=false;
            }
        }
    }
}
