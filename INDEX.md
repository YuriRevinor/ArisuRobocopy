# INDEX

## 项目简介

ArisuRobocopy：Windows `robocopy` 的图形界面。支持 robocopy 全部常规参数，并扩展了“包含源文件夹本身”的复制方式（原版只能复制目录下的内容）。

> 状态：首个版本已实现（M1～M6），界面待用户验收。

## 技术栈

C# / .NET 10（`net10.0-windows`）、WPF、WPF UI 4.3、CommunityToolkit.Mvvm 8.4、Microsoft.Extensions.DependencyInjection、xUnit v3（Microsoft.Testing.Platform）。发布：框架依赖单文件 + ReadyToRun，输出 `dist/ArisuRobocopy.exe`（约 9 MB）。

## 模块关系

```
ArisuRobocopy.App (WPF UI / MVVM)
        │ 引用
        ▼
ArisuRobocopy.Core (参数元数据 / 命令生成与解析 / 执行 / 输出解析 / 任务模型)
        │ 启动进程
        ▼
   robocopy.exe
```

## 模块导航

| 模块 | 职责 | 文档 | 代码 |
|------|------|------|------|
| architecture | 总体架构与跨模块设计 | [docs/architecture.md](docs/architecture.md) | — |
| core | 参数元数据、命令生成/解析、执行、输出解析、持久化 | [docs/core.md](docs/core.md) | `src/ArisuRobocopy.Core/`、`tests/ArisuRobocopy.Core.Tests/` |
| app | 界面、交互、运行队列、本地化 | [docs/app.md](docs/app.md) | `src/ArisuRobocopy.App/` |

## 全局术语

| 术语 | 含义 |
|------|------|
| 包含源文件夹本身 | 实际目标 = 目标路径 \ 子文件夹名，使源目录本身出现在目标下 |
| 任务（Job） | 源、目标与全部选项的快照，可保存与重复运行 |
| 预设 | 内置或用户保存的一组参数模板 |
| 预扫描 | 正式复制前以 `/L` 统计文件数与总字节，用于总进度 |

## 全局约束

- Core 不依赖 WPF。
- 构建使用本机 .NET SDK 和本机 NuGet 包缓存（`NUGET_PACKAGES`），项目内不放 SDK 或包。
- 参数只在元数据表声明一处；界面文本只在中英两份字符串表中。
- 危险参数（`/MIR`、`/PURGE`、`/MOV`、`/MOVE`）执行前必须确认。
- 便携：程序只在自身目录下的 `Data` 写入数据（配置、任务、历史、日志），不写入 %APPDATA% 等其他目录。
