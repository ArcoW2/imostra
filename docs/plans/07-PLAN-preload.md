# Plan 07: Pictures preloaded into memory when a folder is opened

Status: not started; see Status.

- 2026-11-28: draft.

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
its far right, the memory the app uses.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| The cache | per folder: the pictures read, when the folder was last used, per picture when it was seen | -- | 3.1 |
| Making room | folders not shown, oldest first; the other panes' folders; the active folder's seen pictures | the cache | 3.2 |
| Reading ahead | active pane first, then the other panes; from the focused picture outward; stopped when a folder is left | the cache | 3.3 |
| Serving | `/~media/file` and full screen from the cache when the picture is there | the cache | 3.4 |
| Settings | the budget; the drives preloaded: local, network, removable | -- | 3.5 |
| Memory in the bottom bar | the app's memory in use, at the far right of the bottom bar | -- | 3.6 |
| Tests | the order of making room; reading ahead stopped; served from memory | -- | 3.7 |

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
- Reading is lower in priority than every thumbnail and the picture on the screen: until plan 06 builds the queue, one
  background thread that waits while thumbnails are being made (the frame's per-pane `Thumbs` work running).
- On a share: one file at a time (plan 06 3.2's rule for shares).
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
  - "Memory for preloading pictures (MB)"; 0 switches preloading off. Default: [not yet decided; to be tried with the
    memory shown in the bottom bar, 3.6].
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

## 4. Open questions

None.
