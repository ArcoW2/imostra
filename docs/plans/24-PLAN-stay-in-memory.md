# Plan 24: Imostra stays in memory: a fast start, folders kept cached, a tray icon

Status: not started; see Status.

- 2026-12-17: draft.

Taken from Foldex plan 49 (`..\foldex\docs\plans\executed\49-PLAN-background-and-tray.md`; Foldex commits 4cc800c,
9d8432e, b0e6e32, c7b006f, fb86b63, 694cf0e, c7f7a8b), without its profile parts: Imostra has no profiles
(`docs/plans/executed/05-PLAN-frame-trim.md` 3.2), so Foldex plan 57 (one process for every profile) has nothing to carry
over. Imostra's frame was copied at Foldex d7e916d, before plan 49; `tools/frame-diff.ps1` lists the frame files it
changed. Builds on the folder cache (`src/Frame/Shell/FolderCache.cs`, `folderCacheMB`), read ahead and the preload
cache (`docs/plans/executed/07-PLAN-preload.md`, `src/Media/PreloadCache.cs`), and serves plan 23
(`docs/plans/executed/23-PLAN-open-from-explorer.md`).

## 1. What the plan is about

Closing Imostra's last window ends the process (`AppHost.Closed`: `ExitThread`). The next start pays the process start,
.NET, the settings and projects, a WebView2 and its page, and an empty folder cache, so the first folders and pictures
come from disk again; on a share that is slow. The user wants Imostra as Foldex: kept in memory, so a start only opens a
window, with its folders still cached.

## 2. The solution, in brief

As Foldex plan 49, less profiles. Three settings, off by default: keep running when the last window closes, start with
Windows (in the background), keep a window ready. Kept running, closing the last window closes its project as now and
the process stays without a window; a start opens a window in it at once. A tray icon shows it runs, with New window,
the projects closed last, Settings... and Exit, the one way to end it; Exit lists Imostra's running work (file
operations, conversions, date and GPS writes) and stops it only when told. Without a window the folder cache is cut to
a background budget of its own, read ahead goes on within it, Imostra's picture caches are let go and the memory given
back to Windows. A full screen window can be kept ready too, for plan 23.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Keep running | `keepRunning`; last window closed: project closed, process stays | -- | 3.1 |
| Start with Windows | `startWithWindows`; the Run entry; `--background`; Startup apps state | -- | 3.2 |
| Tray icon | New window, projects closed last, Settings..., Exit; a click opens a window | -- | 3.3 |
| Exit | `app.exit`; the running work listed, Don't close the default, Stop and close | -- | 3.4 |
| Background memory | Folder cache to `backgroundCacheMB`, read ahead on, picture caches let go, working set given back | -- | 3.5 |
| Window kept ready | `keepWindowReady`; a hidden main window, and a hidden full screen window | -- | 3.6 |
| Tests | Unit, debug copy, by hand | -- | 3.7 |

## 3. Details

### 3.1 Keep running

Foldex plan 49 3.1 and 6.1. `keepRunning` (Settings, App, Start; off). On: the last window closed closes its project
as now (`ProjectStore.CloseByHand`), then the process goes to the background (3.5) instead of `ExitThread`. A start
reaches it over its pipe (`Program.Send`, as now) and `Route` opens a window with the project closed last on this
desktop. Ended by Windows (log-off, shutdown): as now.

Not taken from Foldex: the per-profile marks, `ProfileProcesses`, the pipe ops between profiles (`here`, `windows`).
Imostra has one process and asks itself.

### 3.2 Start with Windows

Foldex plan 49 3.2, 6.2 (`Startup.Sync`, `Startup.SwitchedOffByWindows`). `startWithWindows` (off; implies keep
running): `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, value `Imostra` = `"<exe>" --background`, written or
removed with the setting, checked at each start, only an entry of its own exe removed, nothing written by a debug
build. `--background`: no window; read ahead starts at once. Windows' Startup apps switch (`StartupApproved\Run`) said
under the setting.

### 3.3 Tray icon

Foldex plan 49 3.3, 6.3 (`Tray.cs`), one profile: a `NotifyIcon` (the exe's icon, tip "Imostra") while the process
runs, with Windows' own menu (no page, so no window: neither docked nor floating):

- New window
- The projects closed last (up to 5, newest first), each opened in a new window
- Settings...: the Settings pane in the window used last, a new window when there is none
- Exit (3.4)

A left click: the window used last to the front, a new window when there is none. Shown only while kept running or
started with Windows (Q1).

### 3.4 Exit

Foldex plan 49 3.4, 6.4 (`AppHost.Exit`, `ConfirmExit`, `AskForm.Question.Live`, `FileOps.CancelAll`). The action
`app.exit` (command palette, keys, the ribbon by Customize) and the tray's Exit: every window closed as by hand, then
the process ends. Running work first listed, the list following as work ends; Don't close the default; Stop and close
cancels it. Imostra's work: file operations (`FileOps`), conversions (`ConvertOps`), date taken writes (`DateChange`,
`DateWriter`), GPS writes (`GpsWrite`), turning (`Turn`). Which of them can be stopped part way and leave files whole
[not yet checked]; one that cannot is waited for, said so in the warning.

Closing windows never stops work, as now.

### 3.5 Memory in the background

Foldex plan 49 3.5, 6.5. Without a window:

- Folder cache: cut to `backgroundCacheMB` (Settings, App, Memory; 16 to `folderCacheMB`; default as Foldex's, 64 MB:
  a choice, not a measurement), used longest ago first (`FolderCache.Trim`). Read ahead goes on within it (`Room`),
  shares too with `cacheNetwork`. A window opening: `folderCacheMB` again.
- Imostra's own caches: the preload cache (decoded pictures, `PreloadCache`), the thumbnail and map tile caches in
  memory (`Lru`, `MapTiles`) emptied; their files on disk stay. The folder sizes and the media store [not yet checked
  what they hold in memory].
- The stream server (plan 21) and the media server search (plan 22): idle without a page asking [not yet checked that
  nothing keeps a connection or a timer].
- Then a full compacting collection and `SetProcessWorkingSetSize(-1, -1)`.
- `lowMemory` (Windows says memory is short), as now: the cache goes entirely, and the windows kept ready (3.6).

Measured: [not yet calculated].

### 3.6 Windows kept ready

Foldex plan 49 3.7, 6.7 (`MakeReady`, `TakeReady`, `Claim`, `Prepare`, `Greeted`, `DropReady`). `keepWindowReady`
(only with keep running): one hidden main window, its WebView2 and page loaded, no project, not counted as a window,
not in the taskbar or Alt+Tab; a start shows it with the project closed last and makes the next one 2 s after (a choice,
as Foldex). Imostra's own addition: when plan 23's registration is on, one hidden full screen window too, its page
loaded, so a start from Explorer only sends it the item. Both gone at Exit, when the setting goes off, and at
`lowMemory`.

### 3.7 Tests

- Unit: the Run entry written and removed; `--background` parsed; the cache cut to `backgroundCacheMB` and back.
- Debug copy (own data folder, `IMOSTRA_DATA`): last window closed, process stays; a start opens a window in it; Exit
  ends it; with a copy running, the warning lists it and Stop and close cancels it; `--background` opens no window.
- By hand: the tray icon and its menu; a start while kept running, with and without a window kept ready, timed as
  Foldex's `ready.mjs` did; the memory without a window, measured.

## 4. Open questions

1. The tray icon: only while Imostra runs without a window or was started with Windows, or always while it runs (as
   Foldex)?
2. One setting per Foldex's three (keep running, start with Windows, keep a window ready), or one switch "stay in
   memory" that sets them together?

## 5. Not used

## 6. As built
