using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

partial class App {
    readonly ScaleTransform screenScale=new ScaleTransform();
    bool narrow,overlay;
    double lastPane;
    readonly string[] flyouts={"SearchMenu","ResultMenu","TeamMenu","DownloadMenu","FollowBox","NavigationMenu","WorkMenu","RecordMenu","CloudMenu","FacetMenu","AirFilterMenu","BookFilterMenu","PreferenceMenu"};
    void SetupLayout(){
        var root=UI<DockPanel>("Shell");
        root.LayoutTransform=screenScale;
        var scale=UI<ComboBox>("AppScale");
        scale.SelectedIndex=Math.Max(0,Math.Min(db.Scale,scale.Items.Count-1));
        scale.SelectionChanged+=delegate{db.Scale=scale.SelectedIndex;Zoom();SaveOptions();};
        root.SizeChanged+=delegate{ArrangeShell(root.ActualWidth);};
        win.SizeChanged+=delegate{Zoom();CloseMenus();};
        win.LocationChanged+=delegate{CloseMenus();};
        win.Deactivated+=delegate{CloseMenus();};
        ArrangeShell(win.Width);
        Click("FromLibrary",()=>Tab=LibraryPage);
        Click("TogglePane",delegate{
            CloseMenus();CloseHints();CloseShelfHints();
            if(narrow)overlay=!overlay;else db.CompactNav=!db.CompactNav;
            MoveRail(root.ActualWidth);
            if(!narrow)SaveOptions();
        });
        var tabs=UI<TabControl>("Tabs");
        SetupMotion(tabs);
        tabs.SelectionChanged+=delegate(object sender,SelectionChangedEventArgs e){
            if(e.OriginalSource!=tabs)return;
            CloseMenus();CloseHints();
            bool extra=tabs.SelectedIndex==SettingsPage;
            Text("MoreLabel").Text=extra?"设置":"更多";
            Btn("MoreNav").SetResourceReference(Control.ForegroundProperty,extra?"AccentInk":"NavText");
            if(overlay){overlay=false;MoveRail(root.ActualWidth);}
            Status("");
            if(tabs.SelectedIndex==SearchPage && Box("TitleBox").Text=="")win.Dispatcher.BeginInvoke(new Action(()=>{if(tabs.SelectedIndex==SearchPage)Box("TitleBox").Focus();}));
        };
        win.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
            if(airDetail!=null){
                if(e.Key==Key.Escape){CloseAirDetails();e.Handled=true;}
                return;
            }
            if(recordAction!=null){RecordKey(e);return;}
            if(choosingSubject){SubjectKey(e);return;}
            if(e.Key==Key.B && Keyboard.Modifiers==ModifierKeys.Control){
                Btn("TogglePane").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));e.Handled=true;
            }
            if(e.Key==Key.Escape){
                var open=flyouts.Select(key=>UI<Popup>(key)).FirstOrDefault(pop=>pop.IsOpen);
                if(open!=null){e.Handled=DismissMenu(open);return;}
                if(overlay){overlay=false;MoveRail(root.ActualWidth);e.Handled=true;}
            }
        };
        win.PreviewMouseDown+=delegate(object sender,MouseButtonEventArgs e){
            if(airDetail!=null){
                if(e.ChangedButton==MouseButton.XButton1){CloseAirDetails();e.Handled=true;}
                return;
            }
            if(recordAction!=null){
                if(e.ChangedButton==MouseButton.XButton1){CloseRecord();e.Handled=true;}
                return;
            }
            if(choosingSubject){
                if(e.ChangedButton==MouseButton.XButton1){CloseSubject();e.Handled=true;}
                return;
            }
            if(overlay && e.GetPosition(root).X>lastPane){overlay=false;MoveRail(root.ActualWidth);e.Handled=true;}
            foreach(string name in flyouts){
                var pop=UI<Popup>(name);
                if(pop.IsOpen && !pop.PlacementTarget.IsMouseOver && !pop.Child.IsMouseOver)pop.IsOpen=false;
            }
        };
        foreach(string name in flyouts){
            var pop=UI<Popup>(name);
            pop.StaysOpen=true;
            pop.Child.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.Key==Key.Escape){e.Handled=DismissMenu(pop);}
                else if(e.Key==Key.Enter && name=="SearchMenu" && Box("Total").IsKeyboardFocused && Btn("FilterApply").IsEnabled){
                    Btn("FilterApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));e.Handled=true;
                }
            };
            pop.Opened+=delegate{
                foreach(string other in flyouts.Where(p=>p!=name))UI<Popup>(other).IsOpen=false;
                CloseHints();
                OpenMenuMotion(pop,pop.PlacementTarget as FrameworkElement,false);
            };
        }
        Click("MoreNav",()=>ToggleMenu("NavigationMenu"));
        Click("MoreWork",()=>ToggleMenu("WorkMenu"));
        Click("JumpDownload",()=>{Tab=DownloadPage;UI<Expander>("TransferOptions").IsExpanded=true;});
        Click("JumpSettings",()=>Tab=SettingsPage);
        foreach(string name in new[]{"NavigationMenu","WorkMenu","RecordMenu","DownloadMenu","PreferenceMenu"}){
            var menu=UI<Popup>(name);
            // Anchor focus on the menu itself until the user picks an action.
            var rootMenu=menu.Child;
            rootMenu.Focusable=true;
            KeyboardNavigation.SetIsTabStop(rootMenu,false);
            KeyboardNavigation.SetTabNavigation(rootMenu,KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetDirectionalNavigation(rootMenu,KeyboardNavigationMode.Cycle);
            menu.Opened+=delegate{if(win.IsActive)rootMenu.Focus();};
            rootMenu.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.Key==Key.Home || e.Key==Key.End ||
                    (rootMenu.IsKeyboardFocused && (e.Key==Key.Down || e.Key==Key.Up))){
                    bool first=e.Key==Key.Down || e.Key==Key.Home;
                    e.Handled=rootMenu.MoveFocus(new TraversalRequest(first?FocusNavigationDirection.First:FocusNavigationDirection.Last));
                }
            };
            rootMenu.AddHandler(Button.ClickEvent,new RoutedEventHandler((o,e)=>menu.IsOpen=false),true);
        }
        Click("MoreSearch",()=>ToggleMenu("SearchMenu"));
        Click("ResultFilters",()=>ToggleMenu("ResultMenu"));
        Click("MoreDownload",()=>ToggleMenu("DownloadMenu"));
    }
    internal bool DismissMenu(Popup menu){
        // Let the inner drop-down handle Esc, then dismiss its parent on the next press.
        if(menu.Name=="FacetMenu" && Kinds.IsDropDownOpen)return false;
        if(menu.Name=="AirFilterMenu" && UI<ComboBox>("AirFilterYears").IsDropDownOpen)return false;
        if(menu.Name=="TeamMenu" && UI<ComboBox>("SwitchTeam").IsDropDownOpen)return false;
        if(menu.Name=="ResultMenu" && resultFilters.Any(key=>UI<ComboBox>(key).IsDropDownOpen))return false;
        var owner=menu.PlacementTarget;
        RetractMenu(menu);
        if(owner!=null)owner.Focus();
        return true;
    }
    // A header, a scroll bar or a button inside a row must not activate the last selection.
    internal static bool HitSelectedItem(Selector list,DependencyObject source,MouseButton button){
        if(button!=MouseButton.Left || list.SelectedItem==null || source==null)return false;
        var row=ItemsControl.ContainerFromElement(list,source);
        if(row==null || !Object.Equals(list.ItemContainerGenerator.ItemFromContainer(row),list.SelectedItem))return false;
        for(var node=source;node!=null && node!=row;){
            if(node is ButtonBase || node is TextBoxBase || node is ScrollBar || node is ComboBox)return false;
            node=node is Visual?VisualTreeHelper.GetParent(node):LogicalTreeHelper.GetParent(node);
        }
        return true;
    }
    static void OnItemDoubleClick(Selector list,Action action){
        list.MouseDoubleClick+=delegate(object sender,MouseButtonEventArgs e){
            if(!e.Handled && HitSelectedItem(list,e.OriginalSource as DependencyObject,e.ChangedButton))action();
        };
    }
    void ToggleMenu(string name){
        var pop=UI<Popup>(name);
        if(pop.IsOpen)RetractMenu(pop);else pop.IsOpen=true;
    }
    void CloseMenus(){foreach(var name in flyouts)UI<Popup>(name).IsOpen=false;}
    void Zoom(){
        var width=win.ActualWidth;var height=win.ActualHeight;
        if(width<1 || height<1)return;
        double auto=width>=2250 && height>=1230?1.25:width>=1750 && height>=930?1.15:1;
        double wanted=new[]{auto,1,1.15,1.25,1.4}[UI<ComboBox>("AppScale").SelectedIndex];
        double size=Math.Min(wanted,Math.Min((width-16)/980,(height-39)/595));
        screenScale.ScaleX=screenScale.ScaleY=Math.Min(wanted,Math.Max(.6,size));
    }
    void ArrangeShell(double width){
        StopRail();
        narrow=width<1330;
        if(!narrow)overlay=false;
        bool full=narrow?overlay:!db.CompactNav;
        double pane=full?202:71;
        double pad=width<1150?16:width>=1670?33:24;
        double start=(narrow?71:pane)+pad;
        var styles=win.Resources;
        lastPane=pane;
        FitDiscovery(UI<DockPanel>("Shell").ActualHeight-pad-36);
        double gap=width<1000?3:width<1060?4:10;
        styles["PickSpacing"]=new Thickness(gap,7,gap,2);
        styles["NavWidth"]=pane;
        styles["RailTips"]=!full;
        styles["NavLabels"]=full?Visibility.Visible:Visibility.Collapsed;
        styles["BodyPad"]=new Thickness(start,pad,pad,36);
        styles["DialogInset"]=new Thickness((narrow?71:pane)+21,24,21,24);
        styles["StatusPad"]=new Thickness(start+3,0,pad,10);
        Btn("TogglePane").ToolTip=full?"折叠侧栏   Ctrl+B":"展开侧栏   Ctrl+B";
    }
}
