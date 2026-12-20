# RW.VideoDownloader

基于 **Avalonia 12 + .NET 10** 的跨平台（Windows / Linux）`yt-dlp` 桌面下载器，采用无容器精简分层架构。

## 功能
- **自管工具链**：一键安装或主动更新 `yt-dlp`（支持 Stable / Nightly 通道）与 `ffmpeg`
- **链接解析**：单视频元数据、封面、画质档位与自定义流解析；播放列表快速探测与批量勾选下载
- **下载队列**：并发调度、结构化实时进度/速度/剩余时间、后处理状态提示、断点续传、进程树彻底取消、队列持久化
- **网络代理与 Cookies**：支持直连 / 手动 SOCKS5/HTTP 代理（内置连通性测速）/ 系统代理；支持浏览器 Cookies 与 `cookies.txt`
- **外观与日志**：基于 `Semi.Avalonia` 的深/浅色主题切换、任务原始输出日志查看与一键复制

## 构建与测试
```powershell
dotnet build RW.VideoDownloader.slnx -c Debug
dotnet build RW.VideoDownloader.slnx -c Release
dotnet test RW.VideoDownloader.slnx -c Debug
# Linux 跨平台编译验证
dotnet build Source/RW.VideoDownloader/RW.VideoDownloader.csproj -c Release -r linux-x64
# Windows x64 精简发布与打包（仅含 win-x64 原生库，依赖本机 .NET 10 运行时）
dotnet publish Source/RW.VideoDownloader/RW.VideoDownloader.csproj -c Release -r win-x64 --no-self-contained
# 或直接双击 Installer\Build Installer.bat 自动发布并编译安装包
```
