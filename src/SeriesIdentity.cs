using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

public partial class Entry {
    static readonly Regex Suffix=new Regex(@"(?i)(?:\s*第\s*[一二三四五六七八九十\d]+\s*[季期]|\s+S(?:eason[ ._-]*)?\d{1,3}|\s+\d+(?:st|nd|rd|th) Season)$");
    internal static string BaseTitle(string name,string number){
        // Only strip an explicit season suffix that agrees with the selected season.
        var tail=Suffix.Match(name);
        if(!tail.Success || Video.GetSeason(tail.Value).ToString()!=number)return name;
        var root=name.Substring(0,tail.Index).TrimEnd(' ','-','·','_');
        return Norm(root).Length>0?root:name;
    }
    string keyedTitle,keyedSeason;
    bool keyedBook;
    HashSet<string> localKeys;
    internal HashSet<string> LocalKeys {
        get{
            if(localKeys==null || keyedTitle!=Title || keyedSeason!=Number || keyedBook!=Novel){
                keyedTitle=Title;keyedSeason=Number;keyedBook=Novel;
                var names=Names;
                localKeys=new HashSet<string>(names.Select(Norm));
                if(!Novel)foreach(var name in names)localKeys.Add(Norm(BaseTitle(name,Number)));
                if(!Novel)LibraryTitles.Expand(localKeys);
                localKeys.Remove("");
            }
            return localKeys;
        }
    }
    internal bool SameSeason(Entry other){
        if(other==null || Novel || other.Novel || Number!=other.Number)return false;
        if(SubjectId>0 && other.SubjectId>0)return SubjectId==other.SubjectId;
        return LocalKeys.Overlaps(other.LocalKeys);
    }
}

public partial class Video {
    // Only completed application deliveries have an associated catalogue record.
    public string OfferedAs;
    [System.ComponentModel.DefaultValue(0)]
    public int CatalogId;
    string[] offeredKeys;
    internal bool MatchesSeries(Entry entry){
        if(IsBook!=entry.Novel)return false;
        if(CatalogId>0 && entry.SubjectId>0 && Math.Max(1,Season).ToString()==entry.Number)
            return CatalogId==entry.SubjectId;
        if(entry.LocalKeys.Contains(Key))return true;
        if(IsBook || String.IsNullOrWhiteSpace(OfferedAs))return false;
        if(offeredKeys==null)offeredKeys=new Entry{Title=OfferedAs,Number=Math.Max(1,Season).ToString()}.LocalKeys.ToArray();
        return entry.LocalKeys.Overlaps(offeredKeys);
    }
}
public partial class Work {
    internal bool MatchesSeries(Entry entry){
        if(Rows.Count==0 || entry.Novel!=Novel)return false;
        if(entry.LocalKeys.Contains(Rows[0].Key))return true;
        return Rows.Any(v=>v.OfferedAs!=null && v.MatchesSeries(entry));
    }
}
public partial class Library {
    // An explicit subject wins. Without one, only exact, unambiguous aliases
    // from a subscription, bookmark or previous delivery may connect titles.
    internal Entry DeliveryIdentity(Entry original){
        var candidates=Items.Concat(Marks.Select(m=>m.Series))
            .Where(original.SameSeason).ToList();
        var jobs=Deliveries.Where(x=>x.Matches(original)).ToList();
        var ids=candidates.Select(e=>e.SubjectId).Concat(jobs.Select(j=>j.SubjectId))
            .Concat(new[]{original.SubjectId}).Where(id=>id>0).Distinct().ToList();
        if(ids.Count>1)throw new InvalidOperationException("有多个同名条目，请先选择对应的 Bangumi 作品。");
        var prior=jobs.FirstOrDefault();
        var preferred=candidates.Concat(new[]{original}).OrderByDescending(c=>c.SubjectId>0)
            .ThenByDescending(c=>c.Names.Length).First();
        string title=prior!=null?prior.Series:preferred.DisplayTitle;
        string root=Entry.BaseTitle(title,original.Number);
        var names=new[]{root}.Concat(original.Names).Concat(candidates.SelectMany(c=>c.Names))
            .Concat(jobs.SelectMany(d=>d.Owner.Names)).Distinct();
        return new Entry{Title=String.Join(" | ",names),Number=original.Number,SubjectId=ids.FirstOrDefault()};
    }
}
