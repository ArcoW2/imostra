# Plan 06: Reading by priority: what is on the screen first, the tree last

Status: not started; see Status.

- 2026-11-27: draft.

Taken out of plan 01 (3.13) while building it. Plan 01 built the rule that nothing is read on the window's thread
(every listing, decode and store access is in the background) and a watch that logs stalls. What is left, ordering
the reading across panes, is a scheduler of its own with choices to make, too large to do as a step of that plan.

## 1. What this is about

Every pane asks for its thumbnails on a thread of its own (the frame's way: a request per pane, the newer replacing
the older). Nothing orders them against each other: the thumbnails in view in the active pane wait behind another
pane's, the preview behind both, and the tree reads its whole level before the chain of folders down to the folder the
media pane already shows. On a slow share that is seconds of nothing where something could have been shown.

## 2. The solution, in brief

One reading queue in the host for every window, with priorities: the picture shown full screen and its neighbours,
the thumbnails in view in the active pane, the preview's item, the thumbnails in view in other panes, the tree's
folders as they open, thumbnails just out of view, and last the store's own work and read-ahead. A pane scrolling or
changing folder reorders what waits and drops what left the screen. Decoding runs on a bounded number of threads; one
share is read by one thread at a time. The tree reads the folders on the path to the active pane's folder first.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| The queue | one queue for all windows, the priorities, work dropped when it left the screen | open question 1 | 3.1 |
| Limits | decoding threads bounded; one thread per share | the queue | 3.2 |
| The tree's path first | the chain of folders to the active pane's folder read before the rest | -- | 3.3 |
| Stalls with a cause | the stall watch says what the window's thread was doing | -- | 3.4 |
| Tests | a slow file system in the tests; a slow share and one down in the test copy | -- | 3.5 |

## 3. Details

### 3.1 The queue

- The pages say what they show: per pane the items in view (already: `thumbs` asks what is in view first), and
  whether it is the active pane (`activePane`). The host keeps one queue, ordered by the priorities in brief.
- A new request of a pane replaces its waiting work, as now; work for items no longer asked is dropped before it
  starts. Work running is finished (its result is kept in the store).
- Full screen's read-ahead (plan 01 3.12) is done by the browser now (images loaded either side); with the queue it
  asks the host to decode a picture the browser cannot show (HEIC, RAW) ahead as well.

### 3.2 Limits

- Decoding: [how many threads: not yet calculated; from the number of cores, measured on a large folder of JPEGs and
  of RAWs].
- A share: one reading thread at a time, so a slow share does not take every thread (the folder cache's network guard
  already knows which paths are shares).

### 3.3 The tree's path first

- At start, or when the active pane's folder comes from a session, the command line or another pane, the tree reads
  the folders from its root down to that folder first (only those, so its highlight can be placed), the rest after.

### 3.4 Stalls with a cause

- Plan 01's stall watch logs how long the window's thread did not answer. It should also say what it was doing: the
  message being handled (`MainForm.OnMessage`'s op), or the timer.

### 3.5 Tests

- Unit: a file system layer that delays every read; the queue's order and dropping; the limits.
- In the test copy: a folder on a slow share and on a share that is down: the media pane shows its pictures before
  the tree is filled; the stall log stays empty.

## 4. Open questions

1. **Where the queue lives.** In the media library (src/Media), taking over the frame's per-pane `Thumbs` threads in
   `MainForm`, or in the frame's folder cache beside its read-ahead? Suggestion: in src/Media, the frame's `Thumbs`
   handing its work to it (one marked change).
