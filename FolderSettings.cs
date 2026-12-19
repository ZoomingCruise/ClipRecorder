using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace QingLuYin;

internal partial class RecorderWindow
{
    private readonly TextBlock audioLocation=T("",12,"Muted"),videoLocation=T("",12,"Muted");
    private Button FolderRow(bool video)
    {
        string title=video?"录屏存放位置":"录音存放位置";
        var value=video?videoLocation:audioLocation;
        value.TextAlignment=TextAlignment.Right;
        value.MaxWidth=240;
        var cells=Row((29,RecorderIcons.Icon(RecorderIcons.Folder,18)),(116,T(title)),(0,value),(30,Symbol("\uE76C",12)));
        cells.Margin=new(16,0,7,0);
        var b=ButtonOf(title,cells,()=>EditFolder(video),quiet:true);
        b.Height=44;b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        return b;
    }
    private void ShowLocations()
    {
        foreach(bool video in new[]{false,true})
        {
            var value=video?videoLocation:audioLocation;
            string folder=settings.Folder(video);
            value.ToolTip=folder;
            value.Text=folder==Store.DefaultFolder(video)
                ?@"%TEMP%\QingLuYin\"+(video?"Video":"Audio")
                :folder.Length>31?folder[..3]+"…"+folder[^26..]:folder;
        }
    }
    private void EditFolder(bool video)
    {
        string selected=settings.Folder(video);
        var path=T(selected,13);
        path.TextWrapping=TextWrapping.Wrap;path.TextTrimming=TextTrimming.None;
        path.Margin=new(10);
        var display=Card(new ScrollViewer{Content=path,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=105},"Button",5);
        var browse=ButtonOf("选择文件夹","选择文件夹…",()=>{
            var dialog=new OpenFolderDialog{Title="选择"+(video?"录屏":"录音")+"存放位置",Multiselect=false};
            if(Directory.Exists(selected))dialog.InitialDirectory=selected;
            if(dialog.ShowDialog(this)==true){selected=dialog.FolderName;path.Text=selected;Error(null);}
        });
        browse.Height=34;browse.Margin=Gap(10);
        var reset=Link("恢复默认位置",()=>{selected=Store.DefaultFolder(video);path.Text=selected;Error(null);});
        var open=Link("打开文件夹",()=>OpenPath(selected));
        var links=Row((-1,reset),(0,new Border()),(-1,open));links.Margin=Gap(6);
        OpenDialog(video?"录屏存放位置":"录音存放位置","仅影响之后录制的文件。自选文件夹中的录制也会按保留时间自动删除，长期保存请另存副本。",
            Stack(false,display,browse,links),()=>{
                try
                {
                    Directory.CreateDirectory(selected);
                    using(var probe=new FileStream(Path.Combine(selected,".ql-write-"+Guid.NewGuid().ToString("N")),
                        FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose))probe.WriteByte(1);
                    string? stored=selected==Store.DefaultFolder(video)?null:selected;
                    if(video)settings.VideoFolder=stored;else settings.AudioFolder=stored;
                    Save();CloseDialog();ShowLocations();
                }
                catch(Exception ex){Program.Log(ex);Error("无法写入该文件夹，请重新选择。");}
            },browse,false);
    }
    private void OpenPath(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
        }
        catch(Exception ex){Program.Log(ex);Inform("无法打开文件夹，请检查路径和访问权限。",true);}
    }
}
