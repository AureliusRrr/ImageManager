# 帧集 Windows 安装包

在 Windows 11 x64 上，从项目根目录运行 PowerShell。构建使用 Visual Studio 的 Roslyn 编译器、系统 WPF 程序集、Windows Installer、makecab，以及 MSVC、Windows SDK 和 CMake。

```powershell
.\packaging\build-msi.ps1 -ReleaseVersion 1.1.8
```

安装包和 `frameshelf-version.txt` 会出现在 `out\release`。版本号使用三段数字。发布修改后的程序时递增版本号。将新版 MSI 放入原发布目录后，最后更新版本清单。安装用户启动帧集时会检查一次，此后每六小时检查。个人使用可以直接保留这个目录。若使用 HTTPS，在同一目录托管这两个文件，并在「图库设置 → 版本与更新」填写清单的完整 HTTPS 地址。

若下载的是 ZIP，请先解压，再双击 MSI 为当前用户安装。向导可用下拉列表选择本地磁盘并浏览文件夹，也可直接输入完整路径，例如 `D:\Apps\FrameShelf`。默认路径为 `%LOCALAPPDATA%\Programs\FrameShelf`，之后升级会沿用已选路径。安装目录内包含 `FrameShelf.exe`、`docs\QuickStart.txt` 、`samples\Sample.jpg` 和私有 WebP 解码模块（许可证位于 `docs\WebP-Notices.txt`）。开始菜单中搜索 **FrameShelf**。在资源管理器中右键图片，进入「打开方式」选择 FrameShelf。通过 Windows「设置 → 应用 → 安装的应用」卸载。图库、原图和 E 盘备份均独立于程序安装目录。

安装验证脚本位于 `tests\Installer.ps1`。在没有安装帧集的测试用户下，向它传入两个不同版本的 MSI（`-Baseline` 和 `-Release`），可以验证首次安装、文件关联、开始菜单、升级、降级拦截和卸载。

GitHub Actions 也会在独立的 Windows 运行器上构建两个测试版本，并运行同一脚本。验证通过后，较新的 MSI 和版本清单会作为 `FrameShelf-Installer-x64` 测试产物提供下载，不会自动发布正式版本；测试失败时可查看安装日志。安装测试检查 WebP 的「打开方式」，并启动安装后的程序验证能打开透明 WebP。
