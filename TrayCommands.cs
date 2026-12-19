using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using NAudio.Wave;

namespace QingLuYin;
internal partial class RecorderWindow
{
    private TrayIcon? tray;
    private bool showSettings;
    private WindowState restoreState=WindowState.Normal;
    private bool TrayAvailable=>tray?.Installed==true;

    internal void StartInTray()
    {
        // Create the message target, without showing or activating the main window.
        new WindowInteropHelper(this).EnsureHandle();
        try{tray=new TrayIcon(this,RestoreWindow,TrayMenu,TrayUnavailable);}
        catch(Exception ex){Program.Log(ex);TrayUnavailable();}
        Refresh();
        if(settings.Key!=0 && global?.Enabled!=true || Video.Key!=0 && screenKey?.Enabled!=true)RestoreWindow();
    }
    private void TrayUnavailable()
    {
        if(closed || TrayAvailable)return;
        RestoreWindow();
        Inform("暂时无法显示托盘图标，请保持窗口打开。",true);
    }
    private List<TrayIcon.Item> TrayMenu()
    {
        var current=session;
        var previous=clip;
        if(picker!=null)return new(){new("继续选择录屏范围",picker.Activate),new("取消录屏",picker.Cancel)};
        var items=new List<TrayIcon.Item>{new("打开设置",OpenSettings,!busy)};
        if(current==null){
            items.Add(new("开始录音\t"+GlobalKey.Text(settings.Key,settings.Mods),()=>{if(session==null&&!busy){if(modal)CloseDialog();Toggle();}},!busy));
            items.Add(new("开始录屏…\t"+GlobalKey.Text(Video.Key,Video.Mods),()=>{if(modal)CloseDialog();ChooseScreen();},!busy));
        }
        if(current!=null)
        {
            bool paused=current.Paused;
            items.Add(new((paused?"继续":"暂停")+(current is VideoSession?"录屏":"录音"),()=>{
                if(session!=current || busy || closing || current.Paused!=paused)return;
                if(modal)CloseDialog();
                Pause();
            },!busy));
            items.Add(new("停止并复制",()=>{
                if(session!=current || busy || closing)return;
                if(modal)CloseDialog();
                Toggle();
            },!busy));
        }
        else if(previous!=null)
        {
            items.Add(new(previous.IsVideo?"查看上次录屏":"查看上次录音",RestoreWindow,!busy));
            items.Add(new("再次复制",()=>{if(clip==previous)CopyAgain();},!busy && repeat.IsEnabled));
        }
        items.Add(new(""));
        items.Add(new("录音快捷键…\t"+GlobalKey.Text(settings.Key,settings.Mods),()=>{videoTab=false;OpenEditor(EditKey);},!busy&&current==null));
        items.Add(new("录屏快捷键…\t"+GlobalKey.Text(Video.Key,Video.Mods),()=>{videoTab=true;OpenEditor(EditScreenKey);},!busy&&current==null));
        items.Add(new("文件保留时间…\t"+Retention(settings.Hours),()=>OpenEditor(()=>EditTime(false)),!busy&&current==null));
        items.Add(new(""));
        items.Add(new("退出轻录音",ExitFromTray,!busy && !closing));
        return items;
    }
    private void OpenEditor(Action edit)
    {
        if(busy || closed || closing)return;
        OpenSettings();
        edit();
    }
    private void OpenSettings()
    {
        if(busy || closed || closing)return;
        if(modal)CloseDialog();
        if(output?.PlaybackState==PlaybackState.Playing)Play();
        PauseMovie();showSettings=clip!=null;
        if(showSettings){timerText.Text="00:00:00";wave.Clear();}
        if(session==null)RefreshDevices();
        Refresh();
        BringToFront();
    }
    internal void RestoreWindow()
    {
        if(closed || closing || videoStarting)return;
        if(picker!=null){picker.Activate();return;}
        if(showSettings && !modal){showSettings=false;Refresh();}
        BringToFront();
    }
    private void BringToFront()
    {
        if(WindowState==WindowState.Minimized)WindowState=restoreState;
        if(!IsVisible)Show();
        LoadMovie();
        Activate();
    }
    private void HideToTray()
    {
        if(closed || closing || !TrayAvailable)return;
        // An editor hidden in the background must never consume the global key.
        if(modal)CloseDialog();
        if(output?.PlaybackState==PlaybackState.Playing)Play();
        Hide();
    }
    private void HandleStateChange()
    {
        if(WindowState!=WindowState.Minimized){restoreState=WindowState;return;}
        if(TrayAvailable)
            Dispatcher.InvokeAsync(()=>{if(WindowState==WindowState.Minimized)HideToTray();},DispatcherPriority.Normal);
    }
    private void ClosingWindow(object? sender,CancelEventArgs args)
    {
        if(closing && !busy && session==null)return;
        args.Cancel=true;
        if(closing)return;
        // WPF does not allow changing visibility from inside a Closing callback.
        Dispatcher.InvokeAsync(()=>{if(TrayAvailable)HideToTray();else ExitFromTray();});
    }
    private async void ExitFromTray()
    {
        if(closed || closing || busy)return;
        if(modal)CloseDialog();
        if(session!=null)
        {
            RestoreWindow();
            closing=true;
            if(MessageBox.Show(this,"是否停止录制、复制文件并退出？","轻录音",MessageBoxButton.OKCancel,
                MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)
            {closing=false;return;}
            await StopAsync();
            if(clip==null || paste.Visibility!=Visibility.Visible){closing=false;return;}
        }
        closing=true;
        Close();
    }
}
