# 轻录音

基于 WPF 和 NAudio 的 Windows x64 托盘录音工具。支持单独或同时录制麦克风和电脑声音。默认按一次 F8 开始，再按一次停止并将音频文件复制到剪贴板。只有快捷键启动录音时才显示置顶语音条。

## 本地构建

在 Windows 上安装 .NET 8 SDK，然后在仓库根目录运行以下命令。

~~~powershell
dotnet publish .\QingLuYin.csproj -c Release -o .\publish
~~~

生成的程序为 **publish\轻录音.exe**，运行需要 .NET 8 Desktop Runtime（x64）。如果已有实例在托盘运行，请先从托盘菜单退出，再启动新构建的版本。

详见[使用说明](./使用说明.md)和 [NAudio 许可](./NAudio-LICENSE.txt)。
