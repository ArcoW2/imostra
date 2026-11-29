# Plan 12: Accompanying images in a child pane

Status: not started; see Status.

- 2026-11-29: draft.

Builds on plan 01 (the default window: a folders pane and its media pane, 3.5; a RAW with its JPEG shown once, as a
stack, 3.5; full screen and the preview, 3.12). Plan 03 (duplicates) reuses it for its grouped panes (3.8 below).

## 1. What this is about

A picture often comes with other files that belong to it: the RAW beside its JPEG, the same shot as HEIC and JPEG, a
sidecar with its edits or metadata (`.xmp`, `.aae`), and the other shots of a burst. In the media pane a RAW is hidden
behind its JPEG (plan 01 3.5) and the rest is scattered in the folder's order. There is no way to see all the files of
one picture together, nor to step through just those in the preview or full screen; and moving a picture leaves its
sidecars behind. Wanted: a child pane of the media pane that shows the focused picture's group, all its files, as an
ordinary pane, opened from the stacked picture's menu when it is not there yet; and sidecars that go with their picture.

## 2. The solution, in brief

A list pane that the user added as a child of the media pane follows the media pane's focused file as a child of a
folders tree follows the tree: when the focus is on a picture, the child pane shows its group, the picture with every
file of the same name and another extension (other formats, the RAW, sidecars) and the other pictures of the burst it
belongs to (shots of the same camera each at most 0.2 s after the one before, a setting); a picture alone is a group of one, shown alone; a folder is shown as now. The child pane is an ordinary
files pane, docked or floating: every view, the preview, a double click for full screen stepping through the group,
rename, delete, copy, move. The media pane stays as it is, a RAW behind its JPEG drawn as a stack; the stacked
picture's menu has "Show individual images", which opens such a child pane at the right of the media pane when it has
none. Sidecars go along with their picture on every file operation, in every pane. The host lists the group as a
location of its own, from the folder cache and the media store; plan 03 gives the same pane its duplicate groups the
same way.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Same-name files | a picture's files: same folder, same name, any other extension, sidecars included | -- | 3.1 |
| Bursts | the other pictures of the burst a picture belongs to: shots each within the setting's time of the one before | -- | 3.2 |
| Settings | Settings > Media > Files: the time between two shots of one burst | -- | 3.2 |
| Group listing | the host lists a group as a location of its own | Same-name files | 3.3 |
| Following the focus | a list child of the media pane shows the focused picture's group, as a tree's child follows the tree | Group listing | 3.4 |
| The group's pane | an ordinary files pane: views, preview, full screen through the group, file operations | Group listing | 3.5 |
| Show individual images | the stacked picture's menu item; opens the child pane at the right when there is none | The group's pane; open question 1 | 3.6 |
| Sidecars along | a picture's sidecars go with it on copy, move, delete, rename, drag, in every pane | Same-name files | 3.7 |
| Changes | files made, removed, renamed in the folder update the group's pane | Group listing | 3.5 |
| Tests | unit, and the test copy | the parts above | 3.9 |

## 3. Details

### 3.1 Same-name files

- The files in the same folder whose name before the extension is the same, case not counting, whatever their
  extension: other picture formats (`IMG_1234.HEIC` with `IMG_1234.JPG`), the RAW (`PICT3791.MRW` with
  `PICT3791.JPG`), and files Imostra does not show as pictures: sidecars (`.xmp`, `.aae`, and any other), which hold
  edits and metadata and belong to the picture.
- This is the frame's own notion of companions (Foldex `rename.js companionsOf`: the files of a folder with the same
  name before the extension, renamed along); Imostra uses it for the group, and for sidecars on every file operation
  (3.7).

### 3.2 Bursts

- A burst: pictures taken one right after the other by the same camera (plan 03 3.12 names them "bursts and series").
  The pictures of the burst the focused picture belongs to are in its group, each with its own same-name files.
- How a burst is told: from the pictures' properties the media store reads (plan 01 3.7): the date taken
  (`System.Photo.DateTaken`) and the camera (`System.Photo.CameraManufacturer`, `System.Photo.CameraModel`). The
  pictures of one camera in the folder, in the order taken, form a chain: a shot taken at most the setting's time
  after the one before it belongs to that one's burst; a longer gap starts a new burst (a camera shooting a few
  pictures per second stays within it). A burst is two or more shots.
- The setting: Settings > Media > Files, "Time between the shots of a burst" (`burstSeconds`), 0.2 s by default;
  proposed range 0.05 to 2 s in steps of 0.05 s.
- The date taken to a fraction of a second: EXIF keeps the seconds in DateTimeOriginal and the fraction in
  SubSecTimeOriginal; whether Windows' property system gives the fraction in `System.Photo.DateTaken`, or it must be
  read apart: [not yet checked] (open question 2 for pictures without it). A camera's own burst mark, where the file
  carries one that Windows' property system can read: [not yet checked].
- Pictures whose properties the store has not read yet join their burst when they are read (in the background, plan
  06); the group's pane takes them in as they come.

### 3.3 The group as a location

- A group is listed by the host as a location of its own: `group:<path of the focused file>`, answered from the
  folder cache's listing of the file's folder (same-name files) and the media store's properties (bursts). No disk is
  read on the window's thread (plan 01 3.13).
- So the frame's list machinery works as for a folder: the pane's `list` request, its parts, thumbnails, columns,
  sorting; the pane's head shows the picture's name with the number of files ("PICT3791 (3 files)").
- A location of this kind is Imostra's own (`src/Media`, a hook in `MainForm.List` marked `Imostra:` beside the
  folder cache, as the frame does for shell places and the place cache); Foldex has no such location.
- The address box shows the folder of the group's files while the pane is active [not yet checked how the frame shows
  a location that is no folder: as a scrap's].

### 3.4 Following the focus

- The child pane behaves as the child of a folders tree: it follows the media pane's **focused** item, after the
  frame's follow delay, as every follower does. The frame's rule (`Layout.follow`, `src/web/frame/panes.js`) moves a
  list follower only for a focused folder; for a child of a media pane Imostra adds the focused file: its group
  (3.3). Imostra's own, through a hook in `src/web/media.js` around `Layout.follow` (as it wraps `passes`, `take` and
  `execute`), not a change of the frame's rule for every pane. The media pane's **selection** does not change what it
  shows.
- A picture with no other files and no burst: a group of one, shown alone. A folder focused: the folder, as now.
- Which pane: the list pane the user added as a child of the media pane (the layout's arrangements: docked, floating,
  a tab of one), or the one "Show individual images" opens (3.6). The default window (plan 01 3.5) stays as it is.
- A pinned child stays as it is (the frame's pin).

### 3.5 The group's pane

- An ordinary files pane, docked or floating as every pane: every view (plan 01 3.6), its columns, its own focus and
  selection. A double click and Enter open full screen, as in the media pane; the preview follows its focus.
- Everything in the group is shown, sidecars too, and a RAW is not hidden behind its JPEG here (plan 01 3.5's setting
  does not apply in a group's pane): the point is to see each file.
- Full screen opened there steps through the group's pictures only, in the pane's order (`media.js execute`: the
  items are the pane's own entries; sidecars are no pictures and are passed over).
- Rename, delete (to the Recycle Bin), copy, move, drag work on its selected files, as in any pane.
- Reading ahead (plan 07) treats it as any pane of images.
- Changes: the folder cache's watcher (`folderChanged` with the ids) reaches the group's pane: a file of the group
  made, removed or renamed is put in or taken out; the focused picture renamed or removed in the media pane moves the
  group's pane with the focus. A folder that is not there any more (plan 07 3.8): striped as its folder would be.

### 3.6 Show individual images

- The media pane stays as it is: a RAW with its JPEG shows once, as the JPEG drawn as a stack with the second sheet
  at its lower right (plan 01 3.5). Which pictures get the stack and this menu item: open question 1.
- The right-click menu of a stacked picture (Windows' menu with Imostra's own items at its top, the frame's plan 26
  3.0) has **Show individual images**. It focuses the picture, and:
  - with a list child of the media pane that follows it (not pinned): makes that pane active, now showing the group;
  - with none: opens one, docked at the right of the media pane (the frame's new child pane, placed beside its
    parent), which then follows as 3.4; it can be floated and tabbed afterwards as any pane.

### 3.7 Sidecars along

- A picture's same-name files that are no pictures (sidecars, 3.1) go with it on copy, cut and paste, move, delete,
  drag out and rename, in every pane, as the RAW goes with its JPEG now (`media.js`: `PairOps` adds the RAW to the
  ids of `clipboard`, `dragOut`, `fileOp`). Rename already takes them through the frame's companions setting
  (Settings > Contents > Items, "Rename companion files").
- Not the other way round: a sidecar acted on alone (in the group's pane) is acted on alone.

### 3.8 Plan 03

- Plan 03 3.15 ("The group's child pane") is this pane with other groups: the pictures of the duplicate group the
  grouped pane focuses. The location (3.3) takes the kind of group: `group:<path>` here, `dupes:<group id>` for a
  duplicate group, both listed by the host from what it knows (the folder cache; plan 03's groups in the media
  store). Following (3.4), the pane (3.5) and Show individual images (3.6) are shared.
- Plan 03's stack in a grouped pane (one item per group, its best picture on top) is the stack of 3.6 with its own
  members; whichever plan is built first builds the stack for both.
- Plan 03's open question 9 asks whether a scrap pane can be such a child; this plan answers it with a location kind
  of its own instead (3.3), so the pane stays an ordinary list.
- Later, a picture's group here may take its duplicates too, once plan 03 has them.

### 3.9 Tests

- Unit: a picture's same-name files (other extensions, case, sidecars, a file alone); bursts from dates taken and
  cameras: a chain of shots each 0.1 s apart (one burst, longer than 0.2 s from first to last), a gap of 0.3 s (two
  bursts), the setting changed, two cameras at the same time (two bursts); the group's listing from a folder's
  entries and properties.
- In the test copy over CDP: a folder with `PICT3791.JPG`, `PICT3791.MRW`, `PICT3791.xmp`, a burst of three JPEGs and
  a file alone. Show individual images on the stack with no child pane: one opens at the right, showing the three
  files; focusing a burst picture shows the burst; the lone file alone; a folder the folder. A double click in the
  child pane opens full screen stepping through its pictures only, not the sidecar. Moving the JPEG in the media pane
  moves its RAW and its sidecar. A file of the group renamed and deleted: the pane follows. The child pane floating:
  the same.

## 4. Open questions

1. Which pictures are stacked in the media pane and get "Show individual images": only a picture with same-name files
   (the RAW behind its JPEG as now, and then also a picture with a sidecar or another format), or a picture of a
   burst too (the burst then not shown as a stack, only the menu item)?
2. Pictures whose date taken has whole seconds only (no fraction in the file, or none that Windows gives): count
   shots in the same second of the same camera as one burst, or never as a burst?

## 5. (not used)
