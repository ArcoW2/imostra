# Plan 13: Rotating pictures from the panes

Status: not started; see Status.

- 2026-11-29: draft.

Builds on plan 11 (writing a file's properties through Windows' property system, keeping its dates:
`src/Media/InfoEdit.cs`, the setting infoKeepDates) and plan 01 (the media store and thumbnails, full screen, the
preview).

## 1. What the plan is about

A picture that stands on its side can only be turned in another program. Wanted: buttons in the ribbon's Home tab,
in an Edit group, that rotate the pictures selected in the active pane a quarter turn left or right, without opening
them.

## 2. The solution, in brief

A new group Edit in the Home tab, after Organize, holds Rotate left and Rotate right. Each works on the selected
items of the active pane that are pictures (the focused item when nothing is selected), in the background. A picture
is turned by changing its orientation (EXIF's Orientation, Windows' `System.Photo.Orientation`) through Windows'
property system, as plan 11 writes properties: the pixels stay as they are, nothing is decoded or encoded again, so
nothing is lost. The file's dates are kept as plan 11's setting says. The thumbnails, the media store, the preview
and full screen show the new orientation at once. A file Windows cannot turn this way is left as it is and named in
the status line.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Ribbon | Home > Edit: Rotate left, Rotate right, with icons | -- | 3.1 |
| Actions | rotate.left, rotate.right on the selected pictures; keys | Open question 3 | 3.2 |
| Rotating | the orientation written through the property system, off the window's thread, dates kept | Open questions 1, 2 | 3.3 |
| Following | thumbnails, media store, read-ahead, preview, full screen show the new orientation | Rotating | 3.4 |
| Full screen | the same keys in full screen | Open question 4 | 3.5 |
| Tests | unit and test copy | Rotating | 3.6 |

## 3. Details

### 3.1 The ribbon

- The Home tab has no Edit group yet: its groups are Clipboard, Organize, Open, Find, Go, Filter and Show
  (`src/defaults/ribbon.json`). The plan adds a group Edit after Organize, with Rotate left and Rotate right as two
  small buttons stacked (as Organize's New folder and Rename). A ribbon of your own (Customize) gets them through the
  ribbon's change mode, as any button.
- Icons in `src/web/frame/ribbonicons.js` (marked `Imostra:`), drawn as the others: a sheet with a curved arrow,
  turning left or right.
- Foldex has no rotation (no action, no icon; checked in `..\foldex\src`). The group, the actions and the icons are
  Imostra's own, marked where they are in frame files (`ribbon.json`, `actions.js`, `ribbonicons.js`).

### 3.2 The actions

- `rotate.left` and `rotate.right` in `src/web/frame/actions.js` (marked), their work in Imostra's own page code
  (`src/web/media.js`), as `map.open` is.
- They work on the **selected** items of the active pane (several at once); with nothing selected, on the focused
  item, as other actions for several items do (`selectedIds`). Folders and files that are no pictures are left out.
  Enabled when at least one picture is in that set.
- Keys: open question 3. `Ctrl+R` is already Fit name column (`columns.fitName`, `src/defaults/keys.json`); `Ctrl+L`,
  `Ctrl+,` and `Ctrl+.` are free.
- Many pictures: done one after another in the background; the status line says how far it is and, at the end, how
  many were turned and which could not be.

### 3.3 Rotating

- The host turns a picture by changing its orientation: it reads `System.Photo.Orientation` (EXIF values 1 to 8: the
  four turns, each also mirrored), works out the value a quarter turn further (a mirrored picture stays mirrored),
  and writes it through the file's property store in one commit (plan 11's `InfoEdit`, on an STA thread of its own,
  never the window's thread). A picture without an orientation counts as 1 (upright).
- Nothing is decoded or encoded again: no loss, and Imostra writes no format itself (Windows' handlers only, as plan
  11 3.7).
- Which types Windows can turn this way: those whose property handler can write `System.Photo.Orientation`, asked
  per file (`IsPropertyWritable`, as plan 11 3.2). JPEG `[not yet checked]`, TIFF `[not yet checked]`, PNG, HEIC and
  RAW `[not yet checked]`. A file that cannot (no handler that writes it, read-only, in use) stays as it is.
- Rewriting the pixels instead (open question 1) would turn the picture for every program, also those that ignore
  the orientation tag, but needs an encoder: lossless for a JPEG only when its size is a multiple of its block size
  `[not yet checked]`, and Windows has no lossless JPEG transform in WIC `[not yet checked]`.
- The dates: kept as plan 11's setting infoKeepDates says (open question 2).

### 3.4 What follows

- The media store: the file's entry is dropped (`Library.InfoWritten`, as plan 11's Save), so its thumbnail is made
  again and its values read again. Read-ahead lets go of the picture (`Preload.Forget`, in the same call).
- The panes: with the dates kept, the file's size and date may be the same as before, so neither the page's
  thumbnail stamp (`thumbStamp` in `src/web/frame/thumbs.js`: size and date) nor the host's thumbnail address (its
  date, `MediaServer.ThumbUrl`, cached by the browser as immutable) would change. The host tells every window which
  files turned; the pages drop those thumbnails (`thumbStore`) and ask again, with an address that carries a turn
  count or the orientation, so the browser does not show the old one.
- Thumbnails and pictures follow the tag: Windows' thumbnails apply the orientation `[not yet checked]`; the browser
  turns a JPEG by its EXIF orientation by default (CSS `image-orientation: from-image`); the host's screen-sized
  picture of a HEIC or RAW `[not yet checked]`.
- The preview and full screen showing a picture that turned: shown again.

### 3.5 Full screen

- The same turn in full screen, on the picture shown (open question 4). R and L are free there (`fullscreen.js` uses
  I, M, P, Z, Space, the digits, + and -).
- While plan 11's information panel has changes not saved, a turn waits for them: they are saved or discarded first
  (its question), as stepping does.

### 3.6 Tests

- Unit: the orientation a quarter turn left and right from each of the eight values; a JPEG made in the test turned
  four times right is back at 1; its dates kept with the setting on.
- Host: a file that cannot be turned (read-only): named, nothing changed.
- In the test copy over CDP: three pictures selected and turned right: their thumbnails show them turned, also with
  the dates kept; the preview and full screen show the turn; a folder and a text file in the selection are left out.

## 4. Open questions

1. Turn by the orientation tag only (lossless, fast, but a program that ignores the tag shows the picture as before),
   or rewrite the pixels (every program sees it turned, but a re-encode, which Imostra avoids)?
2. Keep the files' dates when turning: as plan 11's setting infoKeepDates (one setting for both), a setting of its
   own, or always let the turn change the modified date?
3. Keys for Rotate left and Rotate right in the panes: none (ribbon only), `Ctrl+L` / `Ctrl+.`-like free pairs, or
   others you prefer?
4. Full screen: turn the picture shown with keys too (L and R are free there), or only from the panes?
5. Also Flip horizontal / vertical in the same group (the orientation tag can hold those too), or only the two
   turns?

## 5. (not used)
