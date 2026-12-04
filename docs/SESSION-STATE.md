# Session state (where the last session stopped)

Read this when the user says "Continue". Saved 2026-12-04 (plan 19 partly built). Update or delete it when the work below moves on.

## Branches

- main (pushed) is at 168394e: everything merged, every other branch removed (local and on GitHub), 2026-12-04.
- `build/plan-19` (local, from main, not pushed): plan 19 (docs/plans/19-PLAN-convert.md) partly built, a commit per
  part: own codecs and showing (Magick.NET, `src/Media/Codecs.cs`), the conversion on the host
  (`src/Media/Converting.cs`, `Heic.cs`), a HEIC's information in a sidecar, the dialog with its list, destination,
  settings, presets, names, the run and Of a group for stacks (`src/web/convert.js`, `convertdialog.js`,
  `src/Media/ConvertOps.cs`), the conversion preview. Left: Of a group for similarity groups (waits for plan 20) and
  the rest of the test copy checks; the Status section of plan 19 lists them.

## Where the conversation stands

- Plan 19 is being built; plan 20 (docs/plans/20-PLAN-duplicate-engine.md) comes after it, both without open questions.
- Answered: the licences (credited in About, the notices shipped: enough, Imostra stays free); HEIC's information in a
  sidecar (built); AVIF stays near lossless; a sidecar gets every field needed (Subject added) and the place's town
  and country in fields of their own, the file only the description field (built).
- The user's own instruction for the flow: after each plan, push, then continue on a branch derived from the latest.

## Test setup

- Test copy (data9 copied from the previous session's scratchpad when missing; Convert tried on `<scratch>\cvtest`, a
  copy of stacktest; `restart.ps1` and `open.js` there rebuild, restart and open the dialog): `dotnet build src -c Debug -o <scratch>\build4`, data folder `<scratch>\data9`, started with
  `$env:IMOSTRA_DATA="<scratch>\data9"; $env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS='--remote-debugging-port=9338'`.
  The page files are embedded in the exe: rebuild after any change to src/web. The test copy opens two windows
  (projects 12 and 25); panes live in their own pages (`view.html?pane=p2`), the window's page is index.html.
- The user's own Imostra may be open at the same time: never send keys or clicks to the desktop; answer the host's
  question windows (AskForm) of the test copy through UI Automation on its process only.
- Test folders (D:\prive\_TestImg, free to use): burst (bursts), stacktest (PICT3807 JPG+MRW+xmp and the burst
  shots), turntest (three camera JPEGs, upright, no sidecars: a test that turns them by a sidecar removes the .xmp after), withRaw.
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
