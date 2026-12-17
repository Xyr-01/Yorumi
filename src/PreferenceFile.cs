using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Serialization;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

// This is an allow-list, separate from the library schema. In particular, never
// serialize paths, credentials, download destinations, schedules or activity.
[XmlRoot("YorumiPreferences")]
public sealed class PreferenceFile {
    public int Version,Theme,Scale,Density;
    public bool GrayText,Murasame,UseMoonIcon,ReduceMotion,PlainHeader,HideExtras,SinglePlay,ForgetPlay,MpvOriginal;
    public bool DisableTeamPriority,OfflineCovers,OfflineHints,ManualPreview;
    public string PreferredTeam;
    public string[] DisabledSources;

    internal static PreferenceFile Capture(Library db){
        return new PreferenceFile{
            Version=1,Theme=db.Theme,Scale=db.Scale,Density=db.Density,GrayText=db.GrayText,Murasame=db.Murasame,UseMoonIcon=db.UseMoonIcon,
            ReduceMotion=db.ReduceMotion,PlainHeader=db.PlainHeader,HideExtras=db.HideExtras,SinglePlay=db.SinglePlay,
            ForgetPlay=db.ForgetPlay,MpvOriginal=db.MpvOriginal,DisableTeamPriority=db.DisableTeamPriority,
            PreferredTeam=db.PreferredTeam??"VCB-Studio",OfflineCovers=db.OfflineCovers,OfflineHints=db.OfflineHints,
            ManualPreview=db.ManualPreview,DisabledSources=Source.All.Select(x=>x.Name).Where(db.Disabled.Contains).ToArray()
        };
    }
    void Validate(){
        if(Version!=1 || Theme<0 || Theme>2 || Scale<0 || Scale>4 || Density<0 || Density>2 ||
            String.IsNullOrWhiteSpace(PreferredTeam) || PreferredTeam.Length>64 || PreferredTeam.Any(Char.IsControl) ||
            Hit.TeamKey(PreferredTeam)=="" || DisabledSources==null || DisabledSources.Distinct().Count()!=DisabledSources.Length ||
            DisabledSources.Except(Source.All.Select(x=>x.Name)).Any())
            throw new InvalidDataException("偏好文件版本或选项无效，请选择由当前版本导出的文件。");
    }
    internal void Export(string path){
        Validate();
        // Prepare the entire document first, and never overwrite an existing file.
        using(var buffer=new MemoryStream()){
            new XmlSerializer(typeof(PreferenceFile)).Serialize(buffer,this);
            buffer.Position=0;
            using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))buffer.CopyTo(file);
        }
    }
    internal static PreferenceFile Read(string path){
        var settings=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=65536};
        using(var file=File.OpenRead(path))
        using(var reader=XmlReader.Create(file,settings)){
            var xml=XElement.Load(reader);
            if(xml.Name=="MediaTrackerPreferences"){
                xml.Name="YorumiPreferences";
                if(xml.Element("UseMoonIcon")==null)xml.Add(new XElement("UseMoonIcon",false));
            }
            var fields=typeof(PreferenceFile).GetFields().Select(f=>f.Name).ToArray();
            if(xml.Name!="YorumiPreferences" || xml.Elements().Count()!=fields.Length ||
                fields.Any(f=>xml.Elements(f).Count()!=1) || xml.Element("DisabledSources").Elements().Any(x=>x.Name!="string"))
                throw new InvalidDataException("请选择完整的 Yorumi 偏好文件。");
            var profile=(PreferenceFile)new XmlSerializer(typeof(PreferenceFile)).Deserialize(xml.CreateReader());
            profile.Validate();
            return profile;
        }
    }
    internal void ApplyTo(Library db){
        Validate();
        db.Theme=Theme;db.Scale=Scale;db.Density=Density;db.GrayText=GrayText;db.Murasame=Murasame;db.UseMoonIcon=UseMoonIcon;
        db.ReduceMotion=ReduceMotion;db.PlainHeader=PlainHeader;db.HideExtras=HideExtras;db.SinglePlay=SinglePlay;
        db.ForgetPlay=ForgetPlay;db.MpvOriginal=MpvOriginal;db.DisableTeamPriority=DisableTeamPriority;
        db.PreferredTeam=PreferredTeam;db.OfflineCovers=OfflineCovers;db.OfflineHints=OfflineHints;db.ManualPreview=ManualPreview;
        db.Disabled=db.Disabled.Except(Source.All.Select(x=>x.Name)).Concat(DisabledSources).ToList();
    }
}

partial class App {
    bool applyingProfile;
    void SetupProfiles(){
        Click("ShowPreferences",()=>ToggleMenu("PreferenceMenu"));
        Click("ExportPreferences",()=>{
            CloseMenus();CommitTeamName();
            var dialog=new SaveFileDialog{Title="导出个人偏好",FileName="Yorumi-偏好-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".xml",
                Filter="Yorumi 偏好|*.xml",DefaultExt=".xml",OverwritePrompt=false};
            if(dialog.ShowDialog(win)!=true)return;
            if(File.Exists(dialog.FileName)){Status("这个文件已经存在，请换一个文件名。");return;}
            PreferenceFile.Capture(db).Export(dialog.FileName);
            Status("已导出个人偏好，未包含路径、账户、订阅或媒体记录。");
        });
        Click("ImportPreferences",()=>{
            CloseMenus();
            var dialog=new OpenFileDialog{Title="导入个人偏好",Filter="Yorumi 偏好|*.xml",CheckFileExists=true};
            if(dialog.ShowDialog(win)!=true)return;
            PreferenceFile profile;
            try{profile=PreferenceFile.Read(dialog.FileName);}
            catch(Exception ex){Status("无法读取偏好文件。"+ex.Message);return;}
            string review="将更新外观、播放习惯、搜索来源和发布组偏好。\n\n优先发布组　"+(profile.DisableTeamPriority?"关闭":profile.PreferredTeam)+
                "\n在线联想　"+(profile.OfflineHints?"关闭":"开启")+"\n在线封面　"+(profile.OfflineCovers?"关闭":"开启")+
                "\n\n媒体库、订阅、自动任务、下载方式和本机路径会保留。";
            if(MessageBox.Show(win,review,"导入偏好",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
            ApplyProfile(profile);Status("已导入个人偏好。");
        });
    }
    internal void ApplyProfile(PreferenceFile profile){
        profile.ApplyTo(db);
        Save();
        applyingProfile=true;
        try{
            UI<ComboBox>("ThemeMode").SelectedIndex=db.Theme;
            UI<ComboBox>("AppScale").SelectedIndex=db.Scale;
            UI<ComboBox>("MarkChoice").SelectedIndex=MarkIndex();
            UI<ComboBox>("Density").SelectedIndex=db.Density;
            UI<ComboBox>("TextEdges").SelectedIndex=db.GrayText?1:0;
            UI<CheckBox>("MotionEnabled").IsChecked=!db.ReduceMotion;
            UI<CheckBox>("CoverTint").IsChecked=!db.PlainHeader;
            UI<CheckBox>("HideExtras").IsChecked=db.HideExtras;
            UI<CheckBox>("SinglePlay").IsChecked=db.SinglePlay;
            UI<CheckBox>("RememberPlay").IsChecked=!db.ForgetPlay;
            UI<CheckBox>("MpvOriginal").IsChecked=db.MpvOriginal;
            UI<CheckBox>("UseTeamPriority").IsChecked=!db.DisableTeamPriority;
            Box("PreferredTeam").Text=db.PreferredTeam;
            Box("PreferredTeam").IsEnabled=!db.DisableTeamPriority;
            UI<CheckBox>("OnlineCovers").IsChecked=!db.OfflineCovers;
            UI<CheckBox>("OnlineHints").IsChecked=!db.OfflineHints;
            UI<CheckBox>("VerifyList").IsChecked=!db.ManualPreview;
            foreach(var provider in ProviderSwitches())
                provider.IsChecked=!db.Disabled.Contains((string)provider.Tag);
            UpdateSourceCounts();
            tried.Clear();bookArtTried.Clear();
            CloseHints();CloseShelfHints();SyncMotion();FilterWorks(true);TintHeader();ApplyTeamPriority();
        }finally{applyingProfile=false;}
    }
}
