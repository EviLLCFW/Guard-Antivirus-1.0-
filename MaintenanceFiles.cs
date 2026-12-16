using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Text.RegularExpressions;
using System.Threading;

partial class Guard
{
    enum MaintenanceKind { Temp, Browser, Large }
    sealed record MaintenanceRoot(string Path, MaintenanceKind Kind, string Label, string ProcessName = "");
    sealed record MaintenanceFile(MaintenanceRoot Root, string Path, long Bytes, DateTime Written);
    sealed class MaintenanceResults
    {
        internal int Skipped, Matches;
        internal long Bytes;
        internal List<MaintenanceFile> Items = new();
    }

    static string MaintenanceSize(long bytes)
    {
        double n=bytes;
        string[] units={"B","KiB","MiB","GiB","TiB","PiB"};
        int i=0;
        while(n>=1024 && i<units.Length-1){ n/=1024; i++; }
        return $"{n:N1} {units[i]}";
    }
    static bool MaintenanceIO(Exception ex)=>ex is IOException or UnauthorizedAccessException or SecurityException or ArgumentException or NotSupportedException;
    const FileAttributes MaintenanceBlocked = FileAttributes.ReparsePoint | FileAttributes.Offline |
        FileAttributes.System | FileAttributes.Device | (FileAttributes)0x400000; // RecallOnDataAccess

    static bool MaintenanceLocal(string path)
    {
        if(!Path.IsPathFullyQualified(path) || path.Length<3 || path[1]!=':' || path[2]!='\\' ||
            path.AsSpan(2).Contains(':') || !Path.GetFullPath(path).Equals(path,StringComparison.Ordinal))return false;
        return new DriveInfo(Path.GetPathRoot(path)).DriveType==DriveType.Fixed;
    }
    static bool MaintenancePlainDirectory(string path)
    {
        if(!MaintenanceLocal(path))return false;
        for(var dir=new DirectoryInfo(path);dir!=null;dir=dir.Parent)
            if(!dir.Exists || (dir.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)return false;
        return true;
    }
    static List<MaintenanceRoot> MaintenanceLocations(MaintenanceKind kind)
    {
        var result=new List<MaintenanceRoot>();
        var app=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if(string.IsNullOrEmpty(app) || !MaintenancePlainDirectory(app))return result;
        if(kind==MaintenanceKind.Temp) {
            result.Add(new(Path.Combine(app,"Temp"),kind,"Temp"));
            return result;
        }
        if(kind!=MaintenanceKind.Browser)return result;
        foreach(var (label,exe,basePath) in new[]{
            ("Edge","msedge",@"Microsoft\Edge\User Data"),("Chrome","chrome",@"Google\Chrome\User Data"),
            ("Brave","brave",@"BraveSoftware\Brave-Browser\User Data"),("Firefox","firefox",@"Mozilla\Firefox\Profiles")
        }) {
            try{
                var folder=Path.Combine(app,basePath);
                if(!MaintenancePlainDirectory(folder))continue;
                foreach(var profile in Directory.EnumerateDirectories(folder)){
                    var name=Path.GetFileName(profile);
                    if(exe!="firefox" && !Regex.IsMatch(name,@"^(Default|Profile [0-9]+)$"))continue;
                    var path=Path.Combine(profile,exe=="firefox"?@"cache2\entries":@"Cache\Cache_Data");
                    if(MaintenancePlainDirectory(path))result.Add(new(path,kind,label,exe));
                }
            } catch(Exception e) when(MaintenanceIO(e)){ }
        }
        return result;
    }

    static bool MaintenanceAllowed(MaintenanceRoot area,string path,DateTime written,DateTime now)
    {
        if(area.Kind==MaintenanceKind.Large || written>now.AddDays(-7))return false;
        if(!string.Equals(Path.GetDirectoryName(path),area.Path,StringComparison.Ordinal))return false;
        string name=Path.GetFileName(path);
        if(name.Length==0 || name.Any(ch=>char.IsControl(ch) || char.GetUnicodeCategory(ch)==System.Globalization.UnicodeCategory.Format) ||
           name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)return false;
        if(area.Kind==MaintenanceKind.Temp)return name.EndsWith(".tmp",StringComparison.OrdinalIgnoreCase);
        return Regex.IsMatch(name,area.ProcessName=="firefox"?@"\A[a-fA-F0-9]{40}\z":@"\A[a-fA-F0-9]{16}_[0-9]\z");
    }

    static MaintenanceResults MaintenanceSearch(IEnumerable<MaintenanceRoot> areas,CancellationToken cancel,long threshold=100L*1024*1024)
    {
        var results=new MaintenanceResults();
        var largest=new PriorityQueue<MaintenanceFile,long>();
        var now=DateTime.UtcNow;
        foreach(var area in areas){
            cancel.ThrowIfCancellationRequested();
            var dirs=new Stack<string>();
            dirs.Push(area.Path);
            while(dirs.TryPop(out var dir)){
                cancel.ThrowIfCancellationRequested();
                try {
                    if(!MaintenancePlainDirectory(dir)){results.Skipped++;continue;}
                    foreach(var child in new DirectoryInfo(dir).EnumerateFileSystemInfos()){
                        cancel.ThrowIfCancellationRequested();
                        try {
                            if((child.Attributes&MaintenanceBlocked)!=0){results.Skipped++;continue;}
                            if(child is DirectoryInfo sub){
                                if(area.Kind==MaintenanceKind.Large)dirs.Push(sub.FullName);
                                continue;
                            }
                            if(child is not FileInfo f)continue;
                            if(area.Kind==MaintenanceKind.Large){
                                if(f.Length<threshold)continue;
                            } else if((f.Attributes&FileAttributes.ReadOnly)!=0 ||
                                !MaintenanceAllowed(area,f.FullName,f.LastWriteTimeUtc,now))continue;
                            results.Matches++;
                            results.Bytes+=f.Length;
                            largest.Enqueue(new(area,f.FullName,f.Length,f.LastWriteTimeUtc),f.Length);
                            if(largest.Count>(area.Kind==MaintenanceKind.Large?50:500))largest.Dequeue();
                        } catch(Exception e) when(MaintenanceIO(e)){results.Skipped++;}
                    }
                } catch(Exception e) when(MaintenanceIO(e)){results.Skipped++;}
            }
        }
        results.Items=largest.UnorderedItems.Select(x=>x.Element).OrderByDescending(x=>x.Bytes).ToList();
        return results;
    }

    static bool MaintenanceCanRecycle(MaintenanceFile entry)
    {
        var area=entry.Root;
        if(!MaintenanceAllowed(area,entry.Path,entry.Written,DateTime.UtcNow) ||
           !MaintenanceLocal(entry.Path) || !MaintenancePlainDirectory(area.Path))return false;
        if(area.ProcessName.Length!=0){
            var processes=Process.GetProcessesByName(area.ProcessName);
            foreach(var p in processes)p.Dispose();
            if(processes.Length!=0)return false;
        }
        var current=new FileInfo(entry.Path);
        return current.Exists && (current.Attributes&(MaintenanceBlocked|FileAttributes.Directory|FileAttributes.ReadOnly))==0 &&
               current.Length==entry.Bytes && current.LastWriteTimeUtc==entry.Written;
    }

    internal static void VerifyMaintenance(string tempDirectory)
    {
        string test=Directory.CreateDirectory(Path.Combine(tempDirectory,"Guard-Maintenance-"+Guid.NewGuid().ToString("N"))).FullName;
        var now=DateTime.UtcNow;
        var area=new MaintenanceRoot(test,MaintenanceKind.Temp,"Test");
        var cache=area with { Kind=MaintenanceKind.Browser,ProcessName="chrome" };
        var large=area with { Kind=MaintenanceKind.Large };
        var old=now.AddDays(-10);
        string sample=Path.Combine(test,"alt.tmp");
        File.WriteAllText(sample,"12345");
        File.SetLastWriteTimeUtc(sample,old);
        File.WriteAllText(Path.Combine(test,"neu.tmp"),"123456");
        File.WriteAllText(Path.Combine(test,"privat.txt"),"123");
        if(MaintenanceAllowed(large,sample,old,now) || MaintenanceAllowed(area,sample,now,now) ||
           MaintenanceAllowed(area,Path.Combine(test+"-other","alt.tmp"),old,now) ||
           MaintenanceAllowed(cache,Path.Combine(test,"Cookies"),old,now) ||
           !MaintenanceAllowed(cache,Path.Combine(test,"a123456789abcde0_0"),old,now))
            throw new InvalidOperationException("Ungültige Dateiauswahl.");
        var temp=MaintenanceSearch([area],default);
        var read=MaintenanceSearch([large],default,5);
        if(temp.Items.Count!=1 || temp.Items[0].Path!=sample || read.Matches!=2 || read.Bytes!=11)
            throw new InvalidOperationException("Speicheranalyse fehlgeschlagen.");
        try { MaintenanceSearch([area],new CancellationToken(true)); }
        catch(OperationCanceledException){return;}
        throw new InvalidOperationException("Abbruch fehlgeschlagen.");
    }
}
