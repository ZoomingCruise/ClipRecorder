using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace QingLuYin;

internal static partial class Store
{
    // Keep the index in the application directory. Never search a user-selected
    // location for files to remove, including when the selected folder changes.
    private sealed record Entry(string Path,long Expires,long Created,long Written,long Bytes);
    private static string IndexRoot=>Path.Combine(Root,"FileIndex");
    private static string IndexFile(string key)=>Path.Combine(IndexRoot,key+".json");
    private const string Prefix=".QingLuYin-";
    public static string DefaultFolder(bool video)=>Path.Combine(Path.GetTempPath(),"QingLuYin",video?"Video":"Audio");

    public static string NewFolder(string parent)
    {
        if(!Path.IsPathFullyQualified(parent))throw new IOException("请选择有效的存放位置。");
        Directory.CreateDirectory(parent);
        string key=Guid.NewGuid().ToString("N")[..12];
        string staging=Path.Combine(parent,Prefix+key);
        if(Directory.Exists(staging)||File.Exists(IndexFile(key)))throw new IOException("文件名已被占用，请重试。");
        Atomic(Path.Combine(IndexRoot,key+".pending"),staging);
        Directory.CreateDirectory(staging);
        return staging;
    }
    [GeneratedRegex(@"^(?:录音_[0-9]{8}_[0-9]{6}_([0-9a-f]{12})\.(?:m4a|wav)|录屏_[0-9]{8}_[0-9]{6}_([0-9a-f]{12})\.mp4)$",RegexOptions.CultureInvariant)]
    private static partial Regex FinishedName();
    private static string KeyFor(string path)
    {
        if(Path.GetFileName(path) is "capture.wav" or "capture.mp4" or "capture.m4a")
        {
            var parent=Path.GetFileName(Path.GetDirectoryName(path))??"";
            if(parent.StartsWith(Prefix,StringComparison.Ordinal) && parent.Length==Prefix.Length+12)
                return parent[Prefix.Length..];
        }
        var match=FinishedName().Match(Path.GetFileName(path));
        return match.Groups[1].Value+match.Groups[2].Value;
    }
    private static bool Matches(Entry entry,FileInfo file)=>file.Exists&&!file.Attributes.HasFlag(FileAttributes.ReparsePoint)
        && entry.Created==file.CreationTimeUtc.Ticks && entry.Written==file.LastWriteTimeUtc.Ticks && entry.Bytes==file.Length;
    public static void Mark(string path,DateTimeOffset expires)
    {
        string key=KeyFor(path);
        if(key.Length==0)throw new IOException("文件名无效。");
        var index=IndexFile(key);
        var entry=JsonSerializer.Deserialize<Entry>(File.ReadAllText(index));
        if(entry==null||entry.Path!=path||!Matches(entry,new FileInfo(path)))throw new IOException("文件已移动或更改，无法修改到期时间。");
        Atomic(index,JsonSerializer.Serialize(entry with { Expires=expires.ToUnixTimeMilliseconds() }));
    }
    public static Clip Complete(string partial,DateTimeOffset ended,int hours,TimeSpan length,string sources)
    {
        var staging=new DirectoryInfo(Path.GetDirectoryName(partial)!);
        var key=staging.Name[Prefix.Length..];
        string name=(partial.EndsWith(".mp4")?"录屏_":"录音_")+ended.LocalDateTime.ToString("yyyyMMdd_HHmmss")+"_"+key+Path.GetExtension(partial);
        string path=Path.Combine(staging.Parent!.FullName,name);
        var file=new FileInfo(partial);
        var entry=new Entry(path,ended.AddHours(hours).ToUnixTimeMilliseconds(),file.CreationTimeUtc.Ticks,file.LastWriteTimeUtc.Ticks,file.Length);
        Atomic(IndexFile(key),JsonSerializer.Serialize(entry));
        try{File.Move(partial,path);}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        {
            // Another program may briefly hold the finished file without sharing
            // delete access. Keep this clip usable and under its original expiry.
            if(!File.Exists(partial))throw;
            Program.Log(ex);
            path=partial;
            Atomic(IndexFile(key),JsonSerializer.Serialize(entry with { Path=partial }));
        }
        try{
            File.Delete(Path.Combine(IndexRoot,key+".pending"));
            if(!staging.EnumerateFileSystemInfos().Any())staging.Delete();
        }catch(Exception ex){Program.Log(ex);}
        return new(path,ended,hours,length,sources);
    }
    public static void Discard(string? staging)
    {
        if(staging==null)return;
        try
        {
            string name=Path.GetFileName(staging);
            if(!name.StartsWith(Prefix,StringComparison.Ordinal)||name.Length!=Prefix.Length+12)return;
            string pending=Path.Combine(IndexRoot,name[Prefix.Length..]+".pending");
            if(!File.Exists(pending)||File.ReadAllText(pending)!=staging)return;
            if(Directory.Exists(staging)&&!File.GetAttributes(staging).HasFlag(FileAttributes.ReparsePoint))
            {
                foreach(string file in new[]{"capture.wav","capture.m4a","capture.mp4"})
                    File.Delete(Path.Combine(staging,file));
                if(!Directory.EnumerateFileSystemEntries(staging).Any())Directory.Delete(staging);
            }
            File.Delete(pending);
        }
        catch(Exception ex){Program.Log(ex);}
    }
    private static bool SweepIndex(bool recover)
    {
        if(!Directory.Exists(IndexRoot))return false;
        bool pending=false;
        if(recover)
        {
            foreach(var marker in Directory.GetFiles(IndexRoot,"*.pending"))
            {
                string folder=File.ReadAllText(marker);
                if(Path.IsPathFullyQualified(folder)&&Path.GetFileName(folder)==Prefix+Path.GetFileNameWithoutExtension(marker))
                    Discard(folder);
            }
        }
        foreach(var marker in Directory.GetFiles(IndexRoot,"*.json"))
        {
            try
            {
                var entry=JsonSerializer.Deserialize<Entry>(File.ReadAllText(marker));
                if(entry==null||!Path.IsPathFullyQualified(entry.Path)||KeyFor(entry.Path)!=Path.GetFileNameWithoutExtension(marker))continue;
                if(entry.Expires>DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()){pending=true;continue;}
                var file=new FileInfo(entry.Path);
                if(!Directory.Exists(file.DirectoryName))continue; // disconnected disk: retry next launch
                if(Matches(entry,file))
                {
                    file.Delete();
                    if(file.Directory is { } folder && folder.Name==Prefix+KeyFor(entry.Path) &&
                        !folder.Attributes.HasFlag(FileAttributes.ReparsePoint) && !folder.EnumerateFileSystemInfos().Any())
                        folder.Delete();
                }
                File.Delete(marker);
            }
            catch(FileNotFoundException){}
            catch(DirectoryNotFoundException){}
            catch(JsonException){}
            catch(IOException){pending=true;}
            catch(UnauthorizedAccessException){pending=true;}
        }
        return pending;
    }
}
