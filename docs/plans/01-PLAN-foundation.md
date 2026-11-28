# Plan 01: Foundation: the Foldex frame, and a media store for images and videos

Status: partly executed; see Status and As built.

- 2026-11-21: draft.
- 2026-11-27: partly executed: the frame, the media store, file types, media views, full screen, memory,
  maintenance, thumbnails by URL, the stall watch.
- 2026-11-28: partly executed: Esc twice closes the window; Alt+F4 in Windows' preview; the preview and Info pane
  back as they were.

Builds on Foldex (`..\foldex`), which is built on LexPen (`..\LexPen`). The number in the file name is the priority;
rename to reorder.

## 1. What this is about

Imostra is a viewer for folders of images and videos: a folder tree at the left, at the right the media of the folder
chosen, small, with information labels and small icons on them, in the layouts Foldex has (mosaic, grid cut or fit,
river, details, cards). The repository (`https://github.com/ArcoW2/imostra`) holds no code yet. Foldex already has
everything around that: the WebView2 host, the ribbon, actions and keys, themes, connected and docked panes with
roots and children, projects, a folder cache and a thumbnail cache. What it does not have is a store that remembers
what it learned about a picture or a film: Foldex reads an image's properties anew for every view and keeps its
thumbnails as loose files, which is not enough for libraries of tens of thousands of photos and videos.

## 2. The solution, in brief

Imostra starts as a copy of Foldex's frame, cut down to what a media viewer needs, kept in folders of its own inside
the app (the frame), apart from Imostra's own code, so the frame can be compared with Foldex and fixes carried over by
hand. The frame is: the host, the ribbon, actions and keys, themes and settings, panes that dock, float and connect as
roots and children, projects, the folder cache with its network guard, and the thumbnail views. A window opens with a
folder tree at the left and a media pane following it at the right, showing only the types Imostra can show (images,
GIFs, videos, RAW), a RAW with its JPEG or PNG once, with a mark. Enter opens a picture full screen, enlarged, shrunk,
fitted or stretched as set, Left and Right going through the folder. Imostra adds a media store: a database that keeps per
file its thumbnails and everything read from it (dimensions, dates, camera, GPS, duration, rating, ...), so a known
file is never read again until it changes. By choice it is one central store in the data folder, held under a size
with what was used longest ago purged, or a store in each folder next to the images. The store is kept current from
the folder cache's watchers, maintained in the background, and its thumbnails and recent metadata kept in memory as
well, under a memory budget of their own. Nothing waits on the disk: every read of a folder, a file, a codec or the
store runs in the background, what is on the screen first, and each pane fills on its own, so a media pane shows its
pictures while the tree is still being read.

## Status

### Built

| Part | What | Reference |
|---|---|---|
| Skills | `.claude/skills/plans` and `backslashes` | 3.1 |
| Folder layout | `Imostra.sln`, `src`, `tests`, `docs/plans`, `.gitattributes`, `.gitignore`, `README.md`, `CLAUDE.md`, `LICENSE` | 3.1; 6.1 |
| Host shape | .NET 10 WinForms, single file, version by commit count, defaults next to the exe, data folder | 3.2 |
| The frame | Foldex copied whole into `src/Frame` and `src/web/frame`, renamed; `FROM-FOLDEX.txt`, `tools/frame-diff.ps1` | 3.3; 3.4; 6.1 |
| Default window | a folder tree root at the left, a media pane as its child at the right, in Grid | 3.5; 6.3 |
| File types | only the types Imostra can show, from the codecs present; a RAW with its JPEG or PNG once, with a mark | 3.5; 6.3 |
| Media views | the video properties among the labels; RAW pair, video, rating and not-read-yet marks | 3.6; 6.3 |
| Full screen | Enter opens full screen; Left / Right; enlarge, shrink, fit or stretch | 3.12; 6.4 |
| Media store | per file thumbnails and property values, central or in each folder, a leftover read only | 3.7; 6.2 |
| Memory | thumbnails and information in memory, budgets in Settings > App > Memory | 3.8; 6.2 |
| Maintenance | watchers, gone entries after the grace time, the central store trimmed, its status in Settings > Media | 3.9; 6.2 |
| Thumbnails to the page | served by URL (`~media/thumb`), files too (`~media/file`, ranges for video) | 3.10; 6.2 |
| Nothing waits (the rule) | every read off the window's thread; writes in batches on one thread; the stall watch | 3.13; 6.5 |
| Tests | unit tests of the store, the types, the URLs; the test copy driven over CDP | 3.11; 6.6 |
| Esc twice | two quick Escs that nothing else takes close the window | 3.14; 6.7 |
| Alt+F4 in the preview | closes the window also while Windows' preview of a file has the keyboard | 3.14; 6.7 |
| Views for a pane of images | the ribbon's Views greyed and doing nothing while the folders pane is active | 3.14; 6.7 |
| Enter in the folders pane | Enter in the tree acts on the focused item of the pane of images it feeds | 3.14; 6.7 |
| Preview back as it was | Alt+P and Alt+I bring the preview and the Info pane back where they were when closed | 3.14; 6.7 |

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Measurements | sizes per thumbnail and entry (defaults of 3.8), writes per second local and on the Synology share (batch size), URLs against base64, fingerprint cost, a store on a share from two Imostras | a large library and the Synology share | 3.11 |

Moved out: the frame cut down to what a media viewer needs (3.3) to plan 05; reading by priority across panes, the
tree's path first and the limits on threads (3.13) to plan 06.

## 3. Details

### 3.1 Folder layout

As Foldex (plan 01 3.1 there):

```
Imostra.sln
README.md
CLAUDE.md               Foldex is the model (as Foldex's says of LexPen)
.gitattributes          LF everywhere, as Foldex
.gitignore              Visual Studio, as Foldex
.claude/skills/         plans, backslashes (copied from Foldex; the plans skill adapted for Imostra)
docs/
  plans/                NN-PLAN-name.md, the number is the priority
  plans/executed/       executed plans
src/
  Imostra.csproj
  Frame/                the host side of the frame, from Foldex (3.3)
  Media/                Imostra's own: the media store, readers, maintenance
  defaults/             keys.json, ribbon.json, settings.json, themes/
  web/
    frame/              the page side of the frame, from Foldex
    (Imostra's own pages and scripts)
  img/icon/
tests/
  Imostra.Tests/
```

`CLAUDE.md` carries Foldex's rules over (menus, windows docked and/or floating, selected versus focused), with Foldex
as the model where Foldex has the same thing.

### 3.2 Host shape (as Foldex)

- `net10.0-windows`, WinForms, `PerMonitorV2`, `win-x64`, framework-dependent, `PublishSingleFile`, ReadyToRun.
- Version `1.0.<git rev-list --count HEAD>`, the `GitVersion` target from `Foldex.csproj`.
- One instance, more windows; later launches hand their arguments (folders) over a named pipe of Imostra's own.
- Data folder `%LOCALAPPDATA%\Imostra` with `State\`; `IMOSTRA_DATA` points a test copy elsewhere.
- Defaults next to the exe; user copies in the data folder replace them whole (ribbon, keys) or hold only what differs
  (settings).
- Packages as Foldex: WebView2, Jint (when macros or filters come along, in plans of their own). The media store
  adds a database library (3.7).

### 3.3 The frame: what comes from Foldex

A copy that Imostra owns from then on, as Foldex's copy of LexPen is. Each file keeps a header line naming the Foldex
file it came from. Namespaces become `Imostra.Frame` (host) and the page files keep their names under `web/frame/`.

| Part | Foldex source | Foldex plan | What changes for Imostra |
|---|---|---|---|
| Single instance, windows, pipe, page recovery | `Program.cs`, `AppHost.cs`, `MainForm.cs` | 01, 02 | Names, pipe, data folder |
| Data folder, settings, settings window | `DataFolder.cs`, `SettingsFile.cs`, `web/settings*` | 01, 07 | Other settings (3.7 - 3.9) |
| Actions, keys, F1 | `KeysFile.cs`, `web/actions.js`, `keys.js`, `palette*` | 01 | Media actions (3.6) |
| Ribbon, change mode, icons | `RibbonFile.cs`, `web/ribbon*.js` | 19, 30 | Own tabs and groups |
| Themes, pane themes, fonts | `ThemeFile.cs`, `Fonts.cs`, `web/look.js` | 07, 08, 13 | As they are |
| Connected panes, branches, history | `web/app.js`, `panes.js` | 03, 17, 18 | The media pane as a pane kind |
| Docking, floating panes, pane names | `web/docks.js`, `pane*.js`, `PaneForm.cs`, `PaneHosts.cs` | 12, 14, 25 | As they are |
| Pane heads, breadcrumbs, tree look | `web/app.js` | 16, 29 | As they are |
| Projects, window sessions | `ProjectStore.cs`, `VirtualDesktop.cs`, `web/projects*` | 15 | As they are |
| Shell listing, icons, menus, clipboard, drag | `Shell/ShellListing.cs`, `ShellIcons.cs`, `ShellMenu.cs`, `ShellClipboard.cs`, `ShellDrag.cs`, `ShellNative.cs`, `StaWorker.cs` | 02, 03 | As they are |
| Folder cache, watch, use, read-ahead, network guard | `Shell/FolderCache.cs`, `FolderWatch.cs`, `FolderUse.cs`, `NetworkGuard.cs`, `PlaceCache.cs` | 24 | Tells the media store of changes (3.9) |
| Thumbnail views | `Shell/Thumbnails.cs`, `web/thumbs.js`, `ListView.renderThumbs` | 22 | Store behind it (3.7); URLs (3.10) |
| Columns (the details list) | `web/columns.js`, `ColumnSetsFile.cs` | 11 | Media columns (duration, dimensions, ...) |
| Preview | `Shell/PreviewHost.cs`, `OwnPreview.cs`, `web/preview*` | 04 | Images and videos large |
| File operations | `Shell/FileOps.cs` | 01 | As they are |

Not taken in this plan; each comes later in a plan of its own, copied when wanted: search and scrap (06), bars (10),
quick access and bookmarks (23, 26, 27), multi-rename (21), elevation and the helper (05, 31, 39), filter sets (32,
36), preview plugins (33), macros (34), folder sizes (37), languages (38).

`web/app.js` in Foldex holds the panes, the lists and the trees together in one file. The copy splits off what is
the frame from what is the file list where that is a clean cut; where it is not, it stays whole in `web/frame/` and
the media pane builds on it. [Where the cuts are: not yet checked.]

### 3.4 The frame and Imostra's own code

- The frame is a copy, not a shared library: Foldex and Imostra keep developing apart, as Foldex and LexPen do.
- Imostra's own code does not edit frame files where a hook will do: a pane kind, an action list, a ribbon file, a
  settings section are registered from outside the frame. Where a frame file has to change, the change is marked
  (`// Imostra:`), so a diff against Foldex shows what is Imostra's.
- Comparing with Foldex: a script lists, per frame file, the Foldex file it came from and whether that changed in
  Foldex since the copy (by git commit of the copy). [The script: not yet written.]

### 3.5 The default window

- Two panes, as Foldex's start (plan 03 there): at the left the root, a tree of folders only; filling the rest its
  child, the media pane, showing the folder focused in the tree.
- The media pane shows folders (so a folder of folders can be walked from the pane itself) and only the files Imostra
  can show: images, GIFs, videos and RAW. Other files are not shown; there is no toggle for them.
- **What counts**: a type is shown when Imostra can decode it: an image type with a Windows Imaging Component
  decoder, a video type Media Foundation plays, GIF (animated in full screen and the preview, the first frame as
  thumbnail), a RAW type with a codec installed. The list is built at start from the codecs present; a RAW without a
  codec is not shown. ffmpeg widens the video types in a plan of its own (3.6).
- **A RAW with its JPEG or PNG** (the same name without extension, in the same folder): shown once, as the JPEG or
  PNG, with a RAW mark on it and its thumbnail drawn as a stack of two pictures (a second sheet at its lower right); the RAW goes along with every file operation on it (copy, move, delete, rename). A
  setting (Settings > Media > Show a RAW with its JPEG once, on by default); off, both are shown, each as its own.
- Every other arrangement is the frame's: more children, tabs, floating panes, a preview as a child, projects.

### 3.6 Media views

- The views of Foldex's plan 22: Mosaic, Grid (cut), Grid (fit), River, Details, Cards, and the Details list with
  columns (plan 11). The media pane opens in Grid (cut) by default; per pane, kept with the layout.
- **The panes' shapes are fixed** (Foldex lets each pane choose its shape and what it shows): the folders pane (a pane
  without a parent) is always a tree of folders by their names alone, without other columns or a header; a child
  pane is always one folder showing its files and its folders, the folders switched off by the pane menu's Show
  folders (on by default). The pane menu has no Shape.
- **The preview and Info follow the child panes only.** The folders pane holds nothing but folders: while it is
  active they keep what the last child pane showed, and it offers no preview or Info pane of its own.
- Labels (the information shown in details and cards, and optionally under the image): as Foldex's thumbInfo,
  extended with video properties: duration, frame size, frame rate, codec. Read from the media store (3.7), not from
  Windows per view.
- Icons on an image: Foldex's GPS and RAW marks (the RAW mark also for a RAW shown with its JPEG, 3.5), plus a video
  mark with its duration, a rating, a mark for a file the store has not read yet. Which are shown: one choice for
  every pane, as in Foldex.
- Size by Ctrl+mouse wheel, keyboard and selection as in Foldex's thumbnail views.
- Opening (Enter or a double click): full screen (3.12). The preview as a child pane stays the frame's (Foldex plan
  04).
- Videos: read through Windows (thumbnail handlers, the property system, Media Foundation) in this plan. ffmpeg comes
  in a plan of its own and will be used: every video type, several frames per film (a strip, scrubbing on hover),
  exact codec data.

### 3.7 The media store

- **What it keeps, per file**: its path, size and date changed (its identity, as Foldex's thumbnail key), a
  fingerprint of its content (3.7.1), the thumbnails at Foldex's sizes (96, 192, 384 px), the image's own width and
  height, and the metadata read once: dates (taken, created, modified), camera and lens, exposure, GPS, author and
  copyright, title, description, keywords, rating, orientation; for videos the duration, frame size, frame rate,
  codecs and a frame used as thumbnail. When it was read, and with which reader version, so a better reader can
  re-read old entries.
- **Read once**: a file asked for is looked up by path, size and date changed. Found: thumbnails and metadata come from
  the store, the file is not opened. Not found or changed: read in the background (Windows' thumbnail handlers and
  property system, as Foldex does now), written to the store, sent to the page.
- **Where**: a setting (Settings > Media > Media store), one of two:
  - **Central**: one store in the data folder, `Media\media.db`, for every folder and every drive. Held under a size
    (mediaStoreMB); above it the entries used longest ago are purged (3.9).
  - **In each folder**: a hidden file `.imostra.db` next to the images, made when a folder with media is first read.
    It travels with the folder (copied, moved, on a USB disk, on a share used from another PC). No size limit: it
    holds that folder's files only, and entries of files gone are dropped (3.9). A folder that cannot be written
    (read-only share, camera card set read-only, no rights) uses the central store instead, and the settings show
    how many folders do.
- **A folder's store found while Central is set**: a folder that holds a `.imostra.db` (left from the other setting,
  or brought along on a disk or share from another PC) has it read too, and never written, compacted or removed.
  A file is looked up in the central store first, then in the folder's store, and only then read itself. What comes
  from the folder's store is copied into the central store, so all data goes there. This works on read-only folders
  as well: the folder's store is opened read-only (below).
- **A folder's store that cannot be written while In each folder is set**: the same: it is read, new data goes to the
  central store.
- **Read-only opening**: SQLite opens a database read-only (`Mode=ReadOnly` in `Microsoft.Data.Sqlite`'s connection
  string), which takes no write rights on the file or the folder for a database in rollback journal mode. A database
  in WAL mode needs its `-shm` and `-wal` files beside it, or the right to make them, to be read; in a read-only
  folder without them it does not open. So a store in a folder always uses rollback journal mode, never WAL, also on
  a local disk: WAL keeps its readers in step through memory shared on one PC, and any folder can be reached from
  another PC (this PC sharing it, a USB disk moved, a share), where that memory is not shared and the store can be
  damaged without an error. Neither SQLite nor Imostra can see that from where the folder is. For a
  folder that cannot change at all (a read-only medium) SQLite's `immutable=1` URI option also skips the locking;
  not used on shares, where another PC may be writing. [Read-only opening on a read-only Synology share and on a
  write-protected card: not yet checked; tested in 3.11.]
- A store's entry is used only when path, size and date changed match, and its reader version is current (3.7
  above); a stale entry in a leftover store is passed over and the file read anew.
- **Which database**: SQLite (`Microsoft.Data.Sqlite`) for both, thumbnails as blobs in a table of their own so
  metadata queries stay small. The central store in WAL mode; a store in a folder in rollback journal mode (above). A
  store in each folder needs a database that is a file; a server database such as PostgreSQL cannot be that. The
  store sits behind one class of Imostra's own, so the central store can move to another engine without touching its
  users. SQLite brings a native library into the single file publish (`IncludeNativeLibrariesForSelfExtract`);
  [whether that works with ReadyToRun and the publish profile: not yet checked].
- **In each folder, concurrency**: two Imostras (two PCs on one share) can open the same `.imostra.db`; SQLite's
  locking over SMB is not fully reliable, and WAL mode does not work over a network at all, which rollback journal
  mode avoids. A write that finds the file locked is retried later, not waited for (3.13). [Whether that holds on
  Synology shares: not yet checked; tested in 3.11.]
- **Network shares and removable drives**: kept as local files are; the path includes the share or the volume, so a
  USB disk under another letter is a different place (3.7.1 finds it again).

#### 3.7.1 Moved and renamed files

- A file renamed or moved inside a watched folder is reported by the folder cache's watcher: the store moves the entry
  to the new path, nothing is read.
- A file moved outside Imostra's sight (another program while Imostra was not running, a drive under another letter):
  its fingerprint (its size and a hash of its first and last 64 KB) finds the old entry, which takes the new path;
  only when no entry matches is the file read. [What reading the fingerprint costs against reading the thumbnail
  anew: not yet calculated; measured in the tests.]
- In each folder: a move between folders reported by the watcher takes the entry from the one folder's store to the
  other's. A move outside Imostra's sight is found only in the new folder's own store and the central one; otherwise
  the file is read anew.

### 3.8 Memory

- Three caches, each with a budget in Settings > App > Memory:
  - the folder cache (Foldex's folderCacheMB);
  - thumbnails in memory: the encoded bytes of the thumbnails shown lately, least recently used going first
    (mediaThumbMemoryMB);
  - metadata in memory: the entries of the folders shown lately (mediaInfoMemoryMB).
- On Windows' low-memory notice all three let go of what no pane shows, as Foldex's folder cache does.
- Defaults: [not yet calculated]; set from the size of a thumbnail and an entry measured in the tests. The settings
  window shows what each uses now.

### 3.9 Maintenance

- **Kept current**: the folder cache's watcher (Foldex plan 24 3.4) tells the store of every change in a cached
  folder: created (read in the background when a pane shows it), changed (the entry re-read), deleted (the entry
  marked gone), renamed (the entry moved).
- **Gone files**: an entry marked gone, or whose file is not there when its folder is read, is dropped after a grace
  time (so a file deleted and restored, or a drive unplugged, does not lose its entry at once); [the grace time: not
  yet calculated; a setting].
- **Size** (the central store): a setting mediaStoreMB; above it the entries used longest ago are purged, thumbnails
  and metadata together, until the store is under the size again. Each entry keeps when it was last used for that.
  The database compacted (`VACUUM`) when much was dropped, in the background, while idle.
- **In each folder**: no size limit; entries of files gone are dropped when the folder is read, the file compacted
  when much was dropped. A folder left without media loses its `.imostra.db`.
- **Read-ahead**: Foldex's read-ahead of the folders used most (plan 24 3.6) also fills the store for them, at the
  lowest priority, when nothing else is read.
- **Status**: Settings > Media > Media store shows the size, the number of files and thumbnails, the gone entries
  waiting, the folders that fell back to the central store, and buttons Clean up now and Empty.

### 3.10 Thumbnails to the page

Foldex sends each thumbnail as a base64 data URL inside a JSON message. For folders of thousands of images that is a
lot of text through the message channel and keeps every image in the page's memory as a string. Imostra serves them
by URL from the host (`https://media.imostra/<key>`, WebView2's `WebResourceRequested`), so the browser loads,
caches and lets go of them itself; the page gets only keys, sizes and metadata. [Whether that is faster for a folder
of thousands: not yet calculated; measured in the tests against Foldex's way.]

### 3.11 Tests

- `tests/Imostra.Tests` from the first commit, with `InternalsVisibleTo`; Foldex's tests for the copied parts come
  along and must pass.
- Unit: a file read once and found again without opening it; re-read after it changed; a rename reported by the
  watcher moves the entry; a moved file found by its fingerprint; gone entries dropped after the grace time; the
  central store trimmed to its size, longest unused first; a store in each folder, a move between two folders, a
  read-only folder falling back to the central store; a leftover folder store read with Central set, its entries
  copied to the central store and the file itself unchanged (date and hash); a stale entry in it passed over; the
  type list from the codecs present; a RAW with its JPEG shown once, and both with the setting off; the memory caches
  letting go least recently used first.
- In the test copy (`IMOSTRA_DATA` in a scratch folder, WebView2 debugging port of its own, as Foldex's README): a
  folder of photos, GIFs, RAWs and videos in every view (screenshots); a second visit, and a visit after a restart,
  with no file opened (the host's log of reads); both store modes; a folder store read on a read-only share and on
  a write-protected card; a store in a folder on a share opened from two Imostras; the writes per second of a store
  in a folder, batched, on a local disk and on the Synology share, against the central store (for 3.13); a file
  renamed and one moved from outside; full screen in each size mode with a small, a large and a portrait picture,
  Left and Right, a video and a GIF; the sizes per thumbnail and per entry measured (for 3.8 and 3.9); URLs against
  base64 for a large folder (3.10).
- Nothing waits (3.13): unit tests with a file system layer that delays every read, checking that the window's
  thread is never held and that work runs in priority order; in the test copy a folder on a slow share and on a share
  that is down: the media pane shows its pictures before the tree is filled, full screen steps without waiting, and
  the stall watch logs nothing.
- First checks: the solution builds without warnings, `dotnet test` passes, the version target gives `1.0.<count>`.

### 3.12 Full screen

- Enter or a double click on a picture or video in a media pane opens it full screen, on the monitor the window is
  on. Escape (or Enter again) closes it and leaves the cursor on the item shown last.
- **Left / Right** (and the mouse wheel) go to the previous and next item of the pane's list, as sorted and filtered
  there; folders are passed over. A RAW shown with its JPEG (3.5) is one item. Home and End go to the first and last.
- **Size**, a setting (Settings > Media > Full screen), also switched in full screen with a key:
  - **Enlarge**: a picture smaller than the screen is enlarged until it fits; a larger one is shown at its own size,
    centred, so only its centre is on the screen.
  - **Shrink**: a picture larger than the screen is shrunk until it fits; a smaller one stays at its own size,
    centred.
  - **Fit**: both: enlarged or shrunk until the whole picture is on the screen.
  - **Stretch**: width and height made the screen's, its proportions not kept.
  Enlarge, Shrink and Fit keep the proportions. Default: Fit.
- Orientation from the metadata applied. Videos play (Media Foundation, as the preview), Space pauses; GIFs animate.
- The slideshow is plan 04. The rest of a viewer (zoom and pan, information over the picture, rotate, rate, delete)
  comes in plans of their own.

### 3.13 Nothing waits on the disk

A rule for all of Imostra, not one part: the window and the page never wait on a disk, a network share, a codec or
the media store. Foldex already has the base of it (plan 24 3.8 there: every touch of a share off the window's
thread with a short limit, an unreachable share not tried again for a while, its folders showing what the cache
has); Imostra takes it over and widens it to everything it reads.

- **Off the window's thread, always**: listing a folder, reading a file's properties, decoding a thumbnail or a full
  picture, reading or writing the media store, the shell calls that can hang (icons, menus, properties: Foldex's
  `StaWorker`), and file operations. The window's thread only hands out work and puts results on the screen.
- **Each pane on its own**: a media pane reads its folder directly through the folder cache; it does not wait for
  the tree. At start, or when a pane's folder comes from a session, the command line or another pane, the media pane
  shows its pictures as soon as its own folder is listed, while the tree still fills. The tree reads the chain of
  folders from the root down to the active pane's folder first (only those, so its highlight can be placed, plan 02
  3.2), the rest of the tree after that.
- **Streamed, not all at once**: a pane shows the items of its folder as they come (the folder cache hands out what
  is read so far, Foldex plan 24); thumbnails fill in as they are decoded, a placeholder until then; sorting on a
  value not yet read places those items last and moves them when the value comes.
- **By priority**, highest first:
  1. the picture shown full screen, and its neighbours either side (read ahead);
  2. the thumbnails in view in the active pane;
  3. the preview's item;
  4. the thumbnails in view in the other panes;
  5. the tree's folders as they are opened;
  6. thumbnails just out of view (a scroll ahead);
  7. the store's background work and read-ahead of folders (3.9).
  Scrolling or switching folders reorders what waits; work for what left the screen is dropped (except writes to the
  store of what was already read).
- **Full screen never waits**: Left and Right show the next item at once, from the store's largest thumbnail
  enlarged, and replace it by the full picture when that is decoded. A picture still decoding when the user moves
  on is dropped.
- **The store**: reads come from memory (3.8) or a reader thread; writes are gathered and written by one writer
  thread, in batches, so a store in a folder (rollback journal mode, 3.7) pays its commit once per batch, not once
  per file. [The batch size: not yet calculated; set from the writes per second measured in 3.11.] A store in a
  folder on a slow share never holds a pane: a miss shows a placeholder and is read later.
- **Limits**: decoding runs on a bounded number of threads, [how many: not yet calculated; from the number of cores,
  measured in the tests]; one share is read by one thread at a time, so a slow share does not take every thread.
- **Watching for stalls**: a watch on the window's thread (in every build, written to the log; in debug builds also
  shown) notes every moment the thread did not answer within a limit, with what it was doing. [The limit: not yet
  decided; set in the first build.] A stall is a defect.

### 3.14 The window's keys and the preview

- **Esc twice**: two Escs in quick succession in the window, neither taken by something else (a menu, a rename, the
  search bar, a filter switched off, a text box), close the window as its close button does; the last window closing
  ends Imostra. One Esc does what it did.
- **Alt+F4 in the preview**: closes the window the preview is in, as everywhere else, also while Windows' preview of a
  file (a preview handler in a process of its own) has the keyboard.
- **Views** (the ribbon's button): only for a pane of images. With the folders pane active it is greyed out and does
  nothing (the frame would act on the pane following the tree, which was unclear and, in use, failed).
- **Enter in the folders pane**: Enter (and the ribbon's Open) with the folders pane active does what Enter does in
  the pane of images it feeds, on that pane's focused item: a picture opens full screen, a folder opens there.
- **The preview on the files pane's focus**: the preview and Info show the focused item of the pane of images they
  belong to (the active one, else the one active last), also when its focus moves while another pane is active (its
  folder changed from the folders pane) and at start. A picture in the preview zooms by the wheel, shows its true
  percentage and has Fit; docked, its zoom and Fit are in the pane's head (no inner bar, no viewer name, no Open).
  The preview's and Info pane's title (a path when the item is not found by name) is cut at its front when too
  long, so the file's name stays in view (`app.js` `frontCutTitle`, marked).
- **Space plays the previewed video**: while the preview shows a video, Space in the pane of images or the folders
  pane (not while typing a name to find) plays or pauses it, wherever the keyboard is.
- **The preview back as it was**: the preview (Alt+P) and the Info pane (Alt+I) come back as they were when last
  closed, by their Close or by Alt+P / Alt+I: floating where their window was, or docked at their place. The first
  time at the right, as before. Kept with the window's layout, so also after a restart.

## 4. Open questions

None.

## 5. Not used

## 6. As built

### 6.1 The frame

- Foldex was copied at commit d7e916d, whole: cutting out the parts 3.3 leaves out is a step of its own, with choices
  (plan 05). Every Foldex, foldex and FOLDEX became Imostra, imostra and IMOSTRA; namespaces `Imostra.Frame` and
  `Imostra.Frame.Shell`; the tests `Imostra.Tests`.
- Each copied file starts with a line naming its Foldex source and commit (in an HTML file after its doctype, so it
  does not fall into quirks mode); `src/Frame/FROM-FOLDEX.txt` lists them all, `tools/frame-diff.ps1` shows which
  changed in Foldex since.
- The page's files: the frame's in `web/frame`, Imostra's own in `web`, both served from the page's root (the
  embedded resources and the debug build's folders), so the frame's paths stay as they are. The debug build no longer
  maps the page's folder to the host name; it serves both folders through the same handler.
- Every change to a frame file is marked `Imostra:`: WebFiles (two folders, `~media`, all source kinds for the page's
  host, because the panes' frames load thumbnails from it), MainForm (Imostra's requests first, thumbnails and
  properties through the media store), AppHost (the store's settings, low memory, upkeep, status, the stall watch),
  PaneHosts (the settings' buttons), FolderCache (changes and listings told to the store), Thumbnails (Make and Encode
  internal), the settings defaults and rows, thumbs.js (the new marks and labels), index.html and view.html (media.js
  and media.css).
- Foldex's own thumbnail cache (`Thumbnails.Get`, `thumbnailCache`, `thumbnailCacheMB`) is no longer used; the code
  stays until plan 05.

### 6.2 The media store

- `src/Media`: `MediaStore` (one SQLite file), `Library` (which store, read once, memory, the watchers, upkeep),
  `Writer` (one thread, batches of what came in within 250 ms, at most 500, a locked store tried again a second
  later), `Lru`, `MediaServer`, `MediaTypes`, `FullScreenForm` with `MediaOps`, `StallWatch`.
- Thumbnails and property values are both kept. A property is kept per name as the page asks for it, a property
  without a value too (so it is not asked again); the store keeps whatever the page shows (labels, columns, marks).
- A folder's store is made only when something is written about a file in it (Mode Folder), never for a folder only
  read, and dropped when its folder is read without media in it.
- SQLite opens a file it may not write read-only without a word; `sqlite3_db_readonly` tells, and such a store is
  then one to read only (the folder falls back to the central store).
- The central store's size: entries used longest ago are dropped a tenth of the entries at a time (at most 200),
  measured again after each, with `auto_vacuum=INCREMENTAL` and `incremental_vacuum` giving the space back.
- Defaults chosen, not measured: grace time 14 days, central store 1024 MB, thumbnails in memory 128 MB, information
  in memory 32 MB (3.8 and 3.9 wait for the measurements).
- The fingerprint is a SHA-256 of the first and last 64 KB (with the size), computed only on a miss.
- The store's status for the settings is counted in the background every timer tick and sent with the folder cache's
  info, so the window's thread never asks the database.

### 6.3 File types and the media pane

- The types: WIC's decoders as WIC lists them (`IWICImagingFactory.CreateComponentEnumerator`); the registry lists
  only the decoders added to Windows (here the RAW and JPEG XL ones), not the built-in ones. Videos: Media
  Foundation's byte stream handlers, sound-only types left out.
- `src/web/media.js` wraps the frame's functions instead of editing them: `ListView.passes` (folders and media only;
  a RAW with a JPEG or PNG of the same name hidden), `take` (a JPEG come after its RAW), `makeView` (the panes' shapes: a tree of names, a child of files and folders in Grid), `setPaneView` (Details kept as
  chosen), `paneMenu` (no Shape; Show folders; no preview of the folders pane), `showGlobal` and `globalPane` (the
  preview not following the folders pane),
  `renderThumbs` (the marks), `post` (copy, cut, drag and delete of a JPEG take its RAW), `execute` (full screen).
  `execute` is wrapped after every script has run: a pane's own page (viewpage.js) sets its own after media.js.
- Renaming a JPEG renames its RAW through the frame's own setting renameCompanions.
- The stack: `renderThumbs` (media.js) marks a JPEG with its RAW (`stacked`), takes 7 px [chosen, not measured] off
  its picture, and media.css draws a gap and a second sheet behind it with `drop-shadow`, which follows the picture's
  own shape (a fitted picture is letterboxed in its box). In every thumbnail layout. Tried in the test copy on a JPEG
  with a RAW beside it.

### 6.4 Full screen

- A window without a border over the owner's monitor, one per main window, hidden in between; its page is
  `web/fullscreen.html`. The picture shows from the store's 384 px thumbnail at once, then the full one; the items
  either side are loaded ahead by the browser.
- Types the browser shows (JPEG, PNG, GIF, WebP, AVIF, BMP, MP4, WebM, MOV) are served as the file, with ranges for
  video; others (HEIC, TIFF, RAW) are decoded by Windows at the screen's size.
- Z switches the size mode and keeps it as the setting fullScreenSize; Esc, Enter or a double click closes it, and the
  pane's cursor goes to the item shown last.

### 6.5 Nothing waits

- The stall watch's limit is 250 ms (chosen in the build); stalls go to `State\stalls.log`. Opening and closing full
  screen and showing the test folder logged none.

### 6.6 Tests

- Unit (`MediaStoreTests`, `MediaTypesTests`, `MediaServerTests`): read once and found again without reading; read
  again after a change; a rename told by the watcher; a file moved out of sight found by its fingerprint; gone entries
  after the grace time; the central store trimmed, longest unused first; a store in each folder (hidden, names only,
  never WAL); a folder store that cannot be written falling back; a leftover store read with Central set, copied, the
  file unchanged; a stale entry passed over; property values kept, a missing one too; the memory cache; the types; the
  URLs.
- `dotnet test`: everything passes except Foldex's own `FolderSizesTests.WhatARecordTakes`, which measures memory and
  fails only in the full parallel run; alone it passes.
- In the test copy (driven over CDP, port 9334): a folder of JPEGs, a PNG, a GIF, an MP4, a fake RAW with a JPEG of
  its name and a text file: the text file and the RAW not shown, the JPEG with a RAW mark, the video with its
  duration, thumbnails from the store by URL; full screen in each size mode, Right, the video playing, Esc with the
  cursor on the item shown last; Settings > Media with the store's status.

### 6.7 The window's keys and the preview

- Esc twice: `src/web/media.js`, in every page of the window (its own and its panes'); "quick" is within 500 ms
  [chosen, not measured]. An Esc another handler took (prevented) does not count. The window closes through
  `MediaOps` (`closeWindow`). A pane's own page hands Esc to the window as its action (clear the filter) and counts
  it handled there, so the window counts such an Esc that found no filter (`runAction` from a page, wrapped in
  `media.js`). Tried in the test copy, the keys sent into the files pane's own page: one Esc left it open, two closed
  it. (The first check sent them to the window's page only, which is why it passed while the user's did not.)
- Alt+F4: Windows' preview handlers run in `prevhost.exe` and pass Imostra only the keys of the table it hands them
  (`Shell/PreviewHost.cs`, `PreviewFrame`, marked `Imostra:`), which held only Esc; Alt+F4 is in it now and closes the
  preview's window (the main window, or a floating preview's). [Not yet checked with real keys: the test copy is
  driven over CDP, which does not go through Windows' keyboard.]
- The preview back as it was: `app.js` (`closePane`, `globalPane`, marked `Imostra:`) keeps the global preview's and
  Info pane's place in the window's `paneHomes`, as the one-of-a-kind panes do. Tried in the test copy: floated, closed
  with Alt+P, opened again at the same bounds; docked at the bottom, closed, opened again at the bottom.
- Views: `media.js` wraps the action (enabled, its list and its run) to the active pane being a files pane. The
  frame's ribbon never greyed a drop-down button and opened an empty list: `ribbon.js` (marked `Imostra:`) greys a
  drop-down-only button whose action is off and opens no empty list; Views is the only drop-down-only action with an
  enabled check. Tried in the test copy with real clicks: the tree active, greyed and no menu; the files pane active,
  the menu.
- Enter in the folders pane: `media.js` marks the tree's `item.execute` (`enterChild`), which the tree's own page
  hands on to the window's page; there `execute` takes the first pane of images following the tree and runs it on
  that pane's focused item. Tried in the test copy: Enter in the tree's page opened the pane's focused picture full
  screen, with that pane's pictures.
- The preview on the focus: `media.js` (`previewFollow`, on the reading ahead's tick) shows the focus of the pane of
  images when it differs, unless that pane is active and something is shown (the frame does that, after followDelay).
  Tried in the test copy: at start the focused picture; the focus moved with the folders pane active; the folder
  changed and back.
- The preview's picture zoom: `previewpane.js` (marked `Imostra:`): fitted at first, the true percentage (the
  picture's own pixels; for a HEIC or RAW, whose preview is Windows' smaller picture, the host sends its own size,
  `MainForm`), +, -, the wheel around the mouse, Ctrl+plus / minus / 0, 1% to 50000%, Fit (four corner arrows).
  Docked, the page has no bar; it tells the window its controls, which `app.js` (`PreviewView.headTools`) draws in the
  pane's head. A native viewer keeps the bar (it lies under it). Tried in the test copy: 57% fitted, + to 63%, Fit,
  the wheel, the head's buttons.
- Space: `media.js` sends a Space that nothing took (no typing, no text box, no menu) from a pane's page to the
  window (`previewPlayPause`), which tells the preview showing a video (`playPause`, `previewpane.js`, marked). The
  browser lets a video start only after a click in its own page, so the WebView2 environment allows playing without
  one (`--autoplay-policy=no-user-gesture-required`, `AppHost.cs`, marked); nothing plays by itself (the preview's
  player does not autoplay). Space no longer scrolls a pane a page down (the browser's default). Tried in the test
  copy: Space in the files pane started the video, Space in the folders pane paused it.
