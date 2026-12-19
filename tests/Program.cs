using System;
using System.IO;

namespace QingLuYin;

// Link the actual storage sources to a fresh, isolated app root. No capture,
// hotkey registration or changes to the Windows clipboard are required.
internal static class Program
{
    private static readonly DirectoryInfo Sandbox=Directory.CreateTempSubdirectory("QingLuYin-test-");
    public static string DataRoot=>Path.Combine(Sandbox.FullName,"data");
    public static void Log(Exception ex)=>Console.WriteLine(ex.Message);

    private static void Check(bool value,string message)
    {
        if(!value)throw new InvalidOperationException(message);
        Console.WriteLine("OK  "+message);
    }

    private static Clip Add(string parent,string ext,bool locked=false)
    {
        var file=Path.Combine(Store.NewFolder(parent),"capture."+ext);
        File.WriteAllText(file,"sample");
        using var handle=locked?File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read):null;
        var result=Store.Complete(file,DateTimeOffset.Now,1,TimeSpan.FromSeconds(3),"test");
        Check(File.Exists(result.Path) && (locked?result.Path==file:Path.GetDirectoryName(result.Path)==parent),ext+" file saved");
        return result;
    }

    [STAThread]
    public static void Main()
    {
        var prefs=new Settings{Mic=false,Desktop=true};
        Check(prefs.Folder(false)==Path.Combine(Path.GetTempPath(),"QingLuYin","Audio")
            && prefs.Folder(true)==Path.Combine(Path.GetTempPath(),"QingLuYin","Video"),"default folders");
        var video=prefs.GetScreen();
        prefs.Mic=true;
        Check(!video.Mic && video.Desktop && prefs.Key==119 && video.Key==120,"independent sources and shortcuts");
        prefs.AudioFolder=Path.Combine(Sandbox.FullName,"我的 录音");
        prefs.VideoFolder=Path.Combine(Sandbox.FullName,"录屏");
        prefs.Save();
        var saved=Settings.Load();
        Check(saved.AudioFolder==prefs.AudioFolder && saved.VideoFolder==prefs.VideoFolder,"folder preferences persist");
        var audio=Add(saved.Folder(false),"m4a");
        var first=Add(saved.Folder(true),"mp4").ChangeHours(27);
        var foreign=Path.Combine(saved.Folder(true),"capture.mp4");
        File.WriteAllText(foreign,"unrelated");
        saved.VideoFolder=Path.Combine(Sandbox.FullName,"新位置");
        var next=Add(saved.Folder(true),"mp4");
        var locked=Add(saved.Folder(true),"mp4",locked:true);
        Store.Sweep(recover:true);
        Check(File.Exists(locked.Path),"locked file survives restart");
        Check(Store.FileData(next.Path).GetFileDropList()[0]==next.Path,"clipboard file drop");
        foreach(var clip in new[]{audio,first,locked})Store.Mark(clip.Path,DateTimeOffset.UtcNow.AddHours(-1));
        File.AppendAllText(audio.Path,"changed");
        Store.Sweep();
        Check(!File.Exists(first.Path) && !File.Exists(locked.Path),"expired files in old and current folders");
        Check(File.Exists(audio.Path) && File.Exists(foreign) && File.Exists(next.Path),"replaced, unrelated and unexpired files preserved");
        Store.Mark(next.Path,DateTimeOffset.UtcNow.AddHours(-1));
        Check(!Store.Sweep() && !File.Exists(next.Path),"cleanup completes");
        foreach(string path in new[]{audio.Path,foreign,Path.Combine(DataRoot,"settings.json")})File.Delete(path);
        foreach(string path in new[]{Path.Combine(DataRoot,"FileIndex"),DataRoot,prefs.AudioFolder,prefs.VideoFolder,saved.VideoFolder})
            Directory.Delete(path);
        Sandbox.Delete();
    }
}
