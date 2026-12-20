# RW.VideoDownloader — 项目开发约定

## 1. 技术栈与目录结构
- **技术栈**：`.NET 10.0`（跨平台 Windows / Linux）、`Avalonia 12.2.2`、`Semi.Avalonia 12.2.0`、`FluentIcons.Avalonia 2.1.345`、`CommunityToolkit.Mvvm 8.4.2`、`RW.Common 1.0.56`（本地 `./Nugets/` 离线包）。
- **无容器精简 3 工程结构**：
  - `Source/RW.VideoDownloader.Core`：跨平台核心配置、数据模型、工具链管理、`yt-dlp` 调用与队列调度。
  - `Source/RW.VideoDownloader`：Avalonia 桌面应用与视图层。
  - `Source/RW.VideoDownloader.Tests`：xUnit + `Avalonia.Headless.XUnit` 自动化测试。
- **服务生命周期**：采用无容器静态单例模式（`public static XxxService Instance { get; } = new();`），启动阶段由 `ServicePool.Initialize()` 显式初始化。

## 2. 编码与架构约定（对齐 `.editorconfig`）
- **Tab 缩进（宽度 4）+ CRLF**、文件级 `namespace`、不加冗余 `this.`。
- **K&R 同行左花括号**（类、方法、控制流的 `{` 均在同一行末尾）。
- **严禁使用 `var`**：局部变量一律显式声明类型（配合目标类型 `new(...)` 与集合表达式 `[]`）。
- null 判断使用 `is null` / `is not null`；`catch (Exception ex)` 先 `Debug.WriteLine(ex);`；丢弃返回值写 `_ = ...`。
- 所有可编辑 `TextBox` 显式设置 `MaxLength="{x:Static configs:InputLimits.*}"`。
- 严格保持编译 **0 Warnings, 0 Errors**。
- `ProgressBar` 严禁硬编码 `IsIndeterminate="True"`，须绑定受控活跃状态。
- 外部进程调用一律使用 `ProcessStartInfo.ArgumentList.Add(...)` 并在 URL 前加 `--` 分隔，取消时调用 `process.Kill(entireProcessTree: true)`。
