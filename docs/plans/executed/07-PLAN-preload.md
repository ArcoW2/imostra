# Plan 07: Pictures preloaded into memory when a folder is opened

Status: executed; see Status.

- 2026-11-28: draft.
- 2026-11-28: partly executed: everything but the measurements and the tests on a share and a removable drive.
- 2026-11-28: partly executed: the measurements and tests on the share and the local disk.
- 2026-11-28: partly executed: reading ahead through plan 06's pools; the budget 0 to 2048 MB.
- 2026-11-29: partly executed: a drive pulled out or a folder gone; reading ahead tested on a USB stick.
- 2026-11-29: executed.

Builds on plan 01 (the media store, `/~media/file`, full screen 3.12, nothing waits 3.13). Plan 06 (reading by
priority) gives it its place in the reading order; until that is built it runs as described in 3.3.

## 1. What this is about

A folder opened in a media pane is likely to be looked at picture by picture: full screen, the preview. Each picture
is then read from the disk or the share only when it is asked for, which shows as a lag per picture on a share or a
removable drive, and on local folders too. Reading the folders' pictures into memory ahead of that, within a budget
the user sets, makes stepping through them instant. The memory the app takes is shown at the far right of the bottom
bar, so the budget can be judged.

## 2. The solution, in brief

When folders are shown, their pictures are read in the background into a preload cache in the host: the active
pane's folder first, then the other panes' folders, each from its focused picture outward, after the thumbnails in
view. The file is kept as it is on disk; a HEIC or RAW, which the browser cannot show, as a screen-sized JPEG. Full
screen and the preview take a picture from the cache when it is there. The cache has a memory budget (a setting), and
which drives are preloaded (local, network, removable) is a setting too. When the cache is full, folders no pane shows
go first, the one used longest ago first; then the other panes' folders; last the active pane's folder, whose seen
pictures go, the one seen longest ago first, and whose unseen pictures are never pushed out. The bottom bar shows, at
its far right, the memory the app uses. When a drive is pulled out, a share goes or a folder is deleted or moved, what
was read stays shown; a pane on a folder that is not there, and the tree's rows of such folders, are striped until it
is back, and then read again.

## Status

### Built

| Part | What | Reference |
|---|---|---|
| The cache | per folder: the pictures read, when the folder was last used, per picture when it was seen | 3.1; 6.1 |
| Making room | folders not shown, oldest first; the other panes' folders; the active folder's seen pictures | 3.2; 6.1 |
| Reading ahead | active pane first, then the other panes; from the focused picture outward; stopped when a folder is left | 3.3; 6.2 |
| Serving | `/~media/file` (full screen) and the preview's files from the cache when the picture is there | 3.4; 6.3 |
| Settings | the budget; the drives preloaded: local, network, removable; the status line | 3.5; 6.4 |
| Memory in the bottom bar | the app's memory in use, at the far right of the bottom bar | 3.6; 6.5 |
| Tests | the order of making room, reading outward, a changed file; served from memory in the test copy | 3.7; 6.6 |
| Measurements: share, local | the time to serve a picture with and without preloading, on the share and the local disk | 3.7; 6.7 |
| Tests on a share | reading ahead on the share; a share that is down passed over, the window answering | 3.7; 6.7 |
| Budget range | 512 MB by default; 0 (off) to 2048 MB | 3.5; 6.4 |
| Not there | a drive pulled out, a share gone, a folder deleted or moved: kept, striped, read again when back | 3.8; 6.8 |
| Tests on a removable drive | reading ahead on a USB stick; the stick pulled out and put back with Imostra open | 3.7; 6.8 |
| Measurement: removable | the time to serve a picture with and without preloading on a USB stick | 3.7; 6.9 |

### Not yet built

## 3. Details

### 3.1 The cache

- In the host (`src/Media`), beside the thumbnail and info caches (`Lru`), with a budget of its own: what is kept is
  counted against the preload setting only, not against `mediaThumbMemoryMB`.
- What is kept per picture: the file as it is on disk (served as is, the browser decodes it). A type the browser
  cannot show (HEIC, RAW): the screen-sized JPEG the host makes of it for full screen, so it is ready ahead as well.
- Per folder (its path, lower case): when it was last used (shown in a pane, or a picture of it shown), and its
  pictures. Per picture: what is kept, its size on disk and date (a changed file is read again), and when it was seen
  (shown full screen or in the preview; never: not yet seen).
- A file renamed, moved or deleted (the library's `Renamed`, `Deleted`): its entry goes or follows it.
- Low memory (the frame's `LowMemory` hook, as the thumbnail cache): the cache is emptied but for the active pane's
  folder's pictures not yet seen.

### 3.2 Making room

When a picture read ahead does not fit, room is made in this order, each step only as far as needed:

1. Folders no pane shows, whole, the one used longest ago first.
2. The other panes' folders (shown, but not in the active pane), the pane active longest ago first: their seen
   pictures, the one seen longest ago first, then their unseen pictures.
3. The active pane's folder: its seen pictures, the one seen longest ago first.
4. Still no room: the picture is not kept and reading ahead stops. A picture seen, a folder left or another pane made
   active frees room or changes the order; reading ahead then goes on.

A picture is never pushed out to make room for one of a folder lower in this order.

### 3.3 Reading ahead

- The active pane's folder first, then the other panes' folders, the pane active most recently first. A pane made
  active moves its folder to the front.
- In a folder: when its listing is in and the thumbnails in view are asked, its pictures in the pane's order from the
  focused one outward (next, previous, next but one, ...), so the first steps in full screen are there first.
- A folder left (the pane goes to another one) stops its reading; what was read stays, under 3.2.
- Reading is lower in priority than every thumbnail, the tree and the picture on the screen: each read is put to its
  source's pool (plan 06 3.2) at the lowest rank, so it waits for everything else there is for that source.
- One file at a time: the next is chosen when the one before is in.
- Only on the drives the setting names (3.5).
- Videos are not preloaded: too large for the gain; full screen streams them with ranges already.

### 3.4 Serving

- `MediaServer.TryServe` for `/~media/file` answers from the cache when the picture is there and unchanged (with
  ranges, as now), else from the disk as now. The picture counts as seen when it is served for full screen or the
  preview (the request says which; a thumbnail's request is not a view).
- Full screen's own read-ahead in the page (the browser loading the neighbours, plan 01 3.12) stays: it decodes; the
  cache saves the reading.

### 3.5 Settings

- Settings > Media > Preload:
  - "Memory for preloading pictures (MB)": 0 (preloading off) to 2048 MB, 512 MB by default. 512 MB holds the
    measured share folders one to three at a time (6.7).
  - "Preload on": local drives, network drives and shares, removable drives; each on or off, all on by default.
- The Media tab's status line also tells what the preload cache holds: its size, the folders and pictures in it.

### 3.6 Memory in the bottom bar

- At the far right of the bottom bar: the memory the app uses now, refreshed with the host's tick (`AppHost`, as the
  cache status). The host process and its WebView2 processes together, as the memory Imostra takes from Windows; the
  tooltip gives each part and the preload cache's share.
- Read off the window's thread (3.13 of plan 01), as every other status.

### 3.7 Tests

- Unit: the order of making room (a folder not shown, another pane's folder, the active folder, seen and unseen
  pictures, a budget that runs out at each step); a changed file read again; a folder left stops its reading; low
  memory keeps the active folder's unseen pictures; a drive type switched off is not read.
- In the test copy: a folder on the share opened, its pictures read ahead (the status line); full screen stepping
  through them served from memory (no reads of the share in the host's log); a budget smaller than the folder: reading
  stops, seeing pictures lets it go on; the bottom bar's memory going up while preloading and down when the cache is
  emptied.
- Measured, not assumed: the time to step to the next picture in full screen, with and without preloading, on a local
  disk, on the share and on a removable drive: [not yet measured].
- Not there (3.8): a USB stick pulled out with a pane and the tree on a folder of it, then put back; a folder deleted
  while a pane shows it; full screen on pictures read ahead and on one not read ahead after the stick is out.

### 3.8 Not there

- A drive pulled out (a USB stick, a card), a share gone, a folder deleted or moved: a pane on it keeps what it showed,
  and its background is striped (diagonal stripes); in a tree the row of that folder, and of every folder above it
  that is not there either, is striped. A drive the tree is open on (or has its focus in) stays in This PC, striped.
- What is checked: each pane's folder and every folder above it up to its drive or share; below a folder that is not
  there nothing is asked. A check that does not answer within a limit leaves the state as it was. Off the window's
  thread.
- When: a drive comes or goes (Windows tells), a listing fails or comes from the folder cache (which does not look at
  the drive), the folder above a pane's changes, full screen cannot read a picture, and every few seconds while
  something is not there (a share coming back gives no event).
- Back: the stripes go, and the folders are read again, This PC too.
- A picture read ahead is served while its drive or share is gone; a thumbnail from the media store as well. Full
  screen on a picture that is not there and was not read ahead says so, instead of a black screen.

## 4. Open questions

None.

## 5. (not used)

## 6. As built

### 6.1 The cache

- `src/Media/PreloadCache.cs`: only the bookkeeping, no disk, so its order is unit tested. The folders' ranks are handed
  in per call (0 the active pane's folder, 1, 2, ... the other panes', `NotShown` for the rest), so it needs no
  knowledge of the panes.
- Making room as 3.2, generalised: a picture may push out everything of folders ranked lower, and the seen pictures of
  its own rank; never an unseen picture of its own rank or anything ranked higher. Unseen pictures of a lower folder go
  in the reverse order of reading (the farthest from that pane's focus first).
- `CanFit` answers before a file is read (from its size on disk), so a full cache reads nothing in vain.
- What is kept per picture: the file's bytes for a type the browser shows; for HEIC, TIFF, RAW the JPEG Windows makes
  at the largest screen's side (`Side`). Full screen asks at its own screen's side: on a second screen of another size
  that picture is decoded as before, not taken from the cache.

### 6.2 Reading ahead

- `src/Media/Preload.cs`: one background thread (below normal priority), woken by any change (a pane's folder or
  focus, the active pane, a picture seen, a setting); otherwise asleep. It chooses the next file and hands it to the
  file's source's pool (plan 06, `src/Media/Reading.cs`) at the rank for reading ahead, the lowest, and waits for it:
  one file at a time on every drive.
- The panes: each page posts `preloadPane` (folder, media ids in the pane's order, focus) for the list panes whose
  items it holds, and the window's page `preloadPanes` (the list panes, the active pane), both only when they changed,
  checked every 500 ms (`src/web/media.js`). The folders pane active leaves the order as it was: the last child pane
  active stays first (as the preview, plan 01).
- Waits for thumbnails: through the pools' ranks (plan 06 3.1); a source's pool takes a read ahead only when nothing
  else waits for it. A HEIC or RAW made at the screen's size counts as a decode (at most one per core, plan 06 3.2).
- A file that cannot be read is not tried again until the panes change (a share may be back).
- Low memory: everything but the active folder's unseen pictures (through `Library.LowMemory`).
- A file renamed or deleted (the library's watchers): its picture goes. A file changed: found when served (its size
  and date compared) and read again.

### 6.3 Serving

- `MediaServer.FileAnswer`: a picture of a type the browser shows from memory when asked whole (a range request, a
  video's, reads the disk as before); a HEIC or RAW from memory when made at the side asked.
- The preview: `Shell/OwnPreview.cs` (frame, marked `Imostra:`) answers from memory as well.
- Seen: full screen posts `seen` for every picture it shows (`fullscreen.js`); the preview counts as seen when the
  page asks the host to preview a file (`MediaOps`, the `preview` op, passed on to the frame).

### 6.4 Settings

- Settings > Media > Preload: the memory (0 to 2048 MB, 0 off, 512 MB by default), and on or off for local, network
  and removable drives. The host clamps a value from the settings file to the same range.
- Under the slider: what the cache holds now (MB, pictures, folders), with the media store's status.

### 6.5 Memory in the bottom bar

- `src/Media/AppMemory.cs`, from the host's 5-second tick (`AppHost`, marked `Imostra:`): the private bytes of the
  host process and of every WebView2 process of its environment (`GetProcessInfos`), measured in the background. The
  bottom bar's far right shows the total; its tooltip the host, the pages, and the pictures read ahead.

### 6.6 Tests

- Unit (`tests/Imostra.Tests/PreloadTests.cs`): folders no pane shows go first, oldest used first; another pane's
  folder seen before unseen; the active folder only its seen pictures, then no room; a lower folder never pushes out a
  higher one; a picture over the budget; low memory; reading outward from the focus; the ranks as panes become active
  and close (the folders pane active keeps the order); a changed file not served. The media tests run in one
  collection with them (static state).
- Test copy (over CDP): every picture of the test folder read ahead (the settings' status line: all of the folder's
  pictures, the same size as on disk); a picture locked on disk (opened by another process without sharing) still
  shown full screen and fetched whole, while the video, locked the same way and not read ahead, gave 404; the bottom
  bar showing the memory at its far right with the tooltip's parts.
- The whole suite: everything passes but Foldex's `FolderSizesTests.WhatARecordTakes`, which fails only in the full
  parallel run (plan 01 6.6).

### 6.7 Measured on the share and the local disk

On this machine (3440 x 1440 screen, the Synology share over the network, a local NVMe SSD), 2026-11-28, in the test
copy over CDP: every picture of a folder fetched one after another as full screen asks it (`/~media/file`, whole), the
time of each answer measured in the page. With preloading the folder was read ahead first; without it (the memory set
to 0) each file came from the disk. A folder was used once only, so no run gets another's files from Windows' cache.

| Where | Preloading | Folder | Answer, median | Slowest |
|---|---|---|---|---|
| Share | on | 43 JPEGs, 176 MB | 42 ms | 80 ms |
| Share | on | 48 JPEGs, 142 MB | 31 ms | 42 ms |
| Share | off | 43 JPEGs, 143 MB | 82 ms | 154 ms |
| Share | off | 51 JPEGs, 167 MB | 82 ms | 132 ms |
| Local | on | 26 JPEGs, 128 MB | 48 ms | 65 ms |
| Local | off | 30 JPEGs, 163 MB | 57 ms | 81 ms |

- Reading ahead on the share: 43 pictures (176 MB) in memory 7.5 s after the folder was opened, 48 (142 MB) in 6.9 s.
  On the local disk 26 pictures (128 MB) in 3.8 s.
- What is left with preloading (30 to 50 ms) is the answer passing through WebView2, not the disk.
- A share that is down: a pane on an address that never answers (192.0.2.1) ranked first, a folder on the share in
  the other pane. Before: reading ahead for the other folder paused about 21 s (a file's size asked of the down share,
  Windows' timeout). Now `Preload.Next` asks the network guard first (at most 2 s, then the share counts as down for
  30 s) and passes the down share over: the other folder was read without that pause. The window answered throughout
  (the page's timer late by 16 ms at most; no stalls logged).
- Not measured: stepping in full screen itself (the page also loads the neighbours, which hides most of the
  difference when stepping at a normal pace); a removable drive.

### 6.8 Not there, and the USB stick

- `src/Media/Availability.cs`: `DriveWatch`, a hidden window of its own for Windows' `WM_DEVICECHANGE` (a volume
  arriving or removed), tells every window's pages (event `checkAvailable`, with `drives`); `Check` answers the
  pages' op `available` (handled in `MediaOps`) for each folder and the folders above it, 2 s per folder at most
  (chosen, not measured), a share through the network guard first.
- The pages (`app.js`, marked `Imostra:`): `checkAvailable` collects the list panes' folders and the trees' open
  folders and focus, keeps the ones not there (`unavailable`), and toggles the stripes (`app.css`); every 10 s again
  while something is not there (chosen, not measured). A list pane whose re-read fails keeps its items; a drive the
  tree is open on stays in This PC (`TreeView.put`). Each pane's page checks its own panes (`checkAvailable` is one of
  the events every page gets).
- Serving: `MediaServer.FileAnswer` asks read-ahead before it looks at the file; `Preload.TryGet` keeps a picture
  whose drive or share is gone; `Library.Thumb` gives the stored thumbnail of a file whose drive is gone.
- Full screen: a picture it cannot read is asked about (`unreadable`); not there: it says so until the next picture,
  and every window's panes check.
- Found on the stick: This PC gave a removable drive a session token as id, not `E:\`, so the tree could not find a
  folder on it (Foldex has the same). `ShellNative.IdOf` gives a drive's root its path (frame, marked).
- Tested on a 4 GB USB stick, 2026-11-29, in the test copy:
  - Started with the stick out and the pane on E:\SCAN_00: the pane striped with Windows' error and Try again; E:    and E:\SCAN_00 found not there.
  - Put in: the pane read the folder again (6 pictures), the stripes went.
  - Read ahead with the stick in: 6 pictures, 5.9 MB (the settings' status). Pulled out with Imostra open: the pane
    kept its 6 thumbnails, striped; the tree's rows E:\ and E:\SCAN_00 striped; all six shown full screen.
  - Before the serving fix, a picture full screen after the pull said it was not there any more.
  - No stall logged through the pulls and the putting back.
  - This PC listed 214 ms and 355 ms after the stick came, measured by a tool waiting for it.
- Unit: `AvailabilityTests` (the chain of folders; a folder gone and what was in it).

### 6.9 Measured on a USB stick

On this machine (3440 x 1440 screen), 2026-11-29, a 4 GB USB stick that reads about 15 MB/s (plan 06 6.3), pulled out
and put back first so Windows' file cache held none of it; in a fresh test copy over CDP, as 6.7: every picture the
pane shows fetched one after another as full screen asks it (a RAW with a JPEG of the same name: the JPEG). A different
folder for each run.

| Preloading | Folder | JPEG: answer, median (range) | Minolta MRW: answer, median (range) |
|---|---|---|---|
| off | 3 JPEGs, 8 MRW | 205 ms (189 to 218) | 1118 ms (1092 to 1378) |
| on | 3 JPEGs, 14 MRW | 23 ms (22 to 23) | 10 ms (7 to 12) |

- Reading ahead: the 17 pictures (21 MB in memory: the JPEGs as they are, the MRWs as screen-sized JPEGs) in 16.8 s
  after the folder was opened.
- A RAW without preloading is made at the screen's size when full screen asks it: over a second per picture on the
  stick. Read ahead, it is there at once.
