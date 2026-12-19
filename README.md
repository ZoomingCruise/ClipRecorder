# 轻录音 1.3

Windows x64 托盘应用，基于 WPF、NAudio 和 ScreenRecorderLib。录制结束后将文件复制到 Windows 剪贴板。默认 F8 切换录音，F9 选择录屏范围或结束录屏。更新时保留原有录音快捷键。

- 录音支持麦克风、电脑声音或两路混音。仅从快捷键启动录音时显示悬浮语音条。
- 录屏支持单屏区域、整块显示器和应用窗口。支持静音或录制声音、拖动控制条、暂停、继续、MP4 预览和跳转。
- 两类文件可分别选目录，默认位于 `%TEMP%\QingLuYin\Audio` 和 `%TEMP%\QingLuYin\Video`。自选目录也执行到期清理。详见[使用说明](./使用说明.md)。

## 本地构建

在 Windows 上安装 .NET 8 SDK，在仓库根目录运行以下命令。

~~~powershell
dotnet publish .\QingLuYin.csproj -c Release -o .\publish
~~~

生成的 `publish\轻录音.exe` 依赖 .NET 8 Desktop Runtime（x64）。录屏使用 Windows Graphics Capture、Media Foundation 和 ScreenRecorderLib 的 x64 原生组件，运行环境需支持 Windows 10 2004 或更高版本，并安装 Visual C++ 2015–2022 x64 运行库。首次运行时单文件包自动解压依赖。升级前先从托盘退出旧版本。

## 本地检查

运行 `dotnet run --project .\tests\StorageChecks.csproj -c Release` 可验证自选目录、设置持久化、文件占用、改目录后到期清理和文件保护。检查使用独立临时目录，不读取现有设置或修改系统剪贴板。

## 实现

- `ScreenPicker.cs` 与 `DesktopCapture.cs` 负责按显示器处理物理像素坐标和窗口句柄。录制窗口时不会切换成桌面区域。
- `VideoSession.cs` 和 `Audio.cs` 负责采集与编码。`ScreenCommands.cs`、`RecorderWindow.cs` 和 `TrayCommands.cs` 处理快捷键与录制状态。
- `RecordingFiles.cs` 负责新文件的暂存、命名和清理。索引记录文件路径、到期时间、大小和时间戳。清理时只检查已登记的文件。`Storage.cs` 同时兼容旧版录音的到期标记。

许可证见 [NAudio 2.2.1](./NAudio-LICENSE.txt) 和 [ScreenRecorderLib 7.0.1](./ScreenRecorderLib-LICENSE.txt)。
