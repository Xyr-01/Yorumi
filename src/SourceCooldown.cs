using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;

// Back off only the host that returned 429. Never sleep a gallery or search worker.
internal sealed class SourceCooldown {
    readonly Dictionary<string,DateTime> blocked=new Dictionary<string,DateTime>(StringComparer.OrdinalIgnoreCase);
    internal static DateTime ResumeTime(string header,DateTime now){
        int seconds;DateTimeOffset deadline;
        if(int.TryParse(header,NumberStyles.None,CultureInfo.InvariantCulture,out seconds))
            return now.AddSeconds(Math.Max(1,seconds));
        if(DateTimeOffset.TryParseExact(header,"r",CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out deadline) &&
            deadline.UtcDateTime>now)return deadline.UtcDateTime;
        return now.AddMinutes(5);
    }
    internal void Pause(string host,string header,DateTime now){
        DateTime resume=ResumeTime(header,now);
        lock(blocked){
            DateTime prior;
            if(!blocked.TryGetValue(host,out prior) || resume>prior)blocked[host]=resume;
        }
    }
    internal DateTime Until(string host){
        lock(blocked){
            DateTime value;
            return blocked.TryGetValue(host,out value)?value:DateTime.MinValue;
        }
    }
    internal void Check(string host,DateTime now){
        DateTime until;
        lock(blocked){
            if(!blocked.TryGetValue(host,out until))return;
            if(until<=now){blocked.Remove(host);return;}
        }
        throw new WebException("站点限流，已跳过。"+until.ToLocalTime().ToString("MM-dd HH:mm:ss")+" 后可重试。");
    }
}
