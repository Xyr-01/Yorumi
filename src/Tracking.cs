using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using Forms=System.Windows.Forms;

partial class App {
    DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromHours(3)};
    Forms.NotifyIcon tray;
    bool closing;
    partial void InspectSetup();
    partial void MoreFeatures(){
        Click("Bili",()=>Open("https://www.linovelib.com/"));
        Click("Update",()=>CheckAll(false));
        Click("CheckWatch",()=>CheckAll(false));
        Click("WatchAnime",()=>Btn("AddWatch").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
        Click("WatchNovel",()=>{Tab=ShelfPage;FocusShelfSearch();});
        Grid("List").PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
            if(e.Key!=Key.Enter || Keyboard.Modifiers!=ModifierKeys.None || Grid("List").SelectedItem==null || !Btn("Find").IsEnabled ||
                !(ItemsControl.ContainerFromElement(Grid("List"),e.OriginalSource as DependencyObject) is DataGridRow))return;
            e.Handled=true;
            if(!e.IsRepeat)Btn("Find").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        var opts=UI<StackPanel>("Options");
        var auto=autoOption=new CheckBox{IsChecked=db.Auto,Content="后台追更",Style=(Style)win.FindResource("SettingSwitch")};
        opts.Children.Add(auto);
        opts.Children.Add(new TextBlock{Text="程序运行时每 3 小时检查一次，发现记录可在追更清单查看。",Style=(Style)win.FindResource("SettingNote")});
        auto.Click+=delegate{
            db.Auto=auto.IsChecked==true;
            try{Save();timer.IsEnabled=db.Auto;Status(db.Auto?"已开启，每 3 小时检查。":"已关闭自动检查。");}
            catch(Exception ex){auto.IsChecked=timer.IsEnabled=db.Auto;Status(ex.Message);}
        };
        timer.Tick+=delegate{if(!busy && db.Auto && db.Items.Count>0)CheckAll(true);};timer.IsEnabled=db.Auto;
        win.Loaded+=async delegate{
            if(!db.Auto || db.Items.Count==0 || DateTime.UtcNow.Ticks-db.LastCheck<TimeSpan.FromHours(3).Ticks)return;
            await Task.Delay(5000);
            if(!closing && db.Auto && db.Items.Count>0 && !busy)CheckAll(true);
        };
        win.Closed+=delegate{closing=true;timer.Stop();if(tray!=null){var icon=tray.Icon;tray.Dispose();if(icon!=null)icon.Dispose();}};
        Grid("List").SelectionChanged+=delegate{
            var item=Grid("List").SelectedItem as Entry;
            if(item!=null)Status(item.Title+"　"+item.Label+"　"+item.Owned+"　"+item.News+(item.Told?"　已提醒，点「上次发现」查看原页。":""));
        };
        SetupWeekly();InspectSetup();
    }
    internal static bool Record(Entry item,Batch batch){
        if(item.Novel && String.IsNullOrEmpty(item.Catalog)){
            var directory=batch.Hits.FirstOrDefault(x=>x.Source=="哔哩轻小说");
            if(directory!=null)item.Catalog=Bili.Clean(directory.Url.Substring(0,directory.Url.LastIndexOf('/'))+"/catalog");
        }
        var h=batch.Hits.FirstOrDefault(x=>x.Eligible && x.Passed);
        // Old catalogs counted labels instead of distinct chapter pages.
        int evidence=item.Novel && h!=null && h.Source=="哔哩轻小说"?1:0;
        bool fresh=h!=null && (!item.Told || evidence>item.CatalogEvidence);
        if(fresh){item.Told=true;item.Notice=h.Url;item.CatalogEvidence=evidence;}
        item.News=DateTime.Now.ToString("MM-dd HH:mm")+"  "+(item.Told?"★ 已发现 · ":"")+
            (h==null?batch.Report(item)+(item.Novel && batch.Hits.Count>0?" · 整卷未确认":""):h.Source+" · "+h.Spec)+"  "+String.Join("  ",batch.Notes);
        return fresh;
    }
    internal static void CheckReminderFiles(Entry entry,Batch batch,Func<Hit,Torrent> fetch){
        if(entry.Novel)return;
        var groups=batch.Hits.Where(h=>h.Passed && h.Eligible && h.Torrent!=null)
            .OrderByDescending(h=>h.Rank).GroupBy(h=>h.HashKey).Take(3).ToList();
        foreach(var group in groups){
            var h=group.First();
            try{
                var meta=Torrent.Matching(h,fetch(h));
                foreach(var row in batch.Hits.Where(x=>x.HashKey==group.Key || Hit.Link(x.Magnet)==meta.Magnet).ToArray()){
                    row.Magnet=meta.Magnet;row.ApplyFiles(entry,meta);
                }
                if(h.Passed && h.Eligible)break;
            }catch(Exception){
                if(h.Inconsistent){h.Passed=h.Eligible=false;}
                batch.Notes.Add(h.Source+(h.Inconsistent?" 标识不符，已排除":" 未读取到文件清单"));
            }
        }
    }
    async void CheckAll(bool background){
        if(busy)return;
        if(db.Items.Count==0){Status("请先加入等 BD 或订阅轻小说卷。");return;}
        var tabs=UI<TabControl>("Tabs");int origin=tabs.SelectedIndex;
        SetBusy(true);Btn("Stop").Visibility=Visibility.Collapsed;
        var fresh=new List<string>();
        try{
            var items=db.Items.ToArray();int i=0,weekly=0;
            var cache=new Dictionary<string,string>();
            foreach(var item in items){
                if(closing || (background && !db.Auto))break;
                Btn("CheckWatch").Content=(++i)+" / "+items.Length;
                if(tabs.SelectedIndex==WatchPage || !background && tabs.SelectedIndex==origin)
                    Status("检查 "+i+" / "+items.Length+"　"+item.Title+" "+item.Label);
                var enabled=Enabled();
                bool inspect=!db.ManualPreview && !item.Novel && !item.Told;
                bool offline=db.OfflineHints;
                var batch=await Task.Run(()=>{
                    Func<string,string> read=url=>{
                    if(!cache.ContainsKey(url))cache[url]=Source.Get(url);
                    return cache[url];
                    };
                    var local=enabled.Where(x=>x.Name!=EpubIndex.Site && (!x.Japanese || offline)).ToList();
                    var found=Source.Run(item,local,read);
                    if(item.Novel && !offline && enabled.Any(x=>x.Japanese)){
                        var jp=Source.Run(Subject.ForJapaneseBooks(item),enabled.Where(x=>x.Japanese),read);
                        if(!local.Any(x=>x.Novel))found.Notes.Clear();
                        found.Hits.AddRange(jp.Hits);found.Notes.AddRange(jp.Notes);found.Successful+=jp.Successful;
                    }
                    Hit.CheckPages(item,found,read);
                    if(inspect)CheckReminderFiles(item,found,Torrent.Fetch);
                    return found;
                });
                if(closing)return;
                if(db.Items.Contains(item)){
                    weekly+=await RunWeekly(item,batch,background);
                    if(closing)return;
                    if(!db.Items.Contains(item))continue;
                    if(Record(item,batch))fresh.Add(item.Names.First()+" "+item.Label);
                    Save();
                }
                if(i<items.Length)await Task.Delay(800);
            }
            if(closing)return;
            string message="已检查 "+i+" 项，WEB 提交 "+weekly+" 集，新提醒 "+fresh.Count+" 项。";
            if(fresh.Count>0){
                message="新发现 "+fresh.Count+" 项，详情见追更清单　"+String.Join("、",fresh.Take(4));
                if(tray==null){
                    tray=new Forms.NotifyIcon{Icon=NotificationIcon(),Text="Yorumi · 点击查看清单",Visible=true};
                    tray.Click+=delegate{win.WindowState=WindowState.Normal;win.Activate();Tab=WatchPage;};
                }
                tray.ShowBalloonTip(8000,"Yorumi",message,Forms.ToolTipIcon.Info);
            }
            if(i==items.Length){db.LastCheck=DateTime.UtcNow.Ticks;Save();}
            if(!background && tabs.SelectedIndex==origin)Tab=WatchPage;
            if(tabs.SelectedIndex==WatchPage)Status(message);
        }catch(Exception ex){Status("检查中断："+ex.Message);}
        finally{Btn("CheckWatch").Content="检查全部";SetBusy(false);}
    }
}
