using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

partial class App {
    // The same input, suggestions, and keyboard handlers serve the welcome view
    // and the compact toolbar. Moving them never launches a second query.
    bool onlineShelf,editingOnlineTitle;
    string shelfReturnTitle,shelfReturnNumber;
    double shelfReturnOffset;
    Action bookRecovery;
    void ArrangeShelf(bool online,bool welcome,bool hasRows){
        onlineShelf=online;
        var inspector=UI<Border>("BookInspector");
        System.Windows.Controls.Grid.SetColumn(inspector,online?0:2);
        System.Windows.Controls.Grid.SetColumnSpan(inspector,online?3:1);
        inspector.MaxWidth=online?1120:Double.PositiveInfinity;
        var art=UI<Border>("BookHero");
        art.Width=online?60:inspector.ActualHeight<560?76:93;
        art.Height=online?85:inspector.ActualHeight<560?108:132;
        Volumes.Margin=new Thickness(0,0,0,online && Volumes.Items.Count>0?8:0);
        UI<DockPanel>("ShelfHeader").MaxWidth=online?1120:Double.PositiveInfinity;
        var commands=UI<DockPanel>("BookCommands");
        var buttons=UI<Border>(online?"BookOnlineButtons":"BookLocalButtons");
        if(commands.Parent!=buttons){
            ((Border)commands.Parent).Child=null;
            buttons.Child=commands;
        }
        UI<Border>("BookOnlineButtons").Visibility=online?Visibility.Visible:Visibility.Collapsed;
        UI<Border>("BookLocalButtons").Visibility=online?Visibility.Collapsed:Visibility.Visible;
        UI<ComboBox>("BookFormat").MaxWidth=online?152:128;
        var active=hasRows && !online?Visibility.Visible:Visibility.Collapsed;
        Shelf.Visibility=UI<GridSplitter>("ShelfDivider").Visibility=active;
        Text("ShelfHeading").Text=online?"在线找书":"我的书架";
        Text("ShelfCount").Visibility=online || welcome?Visibility.Collapsed:Visibility.Visible;
        Btn("ShelfAdd").Visibility=online?Visibility.Collapsed:Visibility.Visible;
        var bar=UI<Border>("ShelfBar");
        var slot=UI<Border>(welcome?"ShelfWelcomeSlot":"ShelfBarSlot");
        if(slot.Child!=bar){
            bool focused=bar.IsKeyboardFocusWithin;
            ((Border)bar.Parent).Child=null;
            slot.Child=bar;
            if(focused)bar.Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{
                if(ShelfActive() && slot.Child==bar && bar.IsVisible && !bar.IsKeyboardFocusWithin)
                    Box("ShelfQuery").Focus();
            }));
        }
        bar.Margin=welcome?new Thickness():new Thickness(0,0,12,0);
        UI<Border>("ShelfWelcomeSlot").Visibility=welcome?Visibility.Visible:Visibility.Collapsed;
        UI<StackPanel>("ShelfExamples").Visibility=welcome?Visibility.Visible:Visibility.Collapsed;
        UI<StackPanel>("ShelfEmptyActions").Visibility=welcome?Visibility.Collapsed:Visibility.Visible;
        Text("ShelfPlaceholder").Text=welcome?"输入书名或作者，也可以输入「书名 第7卷」":"输入书名或作者";
        ShelfOptions.MaxHeight=welcome?180:318;
        if(online){
            Text("ShelfEmpty").Visibility=Visibility.Collapsed;
            Btn("ShelfLocal").Visibility=Visibility.Visible;
            Btn("ShelfFacets").Visibility=Btn("ResetShelfFilters").Visibility=Visibility.Collapsed;
        }
    }
    void RememberShelf(){
        if(onlineShelf || shelfReturnTitle!=null || ShelfBook==null)return;
        shelfReturnTitle=ShelfBook.Title;
        shelfReturnNumber=ShelfVolume==null?null:ShelfVolume.Number;
        var wall=PosterWall.Find(Shelf);
        shelfReturnOffset=wall==null?0:wall.VerticalOffset;
    }
    void SetupShelfExperience(){
        Click("ShelfSearchOnline",LookupShelf);
        Click("BookSourceSetup",()=>OpenSourceSettings(true));
        Click("BookRecover",()=>{if(bookRecovery!=null)bookRecovery();});
        foreach(string name in new[]{"BookSampleOne","BookSampleTwo","BookSampleThree"}){
            var sample=Btn(name);
            Click(name,()=>OpenShelfSearch(BookInput(sample.Content.ToString(),Box("ShelfNumber").Text,""),true));
        }
        win.PreviewKeyDown+=delegate(object sender,KeyEventArgs args){
            if(args.Handled || !ShelfActive() || ShelfHints.IsOpen || UI<ComboBox>("BookFormat").IsDropDownOpen)return;
            bool back=args.Key==Key.System && args.SystemKey==Key.Left && Keyboard.Modifiers==ModifierKeys.Alt;
            if(!back && (args.Key!=Key.Escape || Keyboard.Modifiers!=ModifierKeys.None))return;
            var details=UI<Expander>("BookOptions");
            if(details.IsExpanded){details.IsExpanded=false;Btn(onlineShelf?"FindBook":"FindEdition").Focus();args.Handled=true;return;}
            args.Handled=LeaveShelfSearch();
        };
        win.PreviewMouseDown+=delegate(object sender,MouseButtonEventArgs args){
            if(!args.Handled && args.ChangedButton==MouseButton.XButton1 && ShelfActive())args.Handled=LeaveShelfSearch();
        };
        Box("ShelfNumber").GotKeyboardFocus+=delegate{Box("ShelfNumber").SelectAll();};
        Grid("BookResults").SizeChanged+=delegate{FitBookOffers();};
    }
    bool ShelfActive(){
        return UI<TabControl>("Tabs").SelectedIndex==ShelfPage && !choosingSubject && recordAction==null && airDetail==null && !overlay;
    }
    bool LeaveShelfSearch(){
        if(!onlineShelf && String.IsNullOrEmpty(Box("ShelfQuery").Text))return false;
        BackToShelf();FocusShelfSearch();return true;
    }
    void OfferRecovery(string name=null,Action act=null){
        bookRecovery=act;
        var button=Btn("BookRecover");
        button.Visibility=act==null?Visibility.Collapsed:Visibility.Visible;
        button.Content=name;
    }
    void FitBookOffers(){
        var table=Grid("BookResults");
        if(table.Columns.Count!=4)return;
        bool full=table.ActualWidth>=670;
        bool opds=UI<CheckBox>("OpdsTraditional").Visibility==Visibility.Visible;
        table.Columns[3].Width=new DataGridLength(opds?(full?202:162):(full?128:106));
        table.Columns[2].Width=new DataGridLength(full?114:78);
        table.Columns[1].Width=new DataGridLength(full?154:100);
        table.RowHeight=full?58:47;
    }
}
