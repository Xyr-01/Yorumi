using System;
using System.IO;
using System.Linq;

// Render tests use invented paths and never copy a real library, history or account.
partial class Tests {
    static string ReviewSample(string folder){
        Directory.CreateDirectory("build/review");
        var dir=Directory.CreateDirectory(folder).FullName;
        var db=new Library{FormatVersion=Library.CurrentFormat,ManualRoute=1,DownloadPath=FixturePath(@"Yorumi\Downloads")};
        foreach(string title in new[]{"刀剑神域","败犬女主太多了！","葬送的芙莉莲","碧蓝之海","药屋少女的呢喃","四月是你的谎言",
            "孤独摇滚！","紫罗兰永恒花园","冰菓","摇曳露营△","幸运星","轻音少女"}){
            int count=title.StartsWith("四月")?22:title.StartsWith("败犬") || title.StartsWith("孤独")?12:1;
            foreach(int n in Enumerable.Range(1,count))db.Inventory.Add(new Video{Series=title,Season=1,Ep=n,Version="BD",
                FileName=Path.Combine(FixturePath(@"Sample\Anime"),title,title+" S01E"+n.ToString("D2")+" [BDRip 1080p].mkv")});
        }
        foreach(string file in new[]{"星河 S01E01.mkv","星河 S02E01 BD.mkv","星河 S02E03 WEB-DL.mkv","特典 NCOP1.mkv"})
            db.Inventory.Add(Video.Parse(Path.Combine(FixturePath(@"Sample\Anime\星河"),file)));
        foreach(string title in new[]{"败犬女主太多了","冬天"})
            db.Inventory.Add(Video.Parse(Path.Combine(FixturePath(@"Sample\轻小说"),title,title+" 第7卷.epub")));
        db.Items.Add(new Entry{Title="星河",Number="2",Total=3});
        string path=Path.Combine(dir,"sample-"+Guid.NewGuid().ToString("N")+".xml");
        db.Save(path);return path;
    }
}
