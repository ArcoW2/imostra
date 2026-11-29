# Plan 06: Reading by priority: what is on the screen first, the tree last

Status: executed; see Status.

- 2026-11-27: draft.
- 2026-11-28: partly executed: everything but the measurements on a removable drive and of RAW files.
- 2026-11-29: partly executed: a first measurement of RAW files on a USB stick.
- 2026-11-29: executed.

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
| The priorities | one order across all windows, in src/Media; work dropped when it left the screen | 3.1; 6.1 |
| Pools | workers per source, a decoding limit; each pool finding its size, the best remembered per source | 3.2; 6.2 |
| Measuring: tool, share, SSD | the tool; measured on the share and the local SSD, with the sizes the adapting found | 3.3; 6.3 |
| The tree's path first | the folders a reveal opens read before the tree's others | 3.4; 6.4 |
| Stalls with a cause | the stall watch says what the window's thread was doing | 3.5; 6.5 |
| Tests | the pools in unit tests; a share and one down in the test copy | 3.6; 6.6 |
| Measuring: removable, RAW | the tool on a USB stick, with RAW files Windows had not seen | 3.3; 6.3 |

### Not yet built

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

## 5. (not used)

## 6. As built

### 6.1 The priorities

- `src/Media/Reading.cs`: `Reading.Run(path, owner, kind, job)` puts a read to its source's pool; the rank follows
  from the kind and whether the owner is the active pane: full screen, in view in the active pane, the preview, in
  view in other panes, the tree's path, the tree's other folders, out of view (the active pane's first), reading
  ahead. The active pane comes from the page's `preloadPanes` (plan 07; `MediaOps`): the window that told last.
- Per pool the waiting work is kept per owner and kind, each in the order asked; a worker takes the head with the best
  rank, the oldest first. The rank is worked out when a worker takes work, so a pane made active moves its work up.
- Thumbnails: `MainForm.Thumbs` (frame, marked `Imostra:`) hands a pane's request to `src/Media/ThumbWork.cs`: the
  page tells how many of the ids are in view (`inView`, `app.js` `askThumbs`, marked); a new request of the pane
  drops what it still had waiting (`Reading.Drop`); work running finishes. Results go to the page in batches of
  eight, or 150 ms after the first of a batch.
- Full screen: `/~media/file` reads a picture whole, or makes a HEIC or RAW at the screen's size, at the full screen
  rank (`MediaServer`); the browser's own read-ahead of the neighbours asks the same URLs, so they get it too.
- The preview: a picture is read whole at the preview's rank (`OwnPreview.Open`, frame, marked), unless it is read
  ahead already.
- Reading ahead (plan 07): each read at the lowest rank, which replaces its wait for the thumbnails.
- Not through the pools: a pane's own listing and the shell's places (This PC, Network) keep a thread each, as before:
  a listing of Network can take many seconds and would hold up a pool's worker; the media store's writes keep their
  one writer thread.

### 6.2 Pools

- One pool per share (`\\server\share`) or drive root, found from the path without asking the disk; STA threads,
  started as there is work, gone after 10 s idle.
- Decoding: Windows' thumbnail handler reads and decodes a file in one call, so there is no separate decoding pool;
  instead a limit of one decode per logical processor at once (`Reading.Decode`), around every call that makes a
  picture.
- Adapting: measured only while the pool has more work waiting than workers; one measurement is at least 1 s and
  two pieces of work per worker [chosen, not measured]. One more worker is kept when the work done per second rose by
  a tenth; one fewer when it stays within a tenth; otherwise the pool goes back to the size settled on and tries the
  other way after five measurements [chosen, not measured]. At most 16 workers.
- Remembered: `State\reading.json` in the data folder, per share by `\\server\share`, per drive by its volume
  serial number (asked by the pool's first worker), a mapped drive by its letter; written when the size settled on
  changes, at most once an hour for the same size. A size older than 30 days is not used [chosen, not measured].
- Settings > Media, under the media store: per source its workers, busy and waiting work, the work done per second
  at the last measurement, and the size remembered.

### 6.3 Measuring

- `tools/measure-reading` (console, Imostra's `Pool` and thumbnail code): every run takes a folder under the root
  not read before in that run of the tool, instead of clearing Windows' file cache (that needs administrator
  rights). Windows' own thumbnail cache still serves a folder Explorer or Imostra showed before: such a run shows
  hundreds of MB per second, more than the network carries, and is left out below. `--read` reads each file whole,
  as full screen, the preview and reading ahead do.
- 2026-11-28, this machine (16 logical processors, NVMe SSD), JPEGs of 2008 on the Synology share
  (`\\opslag\arco\Foto\Regulier\2008`); one folder per row:

  | Workers | Thumbnails (192 px): files/s, MB/s | Read whole: files/s, MB/s |
  |---|---|---|
  | 1 | 6.7, 25.1 | 18.6, 67.8; 19.9, 65.3 |
  | 2 | 16.1, 31.4; 11.9, 39.2 | 25.8, 86.1; 20.6, 66.7 |
  | 4 | 22.8, 82.0 | 19.5, 79.6; 20.4, 83.8 |
  | 8 | 9.6, 38.5; 11.3, 39.4 | 25.6, 74.9; 24.5, 86.7 |
  | 16 | 10.5, 38.7 | 36.2, 76.4; 23.3, 75.3 |

  The share gives about 65 to 87 MB/s read whole, whatever the workers; thumbnails run up to about 40 MB/s, a little
  more with 2 to 4 workers than with 1, less with 8 or more (the one row at 4 was a small folder).
- The time to the first 30 thumbnails on the share: 4665 ms with 1 worker; 1889 and 2391 ms with 2; 1724 ms with 4;
  3792 and 3379 ms with 8; 3282 ms with 16.
- Adapting on the share: thumbnails, 112 files in 5.6 s, settled on 2 workers; read whole, 81 files in 4.5 s, settled
  on 1 (more did not read more).
- The local SSD: share folders copied to it (so in Windows' file cache: this measures decoding more than the disk),
  thumbnails: 15.6 files/s with 1 worker, 30.8 with 2, 24.8 with 4, 52.8 with 8, 27.0 with 16, a different folder each
  (sizes differ); adapting settled on 3 workers, 175 files in 8.1 s.
- The processor's use the tool shows stays low (0 to 27 percent of the process): Windows' thumbnail extraction for
  these files does not run in the tool's own process all the time [not checked where].
- 2026-11-29, a 4 GB USB stick (E:\, Minolta MRW files of about 12 MB, in its root only), 1 worker each:
  - Two MRW files nothing had read before: thumbnails (192 px) 2 files in 0.3 s; read whole 14.7 MB/s (1.6 s for
    23.1 MB). The thumbnail's MB/s is not a read rate: Windows takes the picture embedded in the RAW file.
  - Imostra's screen-sized picture of an MRW (1920 px, as full screen and reading ahead make it): 469 and 562 ms for
    the two files above; 1291 ms, then 321, 298 and 275 ms for four others after the test copy had shown them.
  - Not usable: reading the root's 17 MRW files whole after the test copy had shown them gave 2333 MB/s, Windows' file
    cache, not the stick.
- 2026-11-29, the same stick, two folders of MRW files copied onto it, the stick pulled out and put back first (so
  Windows' file cache held none of them), each folder measured on its own:

  | Workers | Folder | Thumbnails (192 px) | Read whole afterwards |
  |---|---|---|---|
  | 1 | 17 MRW, 196 MB | 17.0 files/s, first thumbnail 1.0 s for all | 1.3 files/s, 15.1 MB/s |
  | 2 | 11 MRW, 127 MB | 29.4 files/s | 1.3 files/s, 15.1 MB/s |

  The stick reads about 15 MB/s whatever the workers. A RAW's thumbnail is the picture embedded in it, a small part
  of the file: 2 workers did more than 1 (one folder each, so the folders differ too). No more fresh folders were
  there for more workers or for the adapting.
- Not measured: more than 2 workers on a removable drive; a local hard disk (none here).

### 6.4 The tree's path first

- The tree asks with `path` (`list`, `app.js`, marked) while it reveals a folder: every folder it opens then goes
  before the tree's others. A folder the tree opens for another reason during a reveal counts too.
- `MainForm.List` (marked): a tree's folder on a drive or a share goes to its source's pool at the tree's rank.

### 6.5 Stalls with a cause

- `StallWatch.Note`: `MainForm.OnMessage` notes each request's op, the cache timer itself; a stall's line says what
  was begun last and when, before the stall or during it.
- Seen in the test copy: one stall at start (1422 ms) before any request was noted, so without a cause [not
  investigated: the window being made].

### 6.6 Tests

- `tests/Imostra.Tests/ReadingTests.cs`: the order of all the ranks across panes; a pane asking anew drops what was
  waiting, not what runs; a share that does not answer holds up only its own work; a pool on a simulated drive with
  four channels settles on 4 workers, and on 2 when the drive gets two, and remembers 2 for its source; a stall's
  line with its cause; the sources of paths.
- The test copy (2026-11-28, a fresh data folder): a share folder of 21 JPEGs opened in the list pane: the first
  thumbnail 0.6 s after, all 21 after 2.6 s, the tree's row for the folder after 24 s; no stalls. A share that is
  down (`\\192.0.2.1\share`): the pane shows it as not reachable, the window's timers on time (6 ms late), no
  stalls.
