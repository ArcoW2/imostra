# Plan 12: Accompanying images in a child pane

Status: not started; see Status.

- 2026-11-29: draft.

Builds on plan 01 (the default window: a folders pane and its media pane, 3.5; a RAW with its JPEG shown once, 3.5;
full screen and the preview, 3.12). Plan 03 (duplicates) reuses it for its grouped panes (3.7 below).

## 1. What this is about

A picture often comes with others that belong to it: the RAW beside its JPEG, the same shot as HEIC and JPEG, an
exported or edited copy. In the media pane they are either hidden behind one item (a RAW with its JPEG, plan 01 3.5)
or scattered in the folder's order. There is no way to see all the files of one picture together, nor to step through
just those in the preview or full screen. Wanted: when the focus is on a picture that has accompanying images, a child
pane of the media pane shows all of them, as an ordinary pane: preview, full screen, rename, delete, and browsing
through that list only.

## 2. The solution, in brief

A list pane that follows the media pane (its child, docked or floating as any pane) follows the media pane's focused
file as well as its folders: when that file has accompanying images, the child pane shows the picture and all its
accompanying images, as a list of its own; for a file without any it shows that picture alone, and for a folder it
shows the folder as now. Accompanying images are, to start with, the files of the same folder with the same name
before the extension that Imostra can show (the RAW, the JPEG, the HEIC, the PNG of one shot). The child pane is an
ordinary files pane: every view, columns, the preview, full screen (stepping through these files only), rename,
delete, copy and move; a file added, removed or renamed in the folder updates it. The host lists the group from the
folder cache, so it works the same in a pane's own page and in a floating pane; plan 03 gives the same pane its
duplicate groups through the same listing.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Which files | the accompanying images of a file: same folder, same name, another extension Imostra shows | open question 1 | 3.1 |
| Group listing | the host lists a group as a location of its own, from the folder cache | -- | 3.2 |
| Following a file | a list follower of the media pane shows the group of the focused file | open questions 3, 4, 5 | 3.3 |
| The group's pane | an ordinary files pane: views, preview, full screen through the group, file operations | Group listing | 3.4 |
| Changes | files made, removed, renamed in the folder update the group's pane | Group listing | 3.5 |
| The main pane | how a picture with accompanying images shows in the media pane | open question 2 | 3.6 |
| Tests | unit, and the test copy | the parts above | 3.8 |

## 3. Details

### 3.1 Which files accompany a picture

- To start with (open question 1): the files in the same folder whose name before the extension is the same, case
  not counting, and whose type Imostra shows (plan 01 3.5: an image with a decoder, a video, a RAW with a codec).
  `PICT3791.JPG` and `PICT3791.MRW`; `IMG_1234.HEIC` and `IMG_1234.JPG`.
- This is the frame's own notion of companions (Foldex `rename.js companionsOf`: the files of a folder with the same
  name before the extension, renamed along), narrowed to the types Imostra shows. Sidecars (`.xmp`, `.aae`) are no
  pictures; whether they show in the group's pane: open question 6.
- A file is never its own accompanying image; a file with none has a group of one (itself).

### 3.2 The group as a location

- A group is listed by the host as a location of its own: `group:<path of the focused file>`, answered from the
  folder cache's listing of the file's folder (read once, kept, watched; plan 01 3.13 and the frame's FolderCache),
  filtered to the group (3.1). No disk is read on the window's thread.
- So the frame's list machinery works as for a folder: the pane's `list` request, its parts, thumbnails (plan 06's
  priorities, the pane's own), columns, sorting, the pane's head showing the file's name with "(3 files)".
- A location of this kind is Imostra's own (`src/Media`, a hook in `MainForm.List` marked `Imostra:` beside the
  folder cache, as the frame does for shell places and the place cache); Foldex has no such location.
- Back, Forward and the address box: the group's pane is a follower, so its history is its parent's; the address box
  shows the folder of the group's files while it is active [not yet checked how the frame shows a location that is
  no folder: as a scrap's].

### 3.3 Following the focused file

- The frame's followers (`Layout.follow`, `src/web/frame/panes.js`): a list follower takes a new folder when its
  parent focuses a folder; a focused file leaves it as it is, and a preview follower shows the file. Here a list
  follower of a media pane also follows a focused file: it shows that file's group (3.2). Imostra's own, through a
  hook in `src/web/media.js` around `Layout.follow` (as it wraps `passes`, `take` and `execute`), not a change of
  the frame's rule for every pane.
- It follows the **focused** file (the one the cursor is on), after the frame's follow delay like every follower; the
  **selection** of the media pane does not change what the group's pane shows (open question 4 for a click or a
  double click instead).
- A file with no accompanying images: the group's pane shows that picture alone (as plan 03 3.15 has for a picture in
  no group); a folder focused: the folder, as the frame does now (open question 5).
- Which pane: any list pane that is a child of a media pane (the frame's arrangements: a child added in the layout,
  docked or floating, a tab of one). The default window (plan 01 3.5) has none: open question 3.
- A pinned follower stays as it is (the frame's pin), as for folders.

### 3.4 The group's pane

- An ordinary files pane: every view (plan 01 3.6), its columns, its own focus and selection.
- A RAW with its JPEG is not shown once here (plan 01 3.5's setting does not apply in a group's pane): the point is
  to see each file.
- The preview and full screen work on it as on any media pane; full screen opened there steps through the group's
  files only, in the pane's order (`media.js execute`: the items are the pane's own entries).
- Rename, delete (to the Recycle Bin), copy, move, drag work on its selected files, as in any pane. Renaming one file
  of the group with the frame's companions on (Settings > Contents > Items) renames the others along, as now.
- Reading ahead (plan 07) treats the group's pane as any pane of images: its files are read ahead from the focused
  one outward.

### 3.5 Changes in the folder

- The folder's changes (the folder cache's watcher, `folderChanged` with the ids) reach the group's pane: a file of
  the group made, removed or renamed is put in or taken out; the focused file renamed or removed in the media pane
  moves the group's pane with it (its new name's group, or the next focused file's).
- A folder that is not there any more (plan 07 3.8): the group's pane is striped as its folder would be.

### 3.6 In the media pane

- Unchanged by default: each picture shows as now, a RAW with its JPEG once as a stack (plan 01 3.5). Whether every
  picture with accompanying images should show once, as a stack with its main file on top (the way plan 03 3.15 shows
  a duplicate group): open question 2.
- A mark on a picture that has accompanying images (the RAW mark's place, plan 01 3.6) so it is seen before it is
  focused: [not yet decided; with open question 2].

### 3.7 Plan 03

- Plan 03 3.15 ("The group's child pane") is this pane with other groups: the pictures of the duplicate group the
  grouped pane focuses. The location (3.2) takes the kind of group: `group:<path>` for accompanying images,
  `dupes:<group id>` for a duplicate group, both listed by the host from what it knows (the folder cache; plan 03's
  groups in the media store). Following (3.3), the pane (3.4) and the changes (3.5) are shared.
- Plan 03's stack in a grouped pane (one item per group, its best picture on top) is the stack of 3.6 with its own
  members; whichever plan is built first builds the stack for both.
- Plan 03's open question 9 asks whether a scrap pane can be such a child; this plan answers it with a location kind
  of its own instead (3.2), so the pane stays an ordinary list.

### 3.8 Tests

- Unit: the accompanying files of a file (same name, other extension, case, types not shown left out, a file alone);
  the group's listing from a folder's entries.
- In the test copy over CDP: a folder with `PICT3791.JPG`, `PICT3791.MRW` and a file alone; a child list pane added
  to the media pane: focusing the JPEG shows both files there, focusing the lone file shows it alone, focusing a
  folder shows the folder; full screen from the child pane steps through its two files only; a file of the group
  renamed and deleted: the pane follows; the child pane floating: the same.

## 4. Open questions

1. Which files count as accompanying images: only the same name with another extension (3.1), or also edited and
   exported copies with a suffix (`IMG_1234-edit.jpg`, `IMG_1234 (1).jpg`), bursts, or plan 03's duplicate groups
   in the same pane?
2. In the media pane: keep showing each file as now (only a RAW behind its JPEG), or show every picture with
   accompanying images once, as a stack with its main file on top (then: which file is the main one)?
3. Which child pane: any list pane the user adds as a child of the media pane, or should Imostra add one (the
   default window getting a third pane, or a tab beside the preview)? Docked, floating or both: both, as every pane,
   unless you want otherwise.
4. "Clicked": follow the focused file as every follower does (after the follow delay), or only on a click, or on a
   double click (which now opens full screen)?
5. The focus on a file without accompanying images: the group's pane shows that picture alone (3.3), or keeps the
   group it showed, or empties?
6. Sidecars (`.xmp`, `.aae`) and other files with the same name that are no pictures: shown in the group's pane, or
   pictures only, as the media pane?

## 5. (not used)
