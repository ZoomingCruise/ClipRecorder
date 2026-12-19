using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace QingLuYin;

// The bar has its own top-level HWND, so minimizing the recorder never minimizes it.
internal partial class VoiceBar : Window
{
    private readonly DispatcherTimer expiry=new() { Interval=TimeSpan.FromSeconds(4) };
    private static readonly Brush Amber=new SolidColorBrush(Color.FromRgb(255,195,100));
    private static readonly Brush Red=new SolidColorBrush(Color.FromRgb(255,93,101));
    private static readonly Brush Mint=new SolidColorBrush(Color.FromRgb(96,226,178));
    private static readonly Brush ResumeBlue=new SolidColorBrush(Color.FromRgb(114,202,255));
    private static readonly Brush Neutral=new SolidColorBrush(Color.FromArgb(24,255,255,255));
    private IntPtr hwnd;
    private NativePoint dragStart,dragOffset;
    private bool moved;
    private static NativePoint? lastCenter;
    private bool complete,video;
    internal void ConfigureVideo(CaptureKind kind,string resolution)
    {
        // Layered WPF windows cannot use WDA_EXCLUDEFROMCAPTURE on some
        // Windows 10 builds. Use a normal HWND clipped to the capsule instead.
        AllowsTransparency=false;
        Background=new SolidColorBrush(Color.FromRgb(26,32,44));
        Surface.Effect=null;Surface.Margin=new Thickness(0);
        video=true;Width=370;Height=52;Title="轻录音 · 录屏控制条";
        Grip.ToolTip="拖动控制条 · 双击打开主窗口";
        Dimensions.Text=resolution;
        CaptureType.Child=RecorderIcons.Icon(RecorderIcons.Range(kind),16,ink:new SolidColorBrush(Color.FromRgb(129,204,255)));
        Elapsed.Text="00:00:00";Signal.Visibility=Visibility.Collapsed;
        ScreenInfo.Visibility=OpenVideo.Visibility=Visibility.Visible;
        SetPaused(false);
        SizeChanged+=(_,_)=>RoundCapsule();
        DpiChanged+=(_,_)=>Dispatcher.InvokeAsync(RoundCapsule);
    }
    private void RoundCapsule()
    {
        if(hwnd==IntPtr.Zero || !GetWindowRect(hwnd,out var box))return;
        int height=box.Bottom-box.Top;
        IntPtr r=CreateRoundRectRgn(0,0,box.Right-box.Left+1,height+1,height,height);
        if(r!=IntPtr.Zero && SetWindowRgn(hwnd,r,true)==0)DeleteObject(r);
    }
    [DllImport("gdi32.dll")]private static extern IntPtr CreateRoundRectRgn(int l,int t,int r,int b,int w,int h);
    [DllImport("user32.dll")]private static extern int SetWindowRgn(IntPtr hwnd,IntPtr region,bool redraw);
    [DllImport("gdi32.dll")]private static extern bool DeleteObject(IntPtr item);
    private void OnOpen(object sender,RoutedEventArgs e)=>RestoreRequested?.Invoke();
    public event Action? PauseRequested, StopRequested, CopyRequested, RestoreRequested;
    public VoiceBar()
    {
        InitializeComponent();
        SourceInitialized+=(_,_)=>{
            hwnd=new WindowInteropHelper(this).Handle;
            var flags=GetWindowLong(hwnd,-20);
            SetWindowLong(hwnd,-20,flags | 0x08000000 | 0x80); // WS_EX_NOACTIVATE, WS_EX_TOOLWINDOW
            HwndSource.FromHwnd(hwnd)!.AddHook(HandleMessage);
        };
        expiry.Tick+=(_,_)=>{expiry.Stop();Close();};
        Closed+=(_,_)=>{expiry.Stop();hwnd=IntPtr.Zero;};
        Surface.LostMouseCapture+=(_,_)=>moved=false;
    }

    private IntPtr HandleMessage(IntPtr handle,int msg,IntPtr w,IntPtr l,ref bool handled)
    {
        if(msg==0x21){handled=true;return new IntPtr(3);} // WM_MOUSEACTIVATE: MA_NOACTIVATE
        if(msg==0x7e || msg==0x02e0) // display configuration or per-monitor DPI changed
            Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(Constrain));
        return IntPtr.Zero;
    }
    public void Present(string hotkey,Window main)
    {
        Finish.ToolTip=string.IsNullOrEmpty(hotkey)?"停止并复制":"停止并复制 ("+hotkey+")";
        var helper=new WindowInteropHelper(this);
        helper.EnsureHandle();
        if(video)
        {
            RoundCapsule();
            if(!DesktopCapture.Exclude(this))throw new InvalidOperationException("无法从录屏中排除控制条。"+Marshal.GetLastWin32Error());
        }
        UpdateLayout();
        GetCursorPos(out var mouse);
        var area=WorkArea(lastCenter??mouse);
        var scale=VisualTreeHelper.GetDpi(this);
        var x=lastCenter?.X??(area.Left+area.Right)/2;
        var y=lastCenter?.Y??area.Bottom-(int)(96*scale.DpiScaleY);
        if(lastCenter==null && main.IsActive && main.WindowState==WindowState.Normal &&
            GetWindowRect(new WindowInteropHelper(main).Handle,out var owner) &&
            y<owner.Bottom+32*scale.DpiScaleY && y>owner.Top && x>=owner.Left && x<=owner.Right)
        {
            if(area.Right-owner.Right>Width*scale.DpiScaleX)
                x=(area.Right+owner.Right)/2;
            else if(area.Bottom-owner.Bottom>60*scale.DpiScaleY)
                y=area.Bottom-(int)(32*scale.DpiScaleY);
        }
        Place(x,y);
        Show();
        Place(x,y);
    }

    public void SetPaused(bool paused)
    {
        if(complete)return;
        Light.Fill=paused?Amber:Red;
        Halo.Fill=new SolidColorBrush(paused?Color.FromArgb(25,255,195,100):Color.FromArgb(33,255,86,99));
        Paused.Visibility=PlayShape.Visibility=paused?Visibility.Visible:Visibility.Collapsed;
        PauseShape.Visibility=paused?Visibility.Collapsed:Visibility.Visible;
        Signal.Visibility=paused||video?Visibility.Collapsed:Visibility.Visible;
        ScreenInfo.Visibility=video&&!paused?Visibility.Visible:Visibility.Collapsed;
        Hold.Background=paused?ResumeBlue:Neutral;
        string action=(paused?"继续":"暂停")+(video?"录屏":"录音");
        Hold.ToolTip=action;
        AutomationProperties.SetName(Hold,action);
    }
    public void UpdateAudio(string clock,float peak)
    {
        if(complete)return;
        if(Elapsed.Text!=clock)Elapsed.Text=clock;
        if(Signal.Visibility==Visibility.Visible)Signal.Sample(peak);
    }
    public void Saving()
    {
        complete=true;Hold.IsEnabled=Finish.IsEnabled=false;
        Paused.Visibility=Visibility.Visible;Signal.Visibility=ScreenInfo.Visibility=Visibility.Collapsed;
        PauseText.Text="正在保存";PauseText.Foreground=Brushes.LightGray;
        Light.Fill=Brushes.Silver;
    }
    public void Copying()
    {
        expiry.Stop();Recopy.IsEnabled=false;
    }
    public void ShowResult(bool ok,bool again=false)
    {
        complete=true;
        Live.Visibility=Visibility.Collapsed;
        Result.Visibility=Visibility.Visible;
        Mark.Fill=ok?Mint:Amber;
        ResultLabel.Text=ok?(again?"已重新复制":video?"视频已复制":"已复制"):"复制失败，点击右侧重试";
        Check.Visibility=Keys.Visibility=ok?Visibility.Visible:Visibility.Collapsed;
        Alert.Visibility=ok?Visibility.Collapsed:Visibility.Visible;
        Recopy.IsEnabled=true;
        expiry.Stop();expiry.Start();
    }

    private void OnHold(object sender,RoutedEventArgs e)=>PauseRequested?.Invoke();
    private void OnFinish(object sender,RoutedEventArgs e)=>StopRequested?.Invoke();
    private void OnRecopy(object sender,RoutedEventArgs e)=>CopyRequested?.Invoke();
    private void Grab(object sender,MouseButtonEventArgs e)
    {
        if(e.Handled || hwnd==IntPtr.Zero)return;
        if(e.ClickCount==2){RestoreRequested?.Invoke();e.Handled=true;return;}
        if(!GetCursorPos(out dragStart)||!GetWindowRect(hwnd,out var box))return;
        dragOffset=new((box.Right+box.Left)/2-dragStart.X,(box.Bottom+box.Top)/2-dragStart.Y);
        moved=false;
        e.Handled=Surface.CaptureMouse();
    }
    private void MoveGrip(object sender,MouseEventArgs e)
    {
        if(!Surface.IsMouseCaptured || e.LeftButton!=MouseButtonState.Pressed || !GetCursorPos(out var pt))return;
        if(!moved && Math.Abs(pt.X-dragStart.X)+Math.Abs(pt.Y-dragStart.Y)<4)return;
        moved=true;
        Place(pt.X+dragOffset.X,pt.Y+dragOffset.Y);
    }
    private void ReleaseGrip(object sender,MouseButtonEventArgs e)
    {
        if(!Surface.IsMouseCaptured)return;
        if(moved && GetWindowRect(hwnd,out var box))lastCenter=new((box.Left+box.Right)/2,(box.Top+box.Bottom)/2);
        Surface.ReleaseMouseCapture();
        e.Handled=true;
    }
    private void Constrain()
    {
        if(hwnd!=IntPtr.Zero && IsVisible && GetWindowRect(hwnd,out var box))
            Place((box.Left+box.Right)/2,(box.Top+box.Bottom)/2);
    }
    private void Place(int x,int y)
    {
        if(hwnd==IntPtr.Zero || !GetWindowRect(hwnd,out var bounds))return;
        var area=WorkArea(new(x,y));
        int width=bounds.Right-bounds.Left,height=bounds.Bottom-bounds.Top;
        int left=Math.Clamp(x-width/2,area.Left,Math.Max(area.Left,area.Right-width));
        int top=Math.Clamp(y-height/2,area.Top,Math.Max(area.Top,area.Bottom-height));
        SetWindowPos(hwnd,IntPtr.Zero,left,top,0,0,0x15); // do not activate, resize or change z-order
    }
    private static NativeRect WorkArea(NativePoint pt)
    {
        var info=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};
        if(GetMonitorInfo(MonitorFromPoint(pt,2),ref info))return info.Work;
        var r=SystemParameters.WorkArea;
        return new NativeRect{Left=(int)r.Left,Top=(int)r.Top,Right=(int)r.Right,Bottom=(int)r.Bottom};
    }
    [StructLayout(LayoutKind.Sequential)] private struct NativePoint(int x,int y){public int X=x,Y=y;}
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect{public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo{public int Size;public NativeRect Monitor,Work;public int Flags;}
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out NativePoint pt);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(NativePoint point,int flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr handle,out NativeRect rect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr handle,IntPtr prev,int x,int y,int width,int height,int flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetWindowLong(IntPtr hwnd,int index);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int SetWindowLong(IntPtr hwnd,int index,int val);
}

public sealed class MiniWave:FrameworkElement
{
    private readonly double[] levels=new double[27];
    private readonly LinearGradientBrush tint=new(){
        MappingMode=BrushMappingMode.Absolute,StartPoint=new(0,0),EndPoint=new(108,0),
        GradientStops={new(Color.FromRgb(70,166,255),0),new(Color.FromRgb(103,242,251),.52),new(Color.FromRgb(80,183,255),1)}
    };
    internal void Sample(float peak)
    {
        Array.Copy(levels,1,levels,0,levels.Length-1);
        levels[^1]=Math.Clamp((20*Math.Log10(Math.Max(peak,1e-5))+60)/56,0,1);
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        double w=ActualWidth;
        if(w<4)return;
        for(int i=0;i<levels.Length;i++)
        {
            var h=2.7+levels[i]*28;
            dc.DrawRoundedRectangle(tint,null,new Rect(i*(w-2.7)/(levels.Length-1),(ActualHeight-h)/2,2.7,h),1.35,1.35);
        }
    }
}
