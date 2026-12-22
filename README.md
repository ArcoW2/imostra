# Imostra

A viewer for folders of images and videos for Windows: a folder tree at the left, the pictures of the folder chosen at
the right, in mosaic, grid, river, details or cards, and full screen with Enter. What Imostra learns about a picture
(its thumbnails, dimensions, dates, camera, GPS, duration) is kept in a media store, so a folder seen before opens
without reading its files again. Built on [Foldex](https://github.com/ArcoW2/foldex)'s frame: a WinForms host with one
WebView2 page as its UI.

## Requirements

- Windows 10 or 11 (x64)
- .NET 10 Desktop Runtime (the app is framework-dependent)
- Microsoft Edge WebView2 Runtime (included with Windows 11)

To build: the .NET 10 SDK.

## Build and run

From the top folder:

```powershell
pwsh tools\fetch-ffmpeg.ps1                    # once after a clone: ffmpeg's LGPL DLLs into src\lib\ffmpeg (not in git)
pwsh tools\fetch-soundfont.ps1                 # once after a clone: the SoundFont for MIDI files into src\lib\soundfonts (not in git)
dotnet build                                   # debug build (Imostra and its tests)
dotnet run --project src -- D:\Photos          # run, optionally with a folder
dotnet test                                    # unit tests (tests\Imostra.Tests)
dotnet publish src -c Release -o C:\win32app\Imostra   # release build
```

The version is `1.0.<commits>` (`git rev-list --count HEAD`, the `GitVersion` target in `Imostra.csproj`).

## Data folder

`%LOCALAPPDATA%\Imostra`: your `settings.json` (only what differs from `defaults\settings.json` next to the exe),
`State\` for what Imostra keeps by itself, and `Media\` for the central media store. `IMOSTRA_DATA` points a test copy
elsewhere.

## Testing the app

Start the debug build with `IMOSTRA_DATA=<scratch folder>` and
`WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--remote-debugging-port=9334`, then drive the page through
`http://127.0.0.1:9334/json` and CDP, as in Foldex. Use a port of its own, not one Foldex or LexPen holds.

## The frame

`src/Frame` and `src/web/frame` are a copy of Foldex's, listed with their sources in `src/Frame/FROM-FOLDEX.txt`.
`tools/frame-diff.ps1` lists the ones that changed in Foldex since.

## License

Copyright (c) 2026 Arco Witter. Released under the [MIT License](LICENSE).
