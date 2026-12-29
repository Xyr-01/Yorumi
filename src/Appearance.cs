using System;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Text.RegularExpressions;
using System.Xml.Serialization;

public partial class Video {
    public long LastOpen {get;set;}
    [XmlIgnore] public string Chip {get;set;}
    public string Tip {get{return Join("  ·  ",DisplaySlot,SourceMark,Quality);}}
    public string SourceMark {get{
        if(Version=="WEB / TV")return Regex.IsMatch(Leaf+" "+Arc,@"(?i)\b(?:HDTV|TVRip)\b")?"TV":"WEB";
        if(IsBook)return Version;
        return Version=="BD" || Version=="DVD"?Version:"未知";
    }}
    public string ChipName(int index){
        if(!String.IsNullOrWhiteSpace(CustomName))return DisplaySlot;
        if(IsFilm && MovieName.StartsWith("剧场版"))return MovieName;
        if(IsBook)return !String.IsNullOrEmpty(Volume)?"卷 "+Volume:"书 "+index;
        if(IsFilm || String.IsNullOrEmpty(Extra) && Ep>0 || Extra!=null && Extra.StartsWith("第 "))return DisplaySlot;
        if(Extra=="小剧场"){
            var n=Regex.Match(Leaf,@"(?i)(?:小[剧劇][场場]|ミニ劇場|Mini[ _-]*Theat(?:er|re)|[【\[]|EP?|第)[ .#_-]*(\d{1,3})(?!\d|[pi])");
            return "小剧场 "+(n.Success?n.Groups[1].Value:index.ToString("00"));
        }
        var match=Regex.Match(Leaf,@"(?i)(?<![a-z])(?:NCOP|NCED|OP|ED|PV|OVA|OAD|SP|EX|CM|Movie|Trailer)[\s._-]*\d{0,3}(?![a-z])");
        if(match.Success)return match.Value.ToUpperInvariant().Trim(' ','.','_','-');
        if(!String.IsNullOrEmpty(Extra))return (Extra.Contains("电影")?"特别篇 ":"特典 ")+index;
        return Path.GetFileNameWithoutExtension(Leaf);
    }
}
partial class App {
    ListBox Episodes{get{return UI<ListBox>("Files");}}
    Video SelectedVideo{get{return Episodes.SelectedItem as Video;}}
    string PersonalIcon(bool alternate){
        return Path.Combine(Path.GetDirectoryName(path),"Icons",alternate?"1.ico":"0.ico");
    }
    System.IO.Stream MarkStream(){
        string local=PersonalIcon(db.Murasame);
        try{
            if(!db.UseMoonIcon && File.Exists(local) && new FileInfo(local).Length<1048576){
                byte[] data=File.ReadAllBytes(local);
                using(var check=new MemoryStream(data))
                    new IconBitmapDecoder(check,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                return new MemoryStream(data);
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(NotSupportedException){}catch(ArgumentException){}
        return System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(db.UseMoonIcon?(db.Murasame?"Jade.ico":"Rose.ico"):(db.Murasame?"Murasame.ico":"Ruby.ico"));
    }
    System.Drawing.Icon NotificationIcon(){
        using(var stream=MarkStream())return new System.Drawing.Icon(stream,32,32);
    }
    void ApplyMark(){
        using(var stream=MarkStream()){
            var decoder=new IconBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            var icon=decoder.Frames.OrderByDescending(f=>f.PixelWidth).First();
            icon.Freeze();win.Icon=icon;
            UI<Image>("AppMark").Source=icon;
        }
        if(tray!=null){
            var old=tray.Icon;tray.Icon=NotificationIcon();
            if(old!=null)old.Dispose();
        }
    }
    int MarkIndex(){
        int offset=UI<ComboBox>("MarkChoice").Items.Count-2;
        if(!db.UseMoonIcon)return db.Murasame?1:0;
        return offset+(db.Murasame?1:0);
    }
    void SetupMark(){
        var combo=UI<ComboBox>("MarkChoice");
        for(int i=1;i>=0;i--)
            combo.Items.Insert(0,new ComboBoxItem{Content=i==0?"露比":"丛雨",Tag=i});
        combo.SelectedIndex=MarkIndex();ApplyMark();
        combo.SelectionChanged+=delegate{
            var selected=combo.SelectedItem as ComboBoxItem;
            if(selected==null)return;
            db.UseMoonIcon=selected.Tag==null;
            db.Murasame=db.UseMoonIcon?combo.SelectedIndex==combo.Items.Count-1:(int)selected.Tag==1;
            ApplyMark();SaveOptions();
        };
    }
    readonly System.Windows.Threading.DispatcherTimer preferenceTimer=new System.Windows.Threading.DispatcherTimer{
        Interval=TimeSpan.FromMilliseconds(350)};
    void ApplyTextEdges(){
        // Respect the display's subpixel settings. Grayscale also works on rotated screens.
        var mode=db.GrayText?TextRenderingMode.Grayscale:TextRenderingMode.Auto;
        TextOptions.SetTextRenderingMode(win,mode);
        TextOptions.SetTextRenderingMode(UI<DockPanel>("Shell"),mode);
        // WPF popups have independent presentation sources.
        foreach(var name in flyouts.Concat(hintMenus)){
            var child=UI<System.Windows.Controls.Primitives.Popup>(name).Child;
            TextOptions.SetTextRenderingMode(child,mode);
            TextOptions.SetTextHintingMode(child,TextHintingMode.Fixed);
        }
    }
    bool keyboardHints;
    void UpdateKeyOutline(bool keyboard){
        keyboardHints=keyboard;
        win.Resources["KeyOutline"]=keyboard?win.Resources["FocusRing"]:Brushes.Transparent;
    }
    void ConfigureButtons(){
        // WPF clamps the two axes of a corner independently. Derive a circular end from the laid out short edge.
        var names=NameScope.GetNameScope(win) as System.Collections.Generic.IDictionary<string,object>;
        var round=win.FindResource("RoundTool") as Style;
        if(names!=null && round!=null)foreach(var button in names.Values.OfType<Button>()){
            var style=button.Style;
            while(style!=null && style!=round)style=style.BasedOn;
            if(style==null)continue;
            button.SizeChanged+=SizeRoundButton;
        }
        win.AddHandler(Mouse.PreviewMouseDownEvent,new MouseButtonEventHandler((s,e)=>{
            if(keyboardHints)UpdateKeyOutline(false);
        }),true);
        win.AddHandler(Keyboard.PreviewKeyDownEvent,new KeyEventHandler((s,e)=>{
            if(!keyboardHints && (e.Key==Key.Tab || e.Key==Key.Up || e.Key==Key.Down || e.Key==Key.Left || e.Key==Key.Right))
                UpdateKeyOutline(true);
        }),true);
    }
    static void SizeRoundButton(object sender,SizeChangedEventArgs args){
        if(args.NewSize.Width<=0 || args.NewSize.Height<=0)return;
        var button=(Button)sender;
        if(button.Template==null)return;
        var edge=button.Template.FindName("Face",button) as Border;
        var highlight=button.Template.FindName("Highlight",button) as Border;
        if(edge==null || highlight==null)return;
        double radius=Math.Min(args.NewSize.Width,args.NewSize.Height)*.5;
        edge.CornerRadius=new CornerRadius(radius);
        highlight.CornerRadius=new CornerRadius(Math.Max(0,radius-edge.BorderThickness.Left));
    }
    // Keep a near-fit heading on one line. For genuinely long CJK titles, use
    // a balanced pair of lines instead of stranding the last word or punctuation.
    void FitTitle(TextBlock label){
        double width=label.ActualWidth;
        if(width<80 || String.IsNullOrEmpty(label.Text))return;
        double size=label.Name=="DetailTitle"?23:label.Name=="ShelfTitle"?19:
            UI<Border>("Inspector").ActualHeight<560?19:26;
        double right=0;
        if(label.Text.Length<150 && !label.Text.Contains("\n")){
            var font=new Typeface(label.FontFamily,label.FontStyle,label.FontWeight,label.FontStretch);
            var line=new FormattedText(label.Text,System.Globalization.CultureInfo.GetCultureInfo("zh-CN"),
                FlowDirection.LeftToRight,font,size,Brushes.Black,VisualTreeHelper.GetDpi(label).PixelsPerDip);
            double length=line.Width;
            if(length>width-1){
                double fit=Math.Floor(size*(width-3)/length);
                if(fit>=size-2)size=fit;
                else if(length<width*1.65 && Regex.IsMatch(label.Text,@"[\u3040-\u30ff\u3400-\u9fff]"))
                    right=Math.Max(0,Math.Floor(width-length*.5-size*1.6));
            }
        }
        if(label.FontSize!=size)label.FontSize=size;
        if(label.Padding.Right!=right)label.Padding=new Thickness(0,0,right,0);
    }
    void SetHeading(string name,string value){
        var label=Text(name);
        label.Text=value;label.ToolTip=value;
        FitTitle(label);
    }
    void ConfigureLook(){
        foreach(var name in new[]{"DetailTitle","ShelfTitle","WorkTitle"}){
            var heading=Text(name);
            heading.SizeChanged+=delegate{FitTitle(heading);};
        }
        ConfigureButtons();
        preferenceTimer.Tick+=delegate{FlushOptions();};
        win.Closing+=delegate{if(preferenceTimer.IsEnabled)FlushOptions();};
        var edges=UI<ComboBox>("TextEdges");
        edges.SelectedIndex=db.GrayText?1:0;
        ApplyTextEdges();
        edges.SelectionChanged+=delegate{
            db.GrayText=edges.SelectedIndex==1;
            ApplyTextEdges();SaveOptions();
        };
        var density=UI<ComboBox>("Density");
        density.SelectedIndex=Math.Max(0,Math.Min(2,db.Density));
        density.SelectionChanged+=delegate{
            db.Density=density.SelectedIndex;
            ResizePosters();SaveOptions();
        };
        Toggle("VerifyList",!db.ManualPreview,v=>db.ManualPreview=!v);
        Toggle("MotionEnabled",!db.ReduceMotion,v=>{db.ReduceMotion=!v;SyncMotion();});
        Toggle("CoverTint",!db.PlainHeader,v=>{db.PlainHeader=!v;TintHeader();});
        Toggle("HideExtras",db.HideExtras,v=>{db.HideExtras=v;FilterWorks();});
        Toggle("SinglePlay",db.SinglePlay,v=>db.SinglePlay=v);
        Toggle("RememberPlay",!db.ForgetPlay,v=>db.ForgetPlay=!v);
        Click("GoDownloads",()=>{Tab=DownloadPage;UI<Expander>("TransferOptions").IsExpanded=true;});
        SetupProfiles();
        SetupLocalClear("SettingQuery","ClearSettings");
        SetupSettingPages();
        var scopes=new[]{"LibraryAll","Waiting","WishList"};
        int activeScope=0;
        foreach(var name in scopes){
            UI<RadioButton>(name).Checked+=delegate(object sender,RoutedEventArgs args){
                int next=Array.IndexOf(scopes,((RadioButton)sender).Name);
                ChangeSection("LibraryBody",next-activeScope);
                activeScope=next;
                FilterWorks();
            };
        }
        win.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
            if(choosingSubject || recordAction!=null || airDetail!=null)return;
            if(Keyboard.Modifiers==ModifierKeys.Control && (e.Key==Key.K || e.Key==Key.F)){
                CloseMenus();
                if(e.Key==Key.K)Tab=SearchPage;
                int tab=UI<TabControl>("Tabs").SelectedIndex;
                var field=tab==LibraryPage?Box("Filter"):tab==ShelfPage?Box("ShelfQuery"):tab==CalendarPage?Box("SeasonQuery"):tab==SettingsPage?Box("SettingQuery"):Box("TitleBox");
                if(field==Box("TitleBox"))Tab=SearchPage;
                field.Focus();field.SelectAll();e.Handled=true;
            }
        };
        Episodes.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
            if(e.Key==Key.Enter && SelectedVideo!=null){Btn("Play").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));e.Handled=true;}
        };
        Episodes.PreviewMouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){
            if(!db.SinglePlay || SelectedVideo==null)return;
            var row=ItemsControl.ContainerFromElement(Episodes,e.OriginalSource as DependencyObject) as ListBoxItem;
            if(row!=null && row.DataContext==SelectedVideo)Btn("Play").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        UI<Border>("Inspector").SizeChanged+=delegate{
            bool small=UI<Border>("Inspector").ActualHeight<560;
            Text("WorkTitle").FontSize=small?19:26;
            Text("WorkTitle").LineHeight=small?25:34;
            Text("WorkTitle").MaxHeight=small?50:68;
            FitTitle(Text("WorkTitle"));
            Box("Summary").Height=small?50:76;
            UI<DockPanel>("WorkPane").Margin=new Thickness(18,small?9:16,18,small?1:8);
            UI<Expander>("MoreInfo").Padding=new Thickness(3,small?6:11,3,small?6:11);
        };
    }
    void SetupLocalClear(string fieldName,string buttonName){
        var field=Box(fieldName);
        Click(buttonName,()=>{field.Clear();if(win.IsActive)field.Focus();});
        field.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
            if(e.Key==Key.Escape && Keyboard.Modifiers==ModifierKeys.None && field.Text.Length>0){
                field.Clear();e.Handled=true;
            }
        };
    }
    void Toggle(string name,bool initial,Action<bool> action){
        var check=UI<CheckBox>(name);
        check.IsChecked=initial;
        check.Click+=delegate{action(check.IsChecked==true);SaveOptions();};
    }
    void SaveOptions(){
        if(applyingProfile)return;
        if(!win.IsLoaded){FlushOptions();return;}
        preferenceTimer.Stop();preferenceTimer.Start();
    }
    void FlushOptions(){
        preferenceTimer.Stop();
        try{Save();}catch(Exception ex){Status("偏好保存失败。"+ex.Message);}
    }
    void ResizePosters(){
        double width=Math.Max(260,Works.ActualWidth-SystemParameters.VerticalScrollBarWidth-5);
        int columns=Math.Max(2,(int)Math.Round(width/(db.Density==1?151:db.Density==2?249:206)));
        Works.Tag=Math.Floor(width/columns);
    }
    void TintHeader(){
        var color=Color.FromRgb(53,68,89);
        var w=Current;
        if(w!=null && w.Cover!=null && !db.PlainHeader){
            try{
                var tiny=new TransformedBitmap(w.Cover,new ScaleTransform(14.0/w.Cover.PixelWidth,14.0/w.Cover.PixelHeight));
                var rgb=new FormatConvertedBitmap(tiny,PixelFormats.Bgra32,null,0);
                int row=rgb.PixelWidth*4;byte[] data=new byte[row*rgb.PixelHeight];rgb.CopyPixels(data,row,0);
                double r=0,g=0,b=0,total=0;
                for(int i=0;i<data.Length;i+=4){
                    double red=data[i+2],green=data[i+1],blue=data[i];
                    double contrast=Math.Max(red,Math.Max(green,blue))-Math.Min(red,Math.Min(green,blue));
                    double weight=contrast*contrast;
                    r+=red*weight;g+=green*weight;b+=blue*weight;total+=weight;
                }
                if(total>0)color=Color.FromRgb((byte)(26+r/total*.63),(byte)(20+g/total*.58),(byte)(38+b/total*.64));
            }catch(NotSupportedException){}
        }
        UI<Border>("PlayerHead").Background=new SolidColorBrush(color);
        UI<Border>("ArtBackdrop").Opacity=db.PlainHeader?0:.97;
        ShowDetail(w);
    }
    void EpisodeChanged(){
        var v=SelectedVideo;bool book=v!=null && v.IsBook;
        Text("FileQuality").Text=v==null?"":v.CompactQuality;
        Text("FileQuality").ToolTip=v==null?null:v.Tip;
        var recent=db.ForgetPlay?null:Episodes.Items.Cast<Video>().Where(x=>x.LastOpen>0).OrderByDescending(x=>x.LastOpen).FirstOrDefault();
        Text("RecentEpisode").Text=recent==null?"":"上次打开  "+recent.Chip;
        Box("Summary").Text=v==null?"":Video.Join("  ·  ",v.SourceMark=="未知"?"":v.SourceMark,v.Caption);
        Box("Summary").ToolTip=v==null?null:v.FileName;
        Btn("Play").IsEnabled=Btn("ShowDir").IsEnabled=v!=null;
        Btn("Play").Content=v==null?"播放":book?"打开 "+v.DisplaySlot:"播放";
        Btn("Play").ToolTip=book?"用默认阅读器打开":"用"+Player.Name(player)+"播放选中集，或双击分集";
        Btn("Inspect").IsEnabled=v!=null && !book;
        Btn("Inspect").Visibility=book?Visibility.Collapsed:Visibility.Visible;
    }
}
