using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

partial class Tests {
    sealed class InterruptedOpds : MemoryStream {
        internal InterruptedOpds(byte[] data):base(data){}
        public override int Read(byte[] buffer,int offset,int count){
            if(Position>0)throw new IOException("Interrupted response");
            return base.Read(buffer,offset,Math.Min(721,count));
        }
    }
    static void OpdsTransferTests(){
        const string prepare="https://opds.wol.moe/zh_CN/epub/42.epub";
        const string ready="https://opds-epub.wol.moe/42_zh_CN_abc123.epub";
        string folder=Directory.CreateDirectory("build/opds-transfer-"+Guid.NewGuid().ToString("N")).FullName;
        string dest=Path.Combine(folder,"邮局来信 第2卷.epub");
        var book=new EpubFile{OpdsId="42",OpdsScript="zh_CN",Title="邮局来信",OpdsAuthor="林云",Volume="2",Url="https://invalid.test/"};
        var bytes=OpdsSample();
        Func<OpdsTransfer.Reply> data=()=>new OpdsTransfer.Reply{
            Code=200,Body=new MemoryStream(bytes),Size=bytes.Length,Mime="application/epub+zip; charset=binary"};
        var calls=new List<string>();
        var waits=new List<int>();
        var messages=new List<string>();
        long received=0;
        long offset=0;
        string validator=null;
        var cooldown=new SourceCooldown();
        Func<string,OpdsTransfer.Reply> respond=null;
        Action<CancellationToken,Action<long,long>> run=(token,progress)=>{
            calls.Clear();waits.Clear();messages.Clear();
            OpdsTransfer.Transfer(book,dest,token,progress,messages.Add,
                (url,start,tag,cancel)=>{calls.Add(url);offset=start;validator=tag;return respond(url);},(ms,cancel)=>waits.Add(ms),cooldown);
        };
        Func<bool> clean=()=>!Directory.EnumerateFiles(folder,"*.part").Any();
        Func<bool> rejected=()=>{
            try{run(CancellationToken.None,null);}
            catch(InvalidDataException){return clean() && !File.Exists(dest);}
            catch(IOException){return clean() && !File.Exists(dest);}
            return false;
        };
        respond=url=>{
            if(calls.Count==1)return new OpdsTransfer.Reply{Code=502};
            if(calls.Count==2)return new OpdsTransfer.Reply{Code=202,RetryAfter="6"};
            if(calls.Count==3)return new OpdsTransfer.Reply{Code=202};
            if(calls.Count==4)return new OpdsTransfer.Reply{Code=303,Location=ready};
            return data();
        };
        run(CancellationToken.None,(n,total)=>received=n);
        Assert(calls.SequenceEqual(new[]{prepare,prepare,prepare,prepare,ready}) &&
            waits.SequenceEqual(new[]{1800,6000,8000}) && messages.Any(s=>s.Contains("打包")) &&
            received==bytes.Length && new FileInfo(dest).Length>0 && clean(),
            "OPDS bounds initial retry, waits for packaging and exports the selected volume");
        var saved=File.ReadAllBytes(dest);
        bool exists=false;
        try{run(CancellationToken.None,null);}catch(IOException){exists=true;}
        Assert(exists && calls.Count==0 && saved.SequenceEqual(File.ReadAllBytes(dest)) && clean(),"OPDS refuses to overwrite before contacting the provider");
        File.Delete(dest);
        foreach(string wrong in new[]{"https://invalid.test/book.epub",ready.Replace("42_","41_"),ready.Replace("zh_CN","zh_TW"),
            ready.Replace("https:","http:"),ready.Replace("abc123","../../x"),ready+"?edit=1",ready+"#part",ready+"\n"}){
            respond=url=>new OpdsTransfer.Reply{Code=302,Location=wrong};
            Assert(rejected() && calls.Count==1,"OPDS rejects a mismatched or noncanonical redirect");
        }
        book.OpdsId="42/../1";
        Assert(rejected() && calls.Count==0,"OPDS rejects a malformed book ID locally");
        book.OpdsId="42";book.OpdsScript="zh_TW";
        respond=url=>new OpdsTransfer.Reply{Code=202};
        Assert(rejected() && calls.Count<=15 && calls.All(s=>s==prepare.Replace("zh_CN","zh_TW")) &&
            waits.Sum()<=200000 && waits.Max()==20000,"OPDS packaging deadline keeps the selected script");
        using(var cancel=new CancellationTokenSource()){
            bool stopped=false;
            int requests=0;
            try{
                OpdsTransfer.Transfer(book,dest,cancel.Token,null,null,
                    (url,start,tag,token)=>{requests++;return new OpdsTransfer.Reply{Code=202};},
                    (ms,token)=>cancel.Cancel(),cooldown);
            }catch(OperationCanceledException){stopped=true;}
            Assert(stopped && requests==1 && clean() && !File.Exists(dest),"OPDS cancellation while packaging prevents further requests");
        }
        book.Volume=null;bytes=OpdsSample("zh_TW");
        respond=url=>calls.Count==1?new OpdsTransfer.Reply{Code=302,Location=ready.Replace("zh_CN","zh_TW")}:data();
        run(CancellationToken.None,null);
        Assert(book.Contents=="1,2,2.5" && File.ReadAllBytes(dest).SequenceEqual(bytes) && clean() &&
            calls.SequenceEqual(new[]{prepare.Replace("zh_CN","zh_TW"),ready.Replace("zh_CN","zh_TW")}),
            "OPDS traditional collection retains all original contents and its own hints");
        File.Delete(dest);
        book.Volume="2";bytes=OpdsSample();
        book.OpdsScript="zh_CN";
        foreach(int code in new[]{429,503,403,404}){
            respond=url=>new OpdsTransfer.Reply{Code=code};
            Assert(rejected() && calls.Count==1 && waits.Count==0,"OPDS stops on HTTP "+code+" without retry");
            if(code==429){
                Assert(rejected() && calls.Count==0 && cooldown.Until("opds.wol.moe")>DateTime.UtcNow,
                    "OPDS honors the provider cooldown on a second attempt");
                cooldown=new SourceCooldown();
            }
        }
        foreach(var change in new Action<OpdsTransfer.Reply>[]{
            r=>r.Code=206,r=>r.Code=502,r=>r.Size=-1,r=>r.Size++,r=>r.Size--,r=>r.Size=512L*1024*1024+1,
            r=>r.Mime="text/html",r=>r.Body=new MemoryStream(new byte[bytes.Length])}){
            respond=url=>{
                if(url==prepare)return new OpdsTransfer.Reply{Code=307,Location=ready};
                var result=data();change(result);return result;
            };
            Assert(rejected() && calls.Count==2 && waits.Count==0,"OPDS rejects incomplete or invalid data without repeating a file request");
        }
        Action<OpdsTransfer.Reply> alter=delegate{};
        respond=url=>{
            if(url==prepare)return new OpdsTransfer.Reply{Code=302,Location=ready};
            var response=data();
            response.ETag="\"version1\"";
            if(calls.Count==2)response.Body=new InterruptedOpds(bytes);
            else{
                response.Code=206;
                response.Range="bytes 721-"+(bytes.Length-1)+"/"+bytes.Length;
                response.Size=bytes.Length-721;
                response.Body.Position=721;
                alter(response);
            }
            return response;
        };
        run(CancellationToken.None,(n,total)=>received=n);
        Assert(calls.SequenceEqual(new[]{prepare,ready,ready}) && offset==721 && validator=="\"version1\"" &&
            received==bytes.Length && File.Exists(dest) && clean(),"OPDS resumes one interrupted read at the original byte offset and version");
        File.Delete(dest);
        foreach(var change in new Action<OpdsTransfer.Reply>[]{
            r=>r.Code=200,r=>r.Code=429,r=>r.Range="bytes 720-750/751",r=>r.Size--,r=>r.ETag="\"version2\"",
            r=>r.Body=new InterruptedOpds(bytes)}){
            alter=change;
            Assert(rejected() && calls.Count==3,"OPDS rejects an inconsistent or interrupted continuation without repeating it");
            cooldown=new SourceCooldown();
        }
        respond=url=>url==prepare?new OpdsTransfer.Reply{Code=302,Location=ready}:data();
        using(var cancel=new CancellationTokenSource()){
            bool stopped=false;
            try{run(cancel.Token,(n,total)=>cancel.Cancel());}catch(OperationCanceledException){stopped=true;}
            Assert(stopped && !File.Exists(dest) && clean(),"OPDS cancellation leaves no partial or final file");
        }
        bool preserved=false;
        try{run(CancellationToken.None,(n,total)=>File.WriteAllText(dest,"original"));}
        catch(IOException){preserved=File.ReadAllText(dest)=="original";}
        Assert(preserved && clean(),"OPDS atomic publication preserves a file created during download");
        File.Delete(dest);
        Directory.Delete(folder);
    }
}
