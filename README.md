<p align="center">
  <img src="src/ArisuRobocopy.App/Assets/app-256.png" width="128" alt="Arisu Robocopy" />
</p>

<h1 align="center">Arisu Robocopy</h1>

<p align="center">Windows <code>robocopy</code> 的图形界面，基于 WPF + WPF UI（Fluent 风格）</p>

---

## 特点

- **包含源文件夹本身**：原版 robocopy 只复制源文件夹里的内容。开启后会复制到“目标\源文件夹名”，和资源管理器的复制行为一致。子文件夹名可以自定义。默认开启。
- **全部参数**：90 个 robocopy 参数，分为复制、文件选择、重试、日志、限速等类别。可以搜索、只看已修改的项，并检查参数之间的冲突。实时显示完整命令行，可以一键复制。
- **多个源**：可以拖入多个文件夹或文件，每个源单独运行一次 robocopy。
- **预设**：内置“复制、增量备份、镜像同步、移动、只复制目录结构”五个预设，默认 `/MT:8 /R:3 /W:5`。可以用当前参数覆盖内置预设，也可以随时还原；还可以另存为自己的预设。新建任务使用“复制”预设的参数。
- **运行与监控**：
  - 显示总进度、速度、剩余时间和统计，日志、错误、摘要分开显示。
  - 支持暂停和停止。
  - 可以先模拟运行（`/L`）。
  - 可以先预扫描，用来计算总进度。
- **队列与历史**：任务可以加入队列依次执行，可以保存后重复运行，运行记录保存在历史里。
- **导入和导出**：
  - 可以导入命令行或 `.RCJ` 作业文件。
  - 可以导出为 `.bat`、`.ps1` 或 `.rcj`。
- **安全**：执行 `/MIR`、`/PURGE`、`/MOV`、`/MOVE` 这类会删除或移动文件的参数前，会先要求确认。
- **便携**：配置、任务、历史和日志都写在程序目录下的 `Data` 文件夹，不写入 `%APPDATA%`、注册表等其他位置。
- **其他**：中英双语，浅色、深色或跟随系统主题，Mica 背景。窗口不在前台时，任务结束会闪烁任务栏并播放提示音。

## 运行要求

- Windows 11
- [.NET 10 桌面运行时](https://dotnet.microsoft.com/download/dotnet/10.0)（Windows Desktop Runtime x64）

## 使用

1. 构建或下载 `ArisuRobocopy.exe`，放在任意文件夹中直接运行，不需要安装。
2. 在“复制”页添加源（可以直接拖入），再选择目标。
3. 选择预设或调整常用选项。更多参数在“高级参数”页设置。
4. 确认底部的命令预览，然后点“开始复制”。也可以先点“模拟运行”，或者“加入队列”。

> 程序目录需要可写，否则启动时会提示，设置也无法保存。

## 从源码构建

需要本机安装 .NET 10 SDK（10.0.100 或更高的功能带）。NuGet 包缓存使用本机的全局包目录（由 `NUGET_PACKAGES` 环境变量决定，未设置时为 `%USERPROFILE%\.nuget\packages`），仓库只在 `nuget.config` 中指定包源。

```powershell
# 构建
dotnet build ArisuRobocopy.slnx -c Debug

# 运行
dotnet run --project src/ArisuRobocopy.App

# 测试（.NET 10 使用 Microsoft.Testing.Platform，需要 --project）
dotnet test --project tests/ArisuRobocopy.Core.Tests

# 发布为单个 exe：dist/ArisuRobocopy.exe（依赖框架、ReadyToRun）
dotnet publish src/ArisuRobocopy.App -p:PublishProfile=dist
```

## 项目结构

```
src/ArisuRobocopy.Core/        参数元数据、命令生成与解析、执行、输出解析、持久化（不依赖 WPF）
src/ArisuRobocopy.App/         WPF 界面（MVVM，CommunityToolkit.Mvvm）
tests/ArisuRobocopy.Core.Tests/ 单元测试与集成测试（xUnit v3）
docs/                          设计文档与任务记录
```

技术栈：C# / .NET 10、WPF、[WPF UI](https://github.com/lepoco/wpfui) 4.3、CommunityToolkit.Mvvm、Microsoft.Extensions.DependencyInjection。

设计和开发规范见 [INDEX.md](INDEX.md) 和 [AGENTS.md](AGENTS.md)。
