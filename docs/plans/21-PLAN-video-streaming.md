# Plan 21: Videos stream from a local server, and the preview gets one line of video controls

Status: partly executed; see Status.

- 2026-12-13: draft.
- 2026-12-15: partly executed: the video test tool.
- 2026-12-15: partly executed: the stream server; the preview and full screen get their videos from it.
- 2026-12-15: partly executed: the control line in the preview and full screen, frame and 5 s steps, turning,
  mirroring, brightness and contrast, the video keys.

Builds on the own preview (`src/Frame/Shell/OwnPreview.cs`, `src/web/frame/previewpane.js`, from Foldex
`src/Shell/OwnPreview.cs` and `src/web/previewpane.js`), full screen (`src/Media/MediaServer.cs`,
`src/Media/FullScreenForm.cs`, `src/web/fullscreen.js`), `NetworkGuard` and the frame's menus (`src/web/frame/menu.js`).

## 1. What the plan is about

Imostra crashes when a large video is previewed. The process ends with `0xE0000008` (Chromium's out of memory) in
WebView2's in-process `EmbeddedBrowserWebView.dll`; nothing can catch it. Seen on 2026-12-13 on
`\\opslag\arco\Film\Regulier\2026\100GOPRO\2026-02-14 - 2026-02-21 Wintersport La Plagne` (GoPro MP4s up to 3 GB) with
Info, Preview, grouping and the group's child pane open; it crashes always, also after the preview is closed; a
start without the preview keeps working. A dump taken with procdump shows the crashing thread entirely inside
`EmbeddedBrowserWebView`.

The cause: a video is handed to WebView2 through `WebResourceRequested` as a stream. WebView2 takes a response stream
in whole, and Chromium's first ask for a video is the open range `bytes=0-`, so the answer is the rest of the file.
Full screen does the same (`MediaServer.Ranged`). Foldex has the same code.

Next to that, the preview's video has the browser's own controls only: no skip, no speed, no turning, mirroring or
brightness.

## 2. The solution, in brief

Videos and sounds no longer go through `WebResourceRequested`. A small HTTP server in Imostra's process, on
`localhost` only, on a free port, serves them with byte ranges, reading each range as the player takes it; it serves
only the files Imostra handed out a link for, behind a random token per session, and answers at once when a share
does not. The preview and full screen get their video and sound links from it; pictures, PDFs and text stay as they
are. The preview's and full screen's video get one line of controls at their bottom, the same in both, replacing the
browser's: play and pause, back and forward (a frame while paused, 5 seconds while playing), the position, speed,
turn left and right, mirror, brightness and contrast, sound. Turning and the like are for viewing only: the file is
never changed.

## Status

### Built

| Part | What | Reference |
|---|---|---|
| Video test tool | the measuring app of 3.1 in `tools/video-test` (`run.ps1 -Local <file> -Network <file> -Out <folder>`) | 3.1; 3.8 |
| Stream server | `localhost` server, token, the files handed out, ranges, `NetworkGuard` (`src/Media/StreamServer.cs`) | 3.2; 3.3; 6.1 |
| Preview's links | the own preview's video and sound from the server (frame change) | 3.4; 6.2 |
| Full screen's links | full screen's video from the server | 3.4; 6.2 |
| Old path removed | videos and sounds refused by `OwnPreview.Serve`; `MediaServer.Ranged` gone | 3.4; 6.2 |
| Server tests and crash retest | unit tests of the server; the GoPro folder previewed in the test copy | 3.8; 6.3 |
| Control line | the bottom line for a video, one component for the preview and full screen (`src/web/videoline.js`) | 3.6; 6.4 |
| Frame and 5 s steps | back and forward: a frame while paused, 5 s while playing, presses adding up | 3.6; 6.4 |
| Control line in full screen | the line in full screen, the cursor keys left to full screen | 3.6; 6.4 |
| Picture adjustments | turn, mirror, brightness, contrast on the shown video, for viewing only | 3.7; 6.4 |
| Video keys | Space, `Comma`, `.`, `/` and `?` as actions in `keys.json`, in the preview and full screen | 3.6; 6.5 |

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Measurements again | 3.1's measurements on the built Imostra, a cold share, a share pulled during playing; the crash retest under procdump with Info, grouping and the child pane open | -- | 3.8; 6.3 |

## 3. Details

### 3.1 What was measured

On 2026-12-13, with a standalone WebView2 app (WinForms, WebView2 package 1.0.4258.31 as Imostra), playing
`GX010450.MP4` (3036617780 bytes, 3840x2160, 761.7 s) from local disk and from the share. The page plays, plays plain
for 4 s, skips 10 s forward three times and back three times, jumps to 50% and 90%, then plays 4 s with a CSS filter
and turn, and 4 s with a filter, turn and mirror. Three ways of serving:

- **A, as Imostra now** (`WebResourceRequested`, a file stream per range): crashed with `0xE0000008` on both, within
  about 2 s of the first `bytes=0-`; never a frame.
- **B, a virtual host mapped to the folder** (`SetVirtualHostNameToFolderMapping`): ran on both.
- **C, a loopback server** (`HttpListener` on `localhost`, ranges copied as the socket takes them): ran on both.

| | B local | B share | C local | C share |
|---|---|---|---|---|
| First frame | 405 ms | 426 ms | 524 ms | 398 ms |
| 10 s skip, first new frame | 33-216 ms | 33-217 ms | 63-234 ms | 33-205 ms |
| Jump to 50% / 90%, first new frame | 217 / 133 ms | 216 / 149 ms | 234 / 133 ms | 250 / 134 ms |
| 4 s plain: frames / dropped | 402 / 0 | 402 / 0 | 400 / 0 | 398 / 0 |
| 4 s filter, turn 90: frames / dropped | 399 / 1 | 399 / 1 | 400 / 1 | 399 / 1 |
| 4 s filter, turn 270, mirror: frames / dropped | 400 / 1 | 400 / 0 | 400 / 1 | 400 / 0 |
| Host process, peak | 21 MB | 21 MB | 24 MB | 25 MB |
| WebView2 processes, peak | 911 MB | 910 MB | 931 MB | 913 MB |
| Read of the 3 GB file | -- | -- | 248 MB | 248 MB |

The rows are from the last two runs (the skips and jumps from the one before the filter and mirror run). The share
was warm: the file had been copied from it shortly before; a cold share is not measured. The WebView2 peak holds the
4K decoder, not the file. A first run of the test had a bug that answered any other request (the page's favicon) with
the whole file: B and C then crashed too, which repeats the defect by itself.

Outside sources say the same of `WebResourceRequested`: the response's stream must hold all its content when the
deferral completes (Microsoft's `CoreWebView2WebResourceResponse` docs); large responses crash WebView2
(WebView2Feedback issue 418).

### 3.2 Why a local server (C), not the folder mapping (B), not a cap

B and C stream alike (3.1). C is chosen because Imostra keeps the reading: `NetworkGuard` answers at once for a share
that does not answer, where B leaves the browser process to Windows' timeout; C serves one file per link, where B
opens the whole mapped folder and its subfolders to the page; C is one server for every folder, pane and full
screen, where B needs a mapping per folder in each pane's WebView2, changed with each folder. C costs a server and an
open port on `localhost`.

Answering the open range with a part only (a cap) keeps `WebResourceRequested` but still hands WebView2 whole
streams: not taken.

### 3.3 The stream server

- In `src/Media` (Imostra's own code), started with the first link asked, stopped when the process ends.
- `HttpListener` on `http://localhost:<port>/`: the port is a free one in the dynamic range, tried until one starts.
  `localhost` works without administrator rights (3.1). [not yet checked: a PC where `http.sys` refuses it; then the
  video falls back to the still and a message.]
- A link: `http://localhost:<port>/<token>/<id>/<name>`. The token is random per session; the id stands for a path in
  a table of the files handed out, filled when the preview or full screen asks a link. Any other request: 404.
- A request: `NetworkGuard.Reachable` first (a share down: 503 at once); then the file opened off the window's
  thread, `Range: bytes=a-b`, `bytes=a-`, `bytes=-n` as now (206 with `Content-Range`, 416 when outside the file, 200
  without a range), copied in blocks as the socket takes them. A player dropping a request (it does so all the time
  while seeking) ends the copy without a message.
- `Access-Control-Allow-Origin` for Imostra's own page origin, so a page may draw a frame into a canvas (3.7).
- Reads are not queued through `Reading`: a video read is a long run of small reads the player paces, as the ranged
  path is now; queuing each would put the thumbnails' ranks between the blocks of a playing video.

### 3.4 Who asks for links

- The own preview (`OwnPreview`, kinds `video` and `audio`): `UrlOf` gives the server's link for these; frame change
  marked `// Imostra:`. Pictures, PDFs and text stay on `imostra-files.example`.
- Full screen (`MediaServer.FileUrl` for a video, `fullscreen.js`): the server's link.
- Once both ask the server, the video branches of `OwnPreview.Open` and `MediaServer.Ranged` go.
- The page's `<video>` gets `crossOrigin = 'anonymous'`, so drawing a frame stays allowed (3.1: without it a canvas
  read throws).

### 3.5 Foldex

Foldex's `src/Shell/OwnPreview.cs` has the same defect. The server (3.3) is generic; carrying it over is a separate
step, by hand, when the user says so. `tools/frame-diff.ps1` will list the frame change.

### 3.6 The control line

One line at the bottom of the video, the same in the preview (docked and floating alike: the preview pane is both)
and in full screen; it replaces the browser's controls (`controls` off). One component in Imostra's own code
(`src/web`), used by full screen and by the preview's page; the preview's use of it is a frame change marked
`// Imostra:`. Left to right:

| Control | Does | Key (preview and full screen) |
|---|---|---|
| Play / pause | toggles | Space (in the preview as now, also from a pane) |
| Back / forward | paused: one frame; playing: 5 s, presses adding up | `,` / `.` |
| Position | a slider over the whole video, with `0:00 / 12:41` | -- |
| Speed | menu: 0.25x, 0.5x, 1x, 1.5x, 2x; pitch kept | -- |
| Turn left / turn right | 90 degrees | -- |
| Mirror | left-right | -- |
| Brightness and contrast | menu: two sliders and Back to normal | -- |
| Sound | mute button; volume slider in its menu | `/` and `?` (the key next to `,` and `.`) |

- The keys are actions in `keys.json` (`src/defaults/keys.json`, the user's copy in the data folder), so the user can
  change them as any other key; the preview and full screen both read them. They work on the preview's video while
  the preview is the active pane, and in full screen on a video; in a pane they keep their own meaning (Space plays
  the preview's video as now, a typed key goes to the item starting with it). The cursor keys stay as they are: in
  full screen Left and Right still step to the previous and next item, also on a video (`fullscreen.js` `stepKeys`).
- Back and forward while playing: each press moves 5 s on from where the previous press aimed, not from where the
  player has got to, so quick presses add up (three presses: 15 s) and the player seeks to the sum.
- Back and forward while paused: one frame. A `<video>` has no frame step, so the step is the length of a frame: from
  the video's frame rate as the media store holds it [not yet checked: whether it holds one], else from the media
  times of two frames shown in turn (`requestVideoFrameCallback`).
- Menus follow the frame's rule: their button closes them on a second click; one menu open in the window.
- Too narrow for the line: the time text goes first, then the speed's and turn's buttons move into a More menu; play,
  skip, position and sound stay.
- The line shows while the mouse is over the video or the line, and for a moment after; it stays while paused.
- Looks and icons as the frame's other bars (`app.css`), so a theme colours it.
- Where Imostra differs from Foldex: Foldex keeps the browser's controls; Imostra needs turning, mirroring,
  brightness and frame steps, which those controls lack.

### 3.7 Turning, mirroring, brightness, contrast

- For viewing only: on the shown `<video>`, by CSS (`transform: rotate() scaleX(-1)`, `filter: brightness()
  contrast()`). The file is never changed; turning an MP4 for good is the rotation tools' work, not the preview's.
  Measured cost: at most one dropped frame in 4 s at 4K (3.1).
- Turned 90 or 270 degrees, the video is fitted on its turned size.
- Turn and mirror are kept per file while Imostra runs: the file shown again shows as it was left. Brightness and
  contrast start from normal with each file.
- The turn buttons are lit as turned: turned left the left one, turned right the right one, upside down both.

### 3.8 Tests

- Unit: the server's ranges (206, 416, 200, `bytes=-n`), a wrong token and a path not handed out (404), a share down
  (503 at once), a dropped request (no exception).
- The crash: the test copy under procdump (`-e -ma`) on the GoPro folder above with Info, Preview, grouping and the
  child pane, each MP4 previewed, the preview closed and reopened: no dump, the host's memory flat.
- The measurements of 3.1 again on the built Imostra, through CDP: first frame, skips, jumps, dropped frames; plus a
  cold share (first read after the share's cache is gone) and a share pulled during playing.
- The control line: each control and key, in the preview docked and floating, in full screen, in a narrow pane.
- The keys: changed in `keys.json`, the new key works in the preview and full screen; Left and Right in full screen
  still step items on a video.
- Back and forward: paused, one press moves exactly one frame (the frame shown changes, `currentTime` by one frame's
  length); playing, three quick presses land 15 s on.
- The test app of 3.1 kept in `tools/video-test` with its run script.

## 4. Open questions

None.

## 6. As built

### 6.1 The stream server

- `src/Media/StreamServer.cs`. `Link(path, type)` hands out a link and starts the server with the first one; the
  caller gives the content type (the preview its own table, full screen `MediaServer.BrowserTypes`). A path keeps its
  id for the session.
- The port: a random one in 49152-65535, at most 50 tried. None starts: `Link` gives null and the caller keeps its old
  URL, which now answers 404 for a video, so the preview shows the still and full screen its "cannot be played here".
- `Access-Control-Allow-Origin` echoes the request's origin only for `https://imostra.example` and
  `https://imostra-panes.example` (the preview's page is on the latter), with `Vary: Origin`.
- Also: HEAD answered, other methods 405; a Range header not understood is ignored (200, the whole file); `bytes=-0`
  416; a file gone 404.

### 6.2 The links and the old path

- `OwnPreview.UrlOf` (frame, `// Imostra:`): a video or a sound gets the server's link. `OwnPreview.Serve` refuses
  both (404); its ranged answers stay for PDFs.
- `MediaServer.FileUrl`: a video type of `BrowserTypes` gets the server's link; `FileAnswer` answers 404 for one.
  `Ranged`, its regex and its `Part` stream are gone; a picture is answered whole, without `Accept-Ranges`.
- `previewpane.js` (frame, `// Imostra:`) and `fullscreen.js`: the `<video>` gets `crossOrigin = 'anonymous'`.

### 6.3 Tests

- `StreamServerTests`: the Range header (206, 416, 200, `bytes=-n`), the file and its ranges served, a wrong token and
  ids not handed out (404), the origins, a share that does not answer (503, the second time under 500 ms), a file gone
  (404), dropped requests leave the server serving. Full suite on 2026-12-15: 473 passed.
- The crash retest, through CDP in the test copy on the GoPro folder: each MP4 there focused with the preview open:
  each loaded from the server (readyState 4, 3840 wide, no error), the host's private memory between 46 and 51 MB
  throughout; the preview closed and reopened. One played for 3 s and was sought four times (50-183 ms to the new
  frame); drawing its frame into a canvas was allowed. Full screen on the same files: plays, a seek 103 ms. The
  process stayed up throughout. Not yet done: under procdump with Info, grouping and the child pane open, as in 1.

### 6.4 The control line

- `src/web/videoline.js` and `videoline.css`: `videoLine(video, host, { layout })` puts the line in `host`, over the
  video's bottom. The preview (`previewpane.js` `media`, frame change marked `// Imostra:`; `preview.html` loads both
  files) and full screen (`fullscreen.js` `show`) use it; the browser's controls are off for a video. A sound, and a
  video whose picture cannot be played (the still with its sound), keep the browser's controls.
- The menus (speed; brightness and contrast; volume; More) are the line's own elements, not `menu.js` menus: those
  cannot hold sliders, and a docked pane's menus are drawn by the window's page. In the preview each registers with
  `menu.js` (in `openMenus`, as its opener), so the frame's rules hold: its button closes it, a press elsewhere, Esc,
  another menu or the window closes it, and it closes the other pages' menus when it opens. Full screen has no
  `menu.js`: the line closes its menu on a press outside and on Esc itself.
- Sound: a mute button, the volume slider in the menu of the small arrow beside it.
- Brightness and contrast: a double click on a slider or its name sets that one back to normal (100), the other kept.
- Narrow: the time goes when the line overflows, then speed, turn, mirror, brightness and contrast move into More.
- The line shows while the mouse moves over the video and for 2 s after [chosen, not measured]; always while paused
  or a menu is open. Its buttons take no focus, so Space and the cursor keys stay with the page.
- Frame steps: one frame's length is learned from two frames shown in turn while playing
  (`requestVideoFrameCallback`; not across a seek, at most 0.2 s); not known yet, two frames are played without sound
  and the position put back. Frames are taken to lie one length apart from 0 (a constant frame rate); a step seeks
  to the middle of the next or previous frame. The media store holds no frame rate (checked: no frame rate is read
  anywhere in `src`).
- Turned a quarter, the preview fits the video on its turned size in its box; full screen's `placeVideo` fits it in
  its size mode on the turned size.
- Full screen: its information at the bottom moves up above the line (`fullscreen.html`); a double click on the line
  does not close full screen.

Tested through CDP in the test copy on the GoPro folder (50 frames a second, as learned):
- Preview, paused: three steps forward, three back: each step showed another frame (mean pixel difference to the one
  before 2-3 of 255), the steps back showed the same frames as on the way forward (difference 0) except the last,
  2.08 [not yet checked why]. Playing: three quick presses forward went 15.5 s on, two back 10 s back.
- Preview: More (the line in a pane 280 px wide is narrow), its button closing it again; turn right, the 280 x 778 box
  giving a 778 x 280 element turned; speed 2x; mute on and off; volume; the volume menu closed by a press elsewhere
  and by Esc, the preview staying open.
- Full screen: turn left, mirror, brightness 150 and contrast 120 (the CSS on the video), the menu closed by its
  button; speed menu (1x checked) closed by Esc, full screen staying open; Space paused and played; two presses
  forward while playing went 10.5 s on; Left went to the previous item, its video turned and adjusted as none; the
  information band's bottom at the line's top.
- Not done: the floating preview; the line in the light theme; a real mouse (the events were sent by script).
- Full suite on 2026-12-15 after this part: 473 passed.

### 6.5 The video keys; turn kept per file

- `keys.json`: `Space` video.playPause, `Comma` video.back, `.` video.forward, `/` and `Shift+/` (?) video.mute.
- The actions (frame `actions.js`, marked Imostra) run in the window's page on the preview's video while the preview
  is the active pane (`media.js` `previewVideo`): a key pressed in the preview's page already goes to the window
  (`pane.js`), which makes the preview active first. Elsewhere they are disabled, so the key keeps its meaning. A
  pane's own page sends every window action to the window and keeps the key; the video actions carry `passInPage`,
  and `viewpage.js` (frame, marked Imostra) passes their keys on there, so Space still reaches `media.js` and a typed
  `.` the go-to.
- Full screen: the host sends the merged keys with `show` (`FullScreenForm`, read in the background);
  `videoline.js` `videoKeyStroke` names a key as `keys.js` `strokeOf` does (full screen has no `keys.js`), and
  `videoKeyOp` gives the line's method for a `video.*` action. The `Paused` mark follows the video's own play and
  pause.
- Turn and mirror per file: `videoline.js` `VideoLooks`, by the file's path (lower case), the last 200 turned or
  mirrored files [chosen, not measured], per page: the preview keeps its own, full screen its own. The preview's
  message carries the file's path for it (`app.js` `PreviewView.showOwn`, frame, marked Imostra).

Tested through CDP in the test copy:
- Preview: `,` and `.` paused stepped a frame back and on, `/` muted, `?` unmuted, Space played and paused; in a
  pane's page the four actions pass (`PASS`), and Space there played and paused the preview's video.
- Preview: turned right lit the right button, upside down both, left the left one, mirror the mirror button; another
  file shown came up unturned, the first one again came back turned left and mirrored, fitted on its turned size.
- Full screen: the 60 keys of the merged set arrived; Space paused (the `Paused` mark shown), `,` and `.` stepped a
  frame, `/` and `?` muted and unmuted, Right went to the next item.
- Full suite after this part: 473 passed.

