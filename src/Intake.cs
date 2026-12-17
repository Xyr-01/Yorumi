using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Serialization;

// Kept separately from visible history. Clearing the log must neither abandon an
// active transfer nor submit it again the next time a subscription runs.
public class Delivery {
    public string Hash,Series,Aliases,Directory,Group,Medium;
    public string Film;
    public int Season,Episode,SubjectId;
    public long Submitted;
    public bool Imported;
    public List<string> Names=new List<string>();
    public List<string> Indexed=new List<string>();
    [XmlIgnore] public string Note;
    [XmlIgnore] public string LastProbe;
    [XmlIgnore] public string PathPrefix {get{return Directory.TrimEnd('\\')+"\\";}}
    public bool Contains(string path){return path.StartsWith(PathPrefix,StringComparison.OrdinalIgnoreCase);}
    Entry owner;
    internal Entry Owner {
        get{
            if(owner==null || owner.Title!=(Aliases??Series) || owner.SubjectId!=SubjectId || owner.Number!=Season.ToString())
                owner=new Entry{Title=Aliases??Series,SubjectId=SubjectId,Number=Season.ToString()};
            return owner;
        }
    }
    public bool Matches(Entry e){
        return Season.ToString()==e.Number && Owner.SameSeason(e);
    }
    public Video Identify(string path){
        var row=Video.Describe(path,Directory);
        if(row==null || row.IsBook)return null;
        row.SetSeries(Series);
        int explicitSeason=Video.GetSeason(Path.GetFileNameWithoutExtension(path));
        if(explicitSeason==0 && Contains(path)){
            var dirs=path.Substring(PathPrefix.Length).Split('\\');
            foreach(string dir in dirs.Take(dirs.Length-1).Reverse()){
                if(!Regex.IsMatch(dir,@"(?i)^(?:S(?:eason[ ._-]*)?\d{1,3}|第\s*[一二三四五六七八九十\d]+\s*[季期])$"))continue;
                explicitSeason=Video.GetSeason(dir);break;
            }
        }
        row.Season=explicitSeason>0?explicitSeason:Season;
        row.CatalogId=row.Season==Season?SubjectId:0;row.OfferedAs=Aliases;
        // An explicit season inside a multi-season pack belongs to that season.
        // Release subdirectories by themselves do not constitute story arcs.
        row.Arc=null;
        if(!String.IsNullOrEmpty(Film) && (row.IsFilm || String.IsNullOrEmpty(row.Extra)))LibraryTitles.SetFilm(row,Film);
        else if(String.IsNullOrEmpty(row.Extra) && Episode>0 && row.Ep<=0)row.Ep=Episode;
        if(row.Version=="未知" && Medium!=null){
            if(Medium.StartsWith("BD"))row.Version="BD";
            else if(Medium.StartsWith("WEB"))row.Version="WEB / TV";
        }
        return row;
    }
}
public partial class Library {
    public List<Delivery> Deliveries=new List<Delivery>();
}

internal static class Intake {
    internal static readonly StringComparer Paths=StringComparer.OrdinalIgnoreCase;
    static readonly Regex OldFolder=new Regex(@"^(.+) - [0-9a-f]{12}$",RegexOptions.IgnoreCase);
    internal static string LegacyTitle(string name){
        var match=OldFolder.Match(name);
        return match.Success?match.Groups[1].Value:null;
    }
    internal static string EpisodeSummary(IEnumerable<int> episodes){
        var sorted=episodes.Distinct().OrderBy(n=>n).ToList();
        var ranges=new List<string>();
        for(int i=0;i<sorted.Count && ranges.Count<=4;i++){
            int first=sorted[i];
            while(i+1<sorted.Count && sorted[i+1]==sorted[i]+1)i++;
            ranges.Add(first.ToString("00")+(first==sorted[i]?"":"–"+sorted[i].ToString("00")));
        }
        return ranges.Count==0?"":" ("+String.Join("、",ranges.Take(4))+(ranges.Count>4?"…":"")+")";
    }
    internal static string SafeName(string name){
        var text=String.Join("_",(name??"").Split(Path.GetInvalidFileNameChars(),StringSplitOptions.RemoveEmptyEntries)).Trim(' ','.');
        if(text.Length==0)throw new IOException("请先选择番剧名称。");
        if(text.Length>64)text=text.Substring(0,Char.IsHighSurrogate(text[63])?63:64).TrimEnd(' ','.');
        if(Regex.IsMatch(text,@"(?i)^(CON|NUL|PRN|AUX|COM\d|LPT\d)(\.|$)"))text="_"+text;
        return text;
    }
    internal static string Folder(Library db,Entry e){
        return FolderFor(db,db.DeliveryIdentity(e));
    }
    static string FolderFor(Library db,Entry e){
        var root=db.DownloadPath;
        if(String.IsNullOrWhiteSpace(root) || !Regex.IsMatch(root,@"^[a-zA-Z]:\\") || !Directory.Exists(Path.GetPathRoot(root)))
            throw new IOException("下载盘未连接，请到下载页选择可用目录。");
        root=Path.GetFullPath(root).TrimEnd('\\')+"\\";
        // Old clients saved one hash-suffixed directory per torrent. Keep those
        // jobs intact, but never let one pick the destination for new episodes.
        var prior=db.Deliveries.FirstOrDefault(j=>j.Matches(e) && !String.IsNullOrEmpty(j.Directory) &&
            j.Directory.StartsWith(root,StringComparison.OrdinalIgnoreCase) && j.Directory.Length>root.Length &&
            LegacyTitle(j.Directory.Substring(root.Length).Split('\\')[0])==null);
        if(prior!=null)return prior.Directory;
        var keys=db.SeriesKeys(e);
        var existing=db.Inventory.FirstOrDefault(v=>!v.IsBook && keys.Contains(v.Key) && v.FileName.StartsWith(root,StringComparison.OrdinalIgnoreCase)
            && LegacyTitle(v.FileName.Substring(root.Length).Split('\\')[0])==null);
        var local=existing??db.Inventory.FirstOrDefault(v=>!v.IsBook && keys.Contains(v.Key));
        string sub=SafeName(Entry.BaseTitle(local==null?e.DisplayTitle:local.Series,e.Number));
        // Respect an already named folder even before its first completed episode.
        if(existing==null && !Directory.Exists(Path.Combine(root,sub))){
            foreach(var alias in e.Names.Where(n=>Entry.Norm(n).Length>0)){
                var candidate=SafeName(Entry.BaseTitle(alias,e.Number));
                if(Directory.Exists(Path.Combine(root,candidate))){sub=candidate;break;}
            }
        }
        if(existing!=null){
            var bits=existing.FileName.Substring(root.Length).Split('\\');
            if(bits.Length>1 && keys.Contains(Entry.Norm(bits[0])))sub=bits[0];
        }
        var dir=keys.Contains(Entry.Norm(new DirectoryInfo(root).Name)) && root.Length>3?
            root.TrimEnd('\\'):Path.Combine(root,sub);
        int season=int.Parse(Entry.Num(e.Number,false));
        var prefix=dir+"\\";
        var known=db.Inventory.FirstOrDefault(v=>!v.IsBook && Math.Max(1,v.Season)==season &&
            v.FileName.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) && v.FileName.Substring(prefix.Length).Contains("\\"));
        if(known!=null){
            var section=known.FileName.Substring(prefix.Length).Split('\\')[0];
            if(Video.GetSeason(section)==season && !section.StartsWith("[") && !section.StartsWith("【"))return Path.Combine(dir,section);
        }
        foreach(var section in new[]{"第 "+season+" 季","第"+season+"季","S"+season.ToString("00"),"Season "+season.ToString("00")})
            if(Directory.Exists(Path.Combine(dir,section)))return Path.Combine(dir,section);
        return season<=1?dir:Path.Combine(dir,"第 "+season+" 季");
    }
    internal static void CheckPath(string path){
        for(var dir=new DirectoryInfo(path);dir!=null;dir=dir.Parent){
            if(dir.Exists && (dir.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("下载路径含目录链接，请选择常规文件夹。");
            if(File.Exists(dir.FullName))throw new IOException("下载目录与已有文件重名。");
        }
    }
    internal static Delivery Plan(Library db,Entry owner,Hit h,Torrent t,int episode=0){
        var hash=Hit.Digest(h.Magnet);
        if(hash==null || t!=null && hash!=t.Hash)throw new InvalidDataException("资源标识不一致。");
        if(owner==null || owner.Novel)throw new InvalidDataException("请先选择番剧和季度。");
        int season=int.Parse(Entry.Num(owner.Number,false));
        if(Regex.IsMatch(h.SeasonLabel,@"^S\d+$") && Video.GetSeason(h.SeasonLabel)!=season)
            throw new InvalidDataException("资源的季号与选中的番剧不同，已停止提交。");
        string film=owner.Labels!=null && owner.Labels.Format=="剧场版"?owner.DisplayTitle:null;
        owner=db.DeliveryIdentity(owner);
        var directory=FolderFor(db,owner);
        CheckPath(directory);
        var aliases=db.SeriesKeys(owner);
        var prior=db.Deliveries.FirstOrDefault(j=>j.Matches(owner));
        var local=db.Inventory.FirstOrDefault(v=>!v.IsBook && aliases.Contains(v.Key));
        var job=new Delivery{Hash=hash,Series=local!=null?local.Series:prior==null?owner.DisplayTitle:prior.Series,
            Aliases=owner.Title,SubjectId=owner.SubjectId,Directory=directory,Group=h.Group,Medium=h.Medium,Season=season,
            Film=film,Episode=film!=null?0:episode>0?episode:Math.Max(0,h.SingleNo),Submitted=DateTime.UtcNow.Ticks};
        if(t!=null){
            var main=t.Files.Where(p=>p.Main).ToList();
            if(main.Count>1)job.Episode=0;
            if(main.Count==1 && job.Episode>0){
                var leaf=Path.GetFileNameWithoutExtension(main[0].Name);
                var labelled=Video.MarkedEpisode(leaf);
                var explicitSeason=Video.GetSeason(leaf);
                int number;
                if(explicitSeason>0 && explicitSeason!=season ||
                    labelled.Success && !labelled.Groups[2].Success && int.TryParse(labelled.Groups[1].Value,out number) && number!=job.Episode)
                    throw new InvalidDataException("正片文件与选中的季或集数不符，已停止提交。");
            }
            foreach(var part in t.Files){
                var relative=t.Relative(part);
                var path=Path.GetFullPath(Path.Combine(directory,relative));
                if(!job.Contains(path) || File.Exists(path) || Directory.Exists(path))
                    throw new IOException("目标已存在，未覆盖。请检查 "+path);
                if(db.Deliveries.Any(j=>Paths.Equals(directory,j.Directory) && j.Hash!=hash && j.Names.Contains(relative,Paths)))
                    throw new IOException("同名文件已在其他任务中，未重复提交。");
                if(part.Kind=="视频")job.Names.Add(relative);
            }
        }
        return job;
    }
    internal static bool Restore(Library db){
        bool changed=false;
        if(String.IsNullOrWhiteSpace(db.DownloadPath))return false;
        var prefix=db.DownloadPath.TrimEnd('\\')+"\\";
        foreach(var v in db.Inventory){
            if(!v.FileName.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))continue;
            var bits=v.FileName.Substring(prefix.Length).Split('\\');
            var old=bits.Length>1?LegacyTitle(bits[0]):null;
            if(old==null && !Paths.Equals(v.Series,Path.GetFileName(prefix.TrimEnd('\\'))))continue;
            var updated=Video.Describe(v.FileName,prefix);
            if(updated==null)continue;
            if(old!=null)updated.SetSeries(old);
            if(v.Series==updated.Series && v.Season==updated.Season && v.Ep==updated.Ep && v.Extra==updated.Extra && v.Arc==updated.Arc)continue;
            v.SetSeries(updated.Series);v.Season=updated.Season;v.Arc=updated.Arc;v.Ep=updated.Ep;v.Extra=updated.Extra;
            changed=true;
        }
        if(changed)foreach(var item in db.Items)item.Owned=Video.Summary(db.Inventory,item);
        return changed;
    }
    internal static List<Video> ClassifyScan(Library db,IEnumerable<Video> rows){
        var result=new List<Video>();
        var root=(db.DownloadPath??"").TrimEnd('\\')+"\\";
        var indexed=new HashSet<string>(db.Inventory.Concat(db.RemovedWorks.SelectMany(w=>w.Rows)).Select(v=>v.FileName),Paths);
        foreach(var row in rows){
            var file=row.FileName;
            var job=row.IsBook?null:db.Deliveries.FirstOrDefault(j=>j.Indexed.Contains(file,Paths));
            if(job!=null){result.Add(KeepHeader(job.Identify(file),row));continue;}
            if(!row.IsBook && db.Deliveries.Any(j=>!j.Imported && j.Contains(file) &&
                (j.Names.Count==0?!indexed.Contains(file) && (j.Episode<=0 || row.Ep<=0 || row.Ep==j.Episode):
                 j.Names.Contains(file.Substring(j.PathPrefix.Length),Paths))))continue;
            if(file.StartsWith(root,StringComparison.OrdinalIgnoreCase)){
                var parsed=Video.Describe(file,root);
                if(parsed==null)continue;
                parsed.VolumeHints=row.VolumeHints;
                result.Add(KeepHeader(parsed,row));
            }else result.Add(row);
        }
        return result;
    }
    static Video KeepHeader(Video parsed,Video scanned){
        if(parsed==null)return scanned;
        parsed.DurationSeconds=scanned.DurationSeconds;
        if(scanned.IsFilm && !parsed.IsFilm && parsed.Extra==null && parsed.Ep==0)
            LibraryTitles.SetFilm(parsed,scanned.MovieName);
        return parsed;
    }
}
