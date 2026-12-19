using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;

namespace QingLuYin;

internal static class DesktopCapture
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Box
    {
        public int L,T,R,B;
        public Rect Rect=>new Rect(L,T,Math.Max(0,R-L),Math.Max(0,B-T));
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    private struct Info
    {
        public int Size;
        public Box Bounds,Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Device;
    }
    [StructLayout(LayoutKind.Sequential)] private struct Pt{public int X,Y;}
    private delegate bool DisplayCallback(IntPtr monitor,IntPtr dc,IntPtr rect,IntPtr data);
    private delegate bool WindowCallback(IntPtr hwnd,IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr dc,IntPtr rect,DisplayCallback callback,IntPtr arg);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor,ref Info info);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback,IntPtr arg);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd,StringBuilder title,int count);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd,StringBuilder text,int count);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd,out Box rect);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Pt point);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,int flags);
    [DllImport("user32.dll",SetLastError=true)] private static extern bool SetWindowDisplayAffinity(IntPtr hwnd,uint affinity);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd,int key,out Box value,int length);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd,int key,out int value,int length);
    [DllImport("dwmapi.dll")] internal static extern int DwmFlush();
    public static bool Exclude(Window window)=>OperatingSystem.IsWindowsVersionAtLeast(10,0,19041)
        && SetWindowDisplayAffinity(new WindowInteropHelper(window).EnsureHandle(),0x11);
    public static void Cover(Window window,Rect bounds)
    {
        var handle=new WindowInteropHelper(window).EnsureHandle();
        SetWindowPos(handle,new IntPtr(-1),(int)bounds.X,(int)bounds.Y,(int)bounds.Width,(int)bounds.Height,0x10);
    }
    internal sealed record Monitor(string Device,Rect Bounds);
    internal sealed record Candidate(IntPtr Handle,string Title,Rect Bounds);
    public static Point Pointer()
    {
        GetCursorPos(out var p);return new Point(p.X,p.Y);
    }
    public static List<Monitor> Displays()
    {
        var list=new List<Monitor>();
        EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,(mon,_,_,_)=>{
            var details=new Info{Size=Marshal.SizeOf<Info>()};
            if(GetMonitorInfo(mon,ref details))list.Add(new(details.Device,details.Bounds.Rect));
            return true;
        },IntPtr.Zero);
        return list;
    }
    public static bool Alive(IntPtr hwnd)=>GetWindowThreadProcessId(hwnd,out _)!=0;
    public static bool Available(IntPtr hwnd)=>IsWindowVisible(hwnd) && !IsIconic(hwnd)
        && (DwmGetWindowAttribute(hwnd,14,out int cloaked,4)!=0 || cloaked==0);
    public static Candidate? GetWindow(IntPtr hwnd)
    {
        if(!Available(hwnd))return null;
        GetWindowThreadProcessId(hwnd,out uint pid);
        if(pid==Environment.ProcessId)return null;
        var b=new StringBuilder(256);
        GetClassName(hwnd,b,b.Capacity);
        if(b.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")return null;
        if(GetWindowText(hwnd,b,b.Capacity)<1)return null;
        if(DwmGetWindowAttribute(hwnd,9,out Box box,16)!=0 && !GetWindowRect(hwnd,out box))return null;
        if(box.Rect.Width<32 || box.Rect.Height<32)return null;
        return new(hwnd,b.ToString(),box.Rect);
    }
    public static Candidate? Hit(Point p)
    {
        Candidate? result=null;
        EnumWindows((hwnd,_)=>{
            if(!GetWindowRect(hwnd,out var bounds) || !bounds.Rect.Contains(p))return true;
            var w=GetWindow(hwnd);
            if(w==null || !w.Bounds.Contains(p))return true;
            result=w;return false;
        },IntPtr.Zero);
        return result;
    }
}
