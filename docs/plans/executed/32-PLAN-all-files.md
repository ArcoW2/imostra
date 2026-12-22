# Plan 32: Showing all files

Status: executed; see Status and As built.

- 2026-12-22: draft.
- 2026-12-22: executed.

Builds on the frame's Hidden items (`src/web/frame/actions.js` `hidden.toggle`, Foldex: a pane's own choice kept
with the pane) and plan 23 3.3 (the file types list: which extensions a pane shows). The toggle is for list
panes, docked or floating.

## 1. What the plan is about

A pane shows only what Imostra can show: folders and media files (`src/web/media.js`, `ListView.prototype.passes`:
`!!mediaKind(x.name)`). Other files are listed by the host but not shown. So a folder that looks empty may still hold
documents, a `.mid`, a `.txt` or a program's leftovers, and the user cannot tell from Imostra whether the folder can
be removed.

## 2. The solution, in brief

A toggle **All files**, a small button under Hidden in the Home tab's Filter group (Ctrl+Shift+H): the active
pane's own choice, off until set, kept with the pane; no setting. On, the pane shows every file of the folder, also
one Imostra cannot show (with its Windows icon) and one whose type the file types list hides. Files behind a stack's
face stay in their stack; full screen and the slideshow still take media files only, and Enter on another file
starts it in its program, as now.

## Status

### Built

| Part | What | Reference |
|---|---|---|
| Filter | `passes` lets every file through that is not behind a stack's face when the pane shows all files (`media.js`) | 3.1; 6.1 |
| Toggle | the action `files.all`, a small button under Hidden in Home > Filter, Ctrl+Shift+H, kept with the pane | 3.2; 6.1 |
| Tests | tried in the running app over CDP; no unit test | 3.4; 6.2 |

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|

## 3. Details

### 3.1 The filter

`passes` (media.js) keeps an item when it is a folder, a media server's item, or a media file not behind a stack's
face and of a type the file types list shows. With All files on, every file passes that is not behind a stack's
face: one with no media kind, and one whose type the file types list hides (the point is to see what is in the
folder). A file behind a stack's face (a RAW behind its JPEG, a sidecar) stays behind it: it is not lost, it is in its stack, and
"Show individual images" shows it. Hidden and system files still follow Hidden items.

### 3.2 The toggle

- Action `files.all`, title "All files", hint "every file in the active pane, also those Imostra cannot show (its own
  choice, off until set)", checked when the active pane shows all files, enabled for list panes.
- Kept per pane as `layout.pane(id).allFiles` (as `hidden`), so it is saved with the layout and the pane's page gets
  it; changing it filters the pane again without reading the folder (`searchChanged`). No setting: every pane starts
  without it.
- Ribbon: Home > Filter, a small button stacked under the large Hidden button, with an icon of its own. Key:
  Ctrl+Shift+H (free in keys.json).

### 3.3 Elsewhere

- A file Imostra cannot show gets no thumbnail of its own: its Windows icon, as a folder's.
- The preview pane shows such a file with the frame's viewers (text, hex, properties), as it can already.
- Full screen, the slideshow and the map take media files only (media.js `execute` filters by kind): unchanged.
- The status line's count counts what is shown.

### 3.4 Tests

- Page: a pane over a folder with `a.jpg` and `b.txt`: off, `a.jpg` only; on, both; a JPEG's RAW stays behind it.
- A file whose type the file types list hides shows with the toggle on; a RAW behind its JPEG stays behind it.

## 4. Open questions

None.

## 5. (not used)

## 6. As built

### 6.1 How

- `src/web/media.js`: `paneAllFiles(id)` and `setPaneAllFiles(id, on)` (the choice as `layout.pane(id).allFiles`, left
  out of the layout when off; the pane filtered again by `searchChanged`, then `tellLayout`). `passes` returns the
  all-files test before the media one: a folder, "..", or any file not behind a stack's face.
- `src/web/frame/actions.js`: the action `files.all`, marked `// Imostra:`; enabled for a list pane only.
- `src/defaults/ribbon.json`: `{ "action": "files.all", "label": "All files", "stack": true }` after Hidden in Home >
  Filter, so the ribbon model puts it under the large Hidden button. `src/web/frame/ribbonicons.js`: its icon, three
  sheets one behind the other (`// Imostra:`). `src/defaults/keys.json`: Ctrl+Shift+H.

### 6.2 Tested

In the running app over CDP (the test copy, scratchpad `allfiles.ps1`), on the repository's own folder: off, the pane
showed `.claude,docs,src,tests,tools`; on, also `.gitattributes,.gitignore,CLAUDE.md,Imostra.sln,LICENSE,README.md`;
off again, as before. The button rendered as `rb-btn rb-small` with the hint "All files (Ctrl+Shift+H)", and the
action's `checked` was true while on. No unit test: `passes` needs a pane's page with its layout; the ribbon model's
stacking is covered by its own tests.
