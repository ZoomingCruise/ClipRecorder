using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace QingLuYin;

internal partial class RecorderWindow
{
    private ScreenPicker? picker;
    private bool videoStarting,wasVisible;
    private long spaceCheck;
    private void OnScreenKey()
    {
        if(modal){
            if(keyMode&&keyboardField?.IsKeyboardFocusWithin==true)SetCandidate(Video.Key,Video.Mods);
            return;
        }
        if(closing||closed)return;
        if(videoStarting){stopPending=true;return;}
        if(busy)return;
        if(session is VideoSession){Toggle();return;}
        if(session==null)ChooseScreen();
    }

    private void ChooseScreen()
    {
        if(picker!=null){picker.Activate();return;}
        if(session!=null || busy || closing || closed || modal)return;
        if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,19041))
        {
            Inform("录屏需要 Windows 10 版本 2004 或更高版本。",true);return;
        }
        wasVisible=IsVisible;
        notice?.Hide();voiceBar?.Close();
        ReleasePlayer();Hide();
        picker=new ScreenPicker(Video,dark,Selected);
        try{picker.Show();}
        catch(Exception ex){
            Program.Log(ex);picker?.Cancel();Inform("无法显示范围选择器。"+ex.Message,true);
        }
    }

    private async void Selected(CaptureTarget? target,bool micEnabled,bool soundEnabled)
    {
        picker=null;
        if(target==null){if(wasVisible)BringToFront();return;}
        videoStarting=busy=true;stopPending=false;
        string? folder=null;
        try
        {
            Video.Kind=target.Kind;Video.Mic=micEnabled;Video.Desktop=soundEnabled;
            videoTab=true;Save();
            if((Video.Mic&&!DeviceAvailable(true,Video.MicId))||(Video.Desktop&&!DeviceAvailable(false,Video.OutputId)))
                throw new InvalidOperationException("所选声音设备已断开，请更换设备或取消勾选。");
            sources=Video.Mic?(Video.Desktop?"麦克风 + 电脑声音":"麦克风"):Video.Desktop?"电脑声音":"静音";
            sources+=$"  ·  MP4 · {Video.Fps} 帧/秒";
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            DesktopCapture.DwmFlush();
            folder=Store.NewFolder(settings.Folder(true));
            var capture=await VideoSession.BeginAsync(target,Video,folder);
            session=capture;clip=null;showSettings=false;spaceCheck=Environment.TickCount64;
            videoClock.Text="00:00:00";
            PresentBar();
        }
        catch(Exception ex)
        {
            Program.Log(ex);
            Store.Discard(folder);
            cleanup.Start();showSettings=clip!=null;BringToFront();
            Inform("无法开始录屏。"+ex.GetBaseException().Message,true);
        }
        finally{videoStarting=busy=false;Refresh();}
        if(stopPending&&session!=null)await StopAsync();
    }
    private static bool DeviceAvailable(bool input,string? id)=>
        Endpoint.Resolve(input,id)!=null;
    private void TickScreen(VideoSession video)
    {
        var clock=Clock(video.Duration,true);
        if(videoClock.Text!=clock)videoClock.Text=clock;
        voiceBar?.UpdateAudio(clock,0);
        if(video.Completed){Toggle();return;}
        if(video.Target.Kind==CaptureKind.Window)
        {
            if(!DesktopCapture.Alive(video.Target.Handle)){Toggle();return;}
            if(!video.Paused&&!DesktopCapture.Available(video.Target.Handle))
            {
                Pause();Inform("所选窗口已隐藏，录屏已暂停。恢复窗口后可继续。");
            }
        }
        if(Environment.TickCount64-spaceCheck>=1500)
        {
            spaceCheck=Environment.TickCount64;
            try
            {
                if(video.NearlyFull()){Toggle();Inform("磁盘空间不足，已停止录屏并尝试保存。",true);}
                else if(video.Target.Kind!=CaptureKind.Window && !DesktopCapture.Displays().Any(d=>d.Device==video.Target.Device))
                {Toggle();Inform("显示器已断开，正在保存录屏。",true);}
            }
            catch(IOException e){Program.Log(e);Toggle();}
        }
    }
}
