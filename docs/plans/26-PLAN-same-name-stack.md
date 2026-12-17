# Plan 26: same name, other extensions: one stack, the best on top

Status: not started; see Status.

- 2026-12-17: draft.

Builds on plan 12 (stacks, `group:`, 3.6), plan 20 (the quality score, 3.7, `DupeBest.Ranked`) and plan 25 (full
screen through a stack).

## 1. What the plan is about

Plan 12 3.6 says the files of a picture with the same name and another extension are always one stack, and lists it
as built. They are not: `media.js mediaPairs` puts only a RAW behind a JPEG or PNG of its name. Every other picture
of the same name is a tile of its own. In `\\Opslag\Arco\Foto\Ministeck`, `80x128 Wit.png` and its converted copy
`80x128 Wit.jpg` are two tiles in the images pane, where they should be one stack.

## 2. The solution, in brief

A setting in Settings > Media > Files, "Same name, other extensions: one stack", on by default, makes every picture
file of one name in one folder a single stack, as plan 12 3.6 meant. On top is the best of them by plan 20's quality
score (most pixels, lossless over lossy, higher JPEG quality, and so on). The score is worked out in the background
from what the media store keeps. Until it is known, or where it cannot be had, the order of a list of extensions
decides. The user sets that list next to the setting. Everything that uses the stacks (the panes, full screen, from
Explorer, sidecars along, rename, delete) takes the new stacks as they are.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Setting | the switch and the extension order, in Settings > Media > Files | open question 1 | 3.1 |
| Stacks | every picture of one name one stack in `mediaPairs`; the face by the order, then by the score | -- | 3.2 |
| Best on top | the host's quality score for a pane's stacks, in the background; the face changed when it comes | -- | 3.3 |
| Elsewhere | from Explorer (`ExplorerShow.Steps`), bursts (`Bursts.Pictures`), the face kept on a change | -- | 3.4 |
| Plan 12 | its Status and As built put right | -- | 3.5 |
| Tests | unit, Jint, the test copy | -- | 3.6 |

## 3. Details

### 3.1 The setting

- Settings > Media > Files, toggle "Same name, other extensions: one stack", hint: "the files of one picture with
  another extension (a RAW, a JPEG made from a PNG) shown once, as a stack with the best on top".
- Under it, "Order on top": a list of extensions, the first one present is the face until the score is known.
  Default: `.jpg .jpeg .jpe .png .heic .heif .webp .tif .tiff .avif .jxl`, then the rest in the pane's order, a RAW
  last. Edited as a text line, separated by spaces.
- Its relation to `rawWithJpegOnce` (A RAW with its JPEG once): open question 1.

### 3.2 The stacks

- `mediaPairs`: with the setting on, the media files (pictures; videos: open question 2) of one key (`keyOf`: name
  without extension, in a scrap also its folder) form one stack. One is the face, the others are hidden behind it,
  as a RAW is now. Sidecars stay marks, as now.
- The face: the best by the score when the host has sent it (3.3), else the first in the order of 3.1.
- A RAW is never the face while another picture of the name is there (as now), whatever the score says: it is slow to
  show, and its JPEG is the camera's picture of it. [Whether the user wants a RAW to win on the score: open question 3.]
- `view.mediaStacks`, `mediaPairs` (face to RAW) and the hidden set keep their meaning, so plan 25's full screen
  stack, `PairOps` (sidecars along), rename and `group:` need no change of their own.

### 3.3 The best on top

- The page asks the host (`faces`, off the window's thread) for the panes' stacks with two or more pictures that are
  not RAWs, with their files. The host ranks each with `DupeBest.Ranked` from the prints the media store has, making
  the missing ones as plan 20 makes them (a decode per file, kept). It answers per stack the best file's id.
- Asked when a pane lists its folder and when its files change, at most once per stack and file state (the answers
  kept per file size and date, as the store keeps its values).
- The answer changes the face: the pane draws again. The focus stays on the stack (3.4).
- A stack the score cannot rank (a file that does not decode, a video): the order of 3.1 stays.
- [The time a print takes for a typical picture on a share: not yet measured. If it is too slow for large folders,
  only the visible stacks are asked first, as thumbnails are.]

### 3.4 Elsewhere

- **Focus and selection on a face change**: the focused or selected face moves to the new face of its stack, so the
  cursor does not jump.
- **From Explorer** (`ExplorerShow.Steps`): the same grouping: a step per name, its face by the order (no score: it
  has no page), the rest its stack. A file opened from Explorer that is behind a face lands in that step (as a RAW does
  now, plan 25).
- **Bursts** (`Bursts.Pictures`): a burst's shot is the stack of its name; the pictures behind a face are left out,
  as a RAW is now.
- **Full screen**: plan 25's mark and Shift+Right, Shift+Left work through the new stacks unchanged.

### 3.5 Plan 12

- Its Status row "Stacks" says same-name files are always one stack; the As built gets a line that this was built for
  a RAW only, and that plan 26 builds the rest.

### 3.6 Tests

- Jint: `mediaPairs` with a JPG and a PNG of one name: one stack, the JPG on top by the default order; a score
  answer naming the PNG: the PNG on top, the JPG behind; the setting off: two tiles; a RAW among them never on top.
- Unit: `ExplorerShow.Steps` with a JPG and a PNG of one name: one step. The host's `faces` with two files of one
  picture at different sizes: the larger wins.
- The test copy: `\\Opslag\Arco\Foto\Ministeck`: `80x128 Wit` one stack; full screen "1 of 2".

## 4. Open questions

1. Does the new setting replace "A RAW with its JPEG once" (`rawWithJpegOnce`), or do both stay? Recommended: one
   setting. "Same name, other extensions: one stack" takes over the RAW case too, and the old setting's value carries
   over (off stays off).
2. Does a video of the same name as a picture (an iPhone Live Photo: `IMG_1234.HEIC` and `IMG_1234.MOV`) go into the
   stack, or does it stay a tile of its own? Recommended: into the stack, the picture on top.
3. May a RAW win on the score and be the face? Recommended: no (3.2).
