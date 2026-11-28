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
(each local drive, each share, each removable drive), each pool taking the most urgent work for its source; how many
workers a source gets is measured, not guessed: first with a measuring tool on the kinds of drives at hand, then per
source while Imostra runs. Decoding, which needs the processor rather than the drive, has a pool of its own. The tree
reads the folders on the path to the active pane's folder first.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Measuring | a tool reading and decoding a folder with 1, 2, 4, 8, 16 workers: throughput and time to the first thumbnails | -- | 3.3 |
| The priorities | one order across all windows; work dropped when it left the screen | open question 1 | 3.1 |
| Pools | workers per source, a decoding pool; their sizes from the measuring | measuring; open question 2 | 3.2 |
| The tree's path first | the chain of folders to the active pane's folder read before the rest | -- | 3.4 |
| Stalls with a cause | the stall watch says what the window's thread was doing | -- | 3.5 |
| Tests | a slow file system in the tests; a slow share and one down in the test copy | -- | 3.6 |

## 3. Details

### 3.1 The priorities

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
  Its size: [not yet measured; 3.3].
- **Decoding** (making thumbnails, the screen-sized JPEG of a HEIC or RAW): a pool sized by the processor's cores,
  [how many of them: not yet measured; 3.3], fed by the reading pools.
- **Fixed or adapting** (open question 2): sizes per kind of source from the measurements, or each pool finding its
  own size while it works (adding a worker while throughput rises, taking one away when it falls or the time per read
  climbs, as .NET's thread pool does for its threads). Adapting copes with a share that is fast at one moment and slow
  at the next, and with drives not measured; fixed is simpler and predictable.
- A source that stops answering (a share down) takes no worker from the others: its pool waits, the rest go on.

### 3.3 Measuring

- A tool (`tools/measure-reading`, a console program using the host's own reading and decoding code) that, for a
  folder, clears what it can of Windows' file cache for it (reading another large folder first, or a file opened
  without buffering) and then reads and decodes its pictures with 1, 2, 4, 8 and 16 workers, each a few times, and
  writes per run: files per second, MB per second, the time to the first 30 thumbnails (a screen of them), and the
  processor's use.
- Measured on: the local SSD, a local hard disk if there is one, the Synology share, a USB stick or card; with a folder
  of JPEGs and one of RAWs (decoding weighs differently).
- The results go into this plan's As built (section 6) as measured, with the machine and the date, and set the
  defaults of 3.2.
- In Imostra itself: the media status (Settings > Media) shows per source the workers and files per second now, so
  the adapting of 3.2 can be watched.

### 3.4 The tree's path first

- At start, or when the active pane's folder comes from a session, the command line or another pane, the tree reads
  the folders from its root down to that folder first (only those, so its highlight can be placed), the rest after.

### 3.5 Stalls with a cause

- Plan 01's stall watch logs how long the window's thread did not answer. It should also say what it was doing: the
  message being handled (`MainForm.OnMessage`'s op), or the timer.

### 3.6 Tests

- Unit: a file system layer that delays every read; the order across panes and the dropping; two sources, one slow,
  the fast one not held up; a source down; a pool adapting its size (open question 2).
- In the test copy: a folder on a slow share and on a share that is down: the media pane shows its pictures before
  the tree is filled; the stall log stays empty.

## 4. Open questions

1. **Where the priorities live.** In the media library (src/Media), taking over the frame's per-pane `Thumbs` threads
   in `MainForm`, or in the frame's folder cache beside its read-ahead? Suggestion: in src/Media, the frame's `Thumbs`
   handing its work to it (one marked change).
2. **Fixed or adapting pool sizes.** Sizes per kind of source from the measurements, or pools that find their own size
   while working? Suggestion: decide after measuring (3.3): if the best number differs a lot between runs on the same
   share, adapting; if it is steady per kind of drive, fixed.
