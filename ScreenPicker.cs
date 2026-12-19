using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace QingLuYin;

internal sealed class ScreenPicker
{
    private readonly List<Pane> panes=new();
    private readonly Action<CaptureTarget?,bool,bool> completed;
    private readonly bool dark;
    private bool closed,mic,sound;
    private CaptureKind kind;
    private Pane? current;
    public ScreenPicker(VideoSettings prefs,bool dark,Action<CaptureTarget?,bool,bool> completed)
    {
        kind=prefs.Kind;mic=prefs.Mic;sound=prefs.Desktop;this.dark=dark;this.completed=completed;
    }
    public void Show()
    {
        var monitors=DesktopCapture.Displays();
        if(monitors.Count==0)throw new InvalidOperationException("没有可录制的显示器。");
        foreach(var m in monitors)
        {
            var pane=new Pane(this,m);
            panes.Add(pane);
            pane.Show();
            DesktopCapture.Cover(pane,m.Bounds);
        }
        Point cursor=DesktopCapture.Pointer();
        Switch(panes.FirstOrDefault(p=>p.Display.Bounds.Contains(cursor))??panes[0],kind);
    }
    public void Activate()=>current?.Activate();
    public void Cancel()=>Finish(null);
    private void Switch(Pane pane,CaptureKind next)
    {
        kind=next;current=pane;
        foreach(var p in panes)p.Reset();
        current.Activate();
        current.Focus();
    }
    private void Finish(CaptureTarget? target)
    {
        if(closed)return;
        closed=true;
        foreach(var pane in panes)pane.Close();
        completed(target,mic,sound);
    }

    // One native overlay per monitor. All hit-testing and persisted crop coordinates
    // use physical pixels; only the visuals on each pane are converted to DIPs.
    private sealed class Pane : Window
    {
        private readonly ScreenPicker owner;
        internal readonly DesktopCapture.Monitor Display;
        // Even the clear part must hit-test on a layered HWND, or clicks pass to the desktop.
        private readonly Canvas canvas=new(){Background=new SolidColorBrush(Color.FromArgb(1,0,0,0))};
        private readonly Path shade=new(){Fill=new SolidColorBrush(Color.FromArgb(113,7,21,38)),IsHitTestVisible=false};
        private readonly Border border=new(){BorderThickness=new(2),BorderBrush=Brush("#41B7FF"),IsHitTestVisible=false};
        private readonly TextBlock label=new(){Foreground=Brushes.White,FontSize=13,TextTrimming=TextTrimming.CharacterEllipsis};
        private readonly Border badge,toolbar;
        private readonly StackPanel controls=new(){Orientation=Orientation.Horizontal};
        private readonly Ellipse[] handles=new Ellipse[8];
        private readonly Button confirm;
        private Rect selection=Rect.Empty,startRect;
        private Point origin;
        private int grip=-1;
        private bool locked;
        private DesktopCapture.Candidate? target;
        private bool IsCurrent=>owner.current==this;
        private static SolidColorBrush Brush(string color)=>new((Color)ColorConverter.ConvertFromString(color));
        public Pane(ScreenPicker owner,DesktopCapture.Monitor display)
        {
            this.owner=owner;Display=display;
            Title="轻录音 · 选择录屏范围";WindowStyle=WindowStyle.None;
            ResizeMode=ResizeMode.NoResize;ShowInTaskbar=false;ShowActivated=false;
            Width=display.Bounds.Width;Height=display.Bounds.Height;
            Left=display.Bounds.Left;Top=display.Bounds.Top;
            AllowsTransparency=true;Background=Brushes.Transparent;Topmost=true;
            Content=canvas;UseLayoutRounding=true;
            FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI");
            canvas.Children.Add(shade);canvas.Children.Add(border);
            for(int i=0;i<8;i++)
            {
                handles[i]=new Ellipse{Width=11,Height=11,Stroke=Brush("#067BCF"),StrokeThickness=1.5,Fill=Brushes.White,IsHitTestVisible=false};
                canvas.Children.Add(handles[i]);
            }
            badge=new Border{Background=Brush("#F0172235"),CornerRadius=new(5),Padding=new(11,6,11,6),Child=label,IsHitTestVisible=false};
            canvas.Children.Add(badge);
            toolbar=new Border{Background=Brush(owner.dark?"#252B35":"#FAFCFF"),BorderBrush=Brush("#25526473"),BorderThickness=new(1),
                CornerRadius=new(10),Padding=new(7),Child=controls,Cursor=Cursors.Arrow,
                Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=16,ShadowDepth=4,Opacity=.24}};
            canvas.Children.Add(toolbar);
            confirm=Button("开始录屏","\uE7C8",()=>Confirm(),primary:true);
            SizeChanged+=(_,_)=>Redraw();
            PreviewKeyDown+=(_,e)=>{
                if(e.Key==Key.Escape){e.Handled=true;owner.Cancel();}
                else if(e.Key==Key.Enter){e.Handled=true;owner.current?.Confirm();}
            };
            MouseRightButtonUp+=(_,_)=>owner.Cancel();
            canvas.MouseLeftButtonDown+=Down;
            canvas.MouseLeftButtonUp+=(_,_)=>{
                if(!canvas.IsMouseCaptured)return;
                canvas.ReleaseMouseCapture();
                if(!Valid)selection=Rect.Empty;
                Redraw();
            };
            canvas.MouseMove+=Move;
            Closing+=(_,e)=>{if(!owner.closed){e.Cancel=true;Dispatcher.InvokeAsync(owner.Cancel);}};
        }
        private Button Button(string title,string glyph,Action action,bool active=false,bool primary=false,bool iconOnly=false,CaptureKind? mode=null)
        {
            var ink=primary?Brushes.White:Brush(active?(owner.dark?"#83D6FF":"#005FB8"):(owner.dark?"#F3F6FC":"#19202A"));
            var caption=new StackPanel{Orientation=Orientation.Horizontal};
            caption.Children.Add(mode.HasValue?RecorderIcons.Icon(RecorderIcons.Range(mode.Value),17,ink:ink):new TextBlock{FontFamily=new FontFamily("Segoe MDL2 Assets"),Text=glyph,FontSize=16,
                VerticalAlignment=VerticalAlignment.Center,Foreground=ink});
            if(!iconOnly)caption.Children.Add(new TextBlock{Text=title,FontSize=13,Foreground=ink,Margin=new(7,0,0,0),VerticalAlignment=VerticalAlignment.Center});
            var bg=primary?Brush("#0067C0"):active?Brush(owner.dark?"#264866":"#E3F0FF"):Brushes.Transparent;
            var body=new Border{Background=bg,Padding=new(iconOnly?9:12,0,iconOnly?9:12,0),Height=34,CornerRadius=new(5),Child=caption};
            var b=new Button{Content=body,ToolTip=title,Focusable=false,Margin=new(2,0,2,0),BorderThickness=new(0),Padding=new(0),Background=Brushes.Transparent};
            b.Template=new ControlTemplate(typeof(Button)){VisualTree=new FrameworkElementFactory(typeof(ContentPresenter))};
            b.MouseEnter+=(_,_)=>body.Background=primary?Brush("#1978C8"):Brush(owner.dark?"#455369":"#D9E8F8");
            b.MouseLeave+=(_,_)=>body.Background=bg;
            AutomationProperties.SetName(b,title);b.Click+=(_,_)=>action();
            return b;
        }
        private void Tools()
        {
            controls.Children.Clear();
            void Separator()=>controls.Children.Add(new Border{Background=Brush("#428795A4"),Width=1,Height=22,Margin=new(5,0,5,0)});
            foreach(var m in Enum.GetValues<CaptureKind>())
            {
                var name=m switch{CaptureKind.Region=>"区域",CaptureKind.Display=>"整屏",_=>"窗口"};
                controls.Children.Add(Button(name,"",()=>owner.Switch(this,m),owner.kind==m,mode:m));
            }
            Separator();
            if(owner.kind==CaptureKind.Display && owner.panes.Count>1)
            {
                int i=owner.panes.IndexOf(this);
                controls.Children.Add(Button("屏幕 "+(i+1),"\uE7F4",()=>owner.Switch(owner.panes[(i+1)%owner.panes.Count],CaptureKind.Display)));
                Separator();
            }
            controls.Children.Add(Button(owner.mic?"关闭麦克风":"开启麦克风",owner.mic?"\uE720":"\uEC54",()=>{
                owner.mic=!owner.mic;Tools();Redraw();
            },owner.mic,iconOnly:true));
            controls.Children.Add(Button(owner.sound?"关闭电脑声音":"开启电脑声音",owner.sound?"\uE767":"\uE74F",()=>{
                owner.sound=!owner.sound;Tools();Redraw();
            },owner.sound,iconOnly:true));
            Separator();controls.Children.Add(confirm);
            controls.Children.Add(Button("取消 (Esc)","\uE711",owner.Cancel,iconOnly:true));
        }
        public void Reset()
        {
            target=null;locked=false;selection=Rect.Empty;
            if(IsCurrent)
            {
                if(owner.kind==CaptureKind.Display)selection=Display.Bounds;
                Tools();
            }
            Redraw();
        }
        private bool Valid=>!selection.IsEmpty && selection.Width>=32 && selection.Height>=32;
        private void Confirm()
        {
            if(!IsCurrent || !Valid || canvas.IsMouseCaptured)return;
            if(owner.kind==CaptureKind.Window)
            {
                if(target==null || DesktopCapture.GetWindow(target.Handle) is not { } live){Reset();return;}
                selection=live.Bounds;
            }
            owner.Finish(new CaptureTarget(owner.kind,target?.Handle??IntPtr.Zero,Display.Device,
                (int)(selection.Left-Display.Bounds.Left),(int)(selection.Top-Display.Bounds.Top),
                (int)selection.Width,(int)selection.Height));
        }
        private static Point Corner(Rect r,int i)=>new(
            i is 0 or 6 or 7?r.Left:i is 2 or 3 or 4?r.Right:r.Left+r.Width/2,
            i is 0 or 1 or 2?r.Top:i is 4 or 5 or 6?r.Bottom:r.Top+r.Height/2);
        private int Hit(Point p)
        {
            if(!Valid)return -1;
            for(int i=0;i<8;i++)if((Corner(selection,i)-p).Length<10*VisualTreeHelper.GetDpi(this).DpiScaleX)return i;
            return selection.Contains(p)?8:-1;
        }
        private void Down(object sender,MouseButtonEventArgs e)
        {
            if(toolbar.IsMouseOver)return;
            if(!IsCurrent)owner.Switch(this,owner.kind);
            if(!IsActive)Activate();
            origin=DesktopCapture.Pointer();
            if(owner.kind==CaptureKind.Region)
            {
                grip=Hit(origin);startRect=selection;
                if(grip<0)selection=new Rect(origin,origin);
                canvas.CaptureMouse();
            }
            else if(owner.kind==CaptureKind.Window)
            {
                target=DesktopCapture.Hit(origin);selection=target?.Bounds??Rect.Empty;locked=target!=null;
            }
            Redraw();e.Handled=true;
        }
        private void Move(object sender,MouseEventArgs e)
        {
            if(!IsCurrent || toolbar.IsMouseOver)return;
            var p=DesktopCapture.Pointer();
            if(owner.kind==CaptureKind.Window && !locked)
            {
                var w=DesktopCapture.Hit(p);
                if(w==target)return;
                target=w;selection=w?.Bounds??Rect.Empty;
                Redraw();return;
            }
            if(owner.kind!=CaptureKind.Region)return;
            if(!canvas.IsMouseCaptured)
            {
                canvas.Cursor=Hit(p) switch{0 or 4=>Cursors.SizeNWSE,2 or 6=>Cursors.SizeNESW,1 or 5=>Cursors.SizeNS,
                    3 or 7=>Cursors.SizeWE,8=>Cursors.SizeAll,_=>Cursors.Cross};
                return;
            }
            if(e.LeftButton!=MouseButtonState.Pressed){canvas.ReleaseMouseCapture();Redraw();return;}
            var b=Display.Bounds;
            p=new Point(Math.Clamp(p.X,b.Left,b.Right),Math.Clamp(p.Y,b.Top,b.Bottom));
            var s=startRect;
            if(grip==-1)selection=new Rect(origin,p);
            else if(grip==8)selection=new Rect(Math.Clamp(s.X+p.X-origin.X,b.Left,b.Right-s.Width),
                Math.Clamp(s.Y+p.Y-origin.Y,b.Top,b.Bottom-s.Height),s.Width,s.Height);
            else selection=new Rect(new Point(grip is 0 or 6 or 7?Math.Min(p.X,s.Right-32):s.Left,
                                               grip is 0 or 1 or 2?Math.Min(p.Y,s.Bottom-32):s.Top),
                                    new Point(grip is 2 or 3 or 4?Math.Max(p.X,s.Left+32):s.Right,
                                               grip is 4 or 5 or 6?Math.Max(p.Y,s.Top+32):s.Bottom));
            Redraw();
        }
        private static void Place(UIElement element,double x,double y){Canvas.SetLeft(element,x);Canvas.SetTop(element,y);}
        private void Redraw()
        {
            if(ActualWidth<2 || ActualHeight<2)return;
            var full=new Rect(0,0,ActualWidth,ActualHeight);
            var scale=VisualTreeHelper.GetDpi(this).DpiScaleX;
            var r=Rect.Intersect(selection,Display.Bounds);
            bool show=IsCurrent&&!r.IsEmpty;
            if(show)r=new Rect((r.X-Display.Bounds.X)/scale,(r.Y-Display.Bounds.Y)/scale,r.Width/scale,r.Height/scale);
            shade.Data=show?new CombinedGeometry(GeometryCombineMode.Exclude,new RectangleGeometry(full),new RectangleGeometry(r)):new RectangleGeometry(full);
            border.Visibility=show?Visibility.Visible:Visibility.Hidden;
            if(show){Place(border,r.X,r.Y);border.Width=r.Width;border.Height=r.Height;}
            for(int i=0;i<8;i++){
                bool handle=show && owner.kind==CaptureKind.Region;
                handles[i].Visibility=handle?Visibility.Visible:Visibility.Hidden;
                if(handle){Point p=Corner(r,i);Place(handles[i],p.X-5.5,p.Y-5.5);}
            }
            bool during=canvas.IsMouseCaptured;
            toolbar.Visibility=IsCurrent&&!during?Visibility.Visible:Visibility.Hidden;
            confirm.IsEnabled=Valid;confirm.Opacity=Valid?1:.5;
            string size=show?$"{selection.Width:0} × {selection.Height:0}":"";
            label.MaxWidth=Math.Max(40,Math.Min(510,ActualWidth-52));
            label.Text=!IsCurrent?"点击切换到此屏幕":owner.kind switch{
                CaptureKind.Window=>target==null?"单击选择窗口，按 Esc 取消":size+"   ·   "+target.Title,
                CaptureKind.Display=>$"屏幕 {owner.panes.IndexOf(this)+1}   ·   {size}   ·   按 Enter 开始",
                _=>show?size:"拖动框选录制区域，按 Esc 取消"};
            var inf=new Size(double.PositiveInfinity,double.PositiveInfinity);
            badge.Measure(inf);
            bool locate=show&&owner.kind!=CaptureKind.Display;
            Place(badge,locate?Math.Clamp(r.X,4,Math.Max(4,ActualWidth-badge.DesiredSize.Width-4)):(ActualWidth-badge.DesiredSize.Width)/2,
                locate?(r.Y>40?r.Y-38:8):16);
            if(!IsCurrent||during)return;
            toolbar.Measure(inf);
            double ratio=Math.Min(1,(ActualWidth-16)/Math.Max(1,toolbar.DesiredSize.Width));
            toolbar.RenderTransform=new ScaleTransform(ratio,ratio);
            double w=toolbar.DesiredSize.Width*ratio,h=toolbar.DesiredSize.Height*ratio;
            double x=locate?r.X+r.Width/2:ActualWidth/2;
            double y=locate?r.Bottom+16:ActualHeight-h-64;
            if(y+h>ActualHeight-8)y=locate&&r.Top>h+60?r.Top-h-48:ActualHeight-h-64;
            Place(toolbar,Math.Clamp(x-w/2,8,Math.Max(8,ActualWidth-w-8)),Math.Max(8,y));
        }
    }
}
