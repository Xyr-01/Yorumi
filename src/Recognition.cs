using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

// Windows-style numeric runs, with a stable Chinese collation even on an English system.
internal sealed class NaturalOrder : IComparer<string> {
    internal static readonly NaturalOrder Instance=new NaturalOrder();
    static readonly CompareInfo Culture=CultureInfo.GetCultureInfo("zh-CN").CompareInfo;
    static bool Digit(char c){return c>='0' && c<='9';}
    public int Compare(string a,string b){
        if(a==b)return 0;
        if(a==null || b==null)return a==null?-1:1;
        int i=0,j=0;
        while(i<a.Length && j<b.Length){
            bool num=Digit(a[i]);
            if(num!=Digit(b[j]))return num?-1:1;
            int x=i,y=j;
            while(i<a.Length && Digit(a[i])==num)i++;
            while(j<b.Length && Digit(b[j])==num)j++;
            if(num){
                while(x<i && a[x]=='0')x++;
                while(y<j && b[y]=='0')y++;
                if(i-x!=j-y)return (i-x).CompareTo(j-y);
            }
            int cmp=num?String.CompareOrdinal(a,x,b,y,i-x):Culture.Compare(a,x,i-x,b,y,j-y,CompareOptions.IgnoreCase);
            if(cmp!=0)return cmp;
        }
        int tail=(a.Length-i).CompareTo(b.Length-j);
        return tail!=0?tail:String.CompareOrdinal(a,b);
    }
}

public partial class Video {
    // Only set when transforming a release's absolute episode number. File names stay intact.
    public int OriginalEp;
    public bool ShouldSerializeOriginalEp(){return OriginalEp>0;}
    public int DurationSeconds;
    public bool ShouldSerializeDurationSeconds(){return DurationSeconds>0;}
    public string MovieName {get{return IsFilm && Extra.StartsWith("剧场版：")?Extra.Substring(4):"";}}
    internal int ReleaseNumber {get{return OriginalEp>0?OriginalEp:Ep;}}
}

internal static class MediaRecognition {
    internal static bool SystemFolder(string path){
        string name=Path.GetFileName(path.TrimEnd('\\','/'));
        return name.Equals("$RECYCLE.BIN",StringComparison.OrdinalIgnoreCase) ||
            name.Equals("System Volume Information",StringComparison.OrdinalIgnoreCase) ||
            name.Equals("RECYCLER",StringComparison.OrdinalIgnoreCase);
    }
    static readonly Regex Scope=new Regex(@"(?i)(?:^|[\\/])(?:\$RECYCLE\.BIN|RECYCLER|System Volume Information)[\\/]");
    // Older indices have already been edited. Repair only derived fields, never delete or rename a media file.
    internal static bool Repair(Library db){
        bool changed=db.Inventory.RemoveAll(v=>v.FileName!=null && Scope.IsMatch(v.FileName))>0;
        var edits=db.Edits.ToDictionary(e=>e.FileName,Intake.Paths);
        foreach(var row in db.Inventory.Where(v=>!v.IsBook && !String.IsNullOrWhiteSpace(v.FileName))){
            FileEdit edit;edits.TryGetValue(row.FileName,out edit);
            if((edit==null || edit.Source==null) && (row.Version==null || row.Version=="未知" ||
                row.Version!="BD" && Video.Vcb.IsMatch(row.Leaf+"\\"+(row.Arc??Path.GetDirectoryName(row.FileName))))){
                string medium=Video.LocalMedium(row.Leaf,row.Arc??Path.GetFileName(Path.GetDirectoryName(row.FileName)));
                if(medium!="未知" && medium!=row.Version){row.Version=medium;changed=true;}
            }
            if(edit!=null && (edit.Episode>0 || !String.IsNullOrEmpty(edit.Film)))continue;
            if(row.Ep>0 && row.OriginalEp==0 && row.CatalogId==0 && row.Extra==null &&
                Video.Checksum.Matches(row.Leaf).Cast<Match>().Any(m=>Regex.IsMatch(m.Value,@"(?i)e0*"+row.Ep+"$"))){
                var clean=Video.Describe(row.FileName,Video.RootOf(row.FileName)??db.DownloadPath);
                if(clean!=null && clean.Extra==null && clean.Ep!=row.Ep){
                    row.Ep=clean.Ep;changed=true;
                }
            }
            if(row.Ep>0 || row.Extra!=null && !row.IsFilm && row.Extra!="特别篇 / 电影")continue;
            var old=row.Extra;
            bool mixed=LibraryTitles.MixedPackage.IsMatch(row.Arc??"");
            bool badFilm=row.IsFilm && (mixed || row.MovieName=="" || Regex.IsMatch(row.MovieName,@"(?i)^[\[\(]|[0-9a-f]{8}\)$|^\d{4} E\d+$"));
            if(old!=null && !badFilm && row.Extra!="特别篇 / 电影")continue;
            var updated=Video.Describe(row.FileName,Video.RootOf(row.FileName)??db.DownloadPath);
            if(updated==null || updated.IsBook)continue;
            if(row.Season==0 && updated.Season>0){row.Season=updated.Season;changed=true;}
            row.Ep=updated.Ep;
            row.Extra=updated.Extra;
            if(row.IsFilm || badFilm && !mixed){
                row.Extra=null;
                LibraryTitles.Identify(row,row.Arc);
                if(!row.IsFilm)LibraryTitles.SetFilm(row,row.Series);
            }else if(row.Extra==null)LibraryTitles.Identify(row,row.Arc);
            if(row.Extra!=old || row.Ep>0)changed=true;
        }
        return changed;
    }

    static bool Yuukaku(Video v){
        return (v.Key=="鬼灭之刃" || v.Key=="鬼滅の刃" || v.Key=="鬼滅之刃" || v.Key=="kimetsunoyaiba" ||
             Regex.IsMatch(v.Leaf,@"(?i)Kimetsu[ ._-]+no[ ._-]+Yaiba")) &&
             (Regex.IsMatch(v.Arc+" "+v.Leaf,@"(?i)游郭|遊郭|Yu+ka[kt]u|Entertainment District") || v.Season==2);
    }
    // Never subtract the lowest present file blindly. Missing initial episodes must remain missing.
    // Decide from the preceding season's run, known totals, or an identified arc.
    internal static bool Normalize(Library db){
        var edits=new HashSet<string>(db.Edits.Where(e=>e.Episode>0 || !String.IsNullOrEmpty(e.Film)).Select(e=>e.FileName),Intake.Paths);
        bool changed=false;
        foreach(var show in db.Inventory.Where(r=>!r.IsBook && String.IsNullOrEmpty(r.Extra) && r.Ep>0)
            .GroupBy(r=>r.Key)){
            int previous=0,through=0;
            foreach(var season in show.GroupBy(v=>Math.Max(1,v.Season)).OrderBy(g=>g.Key)){
                int n=season.Key;
                var ordered=season.Select(x=>x.ReleaseNumber).Distinct().OrderBy(x=>x).ToArray();
                int start=ordered[0],last=ordered[ordered.Length-1];
                int total=db.Items.Where(e=>!e.Novel && e.Number==n.ToString() && e.Total>0 && season.First().MatchesSeries(e))
                    .Select(e=>e.Total).DefaultIfEmpty().Max();
                int offset=0;
                if(n>1){
                    var historical=season.Where(v=>v.OriginalEp>0 && v.OriginalEp>v.Ep).Select(v=>v.OriginalEp-v.Ep).Distinct().ToArray();
                    if(historical.Length==1)offset=historical[0];
                    else if(previous==n-1 && through>=3 && start>through &&
                        (start==through+1 || total>0 && last>total && last<=through+total))offset=through;
                    else if(previous==n-1 && through>=3 && start==1 && ordered.Contains(through+1) &&
                        total>0 && total<=through && last<=through+total)offset=through;
                }
                foreach(var row in season){
                    if(edits.Contains(row.FileName))continue;
                    int raw=row.ReleaseNumber;
                    int shift=n==2 && raw>=34 && raw<=44 && Yuukaku(row)?33:offset;
                    if(shift<=0 || raw<=shift)continue;
                    if(row.OriginalEp==raw && row.Ep==raw-shift)continue;
                    row.OriginalEp=raw;row.Ep=raw-shift;changed=true;
                }
                int high=season.Max(v=>v.Ep);
                if(through==0 || n!=previous+1 || season.Any(v=>v.OriginalEp>0))through=last;
                else through+=high;
                previous=n;
            }
        }
        return changed;
    }
}
