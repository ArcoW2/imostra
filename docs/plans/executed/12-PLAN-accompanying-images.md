# Plan 12: Accompanying images in a child pane

Status: executed; see Status.

- 2026-11-29: draft.
- 2026-11-29: partly executed: same-name files as a group location, a list child following a focused picture.
- 2026-11-29: partly executed: bursts, their settings, stacks, the burst icon and Group bursts, sidecars along.
- 2026-11-30: executed.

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

The rule: a picture shown as a stack in the media pane has all its individual files shown in its child pane. What is
put together in one stack: the files of a picture with the same name and another extension (other formats, the RAW,
sidecars), always, as a RAW behind its JPEG is now; and the shots of a burst (shots of the same camera each at most
0.2 s after the one before, a setting; for pictures whose date taken has whole seconds only, the same second, a
second setting), when the media pane's burst icon in its header says so, else each shot is its
own picture. A list pane that the user added as a child of the media pane follows the media pane's focused item as a
child of a folders tree follows the tree: it shows the focused picture's individual files (a picture alone: that
picture with its sidecars), or the focused folder as now. The child pane is an ordinary files pane, docked or
floating: every view, the preview, a double click for full screen stepping through its pictures, rename, delete, copy,
move. A stack's menu has "Show individual images", which opens such a child pane at the right of the media pane when
it has none. Sidecars go along with their picture on every file operation, in every pane. Renaming a stack opens the
Rename dialog with every file the stack stands for, so the user names them all at once; single files of it are renamed
in the child pane, alone; with several selected, every file of each selected stack and each other picture go into the
dialog together, and a few files of each group are renamed through a scrap pane. After a rename the media pane and its child pane are refreshed, as the new names may make or
break stacks and move them. The host lists the group as a
location of its own, from the folder cache and the media store; plan 03 gives the same pane its duplicate groups the
same way.

## Status

### Built

| Part | What | Reference |
|---|---|---|
| Same-name files | a picture's files: same folder, same name, any other extension, sidecars included | 3.1; 6.1 |
| Group listing | the host lists a group as a location of its own (`group:`) | 3.3; 6.1 |
| Following the focus | a list child of the media pane shows the focused picture's group | 3.4; 6.1 |
| Bursts | the other pictures of the burst a picture belongs to: shots each within the setting's time of the one before | 3.2; 6.2 |
| Settings | Settings > Media > Files: the time between two shots of one burst; shots in the same whole second as one burst | 3.2; 6.2 |
| Stacks | a RAW behind its JPEG or PNG of the same name one stack; a burst one stack when the pane's burst icon says so | 3.6; 6.2 |
| Burst icon | in the media pane's header and Home > Filter, Group bursts: bursts as one stack or each shot apart; per pane, kept with the layout | 3.6; 6.2 |
| Sidecars along | a picture's sidecars go with it on copy, move, delete, rename, drag, in every pane | 3.7; 6.2 |
| The group's pane | an ordinary files pane: views, preview, full screen through the group, file operations; the address box its folder | 3.5; 6.3 |
| Show individual images | a stack's menu item; opens the child pane at the right when there is none | 3.6; 6.3 |
| Changes | files made, removed, renamed in the folder update the group's pane; a picture gone: the pane follows the parent's focus | 3.5; 6.3 |
| Renaming a stack | F2 on a stack: the Rename dialog with all its files; in the group's pane a file alone; both panes refreshed after | 3.10; 6.3 |
| Tests | unit, and the test copy | 3.9; 6.3 |

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|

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
  Whether a burst is one stack (and so one group in the child pane, every shot with its own same-name files) or each
  shot is apart: the media pane's burst icon (3.6).
- How a burst is told: from the pictures' properties the media store reads (plan 01 3.7): the date taken
  (`System.Photo.DateTaken`) and the camera (`System.Photo.CameraManufacturer`, `System.Photo.CameraModel`). The
  pictures of one camera in the folder, in the order taken, form a chain: a shot taken at most the setting's time
  after the one before it belongs to that one's burst; a longer gap starts a new burst (a camera shooting a few
  pictures per second stays within it). A burst is two or more shots.
- The setting: Settings > Media > Files, "Time between the shots of a burst" (`burstSeconds`), 0.2 s by default;
  proposed range 0.05 to 2 s in steps of 0.05 s.
- The date taken to a fraction of a second: EXIF keeps the seconds in DateTimeOriginal and the fraction in
  SubSecTimeOriginal. Windows' `System.Photo.DateTaken` has the fraction in it when the file has SubSecTimeOriginal
  (checked), but a value on a whole second cannot tell no fraction from .000. So whether there is one, and its value,
  is read apart: SubSecTimeOriginal (EXIF 0x9291) through WIC's metadata reader, by the media store with the other
  properties, in the background; the whole second comes from the date taken.
- **Whole seconds only**: a picture whose date taken has no fraction (none in the file, or none Windows gives) cannot
  be held against `burstSeconds`. For such pictures only, the shots of the same camera taken in the same whole second
  are one burst, when the setting Settings > Media > Files, "Shots in the same second as one burst"
  (`burstSameSecond`), next to `burstSeconds`, is on; off, such pictures are never in a burst. On by default (a
  proposal). Pictures with a fraction always go by `burstSeconds`, whatever this setting.
- A camera's own burst mark, where the file
  carries one that Windows' property system can read: [not yet checked].
- Pictures whose properties the store has not read yet join their burst when they are read (in the background, plan
  06); the group's pane takes them in as they come.

### 3.3 The group as a location

- A group is listed by the host as a location of its own: `group:<path of the focused file>` for the picture's
  same-name files, `burst:<path of the focused file>` for its whole burst when the media pane shows bursts as one
  stack (3.6); answered from the folder cache's listing of the file's folder (same-name files) and the media store's
  properties (bursts). No disk is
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
- What it shows is the focused item's stack (3.6): all its individual files. A burst shown as one stack: every shot
  of it with its same-name files and sidecars. A shot of a burst shown apart, or a picture in no stack: that picture
  with its same-name files and sidecars, or the picture alone. A folder focused: the folder, as now.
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

### 3.6 Stacks, the burst icon and Show individual images

- **The rule**: a picture shown as a stack in the media pane stands for all its individual files, and the child pane
  shows them all (3.4).
- **Same-name files** are always one stack: the picture shows once, drawn as a stack with the second sheet at its
  lower right, as a RAW with its JPEG does now (plan 01 3.5; its setting "A RAW with its JPEG once", off, shows each
  picture file apart again). The picture shown on top: a JPEG or PNG when there is one (as now), else the first of the
  others in the pane's order. Sidecars are never shown in the media pane (it shows pictures only); a picture whose only
  other file is a sidecar is no stack, and its child pane shows it with the sidecar.
- **Bursts**: an icon in the media pane's header (beside its other head marks) switches between bursts as one stack
  (the shot first taken on top, the number of shots on the stack) and each shot apart (each its own stack of
  same-name files, or a single picture). Per pane, kept with the layout as the pane's other choices; off (each shot
  apart) by default, so a folder looks as before until the icon is used. Its hint says which it is.
- The same switch in the ribbon: Home > Filter, **Group bursts** (a toggle, checked while the active pane shows bursts
  as one stack); an action of its own, so a key can be set for it.
- The right-click menu of a stack (Windows' menu with Imostra's own items at its top, the frame's plan 26 3.0) has
  **Show individual images**, for any stack. It focuses the picture, and:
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
  bursts), the setting changed, two cameras at the same time (two bursts); whole seconds only: three shots in the
  same second one burst with `burstSameSecond` on, none with it off, and shots with fractions in the same second still
  split by `burstSeconds`; the group's listing from a folder's entries and properties.
- In the test copy over CDP: a folder with `PICT3791.JPG`, `PICT3791.MRW`, `PICT3791.xmp`, a burst of three JPEGs and
  a file alone. Show individual images on the stack with no child pane: one opens at the right, showing the three
  files. The burst icon off: each burst shot apart, the child pane showing that shot only; on: the burst one stack,
  the child pane showing its three shots; the icon's state kept with the layout. The lone file alone; a folder the
  folder. A double click in the
  child pane opens full screen stepping through its pictures only, not the sidecar. Moving the JPEG in the media pane
  moves its RAW and its sidecar. A file of the group renamed and deleted: the pane follows. The child pane floating:
  the same.
- Renaming (3.10), in the test copy: F2 on the `PICT3791` stack opens the Rename dialog listing its JPEG, RAW and
  sidecar; a new name renames all three, the stack stays one and the child pane shows it under the new name. Bursts
  as one stack, F2 on a burst: every shot and its files listed; `Trip $001` gives each shot its own number, a shot's
  files the same one. In the child pane, F2 on the RAW alone renames the RAW only: the media pane then shows the JPEG
  and the RAW apart, the child pane the JPEG with its sidecar. Two stacks and a lone picture selected, F2: the
  dialog lists every file of both stacks and the lone picture. The JPEGs of two stacks dragged to a scrap, all
  selected there, renamed: only those two JPEGs renamed, their RAWs and sidecars not. A rename that sorts the stack elsewhere: the media pane
  re-sorted, the renamed picture still focused, its child pane following it.

### 3.10 Renaming a stack

- **F2 on a stack** (focused, nothing else selected) opens the frame's Rename dialog (Foldex plan 21,
  `renamedialog.js openRenameMany`) instead of the name in place, with every file the stack stands for: the picture
  on top, the files behind it (the RAW, other formats), its sidecars, and for a burst shown as one stack every shot
  with its own files. The user sees them all with their new names in the preview and makes sure each is named as
  wanted before Rename.
- **More than one item selected**: the Rename dialog gets every file of every selected stack together with the
  selected pictures that are no stack. A stack is just a shortcut for selecting all its files; there is no choosing a
  few files of each stack in the media pane.
- **A few files of each group**: through a scrap pane (plan 05 3.4). The user drags those files to a scrap, selects
  all there and renames them: in a scrap the dialog gets exactly the scrap's items, its companions option off, so no
  file that is not in the scrap goes along.
- A picture that is no stack (alone, or with only a sidecar) is renamed in place as now, its sidecar along through the
  companions setting.
- In that dialog a counter counts shots, not files: the files of one shot (same name before the extension) take the
  same number, so `Trip $001` keeps a JPEG and its RAW one picture. This changes `renamer.js` (frame, marked
  `Imostra:`) for an Imostra dialog only; Foldex counts every item.
- Companions along: in the dialog the stack's files are items themselves, so the option does not add them twice (the
  dialog already passes over chosen items).
- **In the group's pane** (3.5) a file is renamed alone: F2 names it in place without its companions, whatever the
  companions setting, and with more selected the Rename dialog gets just those, its companions option off. This is how
  the user renames one or some files of a group apart, such as a RAW that should not be paired with that JPEG.
- **After a rename**, from either pane, once the host reports it done: the media pane takes the folder's new listing,
  builds its stacks again from the new names (a renamed file may leave its stack or join another), asks the bursts
  again for its pictures (`askBursts`, keyed on the ids, sees new ids), and sorts again, so a stack may move. The
  focus stays on the renamed picture under its new name, and the child pane follows it to its new `group:` or
  `burst:` location; a child pane showing a file renamed out of the stack shows what is left of the group.
- Imostra's own, through a hook in `src/web/media.js` around the rename action and the operation done (as `PairOps`
  wraps the other file operations), not a change of `actions.js`.

## 4. Open questions

None.

## 5. (not used)

## 6. As built

### 6.1 The group, and following it

- `src/Media/Groups.cs`: `group:<path>` lists the files of the picture's folder with the same name before the
  extension (case not counting), as a folder's listing gives its entries; the pane's head says "PICT3807 (3 files)".
  `MainForm.List` (frame, marked) answers such a location from it, on a thread of its own.
- `media.js`: `Layout.follow` wrapped: a list child of a list pane follows a focused picture or video too, its location
  becoming that picture's group; a group's pane shows every file (sidecars, the RAW beside its JPEG), not the media
  pane's filter.
- Tested in the test copy (`D:\prive\_TestImg\withRaw`, a sidecar `PICT3807.xmp` added): a child pane added to the
  media pane, PICT3807.JPG focused: the child showed PICT3807.JPG, PICT3807.MRW and PICT3807.xmp; another picture
  focused: its group.
- The address box: see 6.3.

### 6.2 Bursts and stacks

- The date taken: Windows' `System.Photo.DateTaken` carries the fraction when the file has SubSecTimeOriginal, but
  cannot tell none from .000; `src/Media/SubSec.cs` reads SubSecTimeOriginal through WIC's metadata query reader
  (`/app1/ifd/exif/{ushort=37521}`, `/ifd/exif/...`), kept in the media store as `Imostra.SubSecTaken` beside
  Windows' properties (`Library.Props` reads it apart). A burst takes the whole second from the date taken and the
  fraction from it.
- `src/Media/Bursts.cs`: `Find` is the rule of 3.2 (per camera, make and model; a chain of shots; with fractions by
  `burstSeconds`, both without by the same whole second when `burstSameSecond` is on; a shot with a fraction and one
  without never join); `Of` reads the properties through the media store; `Pictures` gives a folder's pictures, a RAW
  behind a picture of its name left out.
- The page asks the host (`bursts`) for the bursts among a pane's pictures while that pane shows bursts as one stack,
  again when its pictures or the settings change. `media.js mediaPairs` folds a burst into the stack of its first
  shot: the other shots and what they stand for behind it, their sidecars with it, a mark with the number of shots.
- `burst:<path>` (`Groups.cs`): the focused shot's burst, each shot with its same-name files; the pane's head "Burst
  of B1 (4 files)"; a shot in no burst lists its group, as `group:`. A list child of a pane showing bursts as one
  stack follows to `burst:`, else to `group:`.
- The burst icon in a pane of pictures' head (`media.js`, wrapping the frame's `drawHead`) and the action
  `bursts.toggle` (Home > Filter, Group bursts; frame `actions.js` and `ribbonicons.js`, marked) set `pane.bursts`,
  kept with the layout.
- Settings > Media > Files: "Time between the shots of a burst" (`burstSeconds`, 0.2 s) and "Shots in the same second
  as one burst" (`burstSameSecond`, on).
- Sidecars along: `media.js` `PairOps` adds a picture's stack and sidecars to copy, cut, drag out and delete, except
  in a group's pane; rename through the frame's companions setting.
- Tests: unit (`BurstTests`): the cases of 3.9 for the rule, the fraction from EXIF's digits, the fraction read from a
  JPEG and kept in the media store, and the bursts of the test folder `D:\prive\_TestImg\burst` (made for it: B1 to
  B3 0.15 s apart with fractions, S1 and S2 in one whole second without, L1 alone, a sidecar B1.xmp). In the test
  copy, that folder: each shot apart with the icon off; Group bursts on: B1 with "3 shots", S1 with "2 shots", L1
  alone, the icon lit; B1 focused: the child pane at `burst:` showing B1.jpg, B1.xmp, B2.jpg, B3.jpg.
- Same-name stacks were built for a RAW behind its JPEG or PNG only, not for every file of one name as 3.6 meant.
  Plan 26 (grouping sets) makes what is joined, and which file is on top, the user's choice.
- The burst icon and Group bursts were removed by plan 26 (6.5): the pane's grouping set says whether bursts are one
  stack. A burst's shots also have one picture size since (a resized copy keeps its original's date taken).

### 6.3 The group's pane, Show individual images, renaming

- Show individual images: `media.js` adds it to the page's menu request for a stack or a picture with a sidecar
  (`imostraOwn`, asked in the pane's own page, which has its stacks); the host (`MainForm.ShowMenu`, marked) puts the
  page's own items first in Windows' menu's Imostra part, each run as an action. The action `stack.individual`
  (frame `actions.js`, marked; `media.js showIndividual`) makes a list child that follows the pane active, else
  opens one at the right (the frame's `newChildPane`), which follows the focus.
- Renaming: `media.js` wraps `item.rename`. A stack among the selected items: the frame's Rename dialog with every
  file of each selected stack and the other items (the pane given with all its files as items); its counter per
  shot through a new argument of `renamer.js renamePreview` (the number per item; frame, marked) and
  `renamedialog.js` (the view's `renameIndexes`; `openRenameMany` takes the companions option from its caller;
  marked). In a group's pane: F2 renames in place without companions (`companionsOf` wrapped), several selected go
  to the dialog with its companions option off. No stack selected: as the frame does.
- After a rename: the pane of pictures reads its folder again (the frame's) and makes its stacks and bursts again
  from the new names (`passes`); a group's pane whose picture was renamed or moved goes to it under its new name
  (`events.fileOp` wrapped). A group whose picture is gone (the host's listing answers an error): the pane follows
  what its parent focuses now (`list` wrapped, `groupGone`, asked again a few times while the parent's focus is still
  the gone picture).
- The address box and the path bars show a group's folder, not the `group:` or `burst:` location (`showLocation`
  wrapped).
- Full screen from the group's pane: the pane's pictures only, the sidecar passed over (the existing `execute` wrap).
- Tests: unit (`RenamerTests.TheCounterPerShotWhenGiven`). In the test copy, a folder made for it
  (D:\prive\_TestImg\stacktest: PICT3807.JPG, .MRW and .xmp from withRaw, the burst folder's shots), bursts as one
  stack: the menu request of PICT3807.JPG carried Show individual images, L1.jpg's (no stack) none; with no child
  pane the action opened one at the right showing the focused stack. F2 on PICT3807.JPG: "Rename 3 items" (JPEG, MRW,
  xmp; `Trip $001` gave each Trip 001); B1.jpg and L1.jpg selected: "Rename 5 items", B1's files 001, B2 002, B3 003,
  L1 004. Renamed for real to P7: the pane showed P7.JPG as a stack, focused, the child pane at `burst:...P7.JPG`.
  In the child pane P7.MRW and P7.xmp renamed to Q7 (no companions, the option off): the media pane showed P7.JPG
  alone and Q7.MRW with its sidecar, the child pane P7.JPG only. Full screen from the child pane at B1's burst: B1,
  B2, B3, not B1.xmp. The focused stack S1 deleted: the child pane went to the parent's new focus. The address box
  showed `D:\prive\_TestImg\stacktest` for the child pane.
- Not checked in the test copy: Windows' menu itself clicked (the request checked, not the native menu), the child
  pane floating, moving a JPEG with its RAW and sidecar to another folder from the media pane.
