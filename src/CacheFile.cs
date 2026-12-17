using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

// Shared by cover art, book catalogues and cached broadcast quarters.
// Keep the original hash inputs and filenames wherever possible.
internal static class CacheFile {
    internal static string Keyed(string dir,string identity,string extension){
        string key;
        using(var h=SHA256.Create())key=BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(identity))).Replace("-","");
        var normal=Path.Combine(dir,key+extension);
        var compact=Path.Combine(dir,key.Substring(0,32)+extension);
        // A deep portable install may not fit 64 hex digits under the Framework
        // path limit. Recognize the compact key when the library is moved back.
        if(Path.Combine(Path.GetFullPath(dir),key+extension).Length>=260)return compact;
        return File.Exists(compact) && !File.Exists(normal)?compact:normal;
    }

    internal static void Write(string file,Action<Stream> write,CancellationToken cancel=default(CancellationToken)){
        string dir=Path.GetDirectoryName(file);
        Directory.CreateDirectory(dir);
        // Independent of the target name, but on the same volume for atomic replacement.
        var temp=Path.Combine(dir,Path.GetRandomFileName()+".tmp");
        bool created=false;
        try{
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                created=true;
                write(stream);
            }
            cancel.ThrowIfCancellationRequested();
            if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);
            created=false;
        }finally{
            if(created)try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
}
