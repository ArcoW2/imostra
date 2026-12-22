# Plan 32: Showing all files

Status: not started; see Status.

- 2026-12-22: draft.

Builds on the frame's Hidden items (`src/web/frame/actions.js` `hidden.toggle`, Foldex: a pane's own choice, else
the setting `showHidden`) and plan 23 3.3 (the file types list: which extensions a pane shows). The toggle is for list
panes, docked or floating.

## 1. What the plan is about

A pane shows only what Imostra can show: folders and media files (`src/web/media.js`, `ListView.prototype.passes`:
`!!mediaKind(x.name)`). Other files are listed by the host but not shown. So a folder that looks empty may still hold
documents, a `.mid`, a `.txt` or a program's leftovers, and the user cannot tell from Imostra whether the folder can
be removed.

## 2. The solution, in brief

A toggle **All files** (View, beside Hidden items, Ctrl+Shift+H), as Hidden items works: the active pane's own
choice, else a setting `showAllFiles` (off) for the others. On, the pane shows every file of the folder, a file
Imostra cannot show with its Windows icon. Stacks, sidecars behind their picture and the file types list's choices
stay as they are; full screen and the slideshow still take media files only, and Enter on another file starts it in
its program, as now.

## Status

### Built

| Part | What | Reference |
|---|---|---|
### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Filter | `passes` lets every file through when the pane shows all files | -- | 3.1 |
| Toggle | the action `files.all`, its ribbon button and key, the pane's choice kept with the pane | -- | 3.2 |
| Setting | `showAllFiles`, for panes without a choice of their own | -- | 3.2 |
| Tests | a folder with a media file and a text file, shown with the toggle off and on | Filter | 3.4 |

## 3. Details

### 3.1 The filter

`passes` (media.js) keeps an item when it is a folder, a media server's item, or a media file not behind a stack's
face and of a type the file types list shows. With All files on, a file with no media kind passes too. A file
behind a stack's face (a RAW behind its JPEG, a sidecar) stays behind it: it is not lost, it is in its stack, and
"Show individual images" shows it. Hidden and system files still follow Hidden items.

### 3.2 The toggle

- Action `files.all`, title "All files", hint "every file in the active pane, also those Imostra cannot show (its own
  choice; the setting is for the others)", checked when the active pane shows all files, enabled for list panes.
- Kept per pane as `layout.pane(id).allFiles` (as `hidden`), so it is saved with the layout and the pane's page gets
  it; changing it filters the pane again without reading the folder (`searchChanged`).
- Ribbon: View, next to Hidden items, with an icon of its own. Key: Ctrl+Shift+H (free in keys.json).
- Setting `showAllFiles` (Panes), off by default.

### 3.3 Elsewhere

- A file Imostra cannot show gets no thumbnail of its own: its Windows icon, as a folder's.
- The preview pane shows such a file with the frame's viewers (text, hex, properties), as it can already.
- Full screen, the slideshow and the map take media files only (media.js `execute` filters by kind): unchanged.
- The status line's count counts what is shown.

### 3.4 Tests

- Page: a pane over a folder with `a.jpg` and `b.txt`: off, `a.jpg` only; on, both; a JPEG's RAW stays behind it.
- The setting: a pane without its own choice follows `showAllFiles`.

## 4. Open questions

None.

## 5. (not used)
