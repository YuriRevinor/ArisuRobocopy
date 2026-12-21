# Copy and Manage Jobs

[中文](copy.md) | [English](copy.en.md)

This page explains how to verify where files will land, reuse options, and inspect run results. For first-time launch prerequisites, see [Requirements](../../README.en.md#requirements).

## Verify the Copy Scope

Drag `D:\Sample` onto the **Copy** page and choose `E:\Backup` as the destination. **Include the source folder itself** is enabled by default, so `D:\Sample\a.txt` is copied to `E:\Backup\Sample\a.txt`. When turned off, it lands at `E:\Backup\a.txt`.

When there is a single folder source, you can edit the target subfolder name. A single file source is converted to its parent folder plus a filename filter. Multiple sources invoke `robocopy` separately—check each command in the preview to avoid accidentally targeting the same directory.

> [!WARNING]
> With **Include the source folder itself** turned off, **Mirror (/MIR)** can clear the entire destination directory. **Confirm risky runs** is enabled by default; turning it off skips confirmation prompts for dangerous switches. Extra arguments are passed through verbatim, so review them separately.

## Choose and Save Presets

All built-in presets originally include `/MT:8 /R:3 /W:5`. New jobs start with the current **Copy** preset, including any saved overrides.

| Preset | Extra options | Purpose |
| --- | --- | --- |
| Copy | `/E` | Copy subdirectories, including empty ones |
| Incremental backup | `/E /XO` | Skip source files older than destination files |
| Mirror | `/MIR` | Make destination match source; may delete extra items in the destination |
| Move | `/E /MOVE` | Remove source files and directories after copying |
| Folder structure only | `/E /XF *` | Exclude all files |

1. Pick a preset on the **Copy** page, then search or filter options on the **Advanced** page.
2. When options differ from the selected preset, the dropdown switches to **Temporary preset\***. In this state, **Save to preset** and **Restore** are disabled. Click **Save as…** to create a new preset, or reselect a real preset to revert.
3. When an overridden built-in preset is selected, click **Restore** to reset it to its original definition. You can also restore individual or all built-in presets in **Settings**.

Choose **Preset at startup** in **Settings**. **Last used** restores the draft from the previous session. Choosing a specific preset keeps the draft paths and replaces the options; if that preset no longer exists, it falls back to **Last used**.

## Run and Inspect Results

1. Click **Dry run** (`/L`) first to inspect what will be copied or deleted. A dry run can still write logs.
2. Once verified, click **Start copy**. To run jobs sequentially, add them to the queue, then open the **Queue** page and click **Start queue**.
3. On the **Run** page, monitor overall progress, speed, ETA, statistics, logs, errors, and the summary. You can pause, resume, or stop at any time.
4. Review past runs in **History**. To reuse a job later, save it on the **Copy** page first and load it from the **Queue** page.

Pre-scanning is enabled by default to estimate total size; dry runs and monitor mode skip pre-scanning. When completion alerts are enabled and the window is in the background, the taskbar flashes and a sound plays when the run finishes.

## Exchange Jobs and Migrate Data

On the **Copy** page, import a command line or `.rcj` file and review any unrecognized extra arguments. You can export as `.bat`, `.ps1`, or `.rcj`. `.rcj` uses the system ANSI code page; if characters cannot be encoded, export a UTF-8 script instead.

After exiting the app, back up or move the `Data` folder alongside the executable to keep settings, jobs, presets, history, and internal logs. Any custom log paths must be backed up separately.
