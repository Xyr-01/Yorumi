using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

partial class Tests {
    static void ShelfSuggestionTests(){
        var app=Isolated();
        var query=app.UI<TextBox>("ShelfQuery");
        var number=app.UI<TextBox>("ShelfNumber");
        query.Text="星河 第七卷";number.Text="8";
        Assert(query.Text=="星河" && App.BookInput(query.Text,number.Text,"").Number=="8","manual volume change supersedes inline volume");
        if(!Environment.GetCommandLineArgs().Contains("--render"))return;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var tab=app.UI<TabControl>("Tabs");
        tab.SelectedIndex=App.ShelfPage;
        var options=app.UI<ListBox>("ShelfOptions");
        var popup=app.UI<Popup>("ShelfHints");
        int index=0,subjects=0;
        app.findFileHints=word=>{
            Interlocked.Increment(ref index);
            return new List<EpubIndex.Record>{new EpubIndex.Record{t=word+"物语",au="白鸟"}};
        };
        app.findBookHints=word=>{
            Interlocked.Increment(ref subjects);
            return new List<Subject>{
                new Subject{id=19,type=1,platform="小说",name_cn=word+"物语",name="Story",series=true},
                new Subject{id=20,type=1,platform="漫画",name_cn="漫画"},
                new Subject{id=21,type=1,platform="小说",name_cn="不应显示",nsfw=true}};
        };
        app.win.WindowState=WindowState.Normal;app.win.ShowActivated=false;app.win.Opacity=0;app.win.ShowInTaskbar=false;
        app.win.Show();WaitFor(()=>query.IsVisible,3);
        app.db.OfflineHints=true;query.Text="败犬";
        app.UpdateShelfHints().GetAwaiter().GetResult();
        Assert(options.Items.Count>0 && index==0 && subjects==0,"offline suggestions show local aliases without network");
        app.db.OfflineHints=false;app.db.Disabled.Add("Bangumi 书目");app.db.Disabled.Add(EpubIndex.Site);
        query.Text="星河";app.UpdateShelfHints().GetAwaiter().GetResult();
        Assert(index==0 && subjects==0,"no online hints when both catalog providers are disabled");
        app.db.Disabled.Clear();
        var old=app.UpdateShelfHints();
        query.Text="星空 第七卷";var current=app.UpdateShelfHints();
        WaitFor(()=>old.IsCompleted && current.IsCompleted,5);
        current.GetAwaiter().GetResult();old.GetAwaiter().GetResult();
        var selected=options.Items.Cast<Suggestion>().Single(x=>x.Label=="星空物语");
        Assert(index==1 && subjects==1 && popup.IsOpen && selected.Subject.id==19 && selected.Info==EpubIndex.Site &&
            !options.Items.Cast<Suggestion>().Any(x=>x.Label=="漫画" || x.Label=="不应显示" || x.Label.StartsWith("星河")),
            "only latest query runs, merging file index and safe novel results");
        query.Text="天空";var cancel=app.UpdateShelfHints();
        tab.SelectedIndex=App.SearchPage;
        WaitFor(()=>cancel.IsCompleted,3);
        Assert(!popup.IsOpen && index==1 && subjects==1,"leaving shelf cancels delayed lookup");
        app.db.Disabled.AddRange(Source.All.Where(s=>s.Novel).Select(s=>s.Name));
        query.Text="星空 第七卷";app.PickShelfHint(selected);
        Assert(number.Text=="7" && query.Text=="星空物语" && !popup.IsOpen && !app.bookBusy,"choosing a hint preserves requested volume and respects disabled providers");
        number.Text="7.5";app.PickShelfHint(selected);
        Assert(number.Text=="7.5","choosing a suggestion retains a decimal volume from the number field");
        string path=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(app.db.DownloadPath),"Data","library.xml");
        app.UI<ComboBox>("Density").SelectedIndex=1;
        app.UI<ComboBox>("Density").SelectedIndex=2;
        app.UI<ComboBox>("ThemeMode").SelectedIndex=2;
        Assert(!System.IO.File.Exists(path),"preference burst waits for a single idle flush");
        WaitFor(()=>System.IO.File.Exists(path),3);
        var stored=Library.Read(path);
        Assert(stored.Density==2 && stored.Theme==2 && !System.IO.File.Exists(path+".bak"),"appearance changes consolidated in a single save");
        app.UI<ComboBox>("Density").SelectedIndex=1;
        app.TestSave();
        Assert(Library.Read(path).Density==1 && Library.Read(path+".bak").Density==2,"explicit save flushes pending preferences immediately");
        app.UI<ComboBox>("Density").SelectedIndex=0;
        app.win.Close();
        Assert(Library.Read(path).Density==0,"closing a live window immediately persists preferences");
    }
}
