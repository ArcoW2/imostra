# Plan 07: Pictures preloaded into memory when a folder is opened

Status: not started; see Status.

- 2026-11-28: draft.

Builds on plan 01 (the media store, `/~media/file`, full screen 3.12, nothing waits 3.13). Plan 06 (reading by
priority) gives it its place in the reading order; until that is built it runs as described in 3.3.

## 1. What this is about

A folder opened in a media pane is likely to be looked at picture by picture: full screen, the preview. Each picture
is then read from the disk or the share only when it is asked for, and on a share that is a wait per picture. Reading
the folder's pictures into memory ahead of that, within a budget the user sets, makes stepping through them instant.

## 2. The solution, in brief

When a folder is shown, its pictures are read in the background into a preload cache in the host, starting at the
focused picture and going outward, after the thumbnails in view. Full screen and the preview take a picture from that
cache when it is there. The cache has a memory budget (a setting). When it is full, whole folders go first, the folder
used longest ago first, down to the current folder; within the current folder, the pictures already seen go, the one
seen longest ago first. Pictures not yet seen in the current folder are never pushed out for others of the same
folder; preloading stops there until room comes free.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| The cache | per folder: the pictures read, when the folder was last used, per picture when it was seen | open questions 1, 2 | 3.1 |
| Making room | whole folders oldest first; then the current folder's seen pictures, oldest seen first | the cache | 3.2 |
| Reading ahead | from the focused picture outward, after the thumbnails in view; stopped when the folder is left | the cache; open question 3 | 3.3 |
| Serving | `/~media/file` and full screen from the cache when the picture is there | the cache | 3.4 |
| Setting | Settings > Media > Preload: memory for preloading; 0 is off | open question 4 | 3.5 |
| Tests | the order of making room; reading ahead stopped; served from memory | -- | 3.6 |

## 3. Details

### 3.1 The cache

- In the host (`src/Media`), beside the thumbnail and info caches (`Lru`), with a budget of its own: what is kept is
  counted against the preload setting only, not against `mediaThumbMemoryMB`.
- Per folder (its path, lower case): when it was last used (shown in a pane, or a picture of it shown), and its
  pictures. Per picture: its bytes, its size on disk and date (a changed file is read again), and when it was seen
  (shown full screen or in the preview; never: not yet seen).
- What is kept per picture: open question 1.
- A file renamed, moved or deleted (the library's `Renamed`, `Deleted`): its entry goes or follows it.
- Low memory (the frame's `LowMemory` hook, as the thumbnail cache): the cache is emptied but for the current folder's
  pictures not yet seen.

### 3.2 Making room

When a picture read ahead does not fit:

1. Whole folders other than the current one go, the one used longest ago first, until it fits.
2. Then, in the current folder, the pictures already seen go, the one seen longest ago first.
3. Still no room: the picture is not kept and reading ahead stops for this folder. A picture seen, or a folder left,
   frees room; reading ahead then goes on.

"The current folder" is the active pane's folder. Other panes' folders: open question 2.

### 3.3 Reading ahead

- Starts when the folder's listing is in and the thumbnails in view are asked; reads the pictures in the pane's order,
  from the focused one outward (next, previous, next but one, ...), so the first steps in full screen are there first.
- A folder left (the pane goes to another one) stops its reading; what was read stays, under 3.2.
- Reading is lower in priority than every thumbnail and the picture on the screen: until plan 06 builds the queue, one
  background thread that waits while thumbnails are being made (the frame's per-pane `Thumbs` work running).
- On a share: one file at a time (plan 06 3.2's rule for shares).
- Which folders are read ahead at all: open question 3.
- Videos are not preloaded: too large for the gain; full screen streams them with ranges already.

### 3.4 Serving

- `MediaServer.TryServe` for `/~media/file` answers from the cache when the picture is there and unchanged (with
  ranges, as now), else from the disk as now. The picture counts as seen when it is served for full screen or the
  preview (the request says which; a thumbnail's request is not a view).
- Full screen's own read-ahead in the page (the browser loading the neighbours, plan 01 3.12) stays: it decodes; the
  cache only saves the reading.

### 3.5 The setting

- Settings > Media > Preload: "Memory for preloading pictures (MB)", 0 switches preloading off. Default: open question
  4.
- The Media tab's status line also tells what the preload cache holds: its size, the folders and pictures in it.

### 3.6 Tests

- Unit: the order of making room (two old folders and the current one, seen and not seen pictures, a budget that runs
  out at each step); a changed file read again; a folder left stops its reading; low memory keeps the current folder's
  unseen pictures.
- In the test copy: a folder on the share opened, its pictures read ahead (the status line); full screen stepping
  through them served from memory (no reads of the share in the host's log); a budget smaller than the folder: reading
  stops, seeing pictures lets it go on.
- Measured, not assumed: the time to step to the next picture in full screen, with and without preloading, on the
  local disk and on the share: [not yet measured].

## 4. Open questions

1. **What is kept per picture.** The file as it is on disk (a JPEG of some MB, served as is; the browser still decodes
   it), or a decoded picture fitted to the screen (much larger per picture, but ready at once, and the only way to have
   HEIC and RAW ready ahead)? Suggestion: the file as it is; for types the browser cannot show (HEIC, RAW), the
   screen-sized JPEG the host makes for them.
2. **Which folders count as current.** Only the active pane's, or every folder shown in a pane at the moment (so two
   panes compared both stay)? Suggestion: every folder shown in a pane; the active pane's read first.
3. **Where to preload.** Every folder, or only folders on a share and removable drives (Windows caches local files
   itself; the gain on a local disk is [not yet measured])? Suggestion: every folder, with a setting
   "Only on shares and removable drives", off.
4. **The default budget.** Preloading on by default, and with how much memory? Suggestion: on, with a default you
   choose; [no figure measured yet: the measurements in 3.6 would say what a folder of your pictures takes].
