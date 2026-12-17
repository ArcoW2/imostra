# Plan 23: File types, and Imostra from Explorer: files open in full screen, folders in Imostra

Status: partly executed; see Status.

- 2026-12-17: draft.
- 2026-12-17: partly executed: file types dialog, own extensions, kind found, Show, registration, folder entry,
  settings, `--show`/`--open`, full screen alone, folder list and order, following, Enter and Escape, unit tests.
- 2026-12-17: partly executed: own thumbnails and the preview for own extensions.

Builds on the media types (`src/Media/MediaTypes.cs`: the kinds Imostra shows, built from the codecs present; music
from plan 22), full screen (`src/Media/FullScreenForm.cs`, `src/web/fullscreen.js`;
`docs/plans/executed/08-PLAN-fullscreen-zoom-info.md`, `docs/plans/executed/11-PLAN-fullscreen-info-panel.md`), the start
and its pipe (`src/Frame/Program.cs`, `AppHost.Launch`, `Route`), the projects (Foldex plan 15,
`src/Frame/ProjectStore.cs`) and the folder cache (`src/Frame/Shell/FolderCache.cs`). Its start from Explorer is fast
only with plan 24 (`docs/plans/24-PLAN-stay-in-memory.md`): Imostra kept in memory, a full screen window kept ready.

Taken from LexPen, not Foldex (Foldex registers no file types): the File types dialog and its registry work
(`..\LexPen\docs\plans\executed\PLAN-file-types.md`, `..\LexPen\src\FileTypes.cs`) and the folder entry in Explorer's
menu (`..\LexPen\src\ExplorerMenu.cs`, `..\LexPen\docs\plans\executed\PLAN-explorer-compare.md` 3.4).

## 1. What the plan is about

Which files Imostra shows is fixed: the extensions of the codecs present (`MediaTypes`), nothing to add or leave out.
Enter (or a double click) on a picture, video or sound in Explorer opens it in the app Windows has for its type, and a
folder opens in Explorer. The user wants:

- One list of file types: the extensions Imostra knows, extended by the user's own. Per extension: shown in Imostra's
  panes or not, and opened by Imostra from Explorer or not. An extension the user adds gets its kind (picture, RAW,
  video, sound) when the user gives one; otherwise Imostra finds out by itself how to show it.
- A file of a type given to Imostra opens from Explorer straight in Imostra's full screen, not in its main window.
  Browsing goes through that file's folder; Enter closes full screen and shows Imostra in that folder; Escape closes
  full screen and shows no Imostra window.
- A folder gets "Open with Imostra" in Explorer's menu, which opens the folder in Imostra.
- A project can be chosen in Settings as the project for files from Explorer. Files and folders from Explorer go to its
  window, opened when it is not open; with no project chosen, to the window used last.
- With Imostra running and a setting on, that window follows what full screen shows: its focus moves to the file.

Each part is switched on in Settings. Today Imostra registers nothing with Windows, and full screen opens only from a
pane of a main window, whose listing gives it its items (`media.js` `op: 'fullScreen'`).

## 2. The solution, in brief

Settings > App > File types opens a dialog with one row per extension: those Imostra knows and those you added, each
with its kind, Show in Imostra, Open with Imostra and the app Windows opens it with now. You add extensions in a field
(`*.music;.bmov;mp5`), with a kind or Automatic; Automatic has Imostra find the kind from the first such file it reads.
Show decides which files a picture or video is shown for; its companion files (the same name with another extension,
the RAW, sidecars, a burst's shots) come with it whatever their extension, and the list never changes how files are
grouped. Apply registers Imostra (per
user, no admin, command `--show <file>`) for the extensions with Open checked, takes it off the others and removes a
choice of yours for another app so Windows falls back to Imostra. Settings > App > Windows Explorer adds "Open with
Imostra" on folders, following in Imostra, and the project files and folders from Explorer go to. A `--show` start
opens full screen alone: the file shows at once while the folder is listed in the background, in the order of the
Explorer window it came from, else in Imostra's own order. With following on, the target window's pane follows every
file full screen shows. Enter brings that window to the front on the file shown last; Escape closes full screen only.

## Status

### Built

| Part | What | Reference |
|---|---|---|
| File types dialog | Rows of known and own extensions; Show, Open, kind, opens now with; filter, sort; Apply | 3.1; 6 |
| Own extensions | Added in a field, parsed; a kind or Automatic; removed; `filetypes.json` | 3.1 |
| Kind found | Automatic: the kind from a file's first bytes, else WIC; kept per extension; Find again | 3.2; 6 |
| Own thumbnails | Imostra's own thumbnail where Windows makes none (a picture by Magick.NET, a video's frame); the preview by the like extension | 3.3; 6 |
| Show in Imostra | Known kinds for grouping, Show for what stands as an item; companions along; told to the windows and panes' pages | 3.3 |
| Registration | HKCU ProgIds per kind, Open with, SupportedTypes, Capabilities, UserChoice removed; taken off; follows the exe | 3.4 |
| Folder entry | "Open with Imostra" on folders and drives, into the target window | 3.5; 6 |
| Settings | `explorerFollow`, `explorerProject`; the target window | 3.6 |
| `--show`, `--open` | Arguments parsed; handed over the pipe to a running Imostra | 3.7 |
| Full screen alone | FullScreenForm without an owning main window: its look, its ops, its close | 3.8 |
| Folder list | The folder listed in the background, a file per step, kinds shown, handed to the page | 3.9; 6 |
| Order | Explorer's window's order when the start came from it, else the followed pane's, else by name | 3.9; 6 |
| Following | The target window's pane to the folder, its focus following full screen | 3.10 |
| Enter and Escape | Enter: the target window to the front on the file shown last; Escape: nothing shown | 3.11 |
| Unit tests | Add field, `filetypes.json`, kinds overlay, kind from content, registry under a test root, arguments, steps | 3.13 |

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Stacks as one step | Full screen from Explorer: a stack one step with the pane's face, bursts one step when the pane groups them, a RAW opened shown on its pair's step | -- | 3.9; plan 25 |
| Tests by hand | The registry part with a published Imostra; Explorer's order; Open with Imostra on a folder and a drive | a published build | 3.13 |

## 3. Details

### 3.1 The File types dialog

LexPen's dialog (PLAN-file-types 3.1), widened from "opens in LexPen" to Imostra's two choices. Settings > App gets a
row "File types" with a button "File types...", which opens the dialog over the Settings pane, as Settings' other
dialogs: it is no pane, so neither docked nor floating.

Rows: every extension `MediaTypes` builds from the codecs present (3.3), and every extension you added. Columns:

- Extension (`.jpg`), marked "own" for one you added.
- Kind: Picture, RAW, Video, Sound. For a known extension fixed (from its codec). For an own one a list: Automatic,
  Picture, RAW, Video, Sound; Automatic shows what Imostra found (`Automatic: Video`) or `Automatic: not yet known`
  (3.2).
- Show in Imostra: a checkbox; on for every known extension at first, and for an own one when added.
- Open with Imostra: a checkbox; on where Imostra is registered now (read from the registry, 3.4).
- Opens now with: the app Windows starts now (`AssocQueryString`); "Imostra" in the accent colour; "-" for none.

A click on a header sorts by it; a filter field above (an extension or a kind). Buttons: per checkbox column Check all
and Check none, and per kind (Pictures, RAW, Video, Sound) both columns on; all on the rows the filter shows. Remove:
the own rows selected go (a known extension cannot be removed; Show off hides it). Beside Apply, kept up to date as
the rows change, what it will do ("Apply will: show .bmov; hide .tif; open in Imostra .jpg, .mts; take Imostra off
.flac."); Apply does it at once; Cancel (Close while nothing changed). Under the list, what Show in Imostra and Open
with Imostra mean (also the hints of their headers). When the dialog's window gets the focus again (back from Windows
Settings), what Windows opens each extension with is read again: Opens now with, and Open where the user did not
change it in the dialog.

Adding: a field "Add extensions" with an Add button (Enter in the field adds too), entries separated by `;`, and a Kind
list beside it (Automatic by default) that the new rows get. Each entry is trimmed, a leading `*` dropped, a leading
`.` added when missing, and lower-cased: `*.music`, `.music`, `music` and ` MUSIC ` are all `.music`. An empty entry
(`;;`, a trailing `;`) is skipped. An entry with a character a file extension cannot have (`\ / : * ? " < > |`, a
space), an inner `*` or `.` (`*.tar.gz`, `mp*`) or nothing left after the dot is refused: the field is marked, its hint
names the entry, and the entries that are fine are added. An extension already in the list is not added twice: its row
is scrolled to and marked. A new row has Show on and Open off. The field is emptied once added.

What you changed is kept in the data folder's `filetypes.json` (Imostra's own file, as `keys.json` holds only your
changes to the keys): the extensions you added, each with its kind (`auto` or a kind) and what Automatic found, and the
known extensions you set Show off for. Open with Imostra is kept by Windows (the registry), not in this file.

Windows knows every extension: an extension is a key under `HKCU\Software\Classes` whether or not Windows has a program
for it, so `.mts`, `.mrw` or an own `.bmov` are given to Imostra as `.jpg` is. Read on this PC: `.mts` has Windows Media
Player's file type and `PerceivedType` text, `.m2ts` video, `.cr2` and `.mrw` image with no program of their own; every
one of them a choice of yours (`UserChoice`) already. The perceived type does not decide which app opens a file; Apply
leaves it as it is.

### 3.2 Kind found by Imostra

An own extension set to Automatic: the first file of it Imostra reads (in a pane's listing, a preview, full screen from
Explorer) is looked at on a worker, nothing waiting on it (plan 01 3.13), in this order:

1. WIC: a decoder found from the content (`CreateDecoderFromFilename` without a vendor reads the file's first bytes,
   not its extension): Picture, or RAW when the decoder is a RAW codec's (its container format among the RAW ones).
2. Magick.NET (`Codecs`, plan 19 3.11): the file's format read from its content: Picture.
3. Media Foundation: a source made from the file's content (`IMFSourceResolver` from a byte stream, content sniffing
   on): a video stream: Video; only sound: Sound.
4. Imostra's own players: an MPEG transport stream (sync byte `0x47` every 188 or 192 bytes): Video, played as `.mts`
   is (plan 22).

The kind found is kept per extension in `filetypes.json` and used from then on for every file of it; the dialog shows
it, and a button "Find again" on the row forgets it, so the next file decides. Nothing found: `Automatic: cannot show`;
its files are listed as plain files (no thumbnail, no preview), full screen says it cannot show it. Until a file was
read, an Automatic extension's files are listed, and each asks the finding when its thumbnail is asked.

Files of one extension that hold different kinds (a container used for both sound and video) take the kind of the first
file; giving the row a kind by hand settles it.

### 3.3 Shown in Imostra

Two things, kept apart:

- The known kinds: the kinds from the codecs present, as now, plus the own extensions with their kind (an Automatic
  one with what was found). Show does not change them. Everything that groups files goes by these only, so the list
  of file types never changes a grouping: a picture's group (same folder, same name, any extension: other formats,
  the RAW, sidecars; `Groups.cs`, plan 12), a RAW behind its JPEG (`media.js` `mediaPairs`), the face of a stack, and
  bursts (`Bursts.Pictures`, `askBursts`).
- Shown: which files stand as an item in a pane, a browsing list (3.9) and full screen. A group (or a file alone) is
  shown when at least one of its files has an extension with Show on; then all its companion files come with it,
  whatever their extension and its Show: in its stack, in its child pane of individual files (plan 12), along in
  every file operation (sidecars as now). A file whose extension has Show off and that belongs to no shown group is
  not shown. Example: `.cr2` Show off, `IMG_1.jpg` and `IMG_1.cr2`: the stack shows as now, the RAW in it; `IMG_2.cr2`
  alone: not shown. `.jpg` Show off and `.cr2` on: the same stack, its face the same as before (grouping unchanged).

So `MediaTypes` gets both: `Of` (the known kind, for grouping, preload, library, duplicates, the media server) and a
shown test for the extensions with Show on (sent to the page with `ToJson`). The pane's filter (`media.js`
`ListView.prototype.passes`) tests a stack, not a file: its face passes when any file of the stack is shown. Which
other callers of `MediaTypes.Of` and `IsMedia` stand for "shown" and which for "known" [not yet checked per caller:
preload, library, duplicates, bursts, the media server]; the rule above decides each. Apply builds both again and
tells every open window, whose panes list their folders again (as after a filter change). An own extension's kind
tells how it is shown: Picture through WIC or Magick.NET, RAW as RAW, Video and Sound through the page's player or the
`.mts` repacker.

Thumbnails and the preview pane: Windows makes a thumbnail first, as now. Where it makes none (its thumbnail handler
goes by extension, so an own extension gets none, nor does a video Windows has no handler for), Imostra makes one
itself, in the background as every thumbnail: a picture read by Magick.NET as the known format it is like, a video a
frame a little into it through Media Foundation, opened by its content. The preview pane shows an own extension as the
known one it is like (a picture, a video or sound played). An own extension's file for which none could be made yet
(its kind not found) keeps no empty thumbnail, so it gets one once its kind is found.

Open with and Show are separate: an extension with Show off and Open on opens from Explorer in full screen; its
folder's browsing list (3.9) follows the rule above.

### 3.4 What Apply writes to Windows

As LexPen's `FileTypes.Assign` (PLAN-file-types 3.2, 3.3), under `HKCU\Software\Classes`, no admin:

- A file type per kind: `Imostra.Picture`, `Imostra.Raw`, `Imostra.Video`, `Imostra.Sound`; its name, Imostra's icon,
  `shell\open\command` = `"<exe>" --show "%1"`. An Automatic extension: `Imostra.Media`, the same command, named
  "Media file".
- Per extension with Open on: `.<ext>` (default value) set to its file type, `.<ext>\OpenWithProgids\<type>`,
  `Applications\Imostra.exe\SupportedTypes\.<ext>`, `Software\Imostra\Capabilities\FileAssociations\.<ext>`; and
  `Software\RegisteredApplications\Imostra`, so Default apps lists Imostra.
- Your choice of another app for it (`Explorer\FileExts\.<ext>\UserChoice`, `UserChoiceLatest`) removed: Windows lets
  only itself write it, but it may be removed; Windows then starts the default above.
- Per extension with Open off that Imostra had: its entries removed, the default value only when it is Imostra's. Which
  ones Imostra had is read from its own `Capabilities\FileAssociations`, so an own extension removed from the list is
  taken off too.
- File types no extension uses any more removed; none left: Capabilities and RegisteredApplications go too.
- Then `SHChangeNotify(SHCNE_ASSOCCHANGED)`.
- After Apply, every extension with Open on asked of Windows again (`AssocQueryString`): those Windows still opens
  with another app (associations it protects, the UCPD driver) named, with what to do: only the user can choose Imostra
  for them, in Settings > Apps > Default apps > Imostra. A button Open Default apps opens it
  (`ms-settings:defaultapps?registeredAppUser=Imostra`), not opened unasked: the page takes long to come. Back in the
  dialog, the names left are those Windows still opens with another app. Administrator rights would not help: neither
  the user's choice nor the driver yields to them, and a registration for all users comes after the user's choice.
- The exe is the Imostra that applies; checked at each start (the exe moved by a new publish: the commands follow). A
  debug build refuses the registry part, with a message, as LexPen's; Show and the own extensions it does apply.
- Registry paths below `IMOSTRA_REGISTRY_ROOT` for the tests, as LexPen's `LEXPEN_REGISTRY_ROOT`.

### 3.5 Open with Imostra on folders

A switch "Open with Imostra on folders" (Settings > App > Windows Explorer). On: a verb `Imostra.Open` under
`Directory\shell` and `Drive\shell` (per user), its text "Open with Imostra", Imostra's icon, command
`"<exe>" --open "%1"`. The folder opens in the target window (3.6), its active pane on the folder, brought to the front.
Off: the verbs removed. Windows 11: as LexPen's entries, under "Show more options" (or Shift+right-click); the compact
menu takes only packaged apps (LexPen PLAN-explorer-compare 3.4). A plain start with a folder (`Imostra.exe <folder>`,
no `--open`) stays as it is (`Route`).

### 3.6 The settings and the target window

In Settings > App > Windows Explorer, beside the folder switch:

- `explorerFollow` (off): "Follow files from Explorer in Imostra": with Imostra running, the target window follows what
  full screen shows (3.10).
- `explorerProject` (empty: the window used last on this desktop): a list of the projects by name, and "The window used
  last". The project chosen is the project for files and folders from Explorer.

The target window, for the folder entry (3.5), following (3.10) and Enter (3.11): with a project chosen, its window;
that project not open: opened in a new window, as Manage projects opens one. No project chosen: the window used last on
this desktop (as `Route`), a new window when there is none. A chosen project that no longer exists: as none chosen.

### 3.7 The start

`Program.ParseArgs`: `--show <path>` and `--open <folder>` (3.5) beside `-n`; both handed over the pipe as the paths
are. `--show`, not running: the process starts, skips the restore of windows Windows closed (`Launch`'s
`StartWindows`; they come back at the next plain start) and opens full screen (3.8). Running: full screen opens on the
screen the mouse is on, the windows left as they are (none brought to the front).

Several files selected and Enter: Explorer starts one `--show` per file [not yet checked: up to how many, and whether
`MultiSelectModel` changes it]. Each start replaces the full screen of the one before (`FullScreenForm.Open` already
lets the last open win), so the last one shows. A path that is no file on disk (a phone, a zip): Explorer passes a copy
in Temp or nothing [not yet checked]; it shows alone.

### 3.8 Full screen without a main window

`FullScreenForm` takes an owner `Form` and a `tellOwner` for the pane that opened it. Opened from Explorer:

- Owner: none; the form is a top-level window in the taskbar (`ShowInTaskbar` true then), so Alt+Tab finds it.
- The look (the information panel's colours and font, plan 11 3.1): from the settings and the theme (`AppHost.Look()`).
- `tellOwner`: the followed window (3.10), or nothing.
- The ops full screen asks the host (`MediaOps.Handle`: turn, date taken, info, sidecars) take the full screen form as
  their window. Which of them assume a main window or a pane [not yet checked]; each found is made to work or left out
  of this mode.
- The map (M): only when opened from the map, so not here.
- A sound file: played as full screen plays music now (plan 22 3.5).
- An Automatic extension not yet known: found first (3.2), the file shown once it is.

Nothing waits on the disk (plan 01 3.13): the form shows the given file alone at once, then gets the list (3.9).

### 3.9 The folder's items

On a worker: the folder listed through the folder cache (`FolderCache`; a share too), each with its `changed`, grouped
and kept as a media pane shows it (3.3), so the user travels through the folder as if the target window's pane showed
it behind full screen: where Imostra groups, a stack is one step, its face shown (the face the pane shows; a group of
own extensions only: its file of an own extension), a RAW behind its JPEG not a step of its
own; bursts as one step when the target window's pane shows bursts so. The file opened is a step even when its
extension's Show is off; opened as the RAW of a pair, its pair's step is shown with the RAW's picture. The page gets the whole list and the index of the file shown; it keeps the item
shown and moves the index. A folder that takes long: the file can be looked at meanwhile, browsing waits for the list.

The order: the start gets only the file's path; no app tells Windows the order it shows a folder in, and Windows
passes none to the app it starts (the Photos app gets Explorer's neighbouring files only as a packaged app). One app can
be asked afterwards: Explorer. Every Explorer window is listed by `IShellWindows` (COM, per user); each gives its folder
(`IShellBrowser`, `IFolderView2`) and its items in the order shown (`IFolderView::Items` with `SVGIO_ALLVIEW |
SVGIO_FLAG_VIEWORDER`: its sort and grouping). The window that started Imostra is the one in front at the start
(`GetForegroundWindow`, an Explorer window, class `CabinetWClass`) showing the file's folder; it is asked on a worker,
before it may close. The desktop (Explorer too, through `SWC_DESKTOP`) has no useful order. Any other app (Foldex,
xplorer2, a browser's download list, a mail program) tells nothing: there is no common way, so its starts browse in
Imostra's own order. Foldex could be asked over its own pipe, as a later addition [not yet checked what Foldex would
need to answer].

Imostra's own order, for every start not from an Explorer window showing that folder: the sort the target window's
pane (3.6) would give that folder (its column set and sort for the folder, as when the pane opens it), else Imostra's
default sort for a folder. With following on, the followed pane lists the folder anyway: once its listing is there,
the full screen page takes the order from it. Without a window the full screen page sorts the host's list itself, with
the pane's compare (`src/web/frame/app.js`, its collator) [not yet checked: where a folder's column set and sort are
kept, and whether app.js's compare can be shared with fullscreen.js].

The grouping is the page's (`mediaPairs`, `askBursts`): the full screen page groups the host's list with the same code
[not yet checked whether it can be shared from `media.js` or must move to a module of its own].

### 3.10 Following in Imostra

With `explorerFollow` on and Imostra running: the target window (3.6), opened behind full screen when its project is
not open; no project chosen and no window open: nothing follows. That window's active pane goes to the folder (as a
start with a path, `Show`), not brought to the front, and becomes full screen's `tellOwner`: each file shown moves its
focus there, as full screen opened from a pane does now. Its selection is left as it is (focus only).

### 3.11 Enter and Escape

- Enter (and a double click): full screen closes; the target window (3.6) comes to the front, its active pane in the
  folder with the file shown last focused: the followed window (3.10), else the chosen project's window (opened when
  it is not open), else the window used last on this desktop, else a new window.
- Escape: as now, first back to the size the picture opened in, then closes. Closed: no window shown, none brought to
  the front; a followed window stays where full screen left its focus. When Imostra has no other window the process
  ends, or with plan 24's keep running stays in the background.
- Closing by Alt+F4 or the taskbar: as Escape.

### 3.12 Speed

A start from Explorer pays the process start, .NET and a WebView2 for the full screen page before the picture shows.
Plan 24 keeps Imostra running and can keep a full screen window ready (page loaded, hidden), so `--show` only sends the
item. Measured: [not yet calculated].

### 3.13 Tests

- Unit, under `IMOSTRA_REGISTRY_ROOT` and a test data folder:
  - The add field parsed: `*.music;*.bmov;.flac2;mp5; MP5 ;;` gives `.music`, `.bmov`, `.flac2`, `.mp5`; `mp*`,
    `a b`, `*.tar.gz` refused, the others still added.
  - `filetypes.json` written and read back: own extensions with their kind, Show off for a known one; `MediaTypes`
    knows an own extension and still knows a hidden one, its shown test drops the hidden one.
  - Grouping unchanged by Show: `.cr2` off, `IMG_1.jpg` + `IMG_1.cr2` + `IMG_1.xmp` one stack with all three, `IMG_2.cr2`
    alone not shown; `.jpg` off: the same stack, the same face; bursts the same with and without a type hidden.
  - Kind found from content: a JPEG renamed `.bmov` Picture, an MP4 renamed Video, an FLAC renamed Sound, an `.mts`
    renamed Video, a text file nothing; kept per extension; Find again forgets it.
  - Apply's registry entries per kind (file type, command, default value, Open with, SupportedTypes, Capabilities);
    Open off removes only Imostra's; a UserChoice removed for an extension with Open on, kept for one with it off; an
    own extension removed taken off; the folder verbs written and removed.
  - `ParseArgs` with `--show` and `--open`; the folder list kept to the extensions shown.
- By hand (published Imostra; a debug build refuses the registry part): add `.bmov` (a renamed MP4) as Automatic, see
  it found and shown in a pane; hide `.tif`, see the panes drop the lone TIFFs and keep a TIFF beside its JPEG in the
  stack; Open on for `.jpg`, `.mts`, `.cr2`, `.mp4`, `.flac`,
  `.bmov`; Enter in Explorer opens full screen; browse through the folder; Explorer sorted by date: the same order;
  started from Foldex: Imostra's order; following on, with the window used last and with a chosen project; Enter and
  Escape with and without a window open; "Open with Imostra" on a folder and a drive; a protected extension named after
  Apply.

## 4. Open questions

None.

## 5. Not used

## 6. As built

Built 2026-12-17 on branch `build/plan-23`.

- **Where.** `src/Media/FileTypes.cs` (the list, the add field, the kind from content), `src/Media/Associations.cs`
  (the registry; LexPen's `FileTypes.cs` ported), `src/Media/FileTypeOps.cs` (the dialog's ops, the kinds told to every
  window), `src/Media/ExplorerShow.cs` (full screen from Explorer, the folder's steps, Explorer's order),
  `src/web/filetypes.js` (the dialog, the project setting); `MediaTypes` keeps the codecs' kinds with the own ones laid
  over them and the hidden set (`FormatOf` maps an own extension to the known one it is like, for the media server, the
  preloading and full screen). Frame files changed, marked `Imostra:`: `Program.cs`, `AppHost.cs`, `settingrows.js`,
  `settings.js`, `settings.html`, `pagedviews.js` (`mediaTypes` among the events every pane's page gets).
- **Kind found.** The first 400 bytes against known signatures (JPEG, PNG, GIF, BMP, RIFF WebP/AVI/WAV, TIFF, ftyp
  brands for HEIC, AVIF, CR3, MOV, M4A and MP4, EBML, MPEG transport streams at 188 and 192 bytes, MPEG program
  streams, ASF, FLAC, Ogg, MP3), each giving a kind and the known extension it is like; else WIC decodes it: Picture;
  else nothing. Magick.NET and Media Foundation are not asked: the signatures cover what they would add here.
- **Folder entry.** Its switch is in the File types dialog, applied with the rest, not a row of Settings > App >
  Windows Explorer: both write the registry and a debug build refuses both.
- **Folder list.** Listed with `DirectoryInfo` on a worker (a share checked as reachable first), not through
  `FolderCache`. Grouped by name as a media pane groups (`ExplorerShow.Steps`): a group stands when one of its media
  files has its extension shown, a RAW beside a JPEG or PNG is not a step (`rawWithJpegOnce`), the file opened always
  is. Each file is a step of its own: stacks and bursts are not one step yet (Not yet built).
- **Order.** Explorer's: the window in front at the start (`CabinetWClass`), found among `ShellWindows` by its handle,
  its items in view order (`IFolderView::Items`, `SVGIO_ALLVIEW | SVGIO_FLAG_VIEWORDER`) on an STA worker, used only
  when every item is in the file's folder. Else, with following on, the followed pane's order once it has listed the
  folder (`explorerOrder` op); else by name as numbers count (`StrCmpLogicalW`).
- **Full screen page.** `close` tells `how` ('enter' for Enter and a double click, else 'escape'); a `list` event
  replaces the items and keeps the one shown, also when it comes before the first `show`. The host queues every
  message until the page is loaded (one was kept before, so the list overwrote the show).
- **Codec patterns.** A codec's extension with a wildcard (`.am?`) is not listed in the dialog and never registered.
- **Own thumbnails.** `RawOrientation.Make` (every thumbnail and the preview's picture): Windows' thumbnail, else
  Magick.NET (`Codecs.Picture`, reading an own extension as its `FormatOf` format), else for a video
  `src/Media/VideoFrame.cs`: Media Foundation's source resolver on the file's byte stream (origin name with the like
  extension, content allowed to differ from it), the source reader with video processing to RGB32, seeked a tenth in
  (at most two seconds), one frame scaled to the size. `Library.Thumb` keeps no empty thumbnail for an own extension.
  The preview pane: `OwnPreview.KindOf` and `TypeOf` (frame, marked `Imostra:`) go by `MediaTypes.FormatOf`. Sound
  under an own extension has no thumbnail (as known sound types).
- **Tests.** Unit: `tests/Imostra.Tests/FileTypesTests.cs` (incl. `AssociationsTests` under
  `IMOSTRA_REGISTRY_ROOT`); `ThemeFileTests.EverySettingsRowNamesASetting` leaves out rows that are no setting
  (`noReset`, the File types button). Full suite: 503 passed. By hand, a debug build in a test data folder, driven over
  CDP: `--show` alone (the folder's steps, the file at its place, Escape ends the process); `--show` over the pipe to a
  running window (Escape leaves the window as it was); Enter: the window's pane in the folder, the focus on the file
  shown last, the selection kept; following on: the pane's focus moves with each step; the dialog: own `.bmov` and
  `.mp5` added, `a b` refused, `.jpe` hidden; a JPEG renamed `.bmov` found as Picture like `.jpg`, listed in the pane
  and shown in full screen, `C.jpe` gone from the pane; an MP4 renamed `.mp5` found as Video like `.mp4`, its thumbnail a
  frame of it and the preview pane playing it. Not by hand: the registry part and Explorer's order (Not yet
  built).
