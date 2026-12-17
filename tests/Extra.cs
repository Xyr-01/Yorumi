using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;

partial class Tests {
    static byte[] Ebml(string hex,params byte[][] fields){
        var data=fields.SelectMany(x=>x).ToArray();
        var id=Enumerable.Range(0,hex.Length/2).Select(i=>Convert.ToByte(hex.Substring(i*2,2),16));
        return id.Concat(new[]{(byte)(128+data.Length)}).Concat(data).ToArray();
    }
    static byte[] Track(byte kind,string lang,string codec){
        return Ebml("AE",Ebml("83",new byte[]{kind}),Ebml("22B59C",Encoding.UTF8.GetBytes(lang)),Ebml("86",Encoding.UTF8.GetBytes(codec)));
    }
    static partial void Extra(){
        RunV2();
        var root=Directory.CreateDirectory("build/tracks-"+Guid.NewGuid().ToString("N")).FullName;
        var mkv=Path.Combine(root,"[组] 星空 - 01 [WEB].mkv");
        var data=Ebml("1A45DFA3").Concat(Ebml("18538067",Ebml("1654AE6B",Track(2,"jpn","A_FLAC"),Track(17,"chi","S_TEXT/ASS")))).ToArray();
        File.WriteAllBytes(mkv,data);File.WriteAllText(Path.ChangeExtension(mkv,"chs.ass"),"sample");
        var result=Tracks.Inspect(mkv);
        Assert(result.Contains("日语音轨 A_FLAC") && result.Contains("中文软字幕") && result.Contains(".chs.ass") && File.ReadAllBytes(mkv).SequenceEqual(data),"EBML synthetic tracks / sidecar / no writes");
        File.WriteAllText(Path.Combine(root,"星空 第07卷.epub"),"sample");
        int skip;var found=Video.Scan(root,out skip);
        string path=Path.Combine(root,"Data","library.xml");
        var w=new App(path);w.Import(root,found,skip);w.Import(root,found,skip);
        var reopen=new App(path);
        Assert(reopen.files.Count==2 && reopen.files.Single(x=>x.IsBook).Volume=="7" && reopen.files.Single(x=>!x.IsBook).Ep==1,"persisted inventory / rescan deduplication");
        Assert(Video.Summary(reopen.files,new Entry{Title="星空",Number="7",Novel=true}).Contains("已有") && Video.Summary(reopen.files,new Entry{Title="星空",Number="8",Novel=true})=="","owned volume exact match");
        Assert(Video.GetSeason("第十二季")==12 && Video.Parse(Path.Combine(root,"[组][星空][05][BD].mkv")).Series=="星空","filename variants");
        if(Environment.GetCommandLineArgs().Contains("--live")){
            var list=Subject.Find("败犬女主太多了",false);
            Assert(list.Any(x=>x.Season==2 && x.name.Contains("負けヒロイン")) && list.Any(x=>x.eps==12 && x.Season==1),"Bangumi season selection and Japanese name");
        }
    }
}
