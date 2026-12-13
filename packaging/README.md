# 帧集 Windows 安装包

Windows 11 x64 上需有 Visual Studio Build Tools（MSBuild、MSVC、Windows SDK）、CMake 和 Inno Setup 6.7.4。用 PowerShell 从项目根目录运行：

```powershell
.\packaging\build-inno.ps1 -ReleaseVersion 1.1.16
```

若 ISCC.exe 不在默认位置或 PATH，传入 `-ISCC`。脚本下载并校验简体中文语言文件。安装包 `FrameShelf-1.1.16-x64-Setup.exe` 和单行版本清单 `frameshelf-version.txt` 输出到 `out\release`。发布时提高版本号，把新版安装包放到同一发布目录后再更新清单。可在「图库设置 → 更新」指定本地目录或 HTTPS 清单；1.1.8 及更旧的程序仍只认识 MSI 安装包，首次换到 Inno Setup 请手动下载。

新安装可自行选择可写磁盘和路径，默认使用 `%LOCALAPPDATA%\Programs\FrameShelf`，Inno 安装之间升级保留路径。程序文件、`docs`、`samples` 与图库独立存放。在 Windows「设置 → 应用」可卸载。首次从 MSI 切换时，先卸载旧版程序，然后运行 Inno 向导并按需重新选择原目录；图库、收藏和原图不会移除。旧的 `build-msi.ps1` 保留作历史兼容测试，不是新版本发布入口。

升级前，安装向导会检查当前安装目录中已注册的帧集卸载程序和卸载记录能否更新。若提示文件被占用，请关闭帧集的卸载窗口，等它退出再重试。没有可见窗口时，保存工作并重启 Windows 后再试。请保留原来的卸载文件。若旧安装包在保存卸载信息时失败并回滚，解除占用后可在原目录重新安装，恢复开始菜单快捷方式和「打开方式」。

GitHub Actions 用固定的 Inno 编译器和实际旧版 MSI 测试迁移保护、向导自选目录、升级和卸载，产物名为 `FrameShelf-Installer-x64`。测试安装包没有代码签名。
