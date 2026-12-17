using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

partial class Tests {
    static void RouteTests(){
        string a=new string('a',40),b=new string('b',40);
        var row=new Hit{Magnet=Hit.Link(a),Episode="S2 · 01",Title="A"};
        var mirror=new Hit{Magnet=Hit.Link(a.ToUpperInvariant()),Episode="S2 · 01"};
        var alt=new Hit{Magnet=Hit.Link(b),Episode="S2 · 1",Title="B"};
        alt.External=true;alt.Resolution="1080p";
        var later=new Hit{Episode="S2 · 11"};
        var batch=new Hit{Episode="S2 · 01–12"};
        var compact=Hit.ByEpisode(new List<Hit>{later,row,batch,alt},null);
        Assert(compact.SequenceEqual(new[]{alt,later,batch}) && alt.VersionHint.Contains("2 个版本") && alt.MatchesRelease("第 1 集",1,2) && !batch.MatchesRelease("第 1 集",0,0) && !later.MatchesRelease("第 1 集",0,0),"compact singles by season, sort numerically and keep batches separate");
        Assert(Hit.IsAlternative(row,alt) && !Hit.IsAlternative(row,mirror) &&
            !Hit.IsAlternative(row,new Hit{Magnet=Hit.Link(b),Episode="S2 · 02"}) &&
            !Hit.IsAlternative(row,new Hit{Magnet=Hit.Link(b),Episode="S1 · 01"}) &&
            !Hit.IsAlternative(row,new Hit{Magnet=Hit.Link(b),Episode="S2 · 01–12"}),"switching release preserves episode and excludes same hash, other season and batches");
        var unknown=new Hit{Torrent="https://example.invalid/cache",Episode="S2 · 1"};
        bool refused=false;
        App.ValidateChoice(unknown,row);unknown.Magnet=mirror.Magnet;
        try{App.ValidateChoice(unknown,row);}catch(InvalidDataException){refused=true;}
        Assert(refused,"recheck resolved hash before handoff after switching release");
        int calls=0;bool valid=true;
        const string token="offline-fixture-only";
        var api=new TorBox((method,url,key,mime,data)=>{
            calls++;valid&=key==token && url.StartsWith("https://api.torbox.app/v1/api/torrents/") && !url.Contains(token);
            if(method=="GET"){
                valid&=data==null && url.EndsWith("format=list&hash="+a);
                return "{\"success\":true,\"data\":[{\"hash\":\""+a+"\",\"size\":800,\"name\":\"sample\"}]}";
            }
            var payload=Encoding.UTF8.GetString(data);
            valid&=method=="POST" && url.EndsWith("/createtorrent") && mime.StartsWith("multipart/form-data; boundary=") &&
                payload.Contains("name=\"magnet\"\r\n\r\n"+row.Magnet) && payload.Contains("name=\"add_only_if_cached\"\r\n\r\ntrue") &&
                !payload.Contains(token);
            return "{\"success\":true,\"data\":{\"hash\":\""+a+"\",\"torrent_id\":25}}";
        });
        var cached=api.Check(row,token);
        Assert(calls==1 && cached.size==800 && valid,"TorBox cache lookup is distinct from submission");
        bool rejected=false;
        try{api.AddCached(alt,cached,token);}catch(InvalidOperationException){rejected=true;}
        Assert(rejected && calls==1 && api.AddCached(row,cached,token)==25 && calls==2 && valid,"cache-only TorBox request bound to current hash");
        row.Private=true;rejected=false;
        try{api.Check(row,token);}catch(InvalidOperationException){rejected=true;}
        Assert(rejected && calls==2,"private torrent never sent to a cache API");
        row.Private=false;
        var miss=new TorBox((method,url,key,mime,data)=>"{\"success\":true,\"data\":[]}");
        Assert(miss.Check(row,token)==null,"cache miss does not submit");
        var response=QB.Parse("[{\"state\":\"stalledDL\",\"num_complete\":-1,\"num_seeds\":0,\"isPrivate\":true},{\"state\":\"downloading\",\"num_complete\":8,\"num_seeds\":2}]");
        Assert(response[0].Private && response[0].Seeds=="0 / —" && response[1].Seeds=="2 / 8","qBittorrent separates connected, total, private and unknown data");
        var app=Isolated();
        app.UI<ComboBox>("ManualRoute").SelectedIndex=1;
        Assert(app.db.ManualRoute==1 && !app.db.Auto,"manual handoff preference leaves automatic rules alone");
        var e=new Entry{Title="星河",Number="3"};
        var first=WebSample(e,"01");first.Url="https://example.invalid/1";first.Magnet=Hit.Link(a);
        var second=WebSample(e,"01","其他组");second.Url="https://example.invalid/2";second.Magnet=Hit.Link(b);
        var third=WebSample(e,"02","其他组");third.Url="https://example.invalid/3";
        app.ShowReleases(e,new List<Hit>{first,second,third});
        Assert(app.UI<DataGrid>("Results").Items.Count==2,"default view shows two distinct episodes");
        app.UI<ComboBox>("EpisodeFilter").SelectedItem="第 1 集";
        Assert(app.UI<DataGrid>("Results").Items.Count==2 && !app.UI<DataGrid>("Results").Items.Contains(third),"episode filter expands every matching group");
        app.UI<DataGrid>("Results").SelectedItem=first;
        Press(app,"SwapRelease");
        Assert(app.UI<DataGrid>("Results").Items.Cast<Hit>().Single()==second && app.db.History.Count==0,"switch is a filter, no automatic handoff");
        Press(app,"AllReleases");
        Assert(app.UI<DataGrid>("Results").Items.Count==3,"return from alternative filter");
        var args=Environment.GetCommandLineArgs();
        if(!args.Contains("--render"))return;
        app.win.WindowState=System.Windows.WindowState.Normal;app.win.Opacity=0;app.win.ShowActivated=false;app.win.ShowInTaskbar=false;
        app.win.Show();
        WaitFor(()=>app.UI<Button>("MoreDownload").IsLoaded,3);
        Press(app,"MoreDownload");
        Assert(app.UI<Popup>("DownloadMenu").IsOpen,"download route menu opens");
        Press(app,"UseTorBox");
        Assert(app.UI<Popup>("CloudMenu").IsOpen && !app.UI<Popup>("DownloadMenu").IsOpen && !app.UI<Button>("CloudAdd").IsEnabled,"only TorBox dialog open, adding disabled");
        app.UI<PasswordBox>("CloudKey").Password=token;
        Press(app,"CloudClose");
        WaitFor(()=>!app.UI<Popup>("CloudMenu").IsOpen && app.UI<PasswordBox>("CloudKey").Password=="",2);
        Assert(app.UI<PasswordBox>("CloudKey").Password=="","closing cache dialog clears its key");
        app.win.Close();
    }
}
