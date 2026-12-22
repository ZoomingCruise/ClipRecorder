# ClipRecorder 轻录音 · Windows 录音与录屏

轻录音是一款常驻 Windows 系统托盘的录音和录屏工具。用全局快捷键录下语音、电脑声音或屏幕，停止后直接按 **Ctrl + V**，就能把音频或视频文件粘贴到聊天窗口、问题单或文件夹。

**ClipRecorder is a Windows screen recorder and audio recorder that copies the finished file to the clipboard.** Capture a region, a monitor or an application window. Record microphone and system audio together, use either source alone, or make a silent MP4.

[快速上手](#快速上手) · [完整使用说明](./使用说明.md) · [English guide](#english-guide) · [Build from source](#build-from-source)

<p align="center">
  <img src="docs/screenshots/audio.png" width="31%" alt="录音设置 · Record microphone and system audio together with WASAPI">
  <img src="docs/screenshots/screen.png" width="31%" alt="录屏设置 · Select a region, full screen or application window">
  <img src="docs/screenshots/paste.png" width="31%" alt="录屏完成 · Preview the MP4 and paste the video file from the clipboard">
</p>

## 快速上手

按下表中的默认快捷键即可操作。首次使用请先[编译程序](#build-from-source)。启动后在系统托盘找到蓝色波形图标，右键选择「打开设置」可更换设备、快捷键和存放位置。

| 想做什么 | 操作 | 输出 |
| --- | --- | --- |
| 给同事发语音说明 | 只勾选麦克风，按 **F8** 开始，再按 **F8** 结束 | M4A 音频 |
| 录制电脑内部声音 | 选择「电脑声音」和正在播放的设备。需要同时讲解时再勾选麦克风 | 一份混音文件 |
| 录制软件问题的复现步骤 | 按 **F9**，框选区域或单击应用窗口，按 **Enter** 开始，再按 **F9** 结束 | MP4 视频 |
| 录制无声操作演示 | 关闭录屏面板的两个声音来源，选择整屏、区域或窗口 | 无音轨的 MP4 |

录制结束后，在支持文件粘贴的应用里按 **Ctrl + V**。剪贴板被覆盖时，可以从托盘「再次复制」。**原文件默认 1 小时后自动删除**，自选目录也适用。要长期保存，请在到期前粘贴一份副本到其他文件夹。

- 录音和录屏分别记住声音来源。窗口录制只限定画面范围，电脑声音仍包含所选输出设备上其他应用的声音。
- 录屏支持暂停、继续、显示或隐藏鼠标指针，最高 1080p，可选 30 或 60 帧/秒。按 **Esc** 可在开始前取消选择。
- 音频和视频可分别指定存放位置，保留时长可设为 1 小时至 99 天 23 小时。更改目录只影响新文件。

## English guide

ClipRecorder runs in the Windows system tray. It works well for recording a quick voice note, narrating a software demo or attaching a bug reproduction video to an issue. The interface is in Simplified Chinese. Recordings are processed locally. The app does not upload clips or create sharing links.

1. [Build and run the app](#build-from-source). Click the blue waveform icon in the notification area to open settings. Both global hotkeys are customizable.
2. **Audio recording** — On the 录音 tab, select 麦克风 (microphone), 电脑声音 (system audio via WASAPI loopback) or both. Press **F8** to start and press it again to stop. The app encodes AAC in M4A with a WAV fallback.
3. **Screen recording** — Press **F9**, choose a region, an entire monitor or a specific window, then press **Enter**. Press **Esc** to cancel before recording. Use the floating bar to pause or resume. Press **F9** again to finish the H.264 MP4. Turn off both audio sources for silent video.
4. **Paste the file** — Press **Ctrl + V** in File Explorer or any app that accepts file attachments from the clipboard. The clipboard holds a file reference. Paste a permanent copy before the original expires.

Window capture isolates the picture only. System audio includes every app playing through the selected output device. Audio-only and screen recording sessions run one at a time.

| Storage | Default location |
| --- | --- |
| Audio recordings | `%TEMP%\QingLuYin\Audio` |
| Screen recordings | `%TEMP%\QingLuYin\Video` |
| Settings and expiration index | `%LOCALAPPDATA%\QingLuYin` |

The default retention period is **one hour**. It also applies to custom recording folders. After you exit, a cleanup process can remain active until pending clips expire. It does not capture audio or video.

## Build from source

在 Windows x64 上安装 .NET 8 SDK。录屏需要 Windows 10 版本 2004 或更高版本、媒体功能和 Visual C++ x64 运行库。程序使用简体中文界面。

Use Windows 10 version 2004 or later, including Windows 11, on x64. Install the .NET 8 SDK for development. The published executable requires the .NET 8 Desktop Runtime (x64), Windows media features and the Visual C++ 2015–2022 x64 runtime.

```powershell
git clone https://github.com/ZoomingCruise/ClipRecorder.git
cd ClipRecorder
dotnet publish .\QingLuYin.csproj -c Release -o .\publish
& ".\publish\轻录音.exe"
```

启动后程序收在托盘中。升级前请从托盘退出旧版本。If an instance is already running, launching the executable again opens its window.

### Storage checks

```powershell
dotnet run --project .\tests\StorageChecks.csproj -c Release
```

测试在独立临时目录运行，覆盖自选路径、文件被占用、跨目录到期清理和已修改文件保护。The checks use an isolated test directory and leave the Windows clipboard untouched.

## Source map

| 功能 / Component | Implementation |
| --- | --- |
| 麦克风及电脑声音 / Microphone and WASAPI loopback mixing | [Audio.cs](./Audio.cs) |
| 区域、显示器与窗口 / Monitor coordinates and window selection | [ScreenPicker.cs](./ScreenPicker.cs), [DesktopCapture.cs](./DesktopCapture.cs) |
| 录屏与编码 / Windows Graphics Capture and H.264 encoding | [VideoSession.cs](./VideoSession.cs), [ScreenCommands.cs](./ScreenCommands.cs) |
| 全局快捷键和托盘 / Global hotkeys and system tray | [Hotkey.cs](./Hotkey.cs), [TrayCommands.cs](./TrayCommands.cs) |
| 文件粘贴与到期清理 / Clipboard file drop and retention | [Storage.cs](./Storage.cs), [RecordingFiles.cs](./RecordingFiles.cs), [FolderSettings.cs](./FolderSettings.cs) |

Built with C#, WPF and .NET 8. Third-party licenses are included for [NAudio 2.2.1](./NAudio-LICENSE.txt) and [ScreenRecorderLib 7.0.1](./ScreenRecorderLib-LICENSE.txt).
