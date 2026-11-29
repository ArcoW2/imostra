# Plan 13: Rotating and flipping pictures from the panes

Status: not started; see Status.

- 2026-11-29: draft.

Builds on plan 11 (writing a file's properties through Windows' property system, keeping its dates:
`src/Media/InfoEdit.cs`, the setting infoKeepDates) and plan 01 (the media store and thumbnails, full screen, the
preview).

## 1. What the plan is about

A picture that stands on its side or upside down can only be turned in another program. And a picture whose
orientation tag says it is turned looks right in Imostra and Explorer, but wrong in programs that ignore the tag.
Wanted: buttons in the ribbon's Home tab, in an Edit group, and keys, that turn or flip the selected pictures, and one
that makes the pixels match the tag, all without losing anything of the picture.

## 2. The solution, in brief

A new group Edit in the Home tab, after Organize, holds Rotate left, Rotate right, Rotate 180, Flip horizontal, Flip
vertical and Correct orientation. Each works on the selected pictures of the active pane (the focused one when nothing
is selected), in the background; the keys are chords: Ctrl+E then L, R, U, H or V, and also Ctrl+R then L, R or U and
Ctrl+F then H or V; full screen takes the same keys for the picture shown. A turn or flip moves the pixels losslessly
and sets the orientation tag to normal; Correct orientation turns the pixels of a picture whose tag says it is turned
so they match, and sets the tag to normal, so programs that ignore the tag show it right. The files' dates are kept. A
file that cannot be turned without loss is left as it is and named in the status line. The thumbnails, the media
store, the preview and full screen show the result at once.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Ribbon | Home > Edit: the six buttons, with icons | -- | 3.1 |
| Actions | rotate.left / right / 180, flip.horizontal / vertical, orientation.correct on the selected pictures | -- | 3.2 |
| Keys | the chords Ctrl+E, ...; Ctrl+R, ...; Ctrl+F, ... | Open question 1 | 3.3 |
| Lossless JPEG | the pixels of a JPEG turned or flipped without loss; its partial edge blocks | Open questions 2, 3 | 3.4 |
| Other types | PNG, TIFF, BMP turned through WIC with the same pixels; HEIC, RAW and others refused | Open question 4 | 3.5 |
| Correct orientation | the pixels turned to match the tag, the tag set to normal | Lossless JPEG | 3.6 |
| Following | thumbnails, media store, read-ahead, preview, full screen show the result | Lossless JPEG | 3.7 |
| Full screen | the same chords for the picture shown | Keys | 3.8 |
| Tests | unit and test copy | all | 3.9 |

## 3. Details

### 3.1 The ribbon

- The Home tab has no Edit group yet: its groups are Clipboard, Organize, Open, Find, Go, Filter and Show
  (`src/defaults/ribbon.json`). A group Edit comes after Organize: Rotate left and Rotate right as a pair stacked,
  Rotate 180 under them, Flip horizontal and Flip vertical stacked, and Correct orientation. A ribbon of your own
  (Customize) gets them through the ribbon's change mode, as any button.
- Icons in `src/web/frame/ribbonicons.js` (marked `Imostra:`), drawn as the others: a sheet with a curved arrow
  (left, right, half round), a sheet with its mirror line (across, down), and a sheet set upright for Correct
  orientation.
- Foldex has no rotation (no action, no icon; checked in `..\foldex\src`). The group, the actions and the icons are
  Imostra's own, marked where they are in frame files (`ribbon.json`, `actions.js`, `ribbonicons.js`).

### 3.2 The actions

- `rotate.left`, `rotate.right`, `rotate.180`, `flip.horizontal`, `flip.vertical` and `orientation.correct` in
  `src/web/frame/actions.js` (marked), their work in Imostra's own page code (`src/web/media.js`), as `map.open` is.
- They work on the **selected** items of the active pane (several at once); with nothing selected, on the focused
  item, as other actions for several items do (`selectedIds`). Folders and files that are no pictures are left out.
  Enabled when at least one picture is in that set.
- Many pictures: done one after another in the background, off the window's thread (the host, an STA thread of its
  own). The status line says how far it is and, at the end, how many were done and which could not be.
- The files' dates (created and modified) are kept: read before, set back after the write, as plan 11's Save does.

### 3.3 The keys

- Imostra's keys have chords already (the frame's, from Foldex: `src/web/frame/keys.js`, `src/Frame/KeysFile.cs`;
  keys.json writes one as "Ctrl+K, K"). The first key waits for the second without a time limit, the status line
  shows it ("Ctrl+E, ..."), Esc drops it; the second key never types.
- The chords: Ctrl+E, L rotate left; Ctrl+E, R rotate right; Ctrl+E, U rotate 180; Ctrl+E, H flip horizontal;
  Ctrl+E, V flip vertical. Also Ctrl+R, L / R / U and Ctrl+F, H / V for the same.
- Ctrl+E is free (`src/defaults/keys.json`). Ctrl+R is Fit name column (`columns.fitName`) and Ctrl+F is Find
  (`find`): a key that starts a chord no longer works alone in the frame (`keys.prefixes`). Open question 1.
- Correct orientation has no key (none was asked); one can be set in your keys.json.

### 3.4 Lossless JPEG

- A JPEG is turned or flipped in its compressed blocks, not decoded and encoded again: nothing of the picture is
  lost. What Windows offers for this: `[not yet checked]`. WIC's JPEG encoder encodes again (lossy); a decoder's
  `IWICBitmapSourceTransform` only turns what it decodes. Whether Windows has a lossless JPEG transform Imostra can
  call (as Explorer's or Photos' Rotate may use) is the first thing to check; open question 2 for the case it has
  none.
- A JPEG whose width or height is not a whole number of its blocks (8 or 16 pixels, by its sampling) cannot be turned
  fully losslessly: the partial blocks at the right and bottom edge would land at the left or top. Open question 3.
- After the turn the orientation tag is set to normal (1), the picture's other metadata (EXIF, XMP, GPS, the thumbnail
  in its EXIF, turned too `[not yet checked]`) kept.

### 3.5 Other types

- PNG, TIFF, BMP: lossless by nature. Decoded through WIC, turned (`IWICBitmapFlipRotator`), encoded again through
  WIC with the same pixel format: the same pixels, turned. Their metadata carried over through WIC's metadata
  `[not yet checked]` per format.
- HEIC, WebP, AVIF: encoding again loses quality: refused, named in the status line (open question 4).
- RAW: Windows cannot write a RAW's pixels: refused, named.
- GIF: an animated one has several frames: refused `[not yet checked]` whether WIC keeps an animation.

### 3.6 Correct orientation

- For each selected picture whose orientation tag is not normal (`System.Photo.Orientation`, EXIF values 2 to 8:
  turned, mirrored, or both): its pixels turned and flipped as the tag says (3.4, 3.5), and the tag set to normal.
  It then looks the same in Imostra and Explorer as before, and right in programs that ignore the tag.
- A picture with a normal tag (or none) is left as it is. A type that cannot be turned losslessly: refused, named.

### 3.7 What follows

- Imostra's thumbnails come from Windows (`Thumbnails.Make`, the shell's thumbnail of the file), which shows a
  picture as its orientation tag says `[not yet checked]` on this machine; the browser turns a JPEG by its tag too
  (CSS `image-orientation: from-image`, Chromium's default). After a turn the tag is normal and the pixels turned, so
  both show the result.
- The media store: the file's entry is dropped (`Library.InfoWritten`, as plan 11's Save), so its thumbnail is made
  again and its values read again. Read-ahead lets go of the picture (`Preload.Forget`, in the same call).
- The panes: with the dates kept, a turned file may keep its size and date, so neither the page's thumbnail stamp
  (`thumbStamp` in `src/web/frame/thumbs.js`: size and date) nor the host's thumbnail address (its date,
  `MediaServer.ThumbUrl`, cached by the browser as immutable) would change. The host tells every window which files
  changed; the pages drop those thumbnails (`thumbStore`) and ask again, with an address that carries a change count,
  so the browser does not show the old one.
- The preview and full screen showing a picture that changed: shown again.

### 3.8 Full screen

- The same chords in full screen, on the picture shown: Ctrl+E then L, R, U, H or V, Ctrl+R then L, R or U, Ctrl+F
  then H or V. Full screen has its own keys (`fullscreen.js`), without chords so far: it gets the same chord handling
  (the first key waits, a note says "Ctrl+E, ...", Esc drops it). Ctrl+E, Ctrl+R and Ctrl+F are free there.
- While plan 11's information panel has changes not saved, a turn waits for them: they are saved or discarded first
  (its question), as stepping does.
- After the turn the picture shown is shown again, at the same size mode.

### 3.9 Tests

- Unit: each operation on a small JPEG whose size is a whole number of blocks: its pixels compared with the turned
  original, the orientation tag normal after, its dates kept; Correct orientation on each of the tags 2 to 8; a PNG
  turned: the same pixels; a HEIC and a RAW refused, unchanged.
- Host: a read-only file: named, unchanged; a JPEG with partial edge blocks as open question 3 decides.
- In the test copy over CDP: three pictures selected and turned right by the button and by Ctrl+E, R: their
  thumbnails show them turned, also with the dates kept; the preview and full screen show the turn; Ctrl+E, U in full
  screen; a folder and a text file in the selection are left out.

## 4. Open questions

1. Ctrl+R (Fit name column) and Ctrl+F (Find) cannot start chords and still work alone: the frame makes a chord's
   first key wait. Which way: (a) Find and Fit name column move to other keys you choose (F3 is Pane preview in a
   window, Ctrl+Shift+R is Fit all columns; Ctrl+E alone is free); (b) only the Ctrl+E chords, Ctrl+R and Ctrl+F
   keep what they do; or (c) the frame lets a key be both: alone it runs when no second key follows within a time
   (`[not yet checked]` ms, a setting), which delays Find and Fit name column by that time. Proposal: (b).
2. If Windows has no lossless JPEG transform Imostra can call: bundle one (libjpeg-turbo's lossless transform, a
   library of its own, the one exception to "Windows' handlers only"), or leave JPEGs as Windows can do them (refused
   until then)?
3. A JPEG whose size is not a whole number of blocks: refuse it (named, unchanged), drop the partial edge (a few
   pixels at the right or bottom edge go, the rest lossless), or ask each time?
4. HEIC, WebP and AVIF: refuse them (as proposed), or turn them by the orientation tag only (lossless, but programs
   that ignore the tag show them as before)?

## 5. (not used)
