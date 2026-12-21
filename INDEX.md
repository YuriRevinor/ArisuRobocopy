# ArisuRobocopy 项目地图

ArisuRobocopy 是 Windows `robocopy` 的图形界面。首次使用见[复制与管理任务](docs/guide/copy.md)，维护项目从[协作规范](AGENTS.md)和[待办事项](docs/TODO.md)开始。

## 项目简介

界面把路径、筛选条件和参数组合为复制任务。核心库为每个源生成调用计划，解析运行日志，并将进度和结果提供给界面。

## 技术栈

项目使用 C#、.NET 10（`net10.0-windows`）、WPF、[WPF UI](https://github.com/lepoco/wpfui) 4.3、CommunityToolkit.Mvvm 8.4 和 Microsoft.Extensions.DependencyInjection。测试采用 xUnit v3 与 Microsoft.Testing.Platform。

## 模块关系

App 引用 Core，Core 启动 `robocopy.exe`。日志经 Core 解析为快照，由 App 定时读取。跨模块数据流见[总体架构](docs/architecture/overview.md)。

## 模块导航

| 模块 | 职责 | 代码与测试 |
| --- | --- | --- |
| [App](docs/modules/app.md) | 编辑、队列、运行监控与本地化 | [界面项目](src/ArisuRobocopy.App/) |
| [Core](docs/modules/core.md) | 参数、命令、执行、解析与存储 | [核心库](src/ArisuRobocopy.Core/)、[测试项目](tests/ArisuRobocopy.Core.Tests/) |

## 全局术语

| 术语 | 含义 |
| --- | --- |
| 包含源文件夹本身 | 实际目标 = 目标路径 \ 子文件夹名，使源目录本身出现在目标下 |
| 任务（Job） | 源、目标与全部选项的快照，可保存与重复运行 |
| 预设 | 内置或用户保存的一组参数模板 |
| 预扫描 | 正式复制前以 `/L` 统计文件数与总字节，用于总进度 |

## 全局约束

- Core 不依赖 WPF。参数统一在 `OptionCatalog.All` 声明，中英文资源键保持一致。
- 默认在非模拟运行或入队前确认危险参数。便携数据位于程序目录下的 `Data`，用户指定的复制、导出与日志路径另计。
- 仓库内不存放 SDK、包缓存或 `dist/` 产物。详见[构建与测试](docs/development/build.md)、[文档规范](docs/development/docs-style.md)与[提交与发布规范](docs/development/release.md)。

## 历史任务

按创建日排序，同日按原路径升序分配全局编号。正文中的标题编号与引用保留原模块语境。遇到旧相对链接时按下表定位，尤其是原架构任务 002 引用的同目录 001，现为 006。另两处跨目录引用分别从 001 指向 006、从 006 指向 001。

| 原路径 | 全局任务 |
| --- | --- |
| `docs/app/001-20261207-界面调整与便携化.md` | [001-20261207-界面调整与便携化](docs/tasks/001-20261207-界面调整与便携化.md) |
| `docs/app/002-20261207-内置预设可编辑.md` | [002-20261207-内置预设可编辑](docs/tasks/002-20261207-内置预设可编辑.md) |
| `docs/app/003-20261207-预设记忆与队列页.md` | [003-20261207-预设记忆与队列页](docs/tasks/003-20261207-预设记忆与队列页.md) |
| `docs/app/004-20261207-预设改动标记与启动预设.md` | [004-20261207-预设改动标记与启动预设](docs/tasks/004-20261207-预设改动标记与启动预设.md) |
| `docs/app/005-20261207-临时预设统一命名.md` | [005-20261207-临时预设统一命名](docs/tasks/005-20261207-临时预设统一命名.md) |
| `docs/architecture/001-20261207-总体方案.md` | [006-20261207-总体方案](docs/tasks/006-20261207-总体方案.md) |
| `docs/architecture/002-20261210-改用本机SDK与NuGet缓存.md` | [007-20261210-改用本机SDK与NuGet缓存](docs/tasks/007-20261210-改用本机SDK与NuGet缓存.md) |
