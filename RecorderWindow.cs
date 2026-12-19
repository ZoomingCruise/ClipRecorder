using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace QingLuYin;

internal partial class RecorderWindow
{
    private readonly Settings settings=Settings.Load();
    private readonly DispatcherTimer tick=new(){Interval=TimeSpan.FromMilliseconds(60)};
    private readonly DispatcherTimer cleanup=new(){Interval=TimeSpan.FromSeconds(2)};
    private readonly List<float> peaks=new();
    private GlobalKey? global;
    private VoiceBar? voiceBar;
    private Session? session;
    private Clip? clip;
    private WaveStream? reader;
    private WasapiOut? output;
    private Endpoint? inputDevice,speakerDevice;
    private string sources="";
    private bool busy,starting,stopPending,closing,closed,saveWarning;
    private double seek;
    private DateTime lastCopy;
    private static Visibility VisibleIf(bool visible)=>visible?Visibility.Visible:Visibility.Collapsed;
    private static string Clock(TimeSpan length,bool full=false)=>(full||length.TotalHours>=1?((int)length.TotalHours).ToString("00")+":":"")+length.Minutes.ToString("00")+":"+length.Seconds.ToString("00");
    private static string Retention(int h)=>string.Join(" ",new[]{h>=24?h/24+" 天":"",h%24>0?h%24+" 小时":""}.Where(s=>s!=""));
    public RecorderWindow()
    {
        Build();
        RefreshDevices();
        Refresh();
        SourceInitialized+=(_,_)=>{
            global=new GlobalKey(this,OnHotkey);
            if(!global.Assign(settings.Key,settings.Mods))Inform("快捷键被占用，请更改录音快捷键。",true);
            Refresh();
        };
        StateChanged+=(_,_)=>HandleStateChange();
        IsVisibleChanged+=(_,_)=>RefreshTimer();
        tick.Tick+=(_,_)=>Tick();
        cleanup.Tick+=(_,_)=>{
            CheckExpiry();
            try{if(!Store.Sweep())cleanup.Stop();}catch(Exception ex){Program.Log(ex);}
        };
        cleanup.Start();
        Closing+=ClosingWindow;
        Closed+=(_,_)=>{
            closed=true;tick.Stop();cleanup.Stop();noticeTimer.Stop();
            tray?.Dispose();global?.Dispose();ReleasePlayer();voiceBar?.Close();notice?.Close();
        };
        Activated+=(_,_)=>{if(!busy && session==null && clip==null && !modal)RefreshDevices();};
        PreviewKeyDown+=KeyDownInWindow;
    }
    private void Save()
    {
        try{settings.Save();}
        catch(Exception ex){Program.Log(ex);if(!saveWarning){Inform("无法保存设置，本次设置仅在当前会话生效。",true);saveWarning=true;}}
    }
    private void RefreshDevices()
    {
        static Endpoint? Get(bool input,string? id)
        {
            try
            {
                var available=Endpoint.List(input);
                return id==null ? available.FirstOrDefault() : available.FirstOrDefault(item=>item.Id==id);
            } catch{return null;}
        }
        inputDevice=Get(true,settings.MicId);speakerDevice=Get(false,settings.OutputId);
        micName.Text=inputDevice?.Name??"设备不可用，请重新选择";
        outputName.Text=speakerDevice?.Name??"设备不可用，请重新选择";
        micName.ToolTip=micName.Text;outputName.ToolTip=outputName.Text;
    }
    private void Devices(bool input)
    {
        if(session!=null || busy)return;
        Button anchor=input?micSelect:outputSelect;
        var menu=new ContextMenu{PlacementTarget=anchor,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom,
            Background=C("Panel"),Foreground=C("Ink"),MaxWidth=410};
        var items=Endpoint.List(input);
        var saved=input?settings.MicId:settings.OutputId;
        void Add(string title,string? id)
        {
            var choice=new MenuItem{Header=title,IsChecked=id==saved,Padding=new(8,6,8,6)};
            choice.Click+=(_,_)=>{
                if(input)settings.MicId=id;else settings.OutputId=id;
                RefreshDevices();Refresh();Save();
            };
            menu.Items.Add(choice);
        }
        Add("跟随系统默认设备",null);
        if(items.Count>0)menu.Items.Add(new Separator());
        foreach(var d in items)Add(d.Name+(d.Default?"  ·  默认":""),d.Id);
        menu.IsOpen=true;
    }
    private void Refresh()
    {
        bool recording=session!=null,paused=session?.Mix.Paused==true;
        bool idle=!recording && !busy;
        bool none=!settings.Mic && !settings.Desktop;
        wave.Idle=idle && !none;
        bool enabled=global?.Enabled==true;
        var keyName=GlobalKey.Text(settings.Key,settings.Mods);
        Keys(hotKeys,keyName);Keys(againKeys,keyName);
        hotHint.Text=!enabled?(settings.Key==0?"点击设置快捷键":"快捷键被占用，请更改"):recording?"再按一下停止并复制":"按一下开始，再按一下停止";
        Paint(hotHint,TextBlock.ForegroundProperty,settings.Key!=0&&!enabled?"Red":"Muted");
        againHint.Visibility=VisibleIf(enabled);
        hoursText.Text=Retention(settings.Hours);
        if(clip==null)showSettings=false;
        bool complete=clip!=null && !recording && !showSettings;
        ready.Visibility=VisibleIf(!complete);done.Visibility=VisibleIf(complete);
        returnToClip.Visibility=VisibleIf(showSettings);
        normalTip.Visibility=VisibleIf(!showSettings);
        start.Visibility=VisibleIf(!recording);
        pause.Visibility=stop.Visibility=VisibleIf(recording);
        start.IsEnabled=idle && !none;
        hotButton.IsEnabled=retentionButton.IsEnabled=!busy;
        stop.IsEnabled=pause.IsEnabled=!busy;
        play.IsEnabled=repeat.IsEnabled=fresh.IsEnabled=amend.IsEnabled=againHint.IsEnabled=!busy;
        mic.IsEnabled=pc.IsEnabled=micSelect.IsEnabled=outputSelect.IsEnabled=idle;
        start.ToolTip=enabled?"开始录音 ("+keyName+")":null;stop.ToolTip=enabled?"停止并复制 ("+keyName+")":null;
        mic.Opacity=settings.Mic?1:.8;pc.Opacity=settings.Desktop?1:.8;
        stateText.Text=busy?(starting?"正在启动…":"正在保存…"):recording?(paused?"已暂停":"正在录音"):"准备就绪";
        Paint(stateText,TextBlock.ForegroundProperty,recording && !paused?"Red":"Muted");
        Paint(dot,ShapeFill,recording && !paused?"Red":"Ghost");
        sourceHint.Text=recording?(settings.Mic&&settings.Desktop?"已选择 2 个来源":"已选择 1 个来源"):"可多选";
        hint.Text=none?"请至少选择一个录音来源":recording && settings.Mic && settings.Desktop?"两路声音将合并为一个录音文件":"录音结束后，文件将自动复制到剪贴板";
        Paint(hint,TextBlock.ForegroundProperty,none?"Red":"Muted");
        pause.Content=Caption(paused?"\uE768":"\uE769",paused?"继续":"暂停",false);
        Title=recording?(paused?"已暂停":"正在录音")+" · 轻录音":"轻录音";
        string keyTip=enabled?keyName+(recording?" 停止并复制":" 开始录音"):settings.Key==0?"快捷键已停用":"快捷键被占用";
        tray?.Update("轻录音 · "+stateText.Text+"\n"+keyTip,recording,paused);
        RefreshTimer();
    }
    private static DependencyProperty ShapeFill=>System.Windows.Shapes.Shape.FillProperty;
    private void RefreshTimer()
    {
        // No 60 ms UI timer while waiting in the tray.
        tick.IsEnabled=!closed && (session!=null || (clip!=null && IsVisible));
    }
    private void PresentBar()
    {
        try
        {
            var bar=new VoiceBar();
            voiceBar=bar;
            bar.Closed+=(_,_)=>{if(ReferenceEquals(voiceBar,bar))voiceBar=null;};
            bar.PauseRequested+=()=>{if(!closing && !busy){if(modal)CloseDialog();Pause();}};
            bar.StopRequested+=()=>{if(modal)CloseDialog();Toggle();};
            bar.CopyRequested+=CopyAgain;
            bar.RestoreRequested+=RestoreWindow;
            bar.Present(GlobalKey.Text(settings.Key,settings.Mods),this);
        }
        catch(Exception ex)
        {
            Program.Log(ex);voiceBar?.Close();
            Inform("录音已开始，语音条无法显示。可用快捷键停止。",true);
        }
    }
    private async void OnHotkey()
    {
        if(modal)
        {
            if(keyMode && keyboardField?.IsKeyboardFocusWithin==true)SetCandidate(settings.Key,settings.Mods);
            return;
        }
        if(starting){stopPending=true;return;}
        if(busy||closing||closed)return;
        if(session==null)await StartAsync(fromShortcut:true);
        else await StopAsync();
    }
    private async void Toggle()
    {
        if(busy||modal||closing||closed)return;
        if(session==null)await StartAsync();
        else await StopAsync();
    }
    private async Task StartAsync(bool fromShortcut=false)
    {
        if(!settings.Mic && !settings.Desktop){Inform("请至少选择一个录音来源。",true);return;}
        RefreshDevices();
        if(settings.Mic && inputDevice==null || settings.Desktop && speakerDevice==null)
        {
            Inform("录音设备不可用，请重新选择设备。",true);return;
        }
        voiceBar?.Close();
        ReleasePlayer();clip=null;busy=starting=true;stopPending=false;
        sources=settings.Mic?(settings.Desktop?"麦克风和电脑声音":"麦克风"):"电脑声音";
        peaks.Clear();wave.Clear();micMeter.Clear();pcMeter.Clear();
        timerText.Text="00:00:00";noticeTimer.Stop();notice?.Hide();Refresh();
        string folder=Store.NewFolder();
        try
        {
            var next=new Session(settings.Mic?inputDevice?.Id:null,settings.Desktop?speakerDevice?.Id:null,folder);
            await Task.Run(next.Start);
            session=next;
        }
        catch(Exception e)
        {
            Program.Log(e);
            try{if(Directory.Exists(folder))Directory.Delete(folder);}catch{}
            Inform(e.HResult==unchecked((int)0x80070005)?"无法使用麦克风，请检查 Windows 麦克风权限。":"无法启动录音，请检查设备是否被独占或已断开。",true);
        }
        finally {busy=starting=false;Refresh();}
        if(session!=null && fromShortcut)PresentBar();
        if(stopPending && session!=null)await StopAsync();
    }
    private void Pause()
    {
        if(session==null||busy)return;
        if(session.Mix.Paused)session.Mix.Resume();else session.Mix.Pause();
        voiceBar?.SetPaused(session.Mix.Paused);
        micMeter.Clear();pcMeter.Clear();Refresh();
    }
    private async Task StopAsync()
    {
        if(session is not Session last || busy)return;
        busy=true;var end=DateTimeOffset.Now;
        try
        {
            var stopped=last.StopAsync();voiceBar?.Saving();Refresh();
            string path=await stopped;
            clip=Store.Complete(path,end,settings.Hours,last.Mix.Duration,sources);
            cleanup.Start();
            session=null;
            preview.Load(peaks);seek=0;elapsed.Text="00:00";total.Text=Clock(clip.Length);
            fileName.Text=Path.GetFileName(clip.Path);fileName.ToolTip=clip.Path;
            var bytes=new FileInfo(clip.Path).Length;
            meta.Text=(bytes<1048576?Math.Max(1,bytes/1024)+" KB":(bytes/1048576d).ToString("0.0")+" MB")+"  ·  "+sources;
            ExpiryText();
            var ok=await Store.Copy(clip);
            Copied(ok);
            voiceBar?.ShowResult(ok);
            if(last.Error!=null){Program.Log(last.Error);Inform(ok?"设备中断，已复制中断前的录音。":"设备中断，已保留中断前的录音。",true);}
            else if(voiceBar==null && (!IsActive||WindowState==WindowState.Minimized ||!ok))
                Inform(ok?"录音已复制，按 Ctrl + V 即可粘贴":"复制失败，请点击「再次复制」。",!ok);
        }
        catch(Exception ex)
        {
            Program.Log(ex);session=null;clip=null;timerText.Text="00:00:00";wave.Clear();voiceBar?.Close();
            Inform("录音保存失败。"+ex.GetBaseException().Message,true);
        }
        finally
        {
            busy=false;micMeter.Clear();pcMeter.Clear();Refresh();
        }
    }
    private void Copied(bool success)
    {
        doneTitle.Text=success?"已复制到剪贴板":"录音已保存，复制失败";
        paste.Visibility=VisibleIf(success);
        repeat.Content=Caption("\uE8C8","再次复制",false);
        lastCopy=default;
    }
    private async void CopyAgain()
    {
        if(clip==null || busy || !repeat.IsEnabled)return;
        var previous=clip;repeat.IsEnabled=false;voiceBar?.Copying();
        bool copied=await Store.Copy(previous);
        if(clip!=previous || closed)return;
        repeat.IsEnabled=true;Copied(copied);
        voiceBar?.ShowResult(copied,again:true);
        if(copied){
            lastCopy=DateTime.Now;repeat.Content=Caption("\uE73E","已重新复制",false);
            if(voiceBar==null && (!IsVisible || showSettings))Inform("已重新复制，按 Ctrl + V 即可粘贴");
        }
        else if(voiceBar==null)Inform("无法复制，请检查文件及剪贴板。",true);
    }
    private void Ready()
    {
        voiceBar?.Close();ReleasePlayer();clip=null;wave.Clear();timerText.Text="00:00:00";
        RefreshDevices();Refresh();
    }
    private void ExpiryText()
    {
        if(clip==null)return;
        var t=clip.Expires.LocalDateTime;
        until.Text=(t.Date==DateTime.Today?"今天":t.Date==DateTime.Today.AddDays(1)?"明天":t.ToString("M 月 d 日"))+t.ToString(" HH:mm")+" 过期";
    }
    private void Play()
    {
        if(clip==null||busy)return;
        try
        {
            if(output?.PlaybackState==PlaybackState.Playing){output.Pause();play.Content=Symbol("\uE768",18,"On");return;}
            if(reader==null)
            {
                reader=clip.Path.EndsWith(".wav")?new WaveFileReader(clip.Path):new MediaFoundationReader(clip.Path);
                output=new WasapiOut(AudioClientShareMode.Shared,false,100);
                output.Init(reader);
                output.PlaybackStopped+=(sender,_)=>Dispatcher.InvokeAsync(()=>{
                    if(sender!=output)return;
                    ReleasePlayer();seek=0;elapsed.Text="00:00";preview.Progress=0;
                });
                reader.CurrentTime=TimeSpan.FromSeconds(seek*reader.TotalTime.TotalSeconds);
            }
            output!.Play();play.Content=Symbol("\uE769",18,"On");
        }catch(Exception e){Program.Log(e);ReleasePlayer();Inform("无法播放录音，请检查默认扬声器。",true);}
    }
    private void Seek(double value)
    {
        if(clip==null)return;
        seek=Math.Clamp(value,0,.999);preview.Progress=seek;
        elapsed.Text=Clock(clip.Length*seek);
        if(reader!=null)reader.CurrentTime=reader.TotalTime*seek;
    }
    private void ReleasePlayer()
    {
        var player=output;output=null;
        try{player?.Stop();player?.Dispose();}catch{}
        reader?.Dispose();reader=null;
        play.Content=Symbol("\uE768",18,"On");
    }
    private void Tick()
    {
        if(session!=null && !busy)
        {
            if(session.Error!=null){if(modal)CloseDialog();Toggle();return;}
            var mix=session.Mix;
            timerText.Text=Clock(mix.Duration,true);
            if(!mix.Paused)
            {
                float a=mix.TakePeak(0),b=mix.TakePeak(1),m=Math.Max(a,b);
                micMeter.Push(a);pcMeter.Push(b);wave.Push(m);peaks.Add(m);
                voiceBar?.UpdateAudio(Clock(mix.Duration),m);
            }
        }
        if(clip!=null)
        {
            if(reader!=null && output?.PlaybackState==PlaybackState.Playing)
            {
                seek=reader.CurrentTime.TotalSeconds/Math.Max(.01,reader.TotalTime.TotalSeconds);
                preview.Progress=seek;elapsed.Text=Clock(reader.CurrentTime);
            }
            if(lastCopy!=default && (DateTime.Now-lastCopy).TotalSeconds>1.6)
            {
                repeat.Content=Caption("\uE8C8","再次复制",false);lastCopy=default;
            }
        }
    }
    private void CheckExpiry()
    {
        if(clip==null || busy)return;
        if(clip.Expires>DateTimeOffset.Now){if(IsVisible)ExpiryText();return;}
        if(modal)CloseDialog();
        Ready();
        if(IsVisible)Inform("上一条录音已过期。");
    }
}
