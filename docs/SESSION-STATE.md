# Session state (where the last session stopped)

Read this when the user says "Continue". Saved 2026-11-30. Update or delete it when the work below moves on.

## Branches

- `build/plan-12b` (pushed): plan 12 executed (docs/plans/executed/12-PLAN-accompanying-images.md).
- `build/plan-13b` (pushed), from plan-12b: plan 13's rotation settings, orientation only, sidecar for any picture,
  Ask every time. Left: Drop the edge, waiting for the libjpeg-turbo decision (never answered).
- `build/plan-05` (NOT pushed), from plan-13b: the current branch. Plan 05: its open questions answered (ribbon laid
  out now; keep bookmarks, bookmark folders, quick access, the scrap and multi-rename; the rest goes), the ribbon
  laid out (part "Ribbon first" built). Plan 15 written on this branch too.
- main is at fc1d772; nothing merged since. Push only when asked.

## Where the conversation stands

- Plan 15 (docs/plans/15-PLAN-rename-dialog.md), the Rename dialog, is being designed with the user, not built.
  Latest form: Search for (name / extension / whole name / specific) fills in Find (`$B`, `$E`, `$N`); editing Find
  makes Search for Specific; Find may be a regular expression; Replace with in tokens, regex groups `\1`..`\9`; no
  counter fields, only Step, enabled only with a counter token (`$101` counts 101, 102); case as a token option
  (`$B:upper`, `$E[-1:1]:upper`); token parts `$B[2:3]`, `$E[-1:1]`, `$P[1:4]`; the window resizable, first size the
  smallest, size kept; companions keep one name counter included; a sidecar takes its picture's date taken.
- Waiting on the user: plan 15 open question 1 (keep shifting a date found in the name as a token such as
  `${Date found:yyyyMMdd}` with a shift field, or drop it), and a go to build plan 15.
- After plan 15: plan 05's remaining parts in its order (macros first, then bars, search, the rest, the scrap pane as
  a pane of pictures with its group mark).
- The user's own instruction for the flow: after each plan, push, then continue on a branch derived from the latest.

## Test setup

- Test copy: `dotnet build src -c Debug -o <scratch>\build4`, data folder `<scratch>\data9`, started with
  `$env:IMOSTRA_DATA="<scratch>\data9"; $env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS='--remote-debugging-port=9338'`.
  The page files are embedded in the exe: rebuild after any change to src/web. The test copy opens two windows
  (projects 12 and 25); panes live in their own pages (`view.html?pane=p2`), the window's page is index.html.
- The user's own Imostra may be open at the same time: never send keys or clicks to the desktop; answer the host's
  question windows (AskForm) of the test copy through UI Automation on its process only.
- Test folders (D:\prive\_TestImg, free to use): burst (bursts), stacktest (PICT3807 JPG+MRW+xmp and the burst
  shots), turntest (three camera JPEGs, now with T1-T3.xmp sidecars from a test), withRaw.
- Known flaky in the full parallel test run, passing alone: ThumbnailTests, SidecarTests.EveryField...,
  FolderSizesTests.WhatARecordTakes, TurnTests (a file lock).
- The CDP helper used (save as cdp.ps1 in the scratchpad; `-Port 9338 -Expr "js"`, `-Match 'pane=p2'`, `-Shot x.png`):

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

## Lessons from this session

- Python heredocs eat backslashes (`'\'` became `'\'` in media.js and broke the page; `\n` became real newlines in
  C#). Load the backslashes skill; check `git diff` for backslashes after a scripted edit; parse-check a page file in
  the running page: `fetch('media.js').then(r => r.text()).then(t => new Function(t))`.
- A frame `.find-row` sets `display: flex`, which beats the `hidden` attribute.
