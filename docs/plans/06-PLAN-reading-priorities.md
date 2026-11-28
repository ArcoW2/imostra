# Plan 06: Reading by priority: what is on the screen first, the tree last

Status: not started; see Status.

- 2026-11-27: draft.

Taken out of plan 01 (3.13) while building it. Plan 01 built the rule that nothing is read on the window's thread
(every listing, decode and store access is in the background) and a watch that logs stalls. What is left, ordering
the reading across panes and choosing how much runs at once, is a scheduler of its own with choices to make, too
large to do as a step of that plan.

## 1. What this is about

Every pane asks for its thumbnails on a thread of its own (the frame's way: a request per pane, the newer replacing
the older). Nothing orders them against each other: the thumbnails in view in the active pane wait behind another
pane's, the preview behind both, and the tree reads its whole level before the chain of folders down to the folder the
media pane already shows. Nor is it known how many reads at once each kind of drive does best: a local SSD and a fast
share may do many in parallel, a slow share or a USB stick may do better with few. On a slow share that is seconds of
nothing where something could have been shown; on a fast drive, work that could run side by side waits in line.

## 2. The solution, in brief

The work is ordered by priority across all windows: the picture shown full screen and its neighbours, the thumbnails
in view in the active pane, the preview's item, the thumbnails in view in other panes, the tree's folders as they
open, thumbnails just out of view, and last read-ahead (plan 07) and the store's own work. A pane scrolling or
changing folder reorders what waits and drops what left the screen. The work is done by a pool of workers per source
(each local drive, each share, each removable drive), each pool taking the most urgent work for its source. How many
workers a source gets is not fixed: each pool finds its own size while it works, from what it measures, and the size
that worked best is remembered per source as the start for the next time. The priorities live in Imostra's media
library; the frame's per-pane thumbnail work is handed to it. Decoding, which needs the processor rather than the
drive, has a pool of its own. The tree reads the folders on the path to the active pane's folder first.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Measuring | a tool reading and decoding a folder with 1, 2, 4, 8, 16 workers: throughput and time to the first thumbnails | -- | 3.3 |
| The priorities | one order across all windows, in src/Media; work dropped when it left the screen | -- | 3.1 |
| Pools | workers per source, a decoding pool; each finding its size, the best remembered per source | -- | 3.2 |
| The tree's path first | the chain of folders to the active pane's folder read before the rest | -- | 3.4 |
| Stalls with a cause | the stall watch says what the window's thread was doing | -- | 3.5 |
| Tests | a slow file system in the tests; a slow share and one down in the test copy | -- | 3.6 |

## 3. Details

### 3.1 The priorities

- Where: in the media library (`src/Media`). The frame's per-pane `Thumbs` threads in `MainForm` hand their work to
  it (one change, marked `Imostra:`); the frame's folder cache keeps its own read-ahead of listings.
- The pages say what they show: per pane the items in view (already: `thumbs` asks what is in view first), and
  whether it is the active pane (`activePane`). The host keeps the waiting work ordered by the priorities in brief.
- A new request of a pane replaces its waiting work, as now; work for items no longer asked is dropped before it
  starts. Work running is finished (its result is kept in the store).
- Full screen's read-ahead (plan 01 3.12) is done by the browser now (images loaded either side); with the priorities
  it asks the host to decode a picture the browser cannot show (HEIC, RAW) ahead as well.
- Ordering is one thing, how much runs at once another (3.2): every pool takes the most urgent work there is for it,
  so the order holds within each source, and a slow source never holds up a fast one.

### 3.2 Pools

- **Per source** (a local drive, a share, a removable drive; the folder cache's network guard already knows which
  paths are shares): a pool of workers reading files (the bytes for a thumbnail, a listing, a file for preloading).
  Its size is its own (below).
- **Decoding** (making thumbnails, the screen-sized JPEG of a HEIC or RAW): a pool that finds its size the same way,
  at most the processor's cores, fed by the reading pools.
- **Adapting.** How a source does best depends on the network and the drive behind it, which cannot be known
  beforehand. So each pool finds its own size while it works: it adds a worker while the throughput (files and MB per
  second) rises, and takes one away when it falls or the time per read climbs, as .NET's thread pool does for its
  threads. It starts from what is remembered for that source, else from one worker [the step sizes and how long a
  measurement takes: not yet measured; 3.3].
- **Remembered per source.** The size that gave the best throughput is kept per source (a share by its
  `\\server\share`, a drive by its volume serial number, so a stick is known again on another letter) in the data
  folder, with when it was found; the next time that source starts from it and adapts from there. A source not seen
  for long starts again from one worker [how long: not yet decided].
- A source that stops answering (a share down) takes no worker from the others: its pool waits, the rest go on.

### 3.3 Measuring

- A tool (`tools/measure-reading`, a console program using the host's own reading and decoding code) that, for a
  folder, clears what it can of Windows' file cache for it (reading another large folder first, or a file opened
  without buffering) and then reads and decodes its pictures with 1, 2, 4, 8 and 16 workers, each a few times, and
  writes per run: files per second, MB per second, the time to the first 30 thumbnails (a screen of them), and the
  processor's use. It does not set fixed sizes: it shows where the best size lies per kind of drive, so the adapting
  (3.2) can be checked against it (does it find that size, and how fast).
- Measured on: the local SSD, a local hard disk if there is one, the Synology share, a USB stick or card; with a folder
  of JPEGs and one of RAWs (decoding weighs differently).
- The results go into this plan's As built (section 6) as measured, with the machine and the date, with the sizes
  the adapting found on the same folders.
- In Imostra itself: the media status (Settings > Media) shows per source the workers and files per second now, so
  the adapting of 3.2 can be watched, and the size remembered for it.

### 3.4 The tree's path first

- At start, or when the active pane's folder comes from a session, the command line or another pane, the tree reads
  the folders from its root down to that folder first (only those, so its highlight can be placed), the rest after.

### 3.5 Stalls with a cause

- Plan 01's stall watch logs how long the window's thread did not answer. It should also say what it was doing: the
  message being handled (`MainForm.OnMessage`'s op), or the timer.

### 3.6 Tests

- Unit: a file system layer that delays every read; the order across panes and the dropping; two sources, one slow,
  the fast one not held up; a source down; a pool adapting its size up and down as the delay changes; the size
  remembered per source and started from the next time.
- In the test copy: a folder on a slow share and on a share that is down: the media pane shows its pictures before
  the tree is filled; the stall log stays empty.

## 4. Open questions

None.
