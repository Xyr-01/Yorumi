using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

public partial class Library {
    internal const int CurrentFormat=4;
    void CheckFormat(){
        if(FormatVersion>CurrentFormat || FormatVersion<0)
            throw new NotSupportedException("数据库格式 "+FormatVersion+" 不受此版本支持。请用相应版本打开，未替换数据库。");
    }
    static Library Candidate(string path){
        if(!File.Exists(path))return null;
        try{return Read(path);}
        // Permission failures, locked files and newer versions must not cause rollback.
        catch(InvalidOperationException){return null;}
        catch(InvalidDataException){return null;}
        catch(System.Xml.XmlException){return null;}
    }
    internal static bool Prepare(string path,Func<string,bool> consent){
        var data=Candidate(path);
        if(data==null){
            bool existed=File.Exists(path);
            string directory=Path.GetDirectoryName(path);
            var backups=new List<string>{path+".new",path+".bak",path+".v1"};
            if(Directory.Exists(directory))backups.AddRange(Directory.EnumerateFiles(directory,Path.GetFileName(path)+".new-*"));
            backups=backups.Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).ToList();
            if(!existed && backups.Count==0){
                new Library{FormatVersion=CurrentFormat,ManualRoute=String.IsNullOrEmpty(global::QB.Locate(null))?1:0}.Save(path);return true;
            }
            foreach(string file in backups){
                var saved=Candidate(file);
                if(saved==null)continue;
                string detail=(existed?"当前数据库无法读取。":"未找到当前数据库。")+"\n\n可恢复副本  "+Path.GetFileName(file)+
                    "\n保存时间  "+File.GetLastWriteTime(file).ToString("yyyy-MM-dd HH:mm:ss")+
                    "\n媒体目录 "+saved.Folders.Count+" 个    媒体 "+saved.Inventory.Count+" 项    订阅 "+saved.Items.Count+" 条    交接记录 "+saved.History.Count+" 条"+
                    "\n\n确认使用这份副本？原件和备份会单独保留。选择「否」直接退出，不写入文件。\n"+directory;
                if(!consent(detail))return false;
                var suffix=DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8);
                string copy=path+".recovery-"+suffix,stage=copy+".tmp";
                File.Copy(file,copy);
                File.Copy(copy,stage);
                data=Read(stage);
                if(existed)File.Replace(stage,path,path+".corrupt-"+suffix);
                else File.Move(stage,path);
                break;
            }
            if(data==null)throw new InvalidDataException("媒体库无法读取，找不到有效备份。已保留原文件，未创建空库。\n"+directory);
        }
        if(data.FormatVersion<2 && !File.Exists(path+".v1"))File.Copy(path,path+".v1");
        return true;
    }
}
