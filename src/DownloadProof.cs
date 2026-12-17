using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

public partial class Torrent {
    internal string Root;
    long blockLength;
    int pieceOffset,pieceBytes;
    internal string Relative(Part p){return Root==null?p.Name:Path.Combine(Root,p.Name);}
    static bool Padding(Part p){return p.Name.StartsWith(".pad\\",StringComparison.OrdinalIgnoreCase);}
    // An allocated file may have its final name and size before a single piece
    // has arrived. Without Web UI, verify the payload against v1 piece hashes.
    internal string Stamp(string folder){
        if(blockLength<=0 || blockLength>67108864 || pieceBytes==0 || pieceBytes%20!=0)return null;
        long length=Files.Sum(p=>p.Length);
        if((length-1)/blockLength+1!=pieceBytes/20)return null;
        var stamp=new System.Text.StringBuilder();
        foreach(var p in Files){
            if(Padding(p) || p.Length==0)continue;
            string path=Path.Combine(folder,Relative(p));
            var info=new FileInfo(path);
            if(!info.Exists || info.Length!=p.Length || (info.Attributes&FileAttributes.ReparsePoint)!=0)return null;
            stamp.Append(info.LastWriteTimeUtc.Ticks).Append('/');
        }
        return stamp.ToString();
    }
    internal bool VerifyPayload(string folder,CancellationToken token){
        var stamp=Stamp(folder);
        if(stamp==null)return false;
        var buffer=new byte[256*1024];
        int piece=0;long used=0;
        using(var sha=SHA1.Create()){
            for(int i=0;i<Files.Count;i++){
                Part part=Files[i];
                if(part.Length==0)continue;
                bool pad=Padding(part);
                if(pad)Array.Clear(buffer,0,buffer.Length);
                string path=Path.Combine(folder,Relative(part));
                if(!pad)Intake.CheckPath(Path.GetDirectoryName(path));
                using(var input=pad?null:new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,65536,FileOptions.SequentialScan)){
                    long left=part.Length;
                    while(left>0){
                        token.ThrowIfCancellationRequested();
                        int n=(int)Math.Min(buffer.Length,Math.Min(blockLength-used,left));
                        if(!pad)n=input.Read(buffer,0,n);
                        if(n==0)return false;
                        sha.TransformBlock(buffer,0,n,null,0);used+=n;left-=n;
                        if(used==blockLength){
                            if(!SamePiece(sha,piece++))return false;
                            sha.Initialize();used=0;
                        }
                    }
                }
            }
            if(used!=0 && !SamePiece(sha,piece++))return false;
        }
        return piece==pieceBytes/20 && stamp==Stamp(folder);
    }
    bool SamePiece(HashAlgorithm hash,int index){
        hash.TransformFinalBlock(new byte[0],0,0);
        byte[] digest=hash.Hash;
        for(int k=0;k<20;k++)if(data[pieceOffset+index*20+k]!=digest[k])return false;
        return true;
    }
    internal static Torrent ReadDelivery(string cache,string hash){
        if(hash==null || hash!=Hit.Digest(hash))return null;
        // Only look up the exact hash handed to the local client. Never read
        // qBittorrent settings, enumerate its queue, or copy private metadata.
        string portable=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"QBProfile");
        string backup=Directory.Exists(portable)?Path.Combine(portable,"qBittorrent","data","BT_backup"):
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"qBittorrent","BT_backup");
        foreach(string root in new[]{cache,backup}){
            var file=new FileInfo(Path.Combine(root,hash+".torrent"));
            if(!file.Exists || file.Length>16777216 || (file.Attributes&FileAttributes.ReparsePoint)!=0)continue;
            var t=Parse(File.ReadAllBytes(file.FullName));
            if(t.Hash==hash)return t;
        }
        return null;
    }
}
