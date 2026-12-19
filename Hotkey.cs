using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace QingLuYin;

internal sealed class GlobalKey: IDisposable
{
    [DllImport("user32.dll",SetLastError=true)]
    private static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint vk);
    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hwnd,int id);
    private readonly HwndSource source;
    private readonly Action toggle;
    private int active;
    public int KeyCode {get;private set;}
    public int Mods {get;private set;}
    public bool Enabled=>active!=0;
    private readonly int baseId;
    public GlobalKey(Window window, Action toggle,int baseId=0x712)
    {
        source=HwndSource.FromHwnd(new WindowInteropHelper(window).EnsureHandle())!;
        this.toggle=toggle;this.baseId=baseId;
        source.AddHook(Hook);
    }
    public bool Assign(int vk,int modifiers)
    {
        if(vk==KeyCode && modifiers==Mods && (Enabled || vk==0))return true;
        int next=active==baseId?baseId+1:baseId;
        // Acquire the new registration first. A conflict leaves the previous binding intact.
        if(vk!=0 && !RegisterHotKey(source.Handle,next,(uint)modifiers|0x4000,(uint)vk))return false;
        if(active!=0)UnregisterHotKey(source.Handle,active);
        active=vk==0?0:next;
        KeyCode=vk;Mods=modifiers;
        return true;
    }
    private IntPtr Hook(IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled)
    {
        if(msg==0x312 && active!=0 && w.ToInt32()==active)
        {
            handled=true;toggle();
        }
        return IntPtr.Zero;
    }
    public static string Text(int vk,int mods)
    {
        if(vk==0)return "已停用";
        var keys=new List<string>();
        if((mods&2)!=0)keys.Add("Ctrl");
        if((mods&1)!=0)keys.Add("Alt");
        if((mods&4)!=0)keys.Add("Shift");
        keys.Add(vk switch {
            >=48 and <=57 or >=65 and <=90=>((char)vk).ToString(),
            >=96 and <=105=>"Num"+(vk-96),
            >=112 and <=135=>"F"+(vk-111),
            32=>"空格",45=>"Ins",36=>"Home",35=>"End",33=>"PgUp",34=>"PgDn",
            37=>"←",38=>"↑",39=>"→",40=>"↓",_=>KeyInterop.KeyFromVirtualKey(vk).ToString()
        });
        return string.Join(" + ",keys);
    }
    public static string? Check(int key,int mods)
    {
        if(key==0)return null;
        if((mods&8)!=0 || key==123)return "Windows 键和 F12 由系统保留，请换一个键。";
        if(key is not (>=48 and <=57 or >=65 and <=90 or >=96 and <=105 or >=112 and <=135 or >=32 and <=40 or 45))
            return "请选择功能键、字母、数字或组合键。";
        if(mods==2 && key is 65 or 67 or 70 or 76 or 78 or 80 or 82 or 83 or 84 or 86 or 87 or 88 or 89 or 90 or 115
            || mods==1 && key==115 || mods==6 && key is 86 or 87)
            return "此组合常用于其他操作，请换一个快捷键。";
        return null;
    }
    public void Dispose()
    {
        if(active!=0)UnregisterHotKey(source.Handle,active);
        active=0;source.RemoveHook(Hook);
    }
}
