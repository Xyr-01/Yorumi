using System;
using System.IO;
using System.Linq;
using System.Windows.Controls;

partial class App {
    internal App ReopenSample(){return new App(path);}
    internal void TestSave(){Save();}
}
partial class Tests {
    static void SubscriptionTests(){
        var fresh=Isolated();
        var calendar=fresh.UI<ListBox>("SeasonGrid");
        calendar.ItemsSource=new[]{new Airing{Id=46531,Title="光之丘",Native="光の丘",Date="2026-01-02"}};
        calendar.SelectedIndex=0;Press(fresh,"AirWant");
        var again=fresh.ReopenSample();
        again.UI<RadioButton>("WishList").IsChecked=true;
        Assert((string)again.UI<Button>("LocalWant").Content=="✓ 想看","library wish action reflects the saved mark");
        Assert(again.UI<ListBox>("Works").Items.Count==1 && again.db.Inventory.Count==0 && again.db.Items.Count==0,"calendar wish survives restart without creating files or download rules");
        Press(again,"LocalWatch");
        again.UI<RadioButton>("Waiting").IsChecked=true;
        Assert((string)again.UI<Button>("LocalWant").Content=="＋ 想看","library wish action regains its plus on moving to watching");
        Assert(again.UI<ListBox>("Works").Items.Count==1 && again.db.Marks.Count==1 && !again.db.Marks[0].Want,"move wish into watching from library");
        Press(again,"LocalWatch");
        Assert(again.UI<ListBox>("Works").Items.Count==0 && again.db.Marks.Count==0,"remove bookmark");
        again.UI<TextBox>("TitleBox").Text="光之丘";
        again.UI<TextBox>("Number").Text="1";
        Press(again,"QueryWatch");
        Assert((string)again.UI<Button>("QueryWant").Content=="＋ 想看","search wish action retains the add affordance while following");
        Assert(again.UI<ListBox>("Works").Items.Count==1 && again.db.Items.Count==0,"search bookmark visible in watching without subscription");
        var app=Isolated();
        var dir=Path.GetDirectoryName(app.db.DownloadPath);
        var one=Video.Parse(Path.Combine(dir,"星河 S01E01 WEB-DL.mkv"));
        var two=Video.Parse(Path.Combine(dir,"星河 S02E01 WEB-DL.mkv"));
        app.Import(dir,new[]{one,two}.ToList(),0);
        var works=app.UI<ListBox>("Works");var episodes=app.UI<ListBox>("Files");
        var selected=works.SelectedItem as Work;
        var kinds=app.UI<ComboBox>("Kinds");
        var inventory=app.UI<TextBlock>("Inventory");
        app.UI<TextBox>("Filter").Text="星河";
        app.UI<ComboBox>("SeasonList").SelectedIndex=1;
        app.UI<Expander>("MoreInfo").IsExpanded=true;
        app.UI<TextBox>("TitleBox").Text="Star | 星河";
        app.UI<TextBox>("Number").Text="2";app.UI<TextBox>("Total").Text="3";app.Add();
        Assert(selected.Gap && selected.Gaps.Single()==two && inventory.ToolTip.ToString().Contains("2、3") &&
            works.SelectedItem==selected && episodes.SelectedItem==two && app.UI<Expander>("MoreInfo").IsExpanded,
            "subscription immediately updates gaps, alias, selected season, episode and details");
        kinds.SelectedIndex=6;
        Assert(works.Items.Count==1 && episodes.SelectedItem==two,"gap filter reflects a new total without reopening");
        app.db.Items.Single().Total=1;app.TestSave();
        Assert(works.Items.Count==0 && kinds.SelectedIndex==6 && app.UI<TextBox>("Filter").Text=="星河" && !selected.Gap,
            "editing a subscription clears gaps without clearing active filters");
        app.db.Items.Single().Total=4;app.TestSave();
        Assert(works.Items.Count==1 && selected.Flag=="缺集" && episodes.SelectedItem==two,"edited total brings work back into filtered view");
        app.db.Items.Clear();app.TestSave();
        Assert(works.Items.Count==0 && selected.Gaps.Count==0,"deleting subscription recalculates affected work");
        kinds.SelectedIndex=0;app.UI<RadioButton>("Waiting").IsChecked=true;
        app.db.Put(new Entry{Title="星河",Number="1"});app.TestSave();
        Assert(works.Items.Count==1,"new subscription appears in watching view with unknown total");
        app.db.Items.Clear();app.TestSave();
        Assert(works.Items.Count==0,"watching view removes dropped series");
    }
}
