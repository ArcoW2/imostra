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
show as they are. The pane shows it with a dotted outline, so it is never taken for a real folder. The Group pane shows
every occurrence of the focused item, the one giving the content and the one giving the name highlighted, each with
its own icon; either choice can be changed there. Make real writes the virtual folder to a destination: per item the
content's file under the chosen name. The source is not changed.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| The location | `unique:<folder>`, listed in the background, one item per group | plan 03 grouping, quality score, best name | 3.1 |
| Series names | a name that is part of a series wins over a single name | plan 03 best name | 3.2 |
| The outline | a dotted outline on a pane at a virtual location | open question 1 | 3.3 |
| The Group pane | every occurrence of the focused item, the two choices highlighted, icons | the location; plan 17 | 3.4 |
| Changing a choice | another content or name for an item, kept | the Group pane | 3.5 |
| Make real | the items written to a destination | the location; open questions 2, 3 | 3.6 |
| Tests | unit, in the test copy | all of the above | 3.8 |

## 3. Details

### 3.1 The location

- `unique:<folder>`: a location as plan 12's `group:` and `burst:` (`Groups.Handles`, listed off the window's thread),
  so it opens in a pane or a tab, is kept with the layout, and goes into history and bookmarks like any folder.
- Opened from a folder (a pane's menu and the ribbon: "Without duplicates"; [its key: not yet decided]) and from the
  address box by typing the location.
- **Which pictures**: the source folder's, or with its subfolders (the flat view, plan 03 3.15) as a choice of the
  pane, as there. Groups are made of the pictures the location covers only (plan 03 3.15, "What it works on"), at the
  levels plan 03's scan settings give (Same bytes to Same picture by default; Similar never makes an item of its own).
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
  drag out copy the content's file. Delete, rename, cut and paste do not: the location is read-only, its items are
  made, not stored (open question 4).

### 3.2 Series names

- Plan 03 3.7's name score, with one rule above the others: a name that is part of a series wins over a name that
  stands alone. A series: files in the same folder sharing a stem with a running number (`Holiday 001.jpg`,
  `Holiday 002.jpg`, ...), [the patterns: a first set, as plan 03 3.7's, in the same settings file].
- So a copy named `Holiday 014.jpg` beside its series gives the item its name, over a better-quality copy named
  `beach.jpg` or `IMG_1234.jpg`; the content still comes from the best copy.
- Between two series names: the longer series wins. [Whether that holds on real folders: not yet checked; the
  test copy decides.]

### 3.3 The outline

- A pane at a virtual location has a dotted outline (inside its edge, the accent colour when active, dim otherwise),
  so it is never mistaken for a folder whose files can be changed. A CSS class on the pane, set where the pane's
  location is set (a hook in `media.js`, as plan 12's address box for a group).
- Which locations count as virtual: `unique:` at least; `group:` and `burst:` too, open question 1.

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

- On the pane at `unique:` (its menu and the ribbon: "Make real..."): a dialog with the destination folder (it must
  not be inside the source), and a summary: items, size to write, clashes, files that changed since they were
  listed.
- Per item: the content's file copied to the destination under the chosen name (with its RAW and sidecars, renamed
  with it); a picture in no group copied as it is. The source is not changed.
- With subfolders (3.1): the destination keeps the subfolders; which one an item lands in: open question 2.
- A file that already exists in the destination: open question 3.
- Runs in the background with progress and Stop, as a copy in the frame; the log lists every file written and from
  where. Nothing to undo in the source; the destination can be deleted.

### 3.7 Differs from plan 03

- Plan 03 changes the source: it removes copies and renames the kept one. This plan never changes the source; it
  shows the result and writes it elsewhere. Both share the groups, scores and choices, so a folder can be looked at
  here and then cleaned up there, or the other way round.

### 3.8 Tests

- Unit: an item per group with the content of the best score and the name of the best name; the series rule (a
  series name over a better-quality single name); a clash between two items; the listing of a folder with and without
  subfolders; a choice changed, kept, and dropped when its file changes; Make real into an empty folder (names,
  extensions, RAW and sidecars along), and into one with a file of the same name.
- In the test copy (a folder made with duplicates in it: copies recompressed, scaled, renamed, one part of a
  series): open `unique:` on it, the dotted outline, the Group pane showing every copy with the two icons, another
  content and another name picked, Make real to a new folder, the source unchanged (sizes and dates compared).

## 4. Open questions

1. **Which panes get the dotted outline.** Only a pane at `unique:`, or every location that is no folder, so the
   Group pane at `group:` and `burst:` (plan 12) has it too? Suggestion: every one of them; they are all made, not
   stored, and Delete and Rename there act on real files elsewhere.
2. **Folders when made real with subfolders.** When copies of one picture sit in several subfolders, which subfolder
   does the item land in: the content's, the name's, or the one most of the copies are in? Suggestion: the name's,
   as the name says where the picture belongs (`Holiday 014` beside its series).
3. **A file already in the destination.** Skip it, overwrite it, or ask per run? Suggestion: ask once per run
   (Skip / Overwrite / Keep both with a number), with Skip as the default.
4. **Delete in the virtual folder.** Should Delete on an item do anything (all its copies to the Recycle Bin, or
   leave it out of Make real only)? Suggestion: leave it out of Make real only (an exclude mark, kept with the
   choices), so the location stays read-only.
5. **Similar pictures.** Plan 03's Similar level makes groups that may be different shots. Should the virtual folder
   ever fold them into one item? Suggestion: no; Similar copies stay separate items, as 3.1 has it.
