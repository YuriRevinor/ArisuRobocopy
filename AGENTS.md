# AGENTS.md

## 基本规则

> 所有在本项目工作的 Agent 必须遵守以下规范。

### 沟通

- 思考、回复、计划、写入的文档和记忆一律用**中文**；代码标识符、命令、路径保持原样。
- 需求或设计模糊不清时，先与用户商讨。
- 大改动（如改接口、改架构）在设计后停下，经用户确认再实现。

### 文档规范

#### 结构

```
AGENTS.md         项目级开发规范、常用命令与操作约束
INDEX.md          项目地图
docs/
├── TODO.md       待办事项与任务遗留问题
├── <模块>.md      当前设计 + 任务索引
└── <模块>/
    └── NNN-YYYYMMDD-名称.md   单次任务记录
```

模块较多时可按需对模块进行分类，自行判断。

#### 流程

- 开始前读 **`AGENTS.md`**，**`INDEX.md`**，**`TODO.md`** 和相关模块文档，了解项目规范与当前设计。
- 严格按文档开发：需求 → 设计 → 实现 → 结果，每步完成即更新任务文档。
- 偏离设计时，先更新设计并说明原因。
- 琐碎修改无需详细记录。
- 完成后同步更新模块文档；涉及全局或跨模块变更时更新 INDEX。

#### 规则

- **`AGENTS.md`**：记录项目级开发规范、常用命令与操作约束，不写业务架构和模块设计。
- **`INDEX.md`**：包含项目简介、技术栈、模块关系、模块导航（职责、文档与代码路径）及全局术语与约束；仅在全局或跨模块变更时更新。
- **`TODO.md`**：按“待用户决定 / 未实现 / 工程与工具”分组，每条写清问题、优先级（P1～P3）和来源任务的链接。当前设计里不写待办，只写现行规则。
- **`<模块>.md`**：当前设计始终保持最新；任务索引列出每个任务的链接和一句话简介。
- **任务文档**：包含需求、设计、实现（含改动文件及说明）、结果；完成后不再修改，后续变更开新任务。
- **NNN** 按模块递增，日期为创建日。

## 开发规范

- 语言与框架：C#（启用 `Nullable`、`ImplicitUsings`），WPF + WPF UI，MVVM 使用 CommunityToolkit.Mvvm。
- `ArisuRobocopy.Core` 不得引用任何 WPF / WPF UI 程序集，保证可单元测试。
- UI 线程不做 I/O 与进程等待；长耗时操作一律 `async` 并支持 `CancellationToken`。
- 新增 robocopy 参数只在参数元数据表中声明，不在 UI 中硬编码开关字符串。
- 用户可见文本集中放在资源文件中，不散落在代码里。

## 常用命令

> .NET 10 下测试必须用 `--project`（global.json 已切换到 Microsoft.Testing.Platform）。
> 发布：`dist` 配置输出单个 `dist/ArisuRobocopy.exe`（框架依赖单文件 + ReadyToRun，需要 .NET 10 桌面运行时）；`dist/` 不纳入版本控制。

```powershell
dotnet build ArisuRobocopy.slnx -c Debug
dotnet test --project tests/ArisuRobocopy.Core.Tests
dotnet run --project src/ArisuRobocopy.App
dotnet publish src/ArisuRobocopy.App -p:PublishProfile=dist
```

## 操作约束

- 测试或调试真实执行 robocopy 时，只能在临时目录（如 `%TEMP%\ArisuRobocopyTest\`）内进行；**禁止**对用户真实目录使用 `/MIR`、`/PURGE`、`/MOV`、`/MOVE`。
- 不执行 `/REG`（会写注册表默认值），除非用户明确要求。
- 未经用户确认不提升管理员权限运行。
- 使用系统安装的 .NET SDK（`<sdk-path>`，`global.json` 要求 10.0.100 起、`latestFeature` 前滚），不在项目里放 SDK。
- NuGet 包缓存通过用户级环境变量 `NUGET_PACKAGES` 指定（如 `<cache-dir>\packages`，`NUGET_HTTP_CACHE_PATH`、`NUGET_PLUGINS_CACHE_PATH` 可位于同一目录下）；`nuget.config` 只配置包源，不设 `globalPackagesFolder`。若 shell 读不到这些变量（进程在设置前启动），先从 User 作用域读出再用，并用 `dotnet nuget locals all --list` 确认。
