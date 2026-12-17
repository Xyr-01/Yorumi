using System;
using System.IO;
using System.Reflection;

[assembly: AssemblyTitle("Yorumi "+BuildInfo.Edition)]
[assembly: AssemblyProduct("Yorumi")]
[assembly: AssemblyDescription("番剧与轻小说管理 · 4.4.1")]
[assembly: AssemblyVersion("4.4.1.0")]
[assembly: AssemblyFileVersion("4.4.1.0")]
[assembly: AssemblyInformationalVersion(BuildInfo.Version)]

internal static class BuildInfo {
#if FULL
    internal const string Edition="Full";
#else
    internal const string Edition="Portable";
#endif
    internal static readonly bool Full=Edition=="Full";
    internal static string Root{get{return AppDomain.CurrentDomain.BaseDirectory;}}
    internal static string Mpv{get{return Path.Combine(Root,"Tools","mpv","mpv.exe");}}
    internal static string ClientExe{get{return Path.Combine(Root,"Tools","qBittorrent","qbittorrent.exe");}}
    internal static bool Bundled(string path,string bundled){
        return Full && !String.IsNullOrEmpty(path) && String.Equals(Path.GetFullPath(path),bundled,StringComparison.OrdinalIgnoreCase);
    }
    internal const string Version="4.4.1";
    internal const string Client="Yorumi/"+Version;
}
