# Plan 03: Remove duplicate pictures: find them, keep the best, under the best name

Status: not started; see Status.

- 2026-11-27: draft.

Builds on plan 01 (the media store, plan 01 3.7) and plan 02 (the panes, the compare). Plan 02's compare by picture
(plan 02 3.8) uses this plan's fingerprints.

## 1. What this is about

Photo libraries fill up with copies of the same picture: imported twice, sent by mail or chat and saved back
(smaller, recompressed, metadata stripped), exported from an editor in another format, renamed by a phone or a
backup tool (`IMG_1234 (1).jpg`, `kopie van ...`). They are rarely the same bytes, so a byte compare misses most of
them, and the copy with the best picture is often not the one with the best name or in the best folder. Imostra has
no way to find these, to decide which to keep, or to remove the rest safely.

## 2. The solution, in brief

A scan over one folder, two panes, or either with subfolders, groups pictures that are the same at one of several
levels: the same bytes, the same pixels, the same picture in another size or compression, or (optionally) merely
similar. Each picture gets a quality score from its resolution, format, compression and metadata; the best is
proposed to keep, the others to remove. Separately, the best name among the group is proposed for the kept picture.
A duplicates window shows one row per group: the kept pictures in the first column, those to remove to the right.
The user drags pictures between keep and remove, skips or resets groups, marks pictures or groups to ignore, picks
another name, and compares any two side by side. Executing can stop at a marker the user sets; the rest of the
session is saved and restored later from a menu. Removed files go to the Recycle Bin, the kept one is renamed
afterwards, and every step is logged so it can be undone.

Duplicates can also be worked on in the ordinary panes, for one folder, or one folder with its subfolders shown flat
(as one list). In a files pane switched to Grouped, each group shows once,
as a stack with its best picture on top (as a JPEG with its RAW is shown already); the pane's child pane shows the
contents of the group focused, as an ordinary pane: columns, every view, rename, delete. A sort "Best to worst" ranks
pictures by the quality score.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Starting a scan | scope (folder, two panes, subfolders), levels, filters | plan 02 window shape | 3.1 |
| Fingerprints | byte hash, pixel hash, perceptual hashes, kept in the media store | plan 01 media store | 3.2; 3.3 |
| Grouping | candidates by fingerprint, groups without chaining, a level per group | fingerprints | 3.4 |
| Quality score | per picture, with the reasons shown | fingerprints | 3.5 |
| Side-by-side view | two pictures zoomed and panned together, their facts | -- | 3.6 |
| Best name | the name (and folder) proposed for the kept picture | grouping | 3.7 |
| Duplicates window | groups in rows, keep / remove columns, drag, keys | grouping; quality score | 3.8 |
| Ignore and reset | per picture and per group, remembered across scans | duplicates window | 3.9 |
| Execute up to here, save, restore | a marker, the session saved, restored from a menu, checked for changes | duplicates window | 3.10 |
| Executing | Recycle Bin, renames, order, log, undo | duplicates window; open question 2 | 3.11 |
| Exclusions | RAW with JPEG, bursts, edits | grouping | 3.12 |
| Flat view | a files pane showing a folder with all its subfolders' files as one list | -- | 3.15 |
| Grouped panes | a files pane showing each group once, as a stack with its best picture on top | grouping; quality score; open question 8 | 3.15 |
| The group's child pane | the focused group's pictures in the child pane, an ordinary pane | grouped panes; open question 9 | 3.15 |
| Best to worst | a sort by the quality score; the main picture of a group | quality score | 3.15 |
| Tests | unit, a test set of real duplicates, in the test copy | open question 7 | 3.14 |

## 3. Details

### 3.1 Starting a scan

- From the ribbon (Tools > Find duplicates) and F1, with a dialog for:
  - **Scope**: the active pane's folder; both panes of a compare (plan 02 3.5), duplicates within each side and
    across; With subfolders. The same features whatever the scope: a single folder is a scope like any other.
  - **Levels** to look for (3.2), Same bytes to Same picture on by default, Similar off.
  - **Filters**: file types (images; videos: open question 1), a minimum size, folders to leave out.
- The scan runs in the background with progress (files read, groups found so far) and Stop. Pictures whose
  fingerprints are in the media store are not opened (plan 01 3.7).
- Its result opens the duplicates window (3.8). A scan with no groups says so and opens nothing.

### 3.2 Levels of sameness

Each group has one level, the loosest pair in it, shown in its row:

| Level | Means | Found by |
|---|---|---|
| Same bytes | identical files | size, then byte hash |
| Same pixels | the same image, other file: metadata changed, or a lossless re-save | hash of the decoded pixels |
| Same picture | another size, compression or format of the same image | perceptual hashes very close, same aspect ratio |
| Similar | close, but maybe a different shot, an edit or a crop | perceptual hashes close; off by default |

The level matters for what is proposed: Same bytes to Same picture get a proposal to keep one and remove the rest;
Similar groups get a proposed best picture but nothing marked to remove until the user moves it there (open
question 4).

### 3.3 Fingerprints

- **Byte hash**: a fast non-cryptographic hash (xxHash3 128) of the whole file, read only for files of a size that
  occurs more than once. Plan 01's fingerprint (size plus first and last 64 KB) narrows it first.
- **Pixel hash**: the same hash over the decoded pixels after orientation is applied (EXIF rotation), at full
  size. Read only where needed: two files of the same dimensions whose byte hashes differ.
- **Perceptual hashes**: computed from a small grey version of the picture, oriented: a DCT hash (pHash, 64 bits)
  and a gradient hash (dHash, 64 bits). Two pictures are close when both hashes are within a Hamming distance;
  [the distances for Same picture and Similar: not yet calculated; set from the test set, 3.14, and a setting].
  Mirror and 90 degree rotations: open question 5.
- **Decoding**: Windows Imaging Component, so every type Windows has a codec for (JPEG, PNG, TIFF, HEIC, WebP, RAW
  with the codecs installed) goes through one path, as plan 01 reads them.
- **Kept** in the media store, per file, with the hash version: computed once, recomputed when the file changes or a
  new version of the hashing comes. The store's thumbnail (384 px) is not used for the perceptual hash, so a change
  of thumbnail size never changes the fingerprints.

### 3.4 Grouping

- **Same bytes / Same pixels**: equal hashes, exact groups.
- **Same picture / Similar**: candidates found by the perceptual hash through an index (a BK-tree, or the hash split
  in parts so a close pair shares at least one part exactly), not by comparing every pair. [Time for a library of
  tens of thousands: not yet calculated; measured in the tests.]
- **No chaining**: A close to B and B close to C does not put A and C together unless A and C are close too. A group
  is built around its best picture (3.5): each other picture must be close to it. A picture close to two groups goes
  to the closest; the window shows it may belong to the other (a mark, hover names the group).
- Aspect ratio must match within a margin for Same picture (a crop is Similar at most).
- Groups sorted by level (Same bytes first), then by the space they would free; another sort in the window.

### 3.5 Quality score

- A score per picture inside its group only: the pictures are compared with each other, not with a fixed scale.
- Rules, in order of weight, each shown in the picture's tooltip and the side-by-side view so the proposal can be
  checked:
  1. **Resolution**: more pixels (after orientation) beats fewer. A picture detected as upscaled (a larger image
     whose detail matches a smaller one in the group) does not win on resolution. [How to detect upscaling reliably:
     not yet checked; the first build compares high-frequency energy at the smaller size.]
  2. **Format and compression**: lossless (PNG, TIFF, RAW) over lossy at the same resolution; for JPEG the estimated
     quality from its quantization tables (higher wins); a JPEG saved more than once (double quantization, a lower
     quality than its file size suggests) loses. HEIC and WebP: by bits per pixel, [their quality estimate: not yet
     checked].
  3. **Bit depth and colour**: 16 bits over 8, colour over a grey copy of a colour picture, an embedded colour
     profile over none.
  4. **Metadata**: the original date taken, camera, GPS present over stripped.
  5. **File size** at equal everything else: larger wins, as the last tie breaker only (a larger file is not a
     better picture by itself).
- The highest score is proposed to keep. Equal scores (Same bytes): the one with the best name and folder (3.7)
  is kept, so nothing needs renaming.
- The weights are fixed in the first build; making them settings: only if the test set shows a need.

### 3.6 Side-by-side view

- Two pictures of a group (or of a compare pair, plan 02 3.7) next to each other, zoomed and panned together; 100 %
  and fit; a flip mode showing them in turn at the same place, which shows small differences best.
- Under each: name, folder, dimensions, file size, format, estimated quality, bit depth, date taken, camera, the
  score and its reasons, and which differ marked.
- Opened from the duplicates window (Space or a double click on a picture: that one against the group's kept
  picture; two selected: those two), Left / Right to go through the group.

### 3.7 Best name

- The picture kept and the name it ends with are chosen apart: the kept picture can take the name of one that is
  removed.
- **Name score**, worse names being:
  - copy marks: `(1)`, `- Copy`, `kopie`, `copy of`, `_1` after an otherwise equal name;
  - generated names: camera and phone patterns (`IMG_`, `DSC_`, `PXL_`, `WhatsApp Image ...`), hashes, GUIDs, long
    digit runs, `image`, `download`, `untitled`;
  - better names: words, a description, a date in a readable form someone typed.
  [The list of patterns: a first set in the build, a settings file of its own so it can grow.]
- The extension stays the kept file's own (`.png` kept with the name of a `.jpg`: `name.png`).
- **The folder**: whether the kept file also moves to the folder of the better-named or better-placed one (the
  archive rather than Downloads): open question 3. The proposal below assumes name only.
- Shown under the kept picture in the window: "Named: <name>" with where it came from; a click lists every name in
  the group to choose from, and Edit to type one. Several kept pictures each have their own name.
- A name that would clash with another file in the folder: the clash is shown in the row, and executing that group
  stops until it is solved (another name, or the other file in the group as well).

### 3.8 Duplicates window

- A window of its own (an Imostra window kind, docked and floating as the frame's), one row per group:

```
| # | Level        | Keep                   | Remove                                  |
|---|--------------|------------------------|-----------------------------------------|
| 1 | Same picture | [*A 4032x3024 jpg q95] | [B 1600x1200 jpg q70] [C 4032x3024 q80] |
|   | Named: holiday-beach.jpg (from C)                                          |
| 2 | Same bytes   | [*D]                   | [E] [F]                                 |
| - - - - - - - - - - Execute up to here - - - - - - - - - - - - - - - - - - - |
| 3 | Similar      | [*G]                   |                         (skipped)       |
```

- **Keep** (the first column) holds the proposed best, marked; **Remove** the others, best first. Thumbnail size by
  Ctrl+wheel, as in the media panes; labels with dimensions, size, format and quality.
- **Drag** any picture to any place in its group: to Keep (more than one kept is fine), to Remove, or to another
  position within a column (the order of Keep decides which one's name is proposed when there are several). Dragging
  to another group, or out to make a group of its own: open question 4.
- **Keys**: arrows move through pictures and groups; K keep, R remove, S skip the group, I ignore, Z reset, Space
  side by side, Enter opens in the preview. [Whether those keys clash with plan 01's: not yet checked.]
- **Selecting**: pictures and groups can be selected several at once (Ctrl, Shift, a drag box); every action above
  acts on all selected.
- **Skip** a group: it is left as it is when executing, and stays in the session (unlike ignore, 3.9).
- A filter on top: level, groups changed by hand, skipped, ignored, name clashes; and a total of what executing would
  remove and free.
- Pictures whose files changed or vanished since the scan (the folder cache's watchers, plan 01 3.9) are marked;
  their group cannot execute until it is rescanned (Rescan group).

### 3.9 Ignore and reset

- **Ignore a picture**: it leaves its group (not kept, not removed, not touched), and is remembered in the media
  store as not a duplicate of the others in that group, so a later scan does not group them again. A group left
  with one picture closes.
- **Ignore a group**: all its pictures remembered as not duplicates of each other.
- **Reset** (a picture, a group, or the selection): back to the proposal: the scan's keep and remove, the proposed
  name, not skipped, not ignored. Reset on an ignored picture undoes the ignore, in the store as well.
- Settings > Duplicates > Ignored lists what is remembered, with Forget.

### 3.10 Execute up to here, save, restore

- **The marker**: a line the user drops between two groups (a right-click on a group, Execute up to here; or the
  key M). Execute then does the groups above the marker only; without a marker, all.
- **Saving**: after executing up to a marker, or by Save and close at any time, the window's session is saved:
  scope and options of the scan, the groups still open, each picture's role, the chosen names, skipped and ignored
  marks, the marker, the scroll position, and each file's identity (path, size, date changed). In the data folder,
  `State\Duplicates\<date and scope>.json`.
- **Restoring**: Tools > Duplicates > Saved sessions lists them (scope, date, groups left), Open and Delete. On
  opening, each file's identity is checked: a file changed or gone marks its group as in 3.8; nothing executes
  unchecked.
- Closing the window with unexecuted changes asks: Save, Discard, Cancel.

### 3.11 Executing

- A summary first: groups, files to remove, renames, space freed, clashes or changed files that block a group.
- Per group, in order: the files to remove go to the Recycle Bin; then the kept files are renamed. Removing first
  frees a name that the kept file takes.
- Before each group, its files' identities are checked again; a group whose files changed is left out and marked.
- A file that cannot be removed or renamed (in use, no rights): that group stops, the files already moved are put
  back, the group is marked with the error; the other groups go on.
- Folders without a Recycle Bin (network shares, some removable drives): open question 2.
- **The log**: every step (removed from, renamed from and to) written to `State\Duplicates\log\`, and **Undo the
  last run** restores the files from the Recycle Bin and undoes the renames, as long as they are still there.
- The media store follows: removed entries dropped, renamed ones moved (plan 01 3.7.1), the groups' ignore marks
  kept.

### 3.12 Exclusions

- **RAW with its JPEG or PNG** (the pair plan 01 3.5 shows once): one item, never a duplicate of itself; the RAW goes
  with its JPEG when that is kept or removed. A setting treats the two as separate
  files instead.
- **Bursts and series**: pictures taken within seconds by the same camera are often Similar but different shots;
  they are never proposed for removal on Similar alone. [Whether bursts reach Same picture in practice: not yet
  checked; the test set decides.]
- **Edits**: a crop or a colour correction lands in Similar at most (3.4), so it is never removed without the user.
- **Sidecars** (`.xmp`, `.aae`) belong to their picture: removed with it, renamed with it.

### 3.13 Performance

- Hashing reads files once and keeps the result (3.3); a repeated scan of a library that did not change opens no
  files. [Scan time for a large library, first and repeated: not yet calculated.]
- Decoding for the pixel and perceptual hashes is the costly part; done in parallel with a limit, network folders one
  at a time (the folder cache's network guard, plan 01).
- The window shows thumbnails from the media store; thousands of groups scroll as a virtual list.

### 3.14 Tests

- **A test set** of real duplicates: originals with copies sent through chat apps, re-saved at other qualities,
  scaled, converted to PNG and HEIC, metadata stripped, renamed; plus near misses (bursts, crops, edits, RAW with
  JPEG). Each with the expected group and the expected kept picture. It sets the distances in 3.3 and checks the
  score in 3.5. Open question 7.
- Unit: each hash on known images (and stable across runs); grouping without chaining; the score's rules one by one;
  the name score on a list of names; ignore remembered and reset; the session saved and restored with a changed file;
  executing with a clash, with a file in use (rolled back), and Undo.
- In the test copy: a scan over a folder and over two panes with subfolders, the window (screenshots), drag between
  columns, skip, ignore, the marker, execute up to it, close, restore from the menu, execute the rest, undo.

### 3.15 Groups in a pane

The duplicates window (3.8) works through many groups at once towards one execution; a grouped pane is for looking
through a folder and dealing with its groups one by one with the ordinary tools.

- **Grouped**: a files pane can be switched to Grouped (a choice of the pane, in its menu and Views; [its key: not yet
  decided]). Then every group (3.4) with pictures in that pane shows once: one item, its main picture, drawn as a
  stack (the look of a JPEG with its RAW, plan 01 3.5) with the number of pictures in it on the stack. Pictures in no
  group show as they are. Off, the pane shows every file again.
- **What it works on**: the pictures the pane shows, and nothing outside them: one folder, or one folder with its
  subfolders shown flat (below). A group is made of pictures of that set only; a copy in a folder the pane does not
  show is not part of it (a scan over wider scopes is the duplicates window's, 3.1).
- **The flat view**: a files pane can show a folder with all its subfolders' files as one list ("With subfolders",
  a choice of the pane, beside Grouped), each file with its folder (the Folder column). The frame has no such view;
  it comes with this plan, and is of use without Grouped too. Listing the subfolders runs in the background through
  the folder cache, files coming in as they are read (plan 01 3.13). [How deep, and a limit for a folder with very
  many subfolders: not yet decided; the first build lists every level, with Stop.]
- **Which groups**: the groups of the levels the scan settings say (3.2: Same bytes to Same picture by default), found
  in the background when the pane is switched to Grouped (the fingerprints come from the media store, 3.3, so a
  folder seen before groups at once); a JPEG with its RAW is a group of its own kind as now.
- **The main picture** of a group is its best (3.5), or the one chosen by hand: "Main picture" on a picture in the
  group's child pane (below). It is also the picture proposed to keep (3.8).
- **The group's child pane**: the pane's child (as a folders pane has its files pane, plan 01 3.5) shows the pictures
  of the group the grouped pane focuses: an ordinary files pane with columns (Folder among them in a flat view, where
  they may be in several subfolders), every view, the preview, full screen, rename, delete (to the Recycle Bin, as
  3.11), copy and move. A picture deleted or moved out leaves the group; a group left with one picture is no group
  and shows as a single picture again. A focused item that is no group: the child pane shows that picture alone.
  [Whether the frame's scrap panes (lists of files from anywhere) can be such a child, following another pane's
  focus: not yet checked; else a pane kind of its own on the scrap's base.]
- **Best to worst**: a sort order, also as a column (Rank: 1 the best of its group, with the score's reasons in its
  hint, 3.5): in a group's child pane the best first. In the grouped pane itself: open question 8.
- **Acting on a stack** in the grouped pane: copy, move, delete act on the main picture only, or on the whole group
  [with open question 8].
- The duplicates window and a grouped pane share the groups and their choices (the main picture is the picture to
  keep; a picture ignored, 3.9, leaves its group in both).

## 4. Open questions

1. **Videos.** Duplicates among videos too (the same film in another size or codec), or pictures only in this plan?
   Suggestion: pictures only; videos need frames from the film and a hash per frame, which waits for the ffmpeg plan
   (plan 01 3.6).
2. **Where removed files go when there is no Recycle Bin.** A network share has none. Options: a folder of its own
   next to the pictures (`_duplicates`), a folder you choose once, or delete for good after a second confirmation.
   Suggestion: a folder you choose once, with Undo working from there.
3. **The kept file's folder.** Name only (as written in 3.7), or may the kept file also move to the folder of the
   better-placed copy? Suggestion: name only by default, the folder as a choice per group shown in the same place as
   the name.
4. **Dragging across groups, and Similar groups.** May a picture be dragged to another group, or out into a group of
   its own (a picture grouped wrongly)? And should Similar groups propose pictures to remove, or only show them, as
   3.2 has it? Suggestion: across groups yes, Similar shows only.
5. **Mirror and rotation.** Should a mirrored or 90 degree rotated copy count as the same picture? It costs a hash
   per orientation. Suggestion: no in this plan.
6. **Metadata from removed copies.** When the kept picture lacks what a removed one has (date taken, GPS, keywords,
   rating), copy it over before removing? That writes into the kept file. Suggestion: not in this plan; the side by
   side view shows what would be lost.
7. **The test set.** Do you have a folder of real duplicates (and near misses) to build the test set from, or should
   it be made from a few originals by a script (chat-app style recompression, scaling, converting, renaming)?
   Suggestion: both; your real ones decide the distances.
8. **Best to worst in the grouped pane, and acting on a stack.** The score compares pictures within a group (3.5), so
   "best to worst" means something inside a group (its child pane). In the grouped pane, should that sort order the
   stacks by their main picture's score against the others (which says little between unrelated pictures), or is it
   for the child pane only? And Delete, Copy, Move on a stack: the main picture only, or the whole group?
   Suggestion: the sort in the child pane only; on a stack the whole group, with the number in the question.
9. **The duplicates window beside grouped panes.** Keep the window (keep / remove columns, the marker, saved
   sessions, one execution) for working through many groups at once, with grouped panes for one by one; or do the
   grouped panes replace it? Suggestion: keep both, sharing the groups.
