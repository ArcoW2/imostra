# Plan 18: A folder without duplicates, made real on request

Status: not started; see Status.

- 2026-12-02: draft.

Builds on plan 03 (fingerprints 3.3, grouping 3.4, the quality score 3.5, the best name 3.7, the flat view 3.15), on
plan 12 (a location that is no folder, as `group:` and `burst:`, `src/Media/Groups.cs`) and on plan 17 (the Group
pane, following the active pane's focus).

## 1. What the plan is about

A folder with duplicates in it (plan 03 1) can be cleaned up only by removing files: the duplicates window or a
grouped pane, and the source changes. There is no way to see the folder as it would be without its duplicates, each
picture once, at its best quality and under its best name, before touching anything; nor to get that result as a new
folder elsewhere while the source stays as it is.

## 2. The solution, in brief

A virtual folder: a location of its own (`unique:<folder>`) that lists every picture of a source folder once. Each
group of duplicates (plan 03) is one item, made of two choices: the best content (the quality score) and the best
name (the name score, where a name that is part of a series wins over a single name); pictures without duplicates
show as they are; a series stays together in one folder. It works as a scrap with folders: Delete takes an item out,
nothing on disk changes. A pane at any made location (this one, `group:`, `burst:`) has a dotted outline, so it is
never taken for a real folder. The Group pane shows every occurrence of the focused item, the one giving the content
and the one giving the name highlighted, each with its own icon; either choice can be changed there. Make real writes
the virtual folder into a new folder: per item the content's file under the chosen name. The source is not changed.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| The location | `unique:<folder>`, listed in the background, one item per group, its folders | plan 03 grouping, quality score, best name | 3.1 |
| Series names | a name that is part of a series wins over a single name; a series kept together | plan 03 best name | 3.2 |
| Taking out | Delete takes an item out, as in a scrap; kept with the choices | the location | 3.1; 3.5 |
| The outline | a dotted outline on a pane at `unique:`, `group:` or `burst:` | -- | 3.3 |
| The Group pane | every occurrence of the focused item, the two choices highlighted, icons | the location; plan 17 | 3.4 |
| Changing a choice | another content or name for an item, kept | the Group pane | 3.5 |
| Make real | the items written into a new folder | the location | 3.6 |
| Tests | unit, in the test copy | all of the above | 3.8 |

## 3. Details

### 3.1 The location

- `unique:<folder>`: a location as plan 12's `group:` and `burst:` (`Groups.Handles`, listed off the window's thread),
  so it opens in a pane or a tab, is kept with the layout, and goes into history and bookmarks like any folder.
- Opened from a folder (a pane's menu and the ribbon: "Without duplicates"; [its key: not yet decided]) and from the
  address box by typing the location.
- **As a scrap with folders**: its items come from a list, not from a folder on disk, as a scrap pane's do (plan 05
  3.4, `ScrapView`); the list is made by the grouping. Unlike a scrap it has folders: with subfolders (below), the
  source's subfolders show as folders to browse into (`unique:<folder>\<sub>`), each item in the one 3.2 places it.
- **Which pictures**: the source folder's, or with its subfolders, as a choice of the pane. Groups are made across
  every picture the location covers, so copies in different subfolders are one item, and of those pictures only
  (plan 03 3.15, "What it works on"), at the levels plan 03's scan settings give (Same bytes to Same picture by
  default). Similar never folds pictures into one item: they may be different shots, and stay separate items.
- **An item**: per group one entry, showing the content's picture (thumbnail, dimensions, size, date taken: the
  content's facts) under the chosen name with the content's extension (plan 03 3.7: `name.png` when a `.png` wins
  with the name of a `.jpg`). A picture in no group: one entry, as it is. A picture with its RAW or sidecars (plan 12)
  is one item, and stays one: they go with the content (plan 03 3.12).
- **Two items with the same name** (two different groups whose best names are the same): both shown, the second
  marked with the clash; Make real stops on a clash until it is solved (3.5). [How a clash is shown: not yet
  decided; the first build marks the name in red with a hint.]
- Listing runs in the background: the items come in as the folder is read, grouped once the fingerprints are known
  (from the media store when the folder was seen before, plan 03 3.3), the pane showing progress as a flat view does.
- **What works on it**: the views, columns, sort, preview, full screen and Info (on the content's file); Copy and
  drag out copy the content's file.
- **Delete takes an item out**, as in a scrap (`item.delete` in a scrap, Foldex plan 06 3.5): the item leaves the
  virtual folder and Make real, nothing on disk changes. The taken-out items are kept with the choices (3.5); Reset on
  the folder brings them back. Delete from disk and Delete permanently are off here: a copy is deleted from disk in
  the Group pane, an ordinary pane. Rename, cut and paste are off too: a name is chosen in the Group pane (3.5).

### 3.2 Series names

- Plan 03 3.7's name score, with one rule above the others: a name that is part of a series wins over a name that
  stands alone. A series: files in the same folder sharing a stem with a running number (`Holiday 001.jpg`,
  `Holiday 002.jpg`, ...), [the patterns: a first set, as plan 03 3.7's, in the same settings file].
- So a copy named `Holiday 014.jpg` beside its series gives the item its name, over a better-quality copy named
  `beach.jpg` or `IMG_1234.jpg`; the content still comes from the best copy.
- Between two series names: the longer series wins. [Whether that holds on real folders: not yet checked; the
  test copy decides.]
- **Where an item lands** (with subfolders): a series stays together. Every item whose name is part of a series
  goes to the folder that holds the most of that series' copies; an item with a name from no series goes to the
  folder of the copy giving the name. So the virtual folder, and the folder Make real writes, has each series whole in
  one place, even when its copies were spread over several folders.

### 3.3 The outline

- A pane at a made location has a dotted outline (inside its edge, the accent colour when active, dim otherwise),
  so it is never mistaken for a folder on disk. A CSS class on the pane, set where the pane's location is set (a hook
  in `media.js`, as plan 12's address box for a group).
- The made locations: `unique:` (and the Group pane's location for it, 3.4), and plan 12's `group:` and `burst:`, so
  the Group pane (plan 17) has the outline too.

### 3.4 The Group pane

- With a pane at `unique:` active, the Group pane (plan 17) follows its focus as it follows a media pane, and shows
  every occurrence of the focused item: each copy of the group, wherever it is, as an ordinary list pane (columns
  with Folder, every view, preview, full screen). It is a location of its own as `group:` is
  (`unique-group:<source>|<item>` or similar; [its form: not yet decided]).
- **The two choices** are highlighted, each with its own icon in the item's corner and in a column (Chosen):
  - the content (the quality score's winner, or the one picked by hand): a quality icon;
  - the name: a name icon.
  One file that is both shows both icons. The hint names why (the score's reasons, plan 03 3.5; the name's rule,
  3.2). The order is best to worst (plan 03 3.15).
- A picture in no group: the Group pane shows that picture alone, both icons on it.

### 3.5 Changing a choice

- In the Group pane, on any copy: "Use this content" and "Use this name" (its right-click menu and two keys, [the
  keys: not yet decided]); and "Type a name" for a name none of the copies has. The virtual folder's item follows at
  once.
- Reset (on the item or in the Group pane): back to the scores' choices.
- The choices are kept per source folder, with each file's identity (path, size, date changed), as plan 03 3.10 keeps
  a session; a file that changed or is gone drops its choice back to the score. They are the same choices plan 03's
  duplicates window and grouped pane use (the main picture is the content; the name the name), so a choice made in
  one shows in the others.

### 3.6 Make real

- On the pane at `unique:` (its menu and the ribbon: "Make real..."): a dialog with the new folder's place and name
  (it must not exist yet, and must not be inside the source), and a summary: items, size to write, clashes, files that
  changed since they were listed. Make real creates the folder, so nothing in it can clash with what was there.
- Per item: the content's file copied into the new folder under the chosen name (with its RAW and sidecars, renamed
  with it); a picture in no group copied as it is; an item taken out (3.1) not at all. The source is not changed.
- With subfolders (3.1): the new folder has the virtual folder's subfolders, each item where 3.2 places it.
- Runs in the background with progress and Stop, as a copy in the frame; the log lists every file written and from
  where. Nothing to undo in the source; the destination can be deleted.

### 3.7 Differs from plan 03

- Plan 03 changes the source: it removes copies and renames the kept one. This plan never changes the source; it
  shows the result and writes it elsewhere. Both share the groups, scores and choices, so a folder can be looked at
  here and then cleaned up there, or the other way round.

### 3.8 Tests

- Unit: an item per group with the content of the best score and the name of the best name; the series rule (a
  series name over a better-quality single name); a clash between two items; the listing of a folder with and without
  subfolders; a series spread over subfolders placed whole in the folder with most of it; a choice changed, kept, and
  dropped when its file changes; an item taken out and brought back by Reset; Make real into a new folder (names,
  extensions, RAW and sidecars along, subfolders, taken-out items left out), refused for a folder that exists.
- In the test copy (a folder with subfolders and duplicates in it: copies recompressed, scaled, renamed, a series
  spread over two subfolders): open `unique:` on it, the dotted outline (also on the Group pane at `group:`), the
  series together in one folder, the Group pane showing every copy with the two icons, another content and another
  name picked, an item deleted (out of the folder, the files still on disk), Make real to a new folder, the source
  unchanged (sizes and dates compared).

## 4. Open questions

None.
