using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

partial class App {
    // Reuse the calendar cache. Opening search or changing the row never requests a new cover.
    const int PickCount=5;
    bool samplesChanged=true;
    Task sampleTask;
    int sampleYear,sampleQuarter,lastPickId;
    DateTime sampleDate;
    ItemsControl Picks { get{return UI<ItemsControl>("SearchPicks");} }

    double discoveryLimit=1160,discoveryHeight;
    void FitDiscovery(double height){
        discoveryHeight=height;
        // Wide windows can have less vertical room than a small laptop. Keep two lines and the date.
        double pressure=height>0?Math.Min(1,Math.Max(0,(650-height)/62)):0;
        win.Resources["WelcomeInset"]=new Thickness(0,0,0,Math.Round(36*(1-pressure)));
        Text("SearchGreeting").Margin=new Thickness(18,0,0,Math.Round(26-9*pressure));
        var discovery=UI<StackPanel>("SearchDiscovery");
        discovery.Margin=new Thickness(0,Math.Round((Picks.HasItems?42:22)*(1-.55*pressure)),0,0);
        discoveryLimit=height<=0?1160:Math.Max(855,Math.Floor(1160-Math.Max(0,584-height)*3.65));
        FitPicks();
    }
    void FitPicks(){
        int count=Picks.Items.Count;
        Picks.MaxWidth=count==1?232:Double.PositiveInfinity;
        UI<StackPanel>("SearchDiscovery").MaxWidth=Math.Min(discoveryLimit,count==0?1160:Math.Max(420,count*232));
    }
    bool explicitVolume;
    void FindNovelFromSearch(){
        CloseMenus();CloseHints();
        var text=Box("TitleBox").Text.Trim();
        if(text==""){Tab=ShelfPage;FocusShelfSearch();return;}
        // Parse before navigating. Never use a TV season as a novel's volume.
        var entry=BookInput(text,"1","");
        if(bookBusy && requestedBook!=null && requestedBook.Title==entry.Title && requestedBook.Number==entry.Number){
            Tab=ShelfPage;return;
        }
        OpenShelfSearch(entry,true);
    }
    void SetupDiscovery(){
        SetupQueryActions();
        Click("FromNovels",FindNovelFromSearch);
        Click("FromCalendar",()=>{
            if(sampleYear!=0 && (sampleYear!=seasonYear || sampleQuarter!=quarter))
                SelectQuarter(sampleYear,sampleQuarter);
            Tab=CalendarPage;
        });
        Click("RefreshPicks",async ()=>{await LoadSeasonSamples(true);});
        Picks.AddHandler(Button.ClickEvent,new RoutedEventHandler((o,e)=>{
            var button=e.OriginalSource as Button;
            var show=button==null?null:button.DataContext as Airing;
            if(show==null)return;
            // One click has the same effect as selecting a show in the calendar.
            var item=show.ToEntry();
            item.Soft=UI<CheckBox>("Soft").IsChecked==true;
            FromPoster(SearchPage,show,delegate{Fill(item);Search(item);});
        }));
        win.Loaded+=delegate{ShowSeasonSamples();};
    }
    void SetupQueryActions(){
        var title=Box("TitleBox");
        win.PreviewKeyDown+=delegate(object sender,KeyEventArgs args){
            if(title.IsKeyboardFocused && args.Key==Key.Enter && Keyboard.Modifiers==ModifierKeys.Control &&
                !choosingSubject && recordAction==null && airDetail==null){
                args.Handled=true;
                Btn("FromNovels").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
        };
        HintPanel.Opened+=delegate{if(explicitVolume)CloseHints();};
        UI<Popup>("ResultMenu").Opened+=delegate{if(win.IsActive)UI<ComboBox>("TeamFilter").Focus();};
        Action refresh=()=>{
            bool ready=!String.IsNullOrWhiteSpace(title.Text);
            string unused;
            // A volume suffix already determines the destination. Keep the original
            // title intact on return and don't offer a conflicting TV season picker.
            bool volume=false;
            if(ready && !Book)try{volume=BookNumber.Split(title.Text,false,out unused)!=null;}
                catch(Exception){/* Input validates incomplete or invalid volume numbers on submit. */}
            if(volume)CloseHints();
            if(volume!=explicitVolume){
                explicitVolume=volume;
                Btn("Search").Visibility=Btn("MoreSearch").Visibility=volume?Visibility.Collapsed:Visibility.Visible;
                var season=UI<Border>("QuerySeason");
                if(volume)season.Visibility=Visibility.Collapsed;else season.ClearValue(UIElement.VisibilityProperty);
            }
            Btn("Add").IsEnabled=Btn("FilterApply").IsEnabled=ready;
            Text("SearchTip").Text=ready?"多个别名用 | 分隔":"输入片名后可搜索或加入等 BD";
        };
        title.TextChanged+=delegate{refresh();};
        // An open native popup needs a stable placement target.
        title.PreviewKeyDown+=delegate{StopSearchMotion();};
        Btn("MoreSearch").PreviewMouseDown+=delegate{StopSearchMotion();};
        refresh();
        UI<Popup>("SearchMenu").Opened+=delegate{
            // Opening options and pressing Enter must never subscribe accidentally.
            if(!win.IsActive)return;
            var soft=UI<CheckBox>("Soft");
            if(soft.IsVisible)soft.Focus();else Btn("FilterApply").Focus();
        };
    }

    // The same input survives both layouts, preserving focus, IME state and keyboard shortcuts.
    void SetSearchPage(bool resultsVisible){
        var resultsPanel=UI<Border>("ResultPanel");
        var next=resultsVisible?Visibility.Visible:Visibility.Collapsed;
        if(resultsPanel.Visibility==next)return;
        var bar=UI<Border>("QueryBar");
        var root=UI<DockPanel>("Shell");
        bool move=MotionAllowed && bar.IsVisible && bar.ActualHeight>0;
        double previous=move?bar.TranslatePoint(new Point(),root).Y:0;
        StopSearchMotion();
        if(resultsVisible && !connectedNavigation)CancelExpansion();
        if(!resultsVisible && posterLink!=null){
            Rect from=launchShape!=null?launchShape.Rect:move?BoundsIn(resultsPanel,viewport):Rect.Empty;
            CancelExpansion();
            if(move)ReturnToPoster(SearchPage,from);
            posterLink=null;
        }
        UI<Popup>("ResultMenu").IsOpen=false;
        resultsPanel.Visibility=next; // The input stays in the visual tree in both states.
        if(!move)return;
        // Capture the old visual position, then offset the final layout before its first paint.
        // Only the transform changes while the table fills; subsequent results leave it alone.
        bar.LayoutUpdated+=alignQuery=delegate{
            bar.LayoutUpdated-=alignQuery;alignQuery=null;
            if(!MotionAllowed || !bar.IsVisible || !bar.IsArrangeValid)return;
            double dy=previous-bar.TranslatePoint(new Point(),root).Y;
            if(Math.Abs(dy)<=1)return;
            int duration=(int)Math.Min(265,175+Math.Abs(dy)*.32);
            Tween(MotionOffset(bar),TranslateTransform.YProperty,dy,0,duration);
            if(resultsVisible && previousGreeting!=null && previousGreeting.Fill!=null)
                Tween(MotionOffset(previousGreeting),TranslateTransform.YProperty,0,-dy,duration);
            // Keep the new content attached to the field. Bring it into focus as the field settles.
            FrameworkElement companion=resultsVisible?(FrameworkElement)resultsPanel:Text("SearchGreeting");
            EnterView(companion,dy,duration,0,true);
        };
        if(!resultsVisible)EnterView(UI<StackPanel>("SearchDiscovery"),8,195,.22);
    }
    EventHandler alignQuery;
    void StopSearchMotion(){
        var bar=UI<Border>("QueryBar");
        if(alignQuery!=null){bar.LayoutUpdated-=alignQuery;alignQuery=null;}
        ResetView(bar);
        ResetView(Text("SearchGreeting"));
        ResetView(UI<Border>("ResultPanel"));
        ResetView(UI<StackPanel>("SearchDiscovery"));
    }
    async void ShowSeasonSamples(){if(win.IsLoaded)await LoadSeasonSamples();}
    internal Task LoadSeasonSamples(bool next=false){
        if(sampleTask!=null && !sampleTask.IsCompleted)return sampleTask;
        var now=DateTime.Today;
        int hour=DateTime.Now.Hour;
        Text("SearchGreeting").Text=hour>=18 || hour<5?"今晚想看什么？":"今天想看什么？";
        if(!next && !samplesChanged && sampleDate==now)return Task.FromResult(0);
        sampleDate=now;samplesChanged=false;
        return sampleTask=ReadSamples(now,next);
    }
    async Task ReadSamples(DateTime now,bool next){
        var dir=SeasonDir;
        int after=next?lastPickId:0;
        Btn("RefreshPicks").IsEnabled=false;
        try{
            AirQuarter prepared=null;
            DateTime stamp=DateTime.MinValue;
            var page=await Task.Run(()=>CachedShows(dir,now,after,(value,time)=>{
                if(prepared==null){prepared=value;stamp=time;}
            }));
            if(closing)return;
            PrepareCalendar(prepared,stamp);
            sampleYear=page.Year;sampleQuarter=page.Quarter;
            var cards=page.Shows.Take(PickCount).ToArray();
            Picks.ItemsSource=cards;
            if(cards.Length>0)lastPickId=cards.Last().Id;
            Text("DiscoveryLabel").Text=cards.Length==0?"季度番表":
                sampleYear==now.Year && sampleQuarter==(now.Month-1)/3+1?"本季新番":
                sampleYear+" 年"+"冬春夏秋"[sampleQuarter-1]+"季番剧";
            Btn("RefreshPicks").Visibility=page.Shows.Count>PickCount?Visibility.Visible:Visibility.Collapsed;
            FitDiscovery(discoveryHeight);
            if(next && Picks.IsVisible)EnterView(Picks,6,175,.28);
            if(!works.Any(x=>!x.Novel) && db.Marks.Count==0 && cards.Length==PickCount && (!next || UI<ItemsControl>("SeasonSamples").Items.Count==0)){
                UI<ItemsControl>("SeasonSamples").ItemsSource=new[]{-2,2,-1,1,0}.Select(i=>new{
                    Left=196.0+80*i,Top=9.0+13*Math.Abs(i),Angle=7.0*i,Show=cards[i+2]
                }).ToArray();
                UI<Viewbox>("SeasonStrip").Visibility=Visibility.Visible;
            }
        }catch(IOException){samplesChanged=true;if(next)Status("无法读取本季封面，已保留原有列表。");}
        catch(UnauthorizedAccessException){samplesChanged=true;if(next)Status("无法访问本季封面，已保留原有列表。");}
        finally{Btn("RefreshPicks").IsEnabled=true;}
    }
    internal static AirQuarter CachedShows(string dir,DateTime today,int after,Action<AirQuarter,DateTime> prepare=null){
        if(!Directory.Exists(dir))return new AirQuarter();
        // A quarter can change while offline. Label a recent cached season with its real date.
        for(int ago=0;ago<4;ago++){
            var day=today.AddMonths(-3*ago);
            int q=(day.Month-1)/3+1;
            var stamp=prepare==null?DateTime.MinValue:File.GetLastWriteTimeUtc(AirQuarter.FileFor(dir,day.Year,q));
            var page=AirQuarter.Load(dir,day.Year,q);
            if(page==null)continue;
            if(prepare!=null)prepare(page,stamp);
            var pool=page.Shows.Where(x=>x.Platform=="TV" || x.Platform=="WEB")
                .GroupBy(x=>x.Id).Select(g=>g.First()).ToList();
            var samples=new AirQuarter{Year=page.Year,Quarter=page.Quarter};
            int start=pool.FindIndex(x=>x.Id==after)+1;
            for(int i=0;i<pool.Count && samples.Shows.Count<=PickCount;i++){
                var show=pool[(start+i)%pool.Count];
                show.Cover=show.LoadArt(dir,false);
                show.CacheChecked=true;
                if(show.Cover!=null)samples.Shows.Add(show);
            }
            if(samples.Shows.Count>=3)return samples;
        }
        return new AirQuarter();
    }
}
