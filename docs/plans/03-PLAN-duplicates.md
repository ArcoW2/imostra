# Plan 03: Remove duplicate pictures: find them, keep the best, under the best name

Status: not started; see Status.

- 2026-11-27: draft.

Builds on plan 20 (what counts as a duplicate: the levels, fingerprints, groups, the scores and the merged
information), plan 01 (the media store, plan 01 3.7) and plan 02 (the panes, the compare).

## 1. What this is about

Photo libraries fill up with copies of the same picture: imported twice, sent by mail or chat and saved back
(smaller, recompressed, metadata stripped), exported from an editor in another format, renamed by a phone or a
backup tool (`IMG_1234 (1).jpg`, `kopie van ...`). They are rarely the same bytes, so a byte compare misses most of
them, and the copy with the best picture is often not the one with the best name or in the best folder. Imostra has
no way to find these, to decide which to keep, or to remove the rest safely.

## 2. The solution, in brief

A scan over one folder, two panes, or either with subfolders, groups pictures through plan 20's engine, which says
which are duplicates (or, optionally, merely similar), which copy is best and which name is best. The best is
proposed to keep, the others to remove, and the best name for the kept picture, which also gets the information
merged from the others.
A duplicates window shows one row per group: the kept pictures in the first column, those to remove to the right.
The user drags pictures between keep and remove, skips or resets groups, marks pictures or groups to ignore, picks
another name, and compares any two side by side. Executing can stop at a marker the user sets; the rest of the
session is saved and restored later from a menu. Removed files go to the Recycle Bin, the kept one is renamed
afterwards and gets the merged information, and every step is logged so it can be undone.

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
| What a level does | the proposal per level; a group with a shot | plan 20 | 3.2 |
| Side-by-side view | two pictures zoomed and panned together, their facts | -- | 3.6 |
| Best name | the proposed name shown, another picked or typed; the folder | plan 20 name score | 3.7 |
| Duplicates window | groups in rows, keep / remove columns, drag, keys | plan 20 | 3.8 |
| Ignore and reset | per picture and per group, remembered across scans | duplicates window | 3.9 |
| Execute up to here, save, restore | a marker, the session saved, restored from a menu, checked for changes | duplicates window | 3.10 |
| Executing | Recycle Bin, renames, the merged information written, order, log, undo | duplicates window; open question 2 | 3.11 |
| Sidecars | removed and renamed with their picture | executing | 3.12 |
| Flat view | a files pane showing a folder with all its subfolders' files as one list | -- | 3.15 |
| Grouped panes | a files pane showing each group once, as a stack with its best picture on top | plan 20; open question 5 | 3.15 |
| The group's child pane | the focused group's pictures in the Group pane | grouped panes; plan 17 | 3.15; plan 17 3.2 |
| Best to worst | a sort by the quality score; the main picture of a group | plan 20 quality score | 3.15 |
| Tests | unit, in the test copy | plan 20 test set | 3.14 |

Moved out: fingerprints, grouping, the quality score, the name score and the exclusions (RAW with JPEG, bursts,
edits), to plan 20.

## 3. Details

### 3.1 Starting a scan

- From the ribbon (Tools > Find duplicates) and F1, with a dialog for:
  - **Scope**: the active pane's folder; both panes of a compare (plan 02 3.5), duplicates within each side and
    across; With subfolders. The same features whatever the scope: a single folder is a scope like any other.
  - **Similarity**: the similarity level and its narrowing checks (plan 20 3.14), starting from the level of the
    scope's folder (plan 20 3.15); a level below Same picture's adds Similar groups.
  - **Filters**: file types (images; videos: open question 1), a minimum size, folders to leave out.
- The scan runs in the background with progress (files read, groups found so far) and Stop. Pictures whose
  fingerprints are in the media store are not opened (plan 01 3.7).
- Its result opens the duplicates window (3.8). A scan with no groups says so and opens nothing.

### 3.2 What a level does

The levels, the groups and the scores are plan 20's (3.1 to 3.8 there). This plan decides what happens to them:

- Each group shows its level, the loosest pair in it (plan 20 3.1), in its row.
- Same bytes, Same pixels, Same picture and Same shot: the result's content (plan 20 3.6) is proposed to keep, the
  other copies to remove.
- A group with a shot: what remains of the shot (both, the RAW, the JPEG) is what its folder says (plan 20
  3.10); the files not wanted are proposed to remove like any other copy.
- Similar: a proposed best picture, but nothing marked to remove until the user moves it there (open question 4).

### 3.3 Fingerprints

Plan 20 3.3: made once and kept in the media store, so a repeated scan opens no files.

### 3.4 Grouping

- Plan 20 3.5, over the scan's scope. A picture close to two groups goes to the closest; the window shows it may
  belong to the other (a mark, hover names the group).
- Groups sorted by level (Same bytes first), then by the space they would free; another sort in the window.

### 3.5 Quality score

- Plan 20 3.7. Each rule's reason is shown in the picture's tooltip and the side-by-side view, so the proposal can
  be checked. The highest score is proposed to keep.

### 3.6 Side-by-side view

- Two pictures of a group (or of a compare pair, plan 02 3.7) next to each other, zoomed and panned together; 100 %
  and fit; a flip mode showing them in turn at the same place, which shows small differences best.
- Under each: name, folder, dimensions, file size, format, estimated quality, bit depth, date taken, camera, the
  score and its reasons, and which differ marked.
- Opened from the duplicates window (Space or a double click on a picture: that one against the group's kept
  picture; two selected: those two), Left / Right to go through the group.

### 3.7 Best name

- The name proposed is the result's (plan 20 3.6, 3.8): chosen apart from the picture kept, so the kept picture can
  take the name of one that is removed, with its own extension.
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
- Per group, in order: the files to remove go to the Recycle Bin; then the kept files are renamed; then the merged
  information (plan 20 3.9) is written into the kept files where it differs, through the information panel's
  writer (plan 11) or, for a RAW, its sidecar (plan 14), the files' own dates kept. Removing first frees a name that
  the kept file takes.
- Before each group, its files' identities are checked again; a group whose files changed is left out and marked.
- A file that cannot be removed or renamed (in use, no rights): that group stops, the files already moved are put
  back, the group is marked with the error; the other groups go on.
- Folders without a Recycle Bin (network shares, some removable drives): open question 2.
- **The log**: every step (removed from, renamed from and to, the information written with its values before)
  written to `State\Duplicates\log\`, and **Undo the last run** restores the files from the Recycle Bin, undoes the
  renames and puts the information back, as long as they are still there.
- The media store follows: removed entries dropped, renamed ones moved (plan 01 3.7.1), the groups' ignore marks
  kept.

### 3.12 Sidecars

- RAW with JPEG, bursts and edits are plan 20's (3.1, 3.2 there); bursts and edits are Similar at most, so they are
  never removed without the user (3.2).
- **Sidecars** (`.xmp`, `.aae`) belong to their picture: removed with it, renamed with it.

### 3.13 Performance

- Fingerprints are plan 20's (3.3 there), made once and kept; a repeated scan of a library that did not change opens
  no files. [Scan time for a large library, first and repeated: not yet calculated.]
- The window shows thumbnails from the media store; thousands of groups scroll as a virtual list.

### 3.14 Tests

- What counts as a duplicate, the scores and the merge are tested in plan 20 (3.12, 3.13 there), on its test set.
- Unit: the proposal per level and for a group with a shot; ignore remembered and reset; the session saved and
  restored with a changed file; executing with a clash, with a file in use (rolled back), the merged information
  written (a JPEG and a RAW's sidecar, the files' dates kept), and Undo putting files, names and information back.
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
- **Which groups**: the groups at the folder's similarity level (plan 20 3.15, the Home ribbon), found in the
  background when the pane is switched to Grouped, and again when the level changes (the fingerprints come from the
  media store, 3.3, so a folder seen before groups at once); a JPEG with its RAW is a group of its own kind as now.
- **The main picture** of a group is its best (3.5), or the one chosen by hand: "Main picture" on a picture in the
  group's child pane (below). It is also the picture proposed to keep (3.8).
- **The group's child pane**: the Group pane (plan 17), which follows the active pane, shows the pictures of the
  group the grouped pane focuses: an ordinary files pane with columns (Folder among them in a flat view, where
  they may be in several subfolders), every view, the preview, full screen, rename, delete (to the Recycle Bin, as
  3.11), copy and move. A picture deleted or moved out leaves the group; a group left with one picture is no group
  and shows as a single picture again. A focused item that is no group: the Group pane shows that picture alone.
- **Best to worst**: a sort order, also as a column (Rank: 1 the best of its group, with the score's reasons in its
  hint, 3.5): in a group's child pane the best first. In the grouped pane itself: open question 5.
- **Acting on a stack** in the grouped pane: copy, move, delete act on the main picture only, or on the whole group
  [with open question 5].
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
5. **Best to worst in the grouped pane, and acting on a stack.** The score compares pictures within a group (3.5), so
   "best to worst" means something inside a group (its child pane). In the grouped pane, should that sort order the
   stacks by their main picture's score against the others (which says little between unrelated pictures), or is it
   for the child pane only? And Delete, Copy, Move on a stack: the main picture only, or the whole group?
   Suggestion: the sort in the child pane only; on a stack the whole group, with the number in the question.
6. **The duplicates window beside grouped panes.** Keep the window (keep / remove columns, the marker, saved
   sessions, one execution) for working through many groups at once, with grouped panes for one by one; or do the
   grouped panes replace it? Suggestion: keep both, sharing the groups.
