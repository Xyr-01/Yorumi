using System;
using System.IO;
using System.Linq;

partial class Tests {
    static void RecoveryTests(){
        var dir=Directory.CreateDirectory("build/recovery-"+Guid.NewGuid().ToString("N")).FullName;
        var path=Path.Combine(dir,"library.xml");
        bool asked=false;
        Func<string,bool> no=message=>{asked=true;return false;};
        Assert(Library.Prepare(path,no) && !asked && Library.Read(path).FormatVersion==4,"first launch creates a library only without recovery candidates");
        var db=Library.Read(path);
        db.Items.Add(new Entry{Title="星河",Number="1"});
        db.Folders.Add(dir);
        db.Save(path);db.Save(path);
        string backup=File.ReadAllText(path+".bak");
        const string broken="<Library><Items><Entry>";
        File.WriteAllText(path,broken);
        Assert(!Library.Prepare(path,no) && asked && File.ReadAllText(path)==broken && Directory.GetFiles(dir).Length==2,
            "declining recovery writes nothing");
        bool preview=false;
        Library.Prepare(path,message=>{preview=message.Contains("订阅 1 条") && message.Contains(".bak");return true;});
        Assert(preview && Library.Read(path).Items.Single().Title=="星河" && File.ReadAllText(path+".bak")==backup &&
            File.ReadAllText(Directory.GetFiles(dir,"*.corrupt-*").Single())==broken && File.ReadAllText(Directory.GetFiles(dir,"*.recovery-*").Single())==backup,
            "recovery preview, preserved corrupt original and verified backup");
        var lost=Path.Combine(dir,"missing.xml");File.WriteAllText(lost+".new",backup);
        Assert(Library.Prepare(lost,m=>m.Contains(".new")) && Library.Read(lost).Folders.Single()==dir && File.ReadAllText(lost+".new")==backup,
            "valid interrupted write offered instead of empty library");
        var damaged=Path.Combine(dir,"bad.xml");
        File.WriteAllText(damaged,broken);File.WriteAllText(damaged+".bak",broken);
        bool refused=false;
        try{Library.Prepare(damaged,m=>true);}catch(InvalidDataException){refused=true;}
        Assert(refused && File.ReadAllText(damaged)==broken && File.ReadAllText(damaged+".bak")==broken,"unusable backups never cause silent reset");
        const string newer="<Library><FormatVersion>99</FormatVersion></Library>";
        File.WriteAllText(path,newer);refused=false;asked=false;
        try{Library.Prepare(path,no);}catch(NotSupportedException){refused=true;}
        Assert(refused && !asked && File.ReadAllText(path)==newer && File.ReadAllText(path+".bak")==backup,"future formats never trigger a downgrade");
        var old=Path.Combine(dir,"old.xml");
        File.WriteAllText(old,"<Library />");
        Assert(Library.Prepare(old,no) && File.ReadAllText(old+".v1")=="<Library />","preserve v1 migration snapshot");
    }
}
