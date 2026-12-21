# Arisu Robocopy

[中文](README.md) | [English](README.en.md)

Arisu Robocopy 为 Windows 自带的 `robocopy` 提供图形界面。可以拖入多个文件或文件夹，先查看命令和模拟结果，再执行复制。

<p align="center">
  <img src="src/ArisuRobocopy.App/Assets/app-256.png" width="128" alt="Arisu Robocopy 应用图标" />
</p>

## 特点

- 默认包含源文件夹本身，可自定义单个源的目标子目录名。
- 可搜索 90 项参数、筛选已修改项、检查冲突并复制命令。
- 支持五种内置预设、自定义预设、串行队列和历史记录。
- 支持命令行和 `.rcj` 导入，以及 `.bat`、`.ps1` 和 `.rcj` 导出。
- 提供中英文界面、Mica 背景及浅色、深色和跟随系统主题。

## 运行要求

使用 Windows 11 x64 和 [.NET 10 桌面运行时](https://dotnet.microsoft.com/download/dotnet/10.0)（Windows Desktop Runtime x64）。程序免安装，需放在可写目录，否则启动时会提示，设置无法保存。

## 使用

> [!WARNING]
> `/MIR` 和 `/PURGE` 可能删除目标中的文件，`/MOV` 和 `/MOVE` 会移除已复制的源文件。首次试用请使用临时源目录和空目标目录。

1. 运行 `ArisuRobocopy.exe`。
2. 在**复制**页拖入源文件夹，选择目标。
3. 选择**复制（/E）**，核对命令预览中的实际目标和参数。
4. 单击**模拟运行**，在**运行**页检查日志和摘要。
5. 确认范围后，返回**复制**页单击**开始复制**。

更多操作见[复制与管理任务](docs/guide/copy.md)。

## 从源码构建

按[构建与测试](docs/development/build.md)准备本机 SDK、运行测试并生成 `dist/ArisuRobocopy.exe`。

## 项目结构

[项目地图](INDEX.md)列出模块、代码路径与历史任务。参与开发前请查阅[项目协作规范](AGENTS.md)。

## 许可证

本项目基于 [GNU General Public License v3.0](LICENSE) 发布。
