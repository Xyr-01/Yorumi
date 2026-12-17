using System;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Collections.Generic;

partial class Tests {
    static partial void DownloadTests();
    static void RunV2(){
        var rows=new []{FixturePath(@"番剧\星河\星河 II\[S] Galaxy [01][BDRip].mkv"),FixturePath(@"番剧\星河\星河 II\[S] Galaxy [03][WEB-DL].mkv"),FixturePath(@"番剧\星河\星河 II\NCOP&NCED\OP1.mkv"),FixturePath(@"番剧\星河\01.chs.ass.txt"),FixturePath(@"番剧\星河\README.txt"),FixturePath(@"番剧\星河\星河 I\01.mkv"),FixturePath(@"轻小说\冬天\第七卷.epub")}.Select(Video.Parse).Where(v=>v!=null).ToList();
        var works=Work.Build(rows);
        Assert(works.Count==2 && works[0].Seasons.SequenceEqual(new[]{1,2}) && works[0].Gap && works[0].Web && works[0].Rows.Count(x=>x.Extra!=null)==1 && works[1].Rows.Single().Volume=="7","group titles, seasons, extras, ignore sidecars");
        var directory=Directory.CreateDirectory("build/view-"+Guid.NewGuid().ToString("N")).FullName;
        var path=Path.Combine(directory,"library.xml");
        var app=new App(path);
        app.Import(FixturePath(@"番剧"),rows,0);
        app.UI<ComboBox>("SeasonList").SelectedIndex=1;
        Assert(app.UI<ListBox>("Files").Items.Count==2 && app.UI<TextBlock>("Inventory").Text=="2 集" &&
            app.UI<TextBlock>("Inventory").ToolTip.ToString().Contains("2"),"compact season count with missing episode in tooltip");
        app.UI<Button>("WorkWait").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(Library.Read(path).Items.Single().Number=="2","button subscribes selected season");
        app.UI<TextBox>("Filter").Text="冬天";
        Assert(app.UI<ListBox>("Works").Items.Count==0 && app.UI<ListBox>("Shelf").Items.Count==1,"books only on separate shelf");
        if(Environment.GetCommandLineArgs().Contains("--inventory")){
            var copy=Path.Combine(directory,"old.xml");File.Copy(File.Exists("dist/Data/library.xml.v1")?"dist/Data/library.xml.v1":"dist/Data/library.xml",copy);
            var loaded=new App(copy);
            Console.WriteLine("Existing index: "+loaded.works.Count+" works, "+loaded.files.Count+" files, "+loaded.works.Count(x=>x.Web)+" web, "+loaded.files.Count(x=>x.Extra!=null)+" extras, "+loaded.files.Count(x=>x.IsBook)+" books");
            Assert(loaded.works.Count>100 && loaded.files.All(x=>!x.FileName.EndsWith(".ass.txt")) && loaded.works.All(x=>x.Title!="NCOP&NCED"),"real V1 index grouped offline");
            loaded.UI<TextBox>("Filter").Text="刀剑神域";
            Console.WriteLine("Seasons: "+String.Join(", ",loaded.works.First(x=>x.Title=="刀剑神域").Seasons));
            Assert(loaded.db.Items.Count==Library.Read(copy).Items.Count,"prior subscriptions retained");
        }
        DownloadTests();
    }
}
