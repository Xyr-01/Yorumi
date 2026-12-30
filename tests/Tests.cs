using System;
using System.IO;
using System.Linq;
using System.Windows.Controls;

partial class Tests {
    static string FixturePath(string relative){
        return Path.GetFullPath(Path.Combine("build","fixtures",relative));
    }
    static void Assert(bool v,string s){if(!v)throw new Exception("FAIL "+s);Console.WriteLine("PASS "+s);}
    static partial void More();
    [STAThread] public static int Main(string[] args){
        try{
            if(args.Contains("--calendar-timing")){CalendarTiming(args);return 0;}
            if(args.Contains("--calendar-interrupt")){CalendarInterruptions();return 0;}
            if(args.Contains("--builtins")){BuiltinTests();return 0;}
            if(args.Contains("--experience")){ExperienceTests();return 0;}
            if(args.Contains("--opds")){
                OpdsCatalogTests();OpdsVolumeTests();OpdsTransferTests();
                OpdsShelfTests(args.Contains("--opds-catalog"));return 0;
            }
            if(args.Contains("--ux-library")){LibraryScenes();return 0;}
            if(args.Contains("--render")){ExperienceTests();LibraryScenes();}
            UpdateTests();YorumiTests();
            RecoveryTests();SubscriptionTests();IntakeTests();RecordTests();BatchSelectionTests();FrameTests();AirDetailTests();NextTests();
            var folder=Directory.CreateDirectory("build/sample-"+Guid.NewGuid().ToString("N")).FullName;
            var file=Path.Combine(folder,"星空 S02E01 WEB-DL.mkv");
            File.WriteAllText(file,"untouched");File.WriteAllText(Path.Combine(folder,"星空 S02E03 WEB-DL.mp4"),"video");
            File.WriteAllText(Path.Combine(folder,"星空 S01E02 BD.mkv"),"x");
            var time=File.GetLastWriteTimeUtc(file);
            var path=Path.Combine(folder,"data","library.xml");
            int skipped;
            var app=new App(path);
            app.files=Video.Scan(folder,out skipped);
            app.UI<TextBox>("TitleBox").Text="星空 | Star";
            app.UI<TextBox>("Number").Text="2";app.UI<TextBox>("Total").Text="3";app.Add();
            app.UI<RadioButton>("Book").IsChecked=true;
            app.UI<TextBox>("TitleBox").Text="星空 第7卷";app.Add();
            var newApp=new App(path);
            Assert(!newApp.db.Auto && newApp.db.Items.Count==2 && newApp.db.Items[0].Number=="7","restart / two items / default off");
            var e=newApp.db.Items.Last();
            Assert(e.Want=="等 BD" && e.Owned.Contains("WEB") && e.Owned.Contains("缺 2") && e.Owned.Contains("2 集"),"WEB + wait BD / season / gaps");
            Assert(File.ReadAllText(file)=="untouched" && File.GetLastWriteTimeUtc(file)==time,"read-only scan");
            More();GalleryTests();return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
