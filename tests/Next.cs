using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

partial class Tests {
    static void NextTests(){
        PosterPathTests();
        CatalogRegression();
        FilmHeaderTests();
        SoundRegression();
        FacetRegression();
        TagCacheRegression();
        SeriesShelfRegression();
        BookRequestTests();
        PreferenceRegression();
        TransferViewTests();
        PreferredDiscTests();
        string original;
        const string summary="在新的学期相遇。\n一起前往全国大赛。",jp="新しい季節が始まります。\nみんなで全国大会を目指す。";
        Assert(Airing.MainStory(summary+"\n\n"+jp,out original)==summary && original==jp,"bilingual synopsis separates Japanese paragraphs");
        const string shortLines="序章\n「はい」\n第一話\n\nつづく。";
        foreach(var heading in new[]{"[简介原文]","【簡介原文】","　［日文原文］　","原文：","あらすじ"}){
            var raw=(summary+"\n\n"+heading+"\n"+shortLines).Replace("\n","\r\n");
            Assert(Airing.MainStory(raw,out original)==summary && original==shortLines,
                "a standalone original heading folds the entire Japanese block including short lines: "+heading);
        }
        foreach(var raw in new[]{summary+"\n[简介原文]\n只有中文。",summary+"\n[简介原文]",jp+"\n原文\n"+jp,
            "这里的[简介原文]是书名的一部分。","[简介原文]\n"+jp}){
            Assert(Airing.MainStory(raw,out original)==raw && original=="","an ambiguous heading must not hide the only synopsis");
        }
        Assert(Airing.MainStory(jp,out original)==jp && original=="" &&
            Airing.MainStory("只出现一次「あい」的名字。",out original).Contains("あい") && original=="","monolingual and mixed-name descriptions stay intact");
        var a=Isolated();
        a.db.OfflineHints=a.db.OfflineCovers=true;
        var e=new Entry{Title="星河 | Star",Number="3",Total=12};
        var other=WebSample(e,"01","月光字幕组");other.Seeders=51;
        var vcb=WebSample(e,"01","星组&VCB-Studio");
        vcb.Magnet=Hit.Link(new string('b',40));vcb.Seeders=2;
        other.ReadPage=vcb.ReadPage=true;
        e.Weekly=Weekly.Create(e,other,new[]{other},DateTime.UtcNow);
        a.db.Items.Add(e);
        a.ShowReleases(e,new List<Hit>{other,vcb});
        var grid=a.UI<DataGrid>("Results");
        Assert(a.db.TeamKey=="vcbstudio" && grid.Items.Count==1 && grid.Items[0]==vcb && vcb.PreferredRelease,
            "new and upgraded profiles prefer a VCB-Studio collaboration within an episode");
        a.UI<ComboBox>("Order").SelectedIndex=4;
        Assert(grid.Items.Count==2 && grid.Items[0]==other,"explicit seeder order remains authoritative");
        a.UI<ComboBox>("Order").SelectedIndex=0;
        Assert(grid.Items[0]==vcb && grid.Items.Contains(other),"release preference never removes other groups");
        var team=a.UI<ComboBox>("TeamFilter");
        team.SelectedIndex=1;
        Assert(team.SelectedItem.ToString().Contains("含联名") && grid.Items.Count==1 && grid.Items[0]==vcb,
            "one team filter includes any collaboration credited to the preferred group");
        team.SelectedIndex=0;
        var pack=new Hit{Episode="S3 · 01–12",Title="[星组][VCB-Studio] 星河",Group="星组",Medium="BDRip",Magnet=Hit.Link(new string('c',40))};
        pack.SetPreference(a.db.TeamKey);
        var packs=Hit.ByEpisode(new List<Hit>{other,pack},null);
        Assert(pack.CreditedTeam=="星组 × VCB-Studio" && packs[0]==pack && !pack.Passed && !pack.Eligible && packs.Contains(other),
            "preferred BD pack is easy to find, retains separate credits, never bypasses verification");
        var enabled=a.UI<CheckBox>("UseTeamPriority");
        enabled.IsChecked=false;enabled.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert(!vcb.PreferredRelease && a.ReopenSample().db.DisableTeamPriority && e.Weekly.Group=="月光字幕组","turning off priority persists without changing weekly group");
        Press(a,"TeamDefault");
        Assert(vcb.PreferredRelease && a.ReopenSample().db.TeamKey=="vcbstudio","restore team priority");
        foreach(var s in new[]{"[VCB Studio] 星际","[Rev][VCB-Studio] 星河","【星组】【VCB-S】 星河","[澄空学园×VCB-Studio] 星河"}){
            var h=new Hit{Title=s,Group=Video.Team(s),Magnet=vcb.Magnet};h.SetPreference(a.db.TeamKey);
            Assert(h.PreferredRelease,"joint or alternate group "+s);
        }
        var unrelated=new Hit{Title="[FakeVCB-Studio] 星河 VCB-Studio",Group="FakeVCB-Studio",Magnet=vcb.Magnet};
        unrelated.SetPreference(a.db.TeamKey);
        Assert(!unrelated.PreferredRelease,"group preference ignores substring and prose");
        a.db.RemovedWorks.Add(new RemovedWork{Title="被移除的作品"});
        a.db.Save(System.IO.Path.Combine(a.db.DownloadPath,"isolated.xml"));
        var restored=new App(System.IO.Path.Combine(a.db.DownloadPath,"isolated.xml"));
        restored.UI<TabControl>("Tabs").SelectedIndex=App.SettingsPage;
        var root=(FrameworkElement)restored.win.Content;
        root.Measure(new Size(1370,870));root.Arrange(new Rect(0,0,1370,870));root.UpdateLayout();
        var list=restored.UI<ComboBox>("RemovedWorks");
        Assert(Descendants<TextBlock>(list).Any(t=>t.Text=="被移除的作品") && !Descendants<TextBlock>(list).Any(t=>t.Text=="RemovedWork"),
            "closed combo renders removed title, not the CLR type");
    }
    static void PreferenceRegression(){
        var app=Isolated();
        string dir=System.IO.Directory.CreateDirectory(app.db.DownloadPath).FullName,group="星空字幕组";
        string path=System.IO.Path.Combine(dir,"appearance.xml");
        var original=new Library{Theme=2,Density=2,Scale=2,Murasame=true,OfflineHints=true,OfflineCovers=true,MpvOriginal=true,
            PreferredTeam=group,Auto=true,ManualRoute=4,QB="private-qb.exe",PlayerPath="private-player.exe",DownloadPath="private-folder"};
        original.Items.Add(new Entry{Title="仅原电脑拥有的作品",Number="9"});
        original.History.Add(new Transfer{Title="private-history"});
        original.Disabled.Add(Source.All.First().Name);original.Disabled.Add("unknown-private-field");
        PreferenceFile.Capture(original).Export(path);
        string xml=System.IO.File.ReadAllText(path);
        Assert(!xml.Contains("private") && !xml.Contains("仅原电脑") && !xml.Contains("<Auto>") && !xml.Contains("ManualRoute") &&
            !xml.Contains("Password") && xml.Contains(group),"preference export excludes media, history, unknown sources, paths, automation and credentials");
        bool exists=false;
        try{PreferenceFile.Capture(app.db).Export(path);}catch(System.IO.IOException){exists=true;}
        Assert(exists && xml==System.IO.File.ReadAllText(path),"preference export cannot replace existing data");
        app.db.Items.Add(new Entry{Title="保留此项",Number="1",Weekly=new Weekly{Group="已锁定的组"}});
        app.db.PlayerPath="local-player";app.db.ManualRoute=2;app.db.ConfirmDownload=true;
        app.ApplyProfile(PreferenceFile.Read(path));
        var reopened=app.ReopenSample();
        Assert(reopened.db.Items.Single().Weekly.Group=="已锁定的组" && reopened.db.PlayerPath=="local-player" &&
            reopened.db.DownloadPath==dir && reopened.db.ConfirmDownload && reopened.db.ManualRoute==2 && !reopened.db.Auto,
            "import retains machine-specific paths, existing weekly lock, activity and download policies");
        Assert(reopened.db.Scale==2 && app.UI<ComboBox>("ThemeMode").SelectedIndex==2 && app.UI<CheckBox>("OnlineHints").IsChecked==false &&
            reopened.db.MpvOriginal && reopened.db.Disabled.Single()==Source.All.First().Name && reopened.db.PreferredTeam==group &&
            app.UI<TextBox>("PreferredTeam").Text==group && app.UI<TextBlock>("TeamSummary").Text=="优先 "+group,
            "portable profile updates the live interface and persists its approved fields");
        string invalid=System.IO.Path.Combine(dir,"invalid.xml");
        foreach(string value in new[]{xml.Replace("<Scale>2","<Scale>42"),xml.Replace("<Version>1","<Version>100"),
            xml.Replace("<Theme>2</Theme>",""),"<Library/>","<!DOCTYPE x [<!ENTITY y 'x'>]><MediaTrackerPreferences>&y;</MediaTrackerPreferences>"}){
            System.IO.File.WriteAllText(invalid,value);bool rejected=false;
            try{PreferenceFile.Read(invalid);}catch(Exception){rejected=true;}
            Assert(rejected && app.db.Scale==2 && app.db.Items.Count==1,"invalid preference file rejected before import");
        }
        var empty=System.IO.Path.Combine(dir,"defaults.xml");
        PreferenceFile.Capture(new Library()).Export(empty);
        Assert(PreferenceFile.Read(empty).PreferredTeam=="VCB-Studio","default preferences round trip without disabled sources");
        var legacy=System.IO.File.ReadAllText(empty).Replace("YorumiPreferences","MediaTrackerPreferences")
            .Replace("<UseMoonIcon>false</UseMoonIcon>","");
        System.IO.File.WriteAllText(invalid,legacy);
        Assert(!PreferenceFile.Read(invalid).UseMoonIcon,"older preferences keep the local icon");
        if(Environment.GetCommandLineArgs().Contains("--render")){
            Press(app,"TeamDefault");
            app.UI<TabControl>("Tabs").SelectedIndex=App.SettingsPage;
            var root=(FrameworkElement)app.win.Content;
            Draw(root,1110,740,"settings-default");
            for(int i=1;i<4;i++){
                app.UI<RadioButton>("SettingsTab"+i).IsChecked=true;
                Draw(root,1040,740,"settings-tab"+i);
            }
            app.UI<TextBox>("SettingQuery").Text="VCB";
            Draw(root,1000,620,"settings-team");
            Assert(app.UI<Border>("SearchOptions").Visibility==Visibility.Visible && app.UI<Border>("FrequentSettings").Visibility==Visibility.Collapsed,
                "search for the priority option hides unrelated quick appearance controls");
        }
    }
    static void SeriesShelfRegression(){
        var unnamed=new BookVolume{Id=812,Title="星河!"};
        var numbered=new BookVolume{Id=901,Title="星河！ (2)",Number="2"};
        var catalogue=new BookCatalog{Id=520,Native="星河！",Volumes={numbered,unnamed}};
        var series=new Work{Title="星河！",Novel=true,Rows=new List<Video>()};
        var first=BookSlot.Build(series,catalogue).First();
        Assert(first.Chip=="首卷待核" && first.Tip.Contains("没有标注卷号") && first.Remote==unnamed &&
            first.Files.Count==0 && !first.Following && !first.Gap && unnamed.Number==null &&
            catalogue.FindVolume(new Entry{Number="1",Novel=true})==null,"an unnumbered lead is visible only on the shelf, never treated as an exact file or catalogue match");
        var duplicate=new BookVolume{Title=unnamed.Title,Id=888};
        catalogue.Volumes.Add(duplicate);
        Assert(catalogue.PossibleFirst()==null,"two unnumbered matches are ambiguous");
        duplicate.Number="1";
        Assert(catalogue.PossibleFirst()==null && BookSlot.Build(series,catalogue).First().Remote==duplicate,"explicit volume one always wins");
        catalogue.Volumes.Remove(duplicate);numbered.Number="3";
        Assert(catalogue.PossibleFirst()==null,"an unnumbered name without the second volume stays unknown");
        numbered.Number="2";unnamed.Title+=" 外传";
        Assert(catalogue.PossibleFirst()==null,"an unnumbered spin-off never fills the first slot");
        var app=Isolated();app.db.OfflineHints=app.db.OfflineCovers=true;
        var root=FixturePath("轻小说");
        var rows=new[]{@"雨天\01.epub",@"雨天\03.epub",@"雨天\07.5.epub",@"晴天\01.txt"}.Select(n=>
            Video.Parse(System.IO.Path.Combine(root,n))).ToList();
        app.db.Items.Add(new Entry{Title="烟花 | Fireworks",Number="7.5",Novel=true});
        app.Import(root,rows,0);
        var tabs=app.UI<TabControl>("Tabs");tabs.SelectedIndex=App.ShelfPage;
        var shelf=app.UI<ListBox>("Shelf");var slots=app.UI<ListBox>("Volumes");
        Assert(shelf.Items.Count==3 && app.files.Count==4 && app.works.Count==2,"subscribed titles without files appear only on the bookshelf");
        Action<string,string> toggle=(panel,label)=>{
            var chip=app.UI<WrapPanel>(panel).Children.OfType<ToggleButton>().Single(b=>b.Content.ToString()==label);
            chip.IsChecked=chip.IsChecked!=true;chip.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        };
        toggle("BookStatusFilters","有缺卷");
        var parts=slots.Items.Cast<BookSlot>().ToArray();
        Assert(shelf.Items.Count==1 && parts.Count(p=>p.Gap)==1 && parts.Single(p=>p.Gap).Chip=="第 2 卷" &&
            parts.Any(p=>p.Chip=="第 7.5 卷"),"integer gaps on a shelf stay distinct from decimal volumes");
        toggle("BookTypeFilters","TXT");
        Assert(shelf.Items.Count==0 && app.UI<Button>("ResetShelfFilters").Visibility==Visibility.Visible,"format and subscription filters combine");
        Press(app,"ResetShelfFilters");
        toggle("BookStatusFilters","已订阅");
        var current=(BookSlot)slots.SelectedItem;
        Assert(shelf.Items.Count==1 && current.Chip=="第 7.5 卷" && current.Following && current.Files.Count==0 &&
            app.UI<Button>("OpenBook").Visibility==Visibility.Collapsed,"subscription is usable without pretending to own the file");
        Press(app,"TrackBook");
        Assert(tabs.SelectedIndex==App.WatchPage && app.db.Items.Count==1 && app.UI<DataGrid>("List").SelectedItem==app.db.Items[0],
            "already subscribed volume opens the original subscription without duplication");
        var hits=new List<Hit>{new Hit{Source="书目",BookFile=new EpubFile()},new Hit{Source="哔哩轻小说"}};
        app.ShowAvailability(hits,"7.5",0);
        Assert(app.UI<TextBlock>("BookAvailability").Text.Contains("中文目录，未找到单卷 EPUB") &&
            app.UI<CheckBox>("BookBundles").Visibility==Visibility.Visible && !app.UI<Expander>("BookOptions").IsExpanded,
            "collection can be revealed from the results without claiming an exact volume");
        hits.Add(new Hit{Source="书目",BookFile=new EpubFile{Volume="7.5"}});
        app.ShowAvailability(hits,"7.5",0);
        Assert(app.UI<TextBlock>("BookAvailability").Text.Contains("可下载单卷 EPUB"),"an exact volume is identified separately from bundles and catalogues");
        app.ShowAvailability(new List<Hit>(),"7.5",0,"单卷链接未通过检查，请重试");
        Assert(app.UI<DockPanel>("BookAccess").Visibility==Visibility.Visible && app.UI<TextBlock>("BookAvailability").Text.Contains("请重试"),
            "an unavailable index or failed signature check is not presented as a missing volume");
    }
    static void FacetRegression(){
        var subject=new Subject{id=47,type=2,name_cn="晴空",name="青空",date="2023-07-01",platform="TV",
            meta_tags=new[]{"日本","漫画改","校园"},tags=new[]{new Subject.Tag{name="音乐"},new Subject.Tag{name="轻改"},new Subject.Tag{name="2023"}}};
        var first=Airing.From(subject).ToEntry();
        var future=Airing.From(new Subject{id=54,name_cn="晴空 第二季",platform="WEB",date="2098-01-01",meta_tags=new[]{"原创","科幻"}}).ToEntry();
        var unknown=new Entry{Title="晴空",Number="1",SubjectId=888};
        Assert(first.Labels.Format=="TV" && first.Labels.Origin=="漫画改" && first.Labels.Themes=="校园|音乐" &&
            ShowLabels.From(new Subject{meta_tags=new[]{"原创","漫改"}}).Origin==null,
            "prefer explicit metadata to popular tags and never guess conflicting origins");
        var set=new FacetSelection();var index=new FacetIndex(set,new[]{first,future});
        set.Choose("年份","往年",true);set.Choose("分类","TV",true);
        Assert(index.Matches(first) && !index.Matches(future) && !index.Matches(unknown),"prior-year filtering respects trusted subject IDs");
        set.Choose("年份","未来",true);set.Choose("分类","WEB",true);set.Choose("题材","科幻",true);set.Choose("题材","音乐",true);
        Assert(index.Matches(first) && index.Matches(future) && !index.Matches(unknown),"OR within a facet, AND across independent facets");
        set.Choose("来源","原创",true);
        Assert(!index.Matches(first) && index.Matches(future),"origin and year from different seasons cannot be combined");
        set.Clear();set.Choose("年份","未标注",true);
        Assert(index.Matches(unknown) && !index.Matches(first) && !index.Matches(future),"undated catalogue entries remain accessible");
        var app=Isolated();
        app.db.Items.Add(first);app.db.Put(new Entry{Title="晴空",Number="1"});
        app.db.Save(System.IO.Path.Combine(app.db.DownloadPath,"labels.xml"));
        var copy=Library.Read(System.IO.Path.Combine(app.db.DownloadPath,"labels.xml")).Items.Single();
        Assert(copy.AirDate==first.AirDate && copy.Labels.Themes==first.Labels.Themes,"editing a subscription keeps optional offline labels across restart");
        if(Environment.GetCommandLineArgs().Contains("--render"))FacetInteraction(first,future);
    }
    static void FacetInteraction(Entry first,Entry future){
        System.IO.Directory.CreateDirectory("build/review");
        var app=Isolated();
        app.db.OfflineHints=app.db.OfflineCovers=app.db.ReduceMotion=true;
        app.db.Items.AddRange(new[]{first,future,new Entry{Title="测试轻小说",Number="7.5",Novel=true}});
        var root=FixturePath("番剧");
        app.Import(root,new[]{@"晴空\晴空 S01E01 [BDRip].mkv",@"晴空\晴空 S02E01 [WEB].mkv",@"长夜\长夜 S01E01.mkv",
            @"长夜\剧场版\剧场版 归途.mkv"}.Select(p=>Video.Parse(System.IO.Path.Combine(root,p))).ToList(),0);
        var tabs=app.UI<TabControl>("Tabs");tabs.SelectedIndex=App.LibraryPage;
        app.win.WindowState=WindowState.Normal;app.win.Opacity=0;app.win.ShowActivated=false;app.win.ShowInTaskbar=false;
        app.win.Width=1000;app.win.Height=680;
        app.win.Show();
        try{
            var popup=app.UI<Popup>("FacetMenu");
            var works=app.UI<ListBox>("Works");
            Action<string> click=label=>{
                var chip=app.UI<StackPanel>("FacetGroups").Children.OfType<WrapPanel>()
                    .SelectMany(p=>p.Children.OfType<ToggleButton>()).Single(x=>(string)x.Tag==label);
                chip.IsChecked=chip.IsChecked!=true;chip.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            };
            app.UI<ComboBox>("ThemeMode").SelectedIndex=2;
            app.win.UpdateLayout();Press(app,"LibraryFacets");
            WaitFor(()=>popup.IsOpen && popup.Child.IsVisible,3);
            click("分类/TV");click("年份/2098");
            Assert(works.Items.Count==0 && app.UI<Button>("ResetLibrary").IsVisible,"an impossible season combination has a clear escape");
            click("分类/WEB");click("题材/科幻");click("来源/原创");
            Assert(works.Items.Count==1 && app.UI<ComboBox>("SeasonList").SelectedIndex==1 &&
                app.UI<TextBlock>("FacetSelectionText").Text.Contains("2098"),"matching season opens automatically with visible choices");
            var surface=app.UI<Border>("FacetSurface");
            Draw(surface,(int)surface.Width,(int)Math.Ceiling(surface.ActualHeight),"facet-dark");
            app.UI<ComboBox>("Kinds").SelectedIndex=1;
            Assert(works.Items.Count==0,"local disc in a different season cannot satisfy a WEB release filter");
            Press(app,"FacetReset");
            Assert(works.Items.Count==2 && app.UI<ComboBox>("Kinds").SelectedIndex==0,"clear both local and metadata filters");
            click("分类/剧场版");
            Assert(works.Items.Count==1 && ((Video)app.UI<ListBox>("Files").SelectedItem).IsFilm,"film filter opens the movie section");
            Press(app,"FacetDone");tabs.SelectedIndex=App.WatchPage;app.win.UpdateLayout();
            app.UI<ComboBox>("ThemeMode").SelectedIndex=1;Press(app,"WatchFacets");
            WaitFor(()=>popup.IsOpen && popup.Child.IsVisible,3);
            var list=app.UI<DataGrid>("List");
            click("分类/轻小说");
            Assert(list.Items.Count==1 && ((Entry)list.Items[0]).Novel && app.db.Items.Count==3 &&
                app.UI<DockPanel>("FacetKindRow").Visibility==Visibility.Collapsed,"watch multi-select is a separate view and cannot edit monitoring state");
            Draw(surface,(int)surface.Width,(int)Math.Ceiling(surface.ActualHeight),"facet-light");
            click("年份/2023");
            Assert(list.Items.Count==0 && app.UI<StackPanel>("WatchNoMatches").Visibility==Visibility.Visible,"filtered-empty and no subscriptions are distinct");
            Press(app,"FacetDone");Press(app,"ClearWatchFilter");
            Assert(list.Items.Count==3 && works.Items.Count==1,"clear watch filters independently of library filters");
            tabs.SelectedIndex=App.LibraryPage;Press(app,"ResetLibrary");
            Assert(works.Items.Count==2,"reset library clears the new facets");
        }finally{app.win.Close();}
    }
    static void PreferredDiscTests(){
        var show=new Entry{Title="DARLING in the FRANXX",Number="1"};
        var title="[SweetSub&VCB-Studio] DARLING in the FRANXX / 比翼之吻 10-bit 1080p HEVC BDRip [Reseed Fin]";
        var bd=Hit.Anime(show,title,"","蜜柑计划");
        bd.Magnet=Hit.Link(new string('a',40));bd.Seeders=16;
        var single=Hit.Anime(show,"[星组] DARLING in the FRANXX [01] WEB-DL 1080p 简繁内封","","ACG.RIP");
        single.Magnet=Hit.Link(new string('c',40));single.Seeders=21;
        bd.SetPreference(Hit.TeamKey("https://vcb-s.com/"));
        var rows=new List<Hit>{single,bd};
        Assert(Hit.ByEpisode(rows,null).First()==bd && bd.EpisodeLine=="未标集数" && !bd.Passed && !bd.Eligible,
            "unnumbered collaborative BD release can surface without assuming episodes or approval");
        var spin=Hit.Anime(show,title+" 剧场版","","蜜柑计划");
        spin.Magnet=bd.Magnet;spin.SetPreference("vcbstudio");
        Assert(!spin.PriorityDisc && Hit.ByEpisode(new List<Hit>{spin,single},null).First()==single,
            "an unnumbered movie cannot displace a regular episode");
        Func<string[],Torrent> manifest=names=>{
            var t=new Torrent();
            t.Files.AddRange(names.Select(n=>new Torrent.Part{Name=n,Length=1024}));
            return t;
        };
        foreach(var files in new[]{new[]{"[01].mkv","[03].mkv"},new[]{"[01].mkv","other.mkv"},
            new[]{"S01E01.mkv","S02E02.mkv"},new[]{"[01].mkv","[01] v2.mkv"},new[]{"[01].mkv","[01.5].mkv"}})
            Assert(manifest(files).Details.EpisodeRange==null,"gaps, duplicates, unknown numbers and mixed seasons do not imply continuous coverage");
        var all=Enumerable.Range(1,24).SelectMany(x=>new[]{".mkv",".chs.ass",".cht.ass"}.Select(ext=>
            "[SweetSub&VCB-Studio] DARLING in the FRANXX ["+x.ToString("00")+"][Ma10p_1080p][x265_flac_aac]"+ext));
        var extras=Enumerable.Range(1,45).Select(x=>@"SPs\特別映像 ["+x.ToString("00")+"].mkv");
        bd.ApplyFiles(show,manifest(all.Concat(extras).Concat(new[]{"NCOP01.mkv","NCED01.mkv",@"SPs\花絮.chs.ass"}).ToArray()));
        Assert(bd.Manifest.MainCount==24 && bd.Manifest.TextCount==48 && bd.Manifest.Covered==24 && bd.Manifest.Complete &&
            new Torrent.Part{Name=@"TV + SPs\01.mkv"}.Main,"SPs directory is not a season of main episodes or subtitles, mixed folders remain eligible");
        Assert(bd.EpisodeLine=="第 1–24 集" && bd.Episode=="季未知 · 集未知" && bd.EpisodeChoice=="合集" &&
            !bd.Eligible && !bd.Passed && bd.SingleNo<0,"manifest episode range is display-only and excludes bonus files");
        if(Environment.GetCommandLineArgs().Contains("--render")){
            var app=Isolated();app.db.OfflineHints=app.db.OfflineCovers=true;
            app.UI<ComboBox>("ThemeMode").SelectedIndex=2;
            var web2=Hit.Anime(show,"[白砂字幕组] DARLING in the FRANXX [02] WEB-DL 1080p 简繁内封","","ACG.RIP");
            web2.Magnet=Hit.Link(new string('b',40));web2.Seeders=5;rows.Add(web2);
            foreach(var h in rows)h.ReadPage=true;
            app.ShowReleases(show,rows);
            var grid=app.UI<DataGrid>("Results");
            grid.SelectedIndex=0;
            Draw((FrameworkElement)app.win.Content,1290,760,"priority-bd");
            CheckHighlight(grid);
            Assert(grid.Items.Count==3 && grid.Items[0]==bd && app.UI<TextBlock>("Report").Text.Contains("仍需核对") &&
                !String.IsNullOrWhiteSpace(app.UI<TextBlock>("Why").Text),
                "preferred BD first in the real results grid with reason visible and both WEB episodes retained");
        }
    }
    static void CheckHighlight(DataGrid grid){
        var row=(DataGridRow)grid.ItemContainerGenerator.ContainerFromItem(grid.SelectedItem);
        bool release=grid.Name=="Results";
        var surface=(Border)row.Template.FindName(release?"Plate":"ListHighlight",row);
        Assert(surface!=null && surface.CornerRadius.TopLeft>0 && Object.Equals(surface.Background,row.FindResource(release?"ResultPreview":"Selected")),
            "rounded highlight is visible for the selected "+grid.Name+" row");
    }
    static void SoundRegression(){
        var data=Ebml("1A45DFA3").Concat(Ebml("18538067",Ebml("1654AE6B",Track(2,"jpn","A_FLAC"),
            Track(17,"chi","S_TEXT/ASS"),Track(2,"eng","A_AAC"),Track(2,"und","A_AAC")))).ToArray();
        string file="DARLING in the FRANXX S01E01 [BDRip 1080p FLAC + AAC].mkv";
        var video=Video.Parse(System.IO.Path.Combine(FixturePath("番剧"),file));
        Assert(video.Quality.Contains("FLAC / AAC") && video.CompactQuality=="1080p  ·  FLAC" && !video.Quality.Contains("条音轨"),"compact header keeps one codec and details keep both");
        using(var stream=new System.IO.MemoryStream(data))video.Check=Tracks.Read(stream);
        Assert(video.CompactQuality=="1080p  ·  FLAC" && video.Quality.Contains("3 条音轨") && !video.Quality.Contains("FLAC") &&
            video.Caption.Contains("音轨 1  ·  日语  ·  FLAC\n音轨 2  ·  英语  ·  AAC\n音轨 3  ·  语种未标  ·  AAC") &&
            video.Caption.Contains("中文软字幕"),"inspected MKV distinguishes language, unlabeled and same-codec tracks");
        var e=new Entry{Title="DARLING in the FRANXX",Number="1"};
        var h=Hit.Anime(e,file,"","","音轨1：日语 FLAC\nAudio #2: English AAC");
        Assert(h.Technical.Contains("音轨 1  ·  日语 FLAC\n音轨 2  ·  English AAC"),"numbered release metadata retains its own track assignments");
        Assert(Hit.Anime(e,file,"","").Technical.Contains("FLAC / AAC"),"search detail separates labels from verified tracks");
        var dubbed=Hit.Anime(e,file,"","","Audio 2: Chinese / FLAC\nAudio 1: Japanese / AAC");
        Assert(!dubbed.Lossless && !dubbed.Passed && dubbed.Technical.Contains("音轨 1  ·  Japanese / AAC\n音轨 2  ·  Chinese / FLAC"),
            "a second language's FLAC cannot mark Japanese AAC as lossless");
    }
    static void FilmHeaderTests(){
        string root=System.IO.Directory.CreateDirectory("build/films-"+Guid.NewGuid().ToString("N")+"/番剧").FullName;
        string folder=System.IO.Directory.CreateDirectory(System.IO.Path.Combine(root,@"京吹\S01")).FullName;
        Func<string,byte[]> title=name=>Ebml("7BA9",System.Text.Encoding.UTF8.GetBytes(name));
        Func<byte[],byte[]> mkv=section=>Ebml("1A45DFA3").Concat(Ebml("18538067",section)).ToArray();
        var headers=new[]{
            mkv(Ebml("1549A966",title("誓いのフィナーレ"))),
            mkv(Ebml("1549A966",title("届けたいメロディ"))),
            mkv(Ebml("1549A966",title("北宇治高校吹奏楽部へようこそ"))),
            mkv(Ebml("1549A966",title("誓いのフィナーレ / 届けたいメロディ"))),
            mkv(Ebml("1F43B675",title("誓いのフィナーレ"))),
            mkv(Ebml("1549A966",title("誓いのフィナーレ"),title("届けたいメロディ"))),
            new byte[]{1,2,3}
        };
        for(int i=0;i<headers.Length;i++)System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder,"正片 "+(i+1)+".mkv"),headers[i]);
        int skipped;
        var rows=Video.Scan(root,out skipped).OrderBy(v=>v.FileName).ToArray();
        Assert(skipped==0 && rows.Length==headers.Length && rows[0].Extra=="剧场版：誓言的终章" &&
            rows[1].Extra=="剧场版：想要传达的旋律" && rows[2].Extra=="剧场版：欢迎来到北宇治高中吹奏乐部",
            "ambiguous file numbers use exact MKV segment titles in deliberately shuffled order");
        Assert(rows.All(v=>v.Ep==0) && rows.Skip(3).All(v=>!v.IsFilm) &&
            rows.Select((v,i)=>System.IO.File.ReadAllBytes(v.FileName).SequenceEqual(headers[i])).All(v=>v),
            "invalid, duplicate or conflicting headers and cluster payload are never guessed and originals stay intact");
    }
    static void CatalogRegression(){
        var titles=new[]{"吹响吧！上低音号","京吹","Hibike! Euphonium"};
        string folder=FixturePath("番剧");
        Func<string,Video> file=name=>Video.Parse(System.IO.Path.Combine(folder,name));
        var rows=new List<Video>();
        for(int n=1;n<=3;n++)for(int ep=1;ep<=13;ep++)
            rows.Add(file(titles[n-1]+@"\S0"+n+@"\[VCB-Studio] Hibike! Euphonium S0"+n+"E"+ep.ToString("00")+" [BDRip 1080p].mkv"));
        foreach(var title in new[]{"Chikai no Finale","Kitauji Koukou Suisougakubu he Youkoso","Todoketai Melody"})
            rows.Add(file(@"京吹\S01\[VCB-Studio] Hibike! Euphonium "+title+" [BDRip 1080p].mkv"));
        var work=Work.Build(rows).Single();
        Assert(work.CardCount=="3 季  ·  39 集" && work.Sections.Count==4 && work.Sections.Last().Films &&
            work.Rows.Count(x=>x.IsFilm && x.Ep==0)==3,"three seasons, 39 episodes, three independently titled films");
        Assert(rows[39].ChipName(1)=="剧场版：誓言的终章" && rows[40].ChipName(2).Contains("北宇治") && rows[41].ChipName(3).Contains("旋律"),
            "film titles come from textual evidence, not position");
        var unknown=file(@"京吹\S01\正片 1.mkv");
        var disc=file(@"[SweetSub&VCB-Studio] DARLING in the FRANXX [Ma10p_1080p]\SPs\Program [22].mkv");
        var tv=file(@"比翼之吻\TV + SPs\正片 S01E03.mkv");
        Assert(disc.Series==tv.Series && tv.Ep==3 && tv.Extra==null && disc.Extra=="特典" && disc.Ep==0 &&
            Work.Build(new[]{tv,disc}).Single().CardCount=="1 季  ·  1 集","credited disc folders share an exact alias and SPs do not add TV episodes");
        Assert(unknown.Ep==0 && !unknown.IsFilm && unknown.ChipName(1)=="正片 1","do not invent film titles from generic file numbers");
        Assert(file(@"京吹\剧场版\正片 3.mkv").ChipName(3)=="剧场版：吹响吧！上低音号","use the work name without inventing a film subtitle");
        Assert(file(@"星河\剧场版\特典 NCOP.mkv").Extra=="特典","a disc extra stays an extra");
        var app=Isolated();app.db.OfflineCovers=app.db.OfflineHints=true;
        app.Import(folder,rows,0);
        app.UI<TabControl>("Tabs").SelectedIndex=App.LibraryPage;
        var list=app.UI<ListBox>("Files");
        Assert(list.Items.Count==13 && list.Items.Cast<Video>().First().Chip=="第 1 集","TV counts and chapter labels use only episodes");
        app.UI<ComboBox>("SeasonList").SelectedIndex=3;
        Assert(list.Items.Count==3 && list.Items.Cast<Video>().All(v=>v.IsFilm) && app.UI<Button>("LocalWatch").Visibility==Visibility.Collapsed,
            "dedicated theatrical section cannot subscribe to the wrong TV season");
        app.UI<ComboBox>("SeasonList").SelectedIndex=2;
        Assert(list.Items.Count==13 && app.UI<Button>("LocalWatch").Visibility==Visibility.Visible,"returning from films restores TV controls");
        Assert(app.ReopenSample().works.Single().CardCount==work.CardCount,"film classification survives restart");
        app.UI<ComboBox>("SeasonList").SelectedIndex=3;
        var firstFilm=((Video)list.SelectedItem).FileName;
        Press(app,"EditWork");app.UI<TextBox>("EditFilm").Text="确认后的片名";Press(app,"RecordApply");
        Assert(app.ReopenSample().files.Single(v=>v.FileName==firstFilm).Extra=="剧场版：确认后的片名","manual film corrections survive restart and preserve original path");
        Assert(new Hit{Episode="S3 · 01"}.EpisodeLine=="第 3 季  第 1 集" &&
            new Hit{Episode="S03 · 01–13"}.EpisodeLine=="第 3 季  第 1–13 集" &&
            new Hit{Episode="S01–S03 · 00–09"}.EpisodeLine=="第 1–3 季  第 0–9 集" &&
            new Hit{Episode="S1 · 07.05"}.EpisodeLine=="第 1 季  第 7.05 集","release labels keep range data separate from localized presentation");
        var both=new[]{file(@"星河\星河 S01E01 BD.mkv"),file(@"Star\Star S01E02 WEB.mkv")};
        var library=new Library();library.Items.Add(new Entry{Title="星河 | Star",Number="1"});
        Assert(Work.Build(library.ApplyLibraryRules(both.ToList())).Single().CardCount=="1 季  ·  2 集","linked aliases group without changing paths");
        var conflict=file(@"Star\Star S01E02 WEB.mkv");conflict.CatalogId=209;
        library.Items.Single().SubjectId=201;
        Assert(library.ApplyLibraryRules(new List<Video>{conflict}).Single().Series=="Star","an explicit delivery ID overrides a conflicting library alias");
        var editions=new[]{"BD","WEB-DL"}.SelectMany(format=>Enumerable.Range(1,3).Select(i=>file(@"银河\"+format+@"\银河 S01E0"+i+".mkv"))).ToList();
        var duplicate=Work.Build(editions).Single();
        Assert(duplicate.CardCount=="1 季  ·  3 集" && duplicate.Sections.Count==1 && duplicate.Upgrades.Count==0,
            "BD and WEB folders are alternative versions of three episodes, not separate arcs");
        var arcs=new[]{"悠久之章","黎明之章"}.SelectMany(arc=>Enumerable.Range(1,3).Select(i=>file(@"银河\"+arc+@"\银河 S01E0"+i+".mkv"))).ToList();
        Assert(Work.Build(arcs).Single().Sections.Count==2 && Work.Build(arcs).Single().CardCount=="1 季  ·  6 集",
            "distinct narrative arcs can still restart at episode one");
    }
}
