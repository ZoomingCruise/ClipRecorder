using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using ScreenRecorderLib;

namespace QingLuYin;

// Pixel coordinates are relative to the selected monitor. Window sources are
// always bound to a real HWND and never fall back to the underlying desktop.
internal sealed record CaptureTarget(CaptureKind Kind,IntPtr Handle,string Device,int X,int Y,int Width,int Height)
{
    public (int Width,int Height) Output(int limit)
    {
        double scale=Math.Min(1,Math.Min(limit/(double)Height,limit*16.0/(Width*9.0)));
        int Even(double v)=>Math.Max(2,(int)Math.Round(v/2)*2);
        return (Even(Width*scale),Even(Height*scale));
    }
}

internal sealed class VideoSession : IRecording
{
    private readonly Recorder recorder;
    private readonly Stopwatch clock=new();
    private readonly TaskCompletionSource<bool> started=new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<string> finished=new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly string path;
    private volatile Exception? error;
    private bool stopping;
    public CaptureTarget Target { get; }
    public TimeSpan Duration=>clock.Elapsed;
    public bool Paused {get;private set;}
    public Exception? Error=>error;
    public string Resolution {get;}
    public bool Completed=>finished.Task.IsCompleted;

    private VideoSession(CaptureTarget target,VideoSettings prefs,string output,bool hardware)
    {
        Target=target;path=output;
        var (width,height)=target.Output(prefs.Height);
        Resolution=$"{width} × {height}";
        RecordingSourceBase source;
        if(target.Kind==CaptureKind.Window)
        {
            if(!DesktopCapture.Available(target.Handle))throw new InvalidOperationException("请先恢复所选窗口。");
            source=new WindowRecordingSource(target.Handle){IsCursorCaptureEnabled=prefs.Cursor};
        }
        else
        {
            source=new DisplayRecordingSource(target.Device)
            {
                RecorderApi=RecorderApi.WindowsGraphicsCapture,IsCursorCaptureEnabled=prefs.Cursor
            };
            if(target.Kind==CaptureKind.Region)
                source.SourceRect=new ScreenRect(target.X,target.Y,target.Width,target.Height);
        }
        source.Stretch=StretchMode.Uniform;
        var inputs=new List<AudioSourceBase>();
        if(prefs.Mic)inputs.Add(prefs.MicId==null?CaptureAudioSource.Default:new CaptureAudioSource(prefs.MicId));
        if(prefs.Desktop)inputs.Add(prefs.OutputId==null?LoopbackAudioSource.Default:new LoopbackAudioSource(prefs.OutputId));
        var options=new RecorderOptions
        {
            SourceOptions=new(){RecordingSources={source}},
            OutputOptions=new(){RecorderMode=RecorderMode.Video,OutputFrameSize=new ScreenSize(width,height),Stretch=StretchMode.Uniform},
            VideoEncoderOptions=new()
            {
                Framerate=prefs.Fps,IsFixedFramerate=true,IsHardwareEncodingEnabled=hardware,
                Bitrate=Math.Clamp((int)(width*(double)height*prefs.Fps*.115),1_000_000,14_000_000),
                Encoder=new H264VideoEncoder{BitrateMode=H264BitrateControlMode.CBR,EncoderProfile=H264Profile.Main}
            },
            AudioOptions=new()
            {
                IsAudioEnabled=inputs.Count!=0,AudioSources=inputs,Channels=AudioChannels.Stereo,
                Bitrate=AudioBitrate.bitrate_128kbps
            },
            MouseOptions=new(){IsMousePointerEnabled=prefs.Cursor,IsMouseClicksDetected=false}
        };
        recorder=Recorder.CreateRecorder(options);
        recorder.OnStatusChanged+=(_,e)=>{
            if(e.Status==RecorderStatus.Recording)started.TrySetResult(true);
        };
        recorder.OnRecordingComplete+=(_,e)=>{
            started.TrySetResult(false);
            finished.TrySetResult(e.FilePath);
        };
        recorder.OnRecordingFailed+=(_,e)=>{
            error=new IOException(e.Error);
            started.TrySetResult(false);
            finished.TrySetResult("");
        };
    }

    public static bool LowSpace(string path,long thresholdMiB)
    {
        string? root=Path.GetPathRoot(path);
        return !string.IsNullOrEmpty(root) && new DriveInfo(root).AvailableFreeSpace<thresholdMiB*1024*1024;
    }
    public bool NearlyFull()=>LowSpace(path,128);

    public static async Task<VideoSession> BeginAsync(CaptureTarget target,VideoSettings prefs,string folder)
    {
        string temp=Path.Combine(folder,"capture.mp4");
        if(LowSpace(temp,256))throw new IOException("录屏存放位置所在磁盘可用空间不足 256 MB。");
        Directory.CreateDirectory(folder);
        for(int attempt=0; ;attempt++)
        {
            var session=new VideoSession(target,prefs,temp,attempt==0);
            try
            {
                session.recorder.Record(temp);
                if(!await session.started.Task.WaitAsync(TimeSpan.FromSeconds(12)))
                    throw session.error??new IOException("录屏未能启动。");
                session.clock.Start();
                return session;
            }
            catch(Exception ex)
            {
                if(!session.Completed)session.recorder.Stop();
                session.recorder.Dispose();
                if(attempt!=0 || ex is TimeoutException)throw;
                Program.Log(ex);
                if(File.Exists(temp))File.Delete(temp);
            }
        }
    }
    public void Pause()
    {
        if(Paused || stopping || Completed)return;
        recorder.Pause();clock.Stop();Paused=true;
    }
    public void Resume()
    {
        if(!Paused || stopping || Completed)return;
        recorder.Resume();clock.Start();Paused=false;
    }
    public async Task<string> StopAsync()
    {
        if(stopping)throw new InvalidOperationException("正在保存录屏。");
        stopping=true;clock.Stop();
        try
        {
            if(!Completed)recorder.Stop();
            var result=await finished.Task.WaitAsync(TimeSpan.FromSeconds(30));
            if(string.IsNullOrEmpty(result) || !File.Exists(path) || new FileInfo(path).Length<256)
                throw error??new IOException("未生成有效的视频文件。");
            return path;
        }
        finally{recorder.Dispose();}
    }
}
