# Arisu Robocopy

[中文](README.md) | [English](README.en.md)

Arisu Robocopy provides a graphical interface for Windows' built-in `robocopy`. Drag and drop multiple files or folders, inspect the generated command and dry-run results, and then run the copy.

<p align="center">
  <img src="src/ArisuRobocopy.App/Assets/app-256.png" width="128" alt="Arisu Robocopy icon" />
</p>

## Features

- Includes the source folder itself by default, with customizable target subfolder names per source.
- Search 90 options, filter modified settings, detect conflicts, and copy the generated command.
- Five built-in presets, custom presets, serial queue, and run history.
- Import from command lines and `.rcj` files; export to `.bat`, `.ps1`, and `.rcj`.
- Bilingual (Chinese / English) UI, Mica backdrop, and Light, Dark, or System themes.

## Requirements

Windows 11 x64 and the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (Windows Desktop Runtime x64). The app is portable and must be placed in a writable directory; otherwise it warns on startup and cannot save settings.

## Usage

> [!WARNING]
> `/MIR` and `/PURGE` may delete files in the destination, and `/MOV` and `/MOVE` remove source files after copying. Try with temporary source and empty destination folders first.

1. Run `ArisuRobocopy.exe`.
2. On the **Copy** page, drag in source folders and choose a destination.
3. Select **Copy (/E)** and verify the actual destination and options in the command preview.
4. Click **Dry run** and review the logs and summary on the **Run** page.
5. Once verified, return to the **Copy** page and click **Start copy**.

For more details, see [Copy and Manage Jobs](docs/guide/copy.en.md).

## Build from Source

Follow [docs/development/build.md](docs/development/build.md) (Chinese) to configure the local SDK, run tests, and publish `dist/ArisuRobocopy.exe`.

## Project Structure

See [INDEX.md](INDEX.md) (Chinese) for modules, source paths, and historical tasks. Before contributing, please read [AGENTS.md](AGENTS.md) (Chinese).

## License

This project is licensed under the [GNU General Public License v3.0](LICENSE).
