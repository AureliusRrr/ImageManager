# 帧集 FrameShelf

帧集是 Windows 11 x64 上的本地图片管理器，支持 JPEG、PNG 和静态 WebP；安装包自带 WebP 备用解码器，不要求另外安装商店扩展。添加目录后，帧集会扫描子目录并监测文件变化。原图存放在你选择的位置，图库用 SQLite 保存收藏、收藏夹和浏览位置。同一图库打开多个窗口时，收藏变化会同步，不会让已放大的图片跳回全图。

## 浏览与整理

- 点「打开图片」、按 `Ctrl+O` 或把一张图片拖进图库，可以查看单张图片，不用先添加目录。大图中按 `F` 收藏，按 `Esc` 返回图库。JPEG 会按相机记录的方向显示，不修改原图。

- 在「最近添加」「我的收藏」或收藏夹里按 `Ctrl+F` 搜索。可以用空格组合多个文件名或路径关键词，按 `Esc` 清除输入。
- 按添加时间、文件名、修改时间或文件大小排序，也可以筛选找不到原图的记录。按名称排序及直接打开图片后浏览同目录时，文件名里的数字按数值排列，例如 1、2、10。图库中用方向键按网格移动，`Home` / `End` 跳到首尾；双击或按 `Enter` 打开，大图中的左右箭头沿当前结果切换。按 `F11` 全屏并暂时隐藏缩略图条，按 `Esc` 先退回普通大图。点「1:1」或按 `Ctrl+1` 按原始像素查看，`+` / `-` 缩放，`Ctrl+0` 恢复适应窗口。大尺寸图片先按屏幕尺寸读取预览，放大时再读取原始像素。
- 右键缩略图可收藏、移动、复制路径或在资源管理器中显示。原图移动后，可在「缺失原图」筛选中重新定位并保留收藏记录。
- 在「图库设置」配置备份目录。图库备份包含收藏、添加日期和设置。原图需要用你自己的方式备份。

在「图库设置 → 外观」可调整主题、缩略图大小，以及是否显示大图下方的缩略图。启用 Windows 对比度主题时，帧集优先跟随系统配色，照片本身不变。

在「图库设置 → 关于帧集」可以直接查看并复制版本信息。GitHub Actions 构建同时显示源码提交编号，便于辨认同一版本号下的不同测试版。

## Windows 安装

在 GitHub Actions 已通过的运行中，下载并解压 `FrameShelf-Installer-x64`，运行其中的 `FrameShelf-…-x64-Setup.exe`。Inno Setup 向导可选有写权限的本地磁盘和目录。安装目录下有快速开始文档和示例图片，图库仍独立存放。已安装旧版 MSI 时，请先从 Windows「设置 → 应用」卸载旧版程序，再运行新向导；这不会删除图库、收藏或原图。

## 构建和验证

在 Windows 11 x64 上安装 Visual Studio Build Tools 的 MSBuild、MSVC x64 和 Windows SDK 组件，并让 CMake（3.20 或以上）可在 PowerShell 中运行，从仓库根目录运行 PowerShell。

```powershell
.\build.ps1
.\out\FrameShelf.exe
```

冒烟测试使用临时图库和内置样图，可重复运行。

```powershell
$smoke = .\build.ps1 -SmokeTest
$fixtures = Join-Path $env:TEMP ([Guid]::NewGuid().ToString('N'))
& $smoke $fixtures (Join-Path $PWD 'prototype\art')
```

构建会下载并校验固定版本的 libwebp 源码。只依赖系统解码器的开发构建可传入 `-SystemWebpOnly`，但不能保证支持 WebP。安装包的构建步骤见 [安装包打包说明](packaging/README.md)。

可额外运行冒烟程序并追加 `--measure-idle-scan`（使用新的临时目录），比较一万张合成图片的重复扫描耗时与 CPU 时间。GitHub Actions 手动运行也可勾选该基准。
