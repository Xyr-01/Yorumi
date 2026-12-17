using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

public partial class Hit {
    public int? Seeders,Leechers;
    public string SeedSource;
    public bool Private;
    public string RangeLabel {get{return (Episode??"").Split('·').Last().Trim();}}
    public string SeasonLabel {get{return (Episode??"").Contains("·")?Episode.Split('·')[0].Trim():"";}}
    public string SeedText {get{return Seeders.HasValue?Seeders.Value.ToString():"未知";}}
    public string SeedInfo {get{
        return Seeders.HasValue?((SeedSource??Source)+" · 做种 "+SeedText+(Leechers.HasValue?" · 下载中 "+Leechers:"")+"，以站点上报为准"):
            "此来源没有上报做种人数。";
    }}
    public int AvailabilityRank {get{return Seeders>0?2:Seeders.HasValue?0:1;}}
    public static int? CountOf(string value){
        int count;
        return int.TryParse(value,out count) && count>=0?(int?)count:null;
    }
    public static string Digest(string text){
        if(String.IsNullOrWhiteSpace(text))return null;
        var m=Regex.Match(text.Trim(),@"(?i)^(?:magnet:\?xt=urn:btih:)?([a-z0-9]{32}|[a-f0-9]{40})(?:&[^ \r\n]*)?$");
        return m.Success?global::Source.HexHash(m.Groups[1].Value):null;
    }
    public static string Link(string text){
        string hex=Digest(text);
        return hex==null?null:"magnet:?xt=urn:btih:"+hex;
    }
    // Sharing an HTML catalog page does not identify a torrent. Preserve URL path case.
    public string HashKey {get{return Link(Magnet)??Torrent??Url??Title;}}
    public string ChoiceKey {get{return HashKey;}}
    internal string CacheKey {get{return Torrent??HashKey;}}
    internal static void MergeHealth(IEnumerable<Hit> hits){
        foreach(var group in hits.Where(h=>h.CanDownload).GroupBy(x=>x.HashKey)){
            var best=group.Where(h=>h.Seeders.HasValue).OrderByDescending(h=>h.Seeders).FirstOrDefault();
            bool restricted=group.Any(x=>x.Private);
            var sizes=group.Where(x=>x.Bytes>1 && Digest(x.Magnet)!=null).Select(x=>x.Bytes).Distinct().Take(2).ToList();
            foreach(var h in group){
                if(restricted)h.Private=true;
                if(h.Bytes<=1 && sizes.Count==1 && Digest(h.Magnet)!=null){h.Bytes=sizes[0];h.Notify();}
                if(best==null || h.Seeders==best.Seeders)continue;
                h.Seeders=best.Seeders;h.Leechers=best.Leechers;h.SeedSource=best.SeedSource??best.Source;
                h.Notify();
            }
        }
    }
    public static IOrderedEnumerable<Hit> ActiveFirst(IEnumerable<Hit> hits){
        return hits.OrderByDescending(h=>h.CanDownload).ThenByDescending(h=>h.AvailabilityRank)
            .ThenByDescending(h=>h.Seeders).ThenByDescending(h=>h.Passed).ThenByDescending(h=>h.Rank).ThenByDescending(h=>h.Date);
    }
}
