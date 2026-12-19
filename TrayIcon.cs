using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace QingLuYin;

// The recorder HWND stays alive while hidden. Explorer sends both tray events
// and WM_HOTKEY to the same WPF dispatcher, independent of window visibility.
internal sealed class TrayIcon : IDisposable
{
    internal record Item(string Text,Action? Run=null,bool Enabled=true);
    private const int Callback=0x8000+0x172;
    private const uint Add=0,Modify=1,Delete=2,SetVersion=4;
    private const uint Message=1,Icon=2,Tip=4,ShowTip=128;
    private readonly int taskbarCreated=RegisterWindowMessage("TaskbarCreated");
    private readonly HwndSource source;
    private readonly Action open,unavailable;
    private readonly Func<List<Item>> menuItems;
    private readonly DispatcherTimer retry=new(){Interval=TimeSpan.FromSeconds(2)};
    private readonly IntPtr[] icons=new IntPtr[3];
    private IconData data;
    private bool installed,modern,disposed,inMenu;
    internal bool Installed=>installed;

    internal TrayIcon(Window owner,Action open,Func<List<Item>> menuItems,Action unavailable)
    {
        this.open=open;this.menuItems=menuItems;this.unavailable=unavailable;
        var hwnd=new WindowInteropHelper(owner).EnsureHandle();
        source=HwndSource.FromHwnd(hwnd)!;
        // Render at twice the standard 16 px size for high DPI displays.
        icons[0]=MakeIcon(0);icons[1]=MakeIcon(1);icons[2]=MakeIcon(2);
        data=new(){Size=(uint)Marshal.SizeOf<IconData>(),Window=hwnd,Id=1,
            Flags=Message|Icon|Tip|ShowTip,CallbackMessage=Callback,Image=icons[0],Text="轻录音"};
        source.AddHook(Hook);
        retry.Tick+=(_,_)=>Install();
        Install();
    }
    private void Install()
    {
        if(disposed || installed)return;
        // TaskbarCreated may also be sent after a DPI change with the old icon intact.
        installed=Notify(Add,ref data) || Notify(Modify,ref data);
        if(!installed)
        {
            if(!retry.IsEnabled){retry.Start();source.Dispatcher.InvokeAsync(unavailable);}
            return;
        }
        retry.Stop();
        data.Version=4;
        modern=Notify(SetVersion,ref data);
    }
    internal void Update(string text,bool recording,bool paused)
    {
        var image=icons[paused?2:recording?1:0];
        if(data.Text==text && data.Image==image)return;
        data.Text=text;data.Image=image;
        if(installed && !Notify(Modify,ref data)){installed=false;Install();}
    }
    private IntPtr Hook(IntPtr handle,int msg,IntPtr w,IntPtr l,ref bool handled)
    {
        if(disposed)return IntPtr.Zero;
        if(msg==taskbarCreated && taskbarCreated!=0)
        {
            installed=false;
            Install();
        }
        else if(msg==Callback)
        {
            handled=true;
            int action=(int)(l.ToInt64()&0xffff);
            // NIN_SELECT / NIN_KEYSELECT, or a legacy left click.
            if(modern ? action is 0x400 or 0x401 : action==0x202)
                source.Dispatcher.InvokeAsync(open);
            else if(action==(modern?0x7b:0x205) && !inMenu)
            {
                var p=new NativePoint{X=(short)w.ToInt64(),Y=(short)(w.ToInt64()>>16)};
                if(!modern || (p.X==-1 && p.Y==-1))GetCursorPos(out p);
                Popup(p);
            }
        }
        return IntPtr.Zero;
    }
    private void Popup(NativePoint p)
    {
        var menu=CreatePopupMenu();
        if(menu==IntPtr.Zero)return;
        inMenu=true;
        try
        {
            var items=menuItems();
            for(int i=0;i<items.Count;i++)
            {
                var item=items[i];
                uint flags=item.Run==null?0x800u:item.Enabled?0u:1u;
                AppendMenu(menu,flags,(nuint)(i+1),item.Text);
            }
            SetMenuDefaultItem(menu,1,false);
            SetForegroundWindow(data.Window);
            // TPM_RETURNCMD | TPM_NONOTIFY | TPM_RIGHTBUTTON, native keyboard navigation.
            int command=TrackPopupMenuEx(menu,0x182,p.X,p.Y,data.Window,IntPtr.Zero);
            PostMessage(data.Window,0,IntPtr.Zero,IntPtr.Zero);
            if(command>0 && command<=items.Count && items[command-1] is {Enabled:true,Run:Action run})
                source.Dispatcher.InvokeAsync(run);
        }
        finally{DestroyMenu(menu);inMenu=false;}
    }
    private static IntPtr MakeIcon(int state)
    {
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen())
        {
            Color from=state switch{1=>Color.FromRgb(255,99,105),2=>Color.FromRgb(255,182,48),_=>Color.FromRgb(52,195,255)};
            Color to=state switch{1=>Color.FromRgb(206,28,46),2=>Color.FromRgb(211,111,0),_=>Color.FromRgb(19,81,201)};
            dc.DrawRoundedRectangle(new LinearGradientBrush(from,to,65),null,new Rect(1,1,30,30),7,7);
            if(state==1)dc.DrawEllipse(Brushes.White,null,new Point(16,16),7.5,7.5);
            else if(state==2)
            {
                foreach(int x in new[]{9,18})dc.DrawRoundedRectangle(Brushes.White,null,new Rect(x,8,5,16),1,1);
            }
            else
            {
                for(int i=-2;i<=2;i++)
                {
                    double h=20-7*Math.Abs(i);
                    dc.DrawRoundedRectangle(Brushes.White,null,new Rect(14.5+i*5,16-h/2,3,h),1.5,1.5);
                }
            }
        }
        var frame=new RenderTargetBitmap(32,32,96,96,PixelFormats.Pbgra32);
        frame.Render(visual);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(frame));
        using var stream=new MemoryStream();png.Save(stream);
        byte[] bytes=stream.ToArray();
        var icon=CreateIconFromResourceEx(bytes,(uint)bytes.Length,true,0x30000,32,32,0);
        if(icon==IntPtr.Zero)throw new InvalidOperationException("无法创建托盘图标。");
        return icon;
    }
    public void Dispose()
    {
        if(disposed)return;
        disposed=true;retry.Stop();
        if(installed)Notify(Delete,ref data);
        installed=false;
        source.RemoveHook(Hook);
        foreach(var icon in icons)if(icon!=IntPtr.Zero)DestroyIcon(icon);
    }
    [StructLayout(LayoutKind.Sequential)] private struct NativePoint{public int X,Y;}
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    private struct IconData
    {
        public uint Size;
        public IntPtr Window;
        public uint Id,Flags,CallbackMessage;
        public IntPtr Image;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Text;
        public uint State,StateMask;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)] public string? Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)] public string? Title;
        public uint InfoFlags;
        public Guid Identifier;
        public IntPtr Balloon;
    }
    [DllImport("shell32.dll",EntryPoint="Shell_NotifyIconW")] private static extern bool Notify(uint op,ref IconData data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out NativePoint pt);
    [DllImport("user32.dll")] private static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern bool AppendMenu(IntPtr menu,uint flags,nuint id,string label);
    [DllImport("user32.dll")] private static extern bool SetMenuDefaultItem(IntPtr menu,uint id,bool byPosition);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int TrackPopupMenuEx(IntPtr menu,uint flags,int x,int y,IntPtr hwnd,IntPtr param);
    [DllImport("user32.dll")] private static extern bool DestroyMenu(IntPtr menu);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
    [DllImport("user32.dll")] private static extern IntPtr CreateIconFromResourceEx(byte[] bytes,uint length,bool icon,uint version,int w,int h,uint flags);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
}
