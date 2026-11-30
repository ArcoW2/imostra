# Plan 05: The frame cut down to what a media viewer needs

Status: not started; see Status.

- 2026-11-27: draft.

Taken out of plan 01 (3.3) while building it: the frame was copied from Foldex whole, and cutting out what Imostra
does not take is too large, and has too many choices, to do as one step of that plan.

## 1. What this is about

Plan 01 takes Foldex's frame and leaves out search and scrap (Foldex plan 06), bars (10), quick access and bookmarks
(23, 26, 27), multi-rename (21), elevation and the helper (05, 31, 39), filter sets (32, 36), preview plugins (33),
macros (34), folder sizes (37) and languages (38). The copy in `src/Frame` and `src/web/frame` still has all of them,
and also profiles (41) and the Everything / Windows search engines. They show in the ribbon, in F1 and in the settings,
they cost start time and code to carry, and the ribbon of a media viewer should not lead with Find, Bookmarks and
Filters.

## 2. The solution, in brief

The parts left out are taken out of the frame one at a time, each where it is a clean cut: its files, its ribbon
buttons and actions, its settings rows and defaults, its host requests, and its tests. Where a part is woven into a
file that stays (`web/frame/app.js`, `MainForm.cs`), its code there goes too, marked `// Imostra: removed <part>` at
the place, so a diff against Foldex shows it. Until a part is out, its ribbon buttons are hidden from Imostra's ribbon
so the window shows a media viewer's tools first. `src/Frame/FROM-FOLDEX.txt` loses the files taken out. The scrap
stays: a scrap pane is a normal files pane whose items come from a list kept in memory instead of a folder, with
everything a pane of pictures has (views, preview, full screen, editing), and its dotted frame; an item there whose
group has files outside the scrap is marked, its hint giving the group's number of files. The Rename dialog
(multi-rename) stays too: renaming a stack, and a scrap's items, go through it (plan 12 3.10).

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Ribbon first | Imostra's own ribbon: the parts left out off it | open question 1 | 3.1 |
| Macros | macros, macro language, macro pane, macro files | -- | 3.2 |
| Bars and bookmarks | bars, bookmarks, quick access, bookmark folders | open question 2 | 3.2 |
| Scrap pane as a pane of pictures | the scrap's items fed from memory, everything else as a pane of pictures | -- | 3.4 |
| Search | Find, Everything, Windows search, text search | open question 2 | 3.2 |
| The rest | filter sets, preview plugins, folder sizes, elevation, languages, profiles | open question 2 | 3.2 |
| Tests | the frame's tests of what is gone removed; the rest must pass | -- | 3.3 |

## 3. Details

### 3.1 The ribbon first

- `src/defaults/ribbon.json` is Imostra's own: Home with the media views, full screen, copy, move, delete, rename; View
  with panes, preview and settings. The buttons of the parts still in the frame but left out are not on it.
- Their actions stay in F1 until the part is out.

### 3.2 Taking a part out

- Per part: its files deleted, its `<script>` tags, its actions (`actions.js`), its host cases (`MainForm.OnMessage`,
  `AppHost`), its settings (`defaults/settings.json`, `settingrows.js`), its tests.
- Woven code in files that stay: removed and marked `// Imostra: removed <part>`.
- Each part a commit of its own, the solution building and the tests passing after each.
- Order: macros first (most code, fewest ties: `macrolang.js`, `macros.js`, `macrospane.js`, `MacroRun.cs`,
  `MacrosFile.cs`, Jint), then the others.

### 3.4 The scrap pane

- The scrap stays. A scrap pane is a normal files pane in every way but where its items come from: a list kept in
  memory (what was put in or found), not a folder on disk. It keeps its dotted frame, so it is told from a folder's
  pane at a glance.
- Everything else is the same as a pane of pictures (plan 01 3.6, Imostra's media pane): the views (the thumbnail
  layouts, Details, Cards), the columns, the preview following its focus, a double click for full screen stepping
  through its pictures, the marks on thumbnails, the Edit info pane, turning and flipping (plan 13), copy, move,
  delete, rename. Editing writes where it would for that file in its folder, a RAW's information to its .xmp sidecar
  beside it (plan 14) included.
- Where the frame's scrap pane differs from a pane of pictures today (`ScrapView` in `web/frame/app.js`, Imostra's
  wrappers in `media.js` that pass scraps over: the media filter, the stacks, the group following): the differences
  go, as far as the feeder allows (a scrap has no folder to watch: its items are checked when shown, as now).
- One difference stays on purpose: a scrap's file operations and rename take exactly its items. Its stacks are made
  of the scrap's own items only, and no same-name file or sidecar from the disk goes along (the Rename dialog's
  companions option off). This is how a few files of each group are renamed together (plan 12 3.10).
- So the user sees what is left behind, an item in the scrap whose group (plan 12 3.1: the files of its folder with
  the same name before the extension) has files that are not in the scrap gets a mark on its thumbnail and in its
  row, as the other marks (`thumb-mark`). Its hint says how many files the group has and how many of them are in the
  scrap ("1 of 3 files of PICT3791; the others stay as they are"). A stack in the scrap holding some of its group:
  the same mark and hint on the stack. A group wholly in the scrap: no mark. The group's files are counted from the
  folder cache's listing of the file's folder, off the window's thread (plan 01 3.13), and counted again when that
  folder changes.
- Tested in the test copy: PICT3807.JPG alone dragged to a scrap shows the mark, its hint "1 of 3 files of
  PICT3807"; its MRW and sidecar added: the mark gone.

### 3.3 Tests

- After each part: `dotnet build` without new warnings, `dotnet test`, and the app started in the test copy showing a
  folder of pictures, full screen and the settings window without errors in the page's console.

## 4. Open questions

1. **The ribbon.** Should Imostra's ribbon be laid out now (3.1, a proposal per tab), or stay Foldex's with the left
   out parts' buttons hidden until a ribbon plan of its own? Suggestion: laid out now, small.
2. **What stays after all.** The scrap (3.4) and multi-rename (plan 12 3.10) stay. Other parts left out may be wanted in a media viewer: bookmarks and
   quick access (favourite photo folders), search (find pictures by name or date), folder sizes. Take them out as
   plan 01 says, or keep any? Suggestion: keep bookmarks and quick access, take the rest out.
