using System;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace QingLuYin;

internal sealed class Settings
{
    public bool Mic {get;set;}=true;
    public bool Desktop {get;set;}=true;
    public string? MicId {get;set;}
    public string? OutputId {get;set;}
    public int Hours {get;set;}=1;
    public int Key {get;set;}=0x77; // F8
    public int Mods {get;set;}
    public bool? Dark {get;set;}
    public static Settings Load()
    {
        try
        {
            var s=JsonSerializer.Deserialize<Settings>(File.ReadAllText(Path.Combine(Store.Root,"settings.json")))??new();
            s.Hours=Math.Clamp(s.Hours,1,2399);
            if(s.Key<0 || s.Key>254 || (s.Mods&~7)!=0){s.Key=0x77;s.Mods=0;}
            return s;
        }
        catch{return new();}
    }
    public void Save()=>Store.Atomic(Path.Combine(Store.Root,"settings.json"),JsonSerializer.Serialize(this));
}
internal sealed record Clip(string Path, DateTimeOffset End, int Hours, TimeSpan Length, string Sources)
{
    public DateTimeOffset Expires => End.AddHours(Hours);
    public Clip ChangeHours(int value)
    {
        var updated=this with {Hours=value};
        Store.Mark(Path,updated.Expires);
        return updated;
    }
}
internal static partial class Store
{
    public static string Root {get;}=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QingLuYin");
    private static string AudioRoot=>Path.Combine(Root,"Recordings");
    public static string NewFolder()=>Path.Combine(AudioRoot,Guid.NewGuid().ToString("N"));
    public static void Atomic(string path,string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path+".new",text);
        File.Move(path+".new",path,true);
    }
    public static void Mark(string path,DateTimeOffset expires)=>
        Atomic(Path.Combine(Path.GetDirectoryName(path)!,"expires.utc"),expires.ToUnixTimeMilliseconds().ToString());
    public static Clip Complete(string partial,DateTimeOffset ended,int hours,TimeSpan length,string sources)
    {
        var name="录音_"+ended.LocalDateTime.ToString("yyyyMMdd_HHmmss")+Path.GetExtension(partial);
        var destination=Path.Combine(Path.GetDirectoryName(partial)!,name);
        Mark(partial,ended.AddHours(hours));
        File.Move(partial,destination);
        return new(destination,ended,hours,length,sources);
    }
    public static DataObject FileData(string path)
    {
        if(!File.Exists(path))throw new FileNotFoundException("录音文件已被移动或删除。");
        var data = new DataObject();
        data.SetFileDropList(new StringCollection{path});
        return data;
    }
    public static async Task<bool> Copy(Clip clip)
    {
        for(int retry=0;retry<6;retry++)
        {
            if(clip.Expires<=DateTimeOffset.UtcNow || !File.Exists(clip.Path))return false;
            try
            {
                Clipboard.SetDataObject(FileData(clip.Path),true);
                return VerifyPaste(clip.Path);
            }
            catch { await Task.Delay(70+45*retry); }
        }
        return false;
    }
    private static bool VerifyPaste(string path)
    {
        try
        {
            var files=Clipboard.GetFileDropList();
            return files.Count==1 && string.Equals(files[0],path,StringComparison.OrdinalIgnoreCase);
        }
        catch{return false;}
    }

    [GeneratedRegex(@"^(?:录音_[0-9]{8}_[0-9]{6}|capture)\.(?:m4a|wav)$",RegexOptions.CultureInvariant)]
    private static partial Regex OwnedName();
    // Never follow directory junctions or load file paths from a writable manifest.
    public static bool Sweep(string? testRoot=null,bool recover=false)
    {
        string root=testRoot??AudioRoot;
        bool pending=false;
        if(!Directory.Exists(root))return false;
        if(File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint))return false;
        foreach(var folder in Directory.GetDirectories(root))
        {
            if(!Guid.TryParseExact(Path.GetFileName(folder),"N",out _))continue;
            try
            {
                if(File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint))continue;
                var marker=Path.Combine(folder,"expires.utc");
                bool known=File.Exists(marker);
                if(!known && !recover) continue;
                if(known && long.TryParse(File.ReadAllText(marker),out var when) && when>DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
                {
                    pending=true; continue;
                }
                foreach(var file in Directory.GetFiles(folder))
                {
                    if(!OwnedName().IsMatch(Path.GetFileName(file)))continue;
                    if(!known && !Path.GetFileName(file).StartsWith("capture."))continue;
                    File.Delete(file);
                }
                File.Delete(marker);File.Delete(marker+".new");
                if(!Directory.EnumerateFileSystemEntries(folder).Any())Directory.Delete(folder);
            }
            catch (DirectoryNotFoundException){}
            catch (IOException){pending=true;}
            catch (UnauthorizedAccessException){pending=true;}
        }
        return pending;
    }

    public static void QueueCleanup()
    {
        if(!Sweep())return;
        using var process=Process.Start(new ProcessStartInfo(Environment.ProcessPath!,"--expire")
            {UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden});
    }
    public static void CleanupLoop()
    {
        using var single=new Mutex(true,@"Local\QingLuYin.Cleanup.1",out var owner);
        if(!owner)return;
        try {while(Sweep())Thread.Sleep(3000);} finally{single.ReleaseMutex();}
    }
}
