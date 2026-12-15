# Session state (where the last session stopped)

Read this when the user says "Continue". Saved 2026-12-15 (plan 21 control line built). Update or delete it when
the work below moves on.

## Branches

- main (pushed, f68dd4c): plan 21's stream server (`build/plan-21`) and the media server listing fix
  (`build/dlna-names`: `Native.IdOf` skips the re-parse of a URL parsing name; a list pane's head named by the tree
  while it reads) merged. Foldex got the same listing fix (pushed on `plan01-foundation` and `main`, e1f7113).
- `build/plan-21` (not pushed): main plus the control line (plan 21 6.4).
- `CLAUDE.md` has an uncommitted change by the user (compressed wording). Leave it out of commits.

## Where the conversation stands

- **Plan 21 in progress** on `build/plan-21`: the control line, frame and 5 s steps, turning, mirroring, brightness
  and contrast are built in the preview and full screen. Waiting for the user: open questions 1 and 2 (where the
  video keys are read; M in full screen is the map). Then the measurements again under procdump (plan 21 Status).
- **Open, asked, not answered**: `\\opslag\homes` missing in the tree under `\\opslag` while the host lists it
  (ShellListing.List gives it); asked where in the tree the user looks and whether F5 brings it back.
- **Plan 16, what is left** (its Status): try it in the running app (ribbon Home > Organize > Date taken, the items'
  menu Imostra > Change date taken...), and the writer on copies of real files (a camera JPEG, the GoPro MP4, an MRW
  from D:\prive\_TestImg\stacktest). GoPro companions wait for plan 12 to know `.THM` and `.LRV`.
- **Open question to the user, not answered**: a plan 22 for the GoPro telemetry (GPMF) reader. Asked what it should
  feed: the video's GPS position on the map and in Info; the route as a track; GPS time, altitude, speed in Info;
  the camera's sensors (orientation). Write the plan only after the answer.
- **The user's GoPro folder for the date change**: `\\opslag\arco\Film\Regulier\2026\100GOPRO\2026-02-14 -
  2026-02-21 Wintersport La Plagne`, 20 MP4s, no .THM or .LRV there. Their date was the reason for plan 16; nothing
  was changed in that folder.
- Flow: CLAUDE.md says push only when asked. The user asked "push and merge" each time so far; ask otherwise.

## Test setup

- Last full test run (2026-12-15, build/plan-16): 454 of 455 passed; BurstTests.TheBurstsOfAFolderFromItsFiles failed
  in the parallel run and passed alone. Known flaky in the full parallel run, passing alone: ThumbnailTests,
  SidecarTests.EveryField..., FolderSizesTests.WhatARecordTakes, TurnTests (a file lock), BurstTests.
- Test copy: `dotnet build src -c Debug -o <scratch>\build4`, a data folder of its own, started with
  `$env:IMOSTRA_DATA="<scratch>\data10"; $env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS='--remote-debugging-port=9338'`;
  a folder as the first argument opens it. The page files are embedded in the exe: rebuild after any change to src/web.
- Crash dumps: Sysinternals procdump (download.sysinternals.com/files/Procdump.zip, signed by Microsoft) into the
  scratchpad, `procdump64 -accepteula -ma -e -x <dumps> <exe> <args>`; read with
  `C:\Program Files (x86)\Windows Kits\10\Debuggers\x64\cdb.exe -z <dmp> -c ".ecxr; kn 60; .exr -1; q"`.
- Video measurements: `tools/video-test/run.ps1 -Local <copy> -Network <share file> -Out <scratch folder>`; a local
  copy of `GX010450.MP4` (3 GB) is needed for -Local.
- Probing Windows' properties of a file: load `<build>\Imostra.dll` in `pwsh -STA` and call
  `Imostra.Media.InfoEdit.Read(path)` by reflection; a date is written as a double (ms since 1970).
- The user's own Imostra may be open: never send keys or clicks to the desktop. The test copy's windows are on the
  user's desktop; ask the user to click in them when a test needs it (the preview crash was found that way).
- Test folders (D:\prive\_TestImg, free to use): burst, stacktest (PICT3807 JPG+MRW+xmp), turntest (T1-T3.jpg), withRaw.
  None of its JPEGs has a GPS position (scanned 2026-12-14).
- The CDP helper (save as cdp.ps1 in the scratchpad; `-Port 9338 -Expr "js"`, `-Match 'pane=p2'`, `-Shot x.png`):

```powershell
param([string]$Expr, [string]$Shot, [string]$Match = 'index.html', [int]$Port = 9334)
$targets = Invoke-RestMethod "http://127.0.0.1:$Port/json"
$t = $targets | Where-Object { $_.url -like "*$Match*" } | Select-Object -First 1
if (-not $t) { "no page matching $Match; pages: " + (($targets | ForEach-Object { $_.url }) -join ', '); exit 1 }
$ws = [System.Net.WebSockets.ClientWebSocket]::new()
$ws.Options.KeepAliveInterval = [TimeSpan]::Zero
$ws.ConnectAsync([Uri]$t.webSocketDebuggerUrl, [Threading.CancellationToken]::None).Wait()
function Send($obj) {
  $json = $obj | ConvertTo-Json -Depth 10 -Compress
  $bytes = [Text.Encoding]::UTF8.GetBytes($json)
  $ws.SendAsync([ArraySegment[byte]]::new($bytes), 'Text', $true, [Threading.CancellationToken]::None).Wait()
  $buf = [byte[]]::new(1048576); $sb = [Text.StringBuilder]::new()
  while ($true) {
    $sb.Clear() | Out-Null
    do { $r = $ws.ReceiveAsync([ArraySegment[byte]]::new($buf), [Threading.CancellationToken]::None).Result
         $sb.Append([Text.Encoding]::UTF8.GetString($buf, 0, $r.Count)) | Out-Null } while (-not $r.EndOfMessage)
    $m = $sb.ToString() | ConvertFrom-Json
    if ($m.id -eq $obj.id) { return $m }
  }
}
if ($Shot) {
  $m = Send @{ id = 1; method = 'Page.captureScreenshot'; params = @{ format = 'png' } }
  [IO.File]::WriteAllBytes($Shot, [Convert]::FromBase64String($m.result.data)); "saved $Shot"
} else {
  $m = Send @{ id = 1; method = 'Runtime.evaluate'; params = @{ expression = $Expr; returnByValue = $true; awaitPromise = $true } }
  if ($m.result.exceptionDetails) { "EXCEPTION: " + ($m.result.exceptionDetails | ConvertTo-Json -Depth 6 -Compress) }
  else { $m.result.result.value | ConvertTo-Json -Depth 8 -Compress }
}
```

## Lessons

- Backslashes: never in a scripted edit (Python heredoc made `..\..\tests` a tab in a csproj). Edit tool only; builds
  from the PowerShell tool. Load the backslashes skill.
- A commit message with a here-string in the PowerShell tool fails (`git commit -F -` saw it as a path): commit from
  the Bash tool with a heredoc.
- Records with a mutable member break dictionary keys: DupePrint and DupeFile use reference equality.
- Magick Q16 in memory rounds differently per writer: made test pictures go through a PNG round-trip first.
- A frame `.find-row` sets `display: flex`, which beats the `hidden` attribute.
- A modal `<dialog>` is in the top layer: a page menu opens under it. A drop-down inside a dialog is its own element
  inside the dialog (datechangedialog.js Take from).
- WebResourceRequested responses are taken whole by WebView2: never hand it a large stream (plan 21).
