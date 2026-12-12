# Session state (where the last session stopped)

Read this when the user says "Continue". Saved 2026-12-12 (plan 20 partly built). Update or delete it when the work below moves on.

## Branches

- main (pushed) is at 373fe25: plan 19 so far merged.
- `build/plan-19c` (local) points at the same commit as main; nothing of its own.
- `build/plan-20` (local, from main, not pushed): plan 20 (docs/plans/20-PLAN-duplicate-engine.md) partly built, a
  commit per part: the engine (`src/Media/Dupe*.cs`, tables `prints` and `folders` in MediaStore), the test set
  (`tools/dupe-set`, `tests/Imostra.Tests/dupeset/truth.tsv`, `DupeSetTests` with env `IMOSTRA_DUPESET`), Settings >
  Media > Duplicates, the plan's Status and As built. Not pushed: the user did not ask yet.
- `CLAUDE.md` has an uncommitted change by the user (compressed wording). Leave it out of commits.

## Where the conversation stands

- Plan 20 is built for the engine; its Status section lists what is left: the Home ribbon's similarity level (waits
  for a pane that groups: plans 03/17/18), the folder menu for shots, a test set from the user's own folders,
  double-compression detection.
- Open question to the user, not answered: build the Home ribbon Similarity button (slider, number, checks, Keep for
  this folder, Back to default) now, always greyed until a grouping pane exists, or leave it to that pane?
- Plan 19's last part (Of a group for similarity groups) waits on such a pane too.
- Flow: the session-state note said push after each plan, but CLAUDE.md says push only when asked. Ask before pushing.

## Test setup

- Last full test run (2026-12-10, on build/plan-20): 435 passed, 2 failed (TurnTests.AJpegTurnsWithoutLossItsDatesKept,
  SidecarTests.EveryFieldGoesToTheSidecarAndComesBackTheRawUntouched); both passed run alone (TurnTests + SidecarTests
  23 of 23).
- Duplicate test set: made by `tools/dupe-set make <originals> <set>` from six JPEGs (D:\prive\_TestImg top level and
  turntest) into the scratchpad folder `set`; `report <set> <truth.tsv>` prints distances and checks every row. The
  tool uses its own temp data dir per process; a leftover dupe-set process can hold media.db, stop it.
- Test copy (data9 copied from the previous session's scratchpad when missing): `dotnet build src -c Debug -o
  <scratch>\build4`, data folder `<scratch>\data9`, started with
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

## Lessons

- Backslashes: never in a scripted edit (Python heredoc made `..\..\tests` a tab in a csproj). Edit tool only; builds
  from the PowerShell tool. Load the backslashes skill.
- Records with a mutable member break dictionary keys: DupePrint and DupeFile use reference equality.
- Magick Q16 in memory rounds differently per writer: made test pictures go through a PNG round-trip first.
- A frame `.find-row` sets `display: flex`, which beats the `hidden` attribute.
