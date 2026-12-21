# 构建与测试

本页供在 Windows 11 x64 上从源码运行、测试或打包的维护者使用。命令均在仓库根目录的 PowerShell 中执行。

## 检查环境

使用系统安装的 .NET 10 SDK（如 `<sdk-path>`）。[global.json](../../global.json) 从 10.0.100 起按 `latestFeature` 前滚。SDK 和包缓存均放在仓库外。[nuget.config](../../nuget.config) 只配置 nuget.org 包源，不设置 `globalPackagesFolder`。

可通过用户级环境变量 `NUGET_PACKAGES` 指定包目录（如 `<cache-dir>\packages`），HTTP 和插件缓存通过 `NUGET_HTTP_CACHE_PATH` 与 `NUGET_PLUGINS_CACHE_PATH` 配置在同一上级目录下。未指定包目录时，默认位置为 `%USERPROFILE%\.nuget\packages`。

```powershell
dotnet --version
dotnet nuget locals all --list
```

若终端早于用户变量设置时间启动，在当前会话重新读取已配置的变量。

```powershell
foreach ($name in 'NUGET_PACKAGES','NUGET_HTTP_CACHE_PATH','NUGET_PLUGINS_CACHE_PATH') {
    $value = [Environment]::GetEnvironmentVariable($name, 'User')
    if ($value) { Set-Item -Path "Env:$name" -Value $value }
}
```

再次执行 `dotnet nuget locals all --list` 核对三个缓存路径。

## 构建并运行

```powershell
dotnet build ArisuRobocopy.slnx -c Debug
dotnet run --project src/ArisuRobocopy.App
```

启动后检查主窗口和数据目录可写提示。关闭程序后再打包。

## 运行测试

测试项目使用 xUnit v3 和 Microsoft.Testing.Platform，必须传入 `--project`。

> [!WARNING]
> 真实复制测试和调试仅限临时目录，如 `%TEMP%\ArisuRobocopyTest\`。禁止对真实用户目录使用 `/MIR`、`/PURGE`、`/MOV`、`/MOVE`。避免使用会改写注册表默认值的 `/REG`。

```powershell
dotnet test --project tests/ArisuRobocopy.Core.Tests
```

检查单元与集成测试汇总。Core 测试不覆盖 WPF 的布局和交互。

## 打包单文件

> [!WARNING]
> 打包会更新 `dist/ArisuRobocopy.exe`。需要保留旧文件时先备份。

```powershell
dotnet publish src/ArisuRobocopy.App -p:PublishProfile=dist
```

[dist 配置](../../src/ArisuRobocopy.App/Properties/PublishProfiles/dist.pubxml) 使用 Release、`win-x64`、框架依赖单文件和 ReadyToRun。目标机需要 .NET 10 桌面运行时 x64。此配置无需在 `%TEMP%\.net` 解包原生库。`dist/` 不纳入版本控制。
