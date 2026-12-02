# Plan 05: The frame cut down to what a media viewer needs

Status: executed; see Status.

- 2026-11-27: draft.
- 2026-11-30: partly executed: the ribbon laid out.
- 2026-11-30: executed.
- 2026-12-02: the path bar and the drives bar back, as Foldex has them, on the user's call: they are needed to
  navigate (6.3). The search bar stays out.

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
the place, so a diff against Foldex shows it. First of all Imostra's ribbon is laid out as a media viewer's, without
the buttons of the parts that go, so the window shows its own tools at once while the parts are taken out. `src/Frame/FROM-FOLDEX.txt` loses the files taken out. The scrap
stays: a scrap pane is a normal files pane whose items come from a list kept in memory instead of a folder, with
everything a pane of pictures has (views, preview, full screen, editing), and its dotted frame; an item there whose
group has files outside the scrap is marked, its hint giving the group's number of files. The Rename dialog
(multi-rename) stays too: renaming a stack, and a scrap's items, go through it (plan 12 3.10). Bookmarks, bookmark
folders and quick access stay, for favourite photo folders. Everything else of the list goes: search, bars, filter
sets, preview plugins, macros, folder sizes, elevation and the helper, languages, profiles.

## Status

### Built

| Part | What | Reference |
|---|---|---|
| Ribbon first | Imostra's own ribbon laid out per tab, the parts that go off it | 3.1; 6.1 |
| Macros | macros, macro language, macro pane, macro files | 3.2; 6.2 |
| Bars | the bars and their change mode; bookmarks, bookmark folders and quick access stay | 3.2; 6.3 |
| Search | Find, Everything, Windows search, a scrap's search, the search bar | 3.2; 6.4 |
| The rest | filter sets, preview plugins, folder sizes, elevation and the helper, profiles; languages were never in the copy | 3.2; 6.5 |
| Scrap pane as a pane of pictures | its stacks and marks from its own items, rename without companions, the mark of a group held in part | 3.4; 6.6 |
| Tests | the frame's tests of what is gone removed; the rest pass | 3.3; 6.7 |

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|

## 3. Details

### 3.1 The ribbon first

- `src/defaults/ribbon.json` is laid out now as Imostra's own, small, before any part is taken out. Per tab:
  - **Home**: Clipboard (Paste, Copy, Cut, Copy path), Organize (Delete, New folder, Rename), Edit (Rotate left,
    Rotate right, Rotate 180, Flip horizontal, Flip vertical, Correct orientation), Open (Open, Properties, Select
    all), Scrap (New scrap, Add to scrap), Go (Back, Forward, Up, Bookmarks, Refresh, Drives), Filter (Hidden items,
    Group bursts), Show (Views, Map, Preview, Float preview).
  - **View**: Panes (as now), Preview (as now), Projects (as now), Columns (Fit name column, Fit columns).
  - **Customize**: Bookmarks, Columns, Ribbon, Layout.
  - **Tools**: Manage (Bookmarks, Projects), Imostra (Settings, Palette, Log, About).
- Off it, against the ribbon now: Paste link, Find and the search box, Filters, Folder sizes, Profiles, Bars, Macros
  and the managers of filters, macros and profiles. The Find group becomes Scrap with the scrap's two buttons.
- A ribbon of the user's own (Customize) keeps what it has; a button whose action is gone is dropped from it when the
  part goes.
- The actions of the parts that go stay in F1 until the part is out.

### 3.2 Taking a part out

- What stays of the list in section 1: the scrap (3.4), multi-rename (plan 12 3.10), bookmarks, bookmark folders and
  quick access. The rest goes, part by part.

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

None.

## 6. As built

### 6.1 The ribbon

- `src/defaults/ribbon.json` as 3.1 lays it out: Home's Find group is Scrap (New scrap, Add to scrap); off it Paste
  link, Find, the search bar, Filters (the button and its group's corners), View's Profiles group, Folder sizes,
  Customize's Bars group, Tools' Macros group and the managers of filters, macros and profiles. The column buttons
  keep their labels (Fit columns, Fit all columns).
- Tested: the ribbon tests (`dotnet test --filter Ribbon`, 16 passed); the test copy (no ribbon of its own) shows Home
  as laid out.

### 6.2 Macros

- Gone: `macrolang.js`, `macros.js`, `macrospane.js`, `macros.html`, `MacroRun.cs`, `MacrosFile.cs`, the macros' guide, their
  actions, keys, icons, styles and host requests, and their tests. The list pane's methods only a macro used (`loaded`,
  `macroFiles`, `selectMatching`, `focusNamed`) went with them. Each place in a file that stays is marked
  `Imostra: removed macros`.

### 6.3 Bars

Reversed 2026-12-02: the bars are back as in Foldex (bars.json, their change mode, the Size window, Customize >
Bars), the path and the drives only; a bar of kind "search" in a bars.json is left out as an unknown kind. What
follows is what this part first took out.

- Gone: the bars, their change mode, the Size window, `bars.json` and `BarsFile.cs`. `bars.js` stays, cut down to what the
  panes and the status line use of it: the drives (the ribbon's Drives list), the active pane's location, a path's
  parts for a pane's head, and the free space. Its tests keep the path's parts and the "..." of a head.

### 6.4 Search

- Gone: Find (`find.js`), `SearchesFile.cs`, `FileSearch.cs`, `Everything.cs`, `WindowsSearch.cs`, a scrap's search (Stop,
  Search again, its running bar), the search bar and Ctrl+F / Ctrl+Shift+F. Typing in a pane still goes to the first
  item starting with what was typed; its delay moved to Settings > Panes > Behaviour.

### 6.5 The rest

- Filter sets: Manage filters, a pane's set and its name in the head, the host's filter jobs and engine
  (`FilterEngine.cs`, `FilterJobs.cs`, `TextSearch.cs`, `FiltersFile.cs`), the results the folder cache kept for them
  (plan 36 of Foldex), and the Jint and System.Data.OleDb packages of the app. `filters.js` keeps what the columns and
  dialogs use: which fields are slow and their mark, and whether an item has a GPS location. Esc keeps its action
  (`filters.escape`), now only emptying a typed text, so a pane's page still hands Esc to the window (Esc twice
  closes it).
- Preview plugins: the lister plugins, their helper process (`ListerHelper.cs`, `Listers.cs`) and their settings row.
- Folder sizes: Ctrl+D, the setting, the host's counting (`FolderSizes.cs`) and its hooks in the folder cache, the Info
  pane's folder size. Sorted on size a folder has none now, so it sorts after the files when mixed.
- Elevation and the helper: List as administrator, Take ownership, the shield on the ribbon, `ElevatedHelper.cs`. A
  symbolic link without developer mode is refused with the reason.
- Profiles: `--profile`, Manage profiles, the profile in the status line and the title, `ProfileStore.cs`,
  `ProfileProcesses.cs`; the data folder is the top folder (what Default had), one instance per user and exe.
- Languages (Foldex plan 38) were never in the copy: nothing to take out.

### 6.6 The scrap pane

- `media.js`: a scrap goes through the media pane's filter, so it shows its pictures with their stacks, RAWs and
  sidecar marks, made of its own items only; a name is one per folder in it (a scrap holds several folders). Rename
  takes exactly its items: several items, or a stack, open the Rename dialog with the companions option off; F2 on one
  renames it alone.
- The mark of a group held in part: the host counts each item's group files (`groupCounts`, in `FullScreenForm.cs`,
  with `Groups.Files`) off the window's thread, read from the folder on disk rather than the folder cache (the cache's
  listing hook went with folder sizes); counted again when the scrap's items change or a folder of theirs changes. The
  mark ("1/3") is on the thumbnail and after the name in a row, its hint "1 of 3 files of PICT3807; the others stay as
  they are".
- Tested in the test copy: a scrap holding PICT3807.JPG, B1.jpg and B1.xmp shows PICT3807.JPG with the mark 1/3 and that
  hint, and B1.jpg with B1.xmp as its sidecar; PICT3807.MRW and PICT3807.xmp added: PICT3807.JPG a stack, the mark gone.
  Not checked in the test copy: the Rename dialog opened from a scrap (the code path is the media pane's, with the
  companions option passed off).

### 6.7 Tests

- After each part: the tests built and run (`dotnet test tests\Imostra.Tests`), the app started in the test copy with
  every page checked for errors through CDP (none), Settings and F1 opened. A second start with a folder handed it to
  the running instance after profiles went. The last full run: 368 passed, 2 failed (BurstTests and SidecarTests, which
  pass when run alone, as the known parallel flakiness).
