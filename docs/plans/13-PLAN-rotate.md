# Plan 13: Rotating and flipping pictures from the panes

Status: not started; see Status.

- 2026-11-29: draft.

Builds on plan 11 (writing a file's properties through Windows' property system, keeping its dates:
`src/Media/InfoEdit.cs`) and plan 01 (the media store and thumbnails, full screen, the preview).

## 1. What the plan is about

A picture that stands on its side or upside down can only be turned in another program. And a picture whose
orientation tag says it is turned looks right in Imostra and Explorer, but wrong in programs that ignore the tag.
Wanted: buttons in the ribbon's Home tab, in an Edit group, and keys, that turn or flip the selected pictures, and one
that makes the pixels match the tag, all without losing anything of the picture.

## 2. The solution, in brief

A new group Edit in the Home tab, after Organize, holds Rotate left, Rotate right, Rotate 180, Flip horizontal, Flip
vertical and Correct orientation. Each works on the selected pictures of the active pane (the focused one when nothing
is selected), in the background; the keys are the chords Ctrl+E then L, R, U, H or V (E for edit), in the panes and in
full screen. Only lossless: a turn or flip moves a JPEG's compressed blocks or a PNG's, TIFF's or BMP's exact pixels,
then sets the orientation tag to normal; what cannot be done without loss is refused and named in the status line,
never done lossy. A JPEG whose sides are not whole blocks cannot have its partial edge blocks turned for some turns:
a setting says whether such a turn is refused, asked about, or done by dropping those few edge pixels. A RAW's pixels are never touched: only its orientation tag changes, when Windows can write it.
Correct orientation turns the pixels of a picture whose tag says it is turned so they match, and sets the tag to
normal. The files' dates are kept. The thumbnails, the media store, the preview and full screen show the result at
once.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Ribbon | Home > Edit: the six buttons, with icons | -- | 3.1 |
| Actions | rotate.left / right / 180, flip.horizontal / vertical, orientation.correct on the selected pictures | -- | 3.2 |
| Keys | the chords Ctrl+E, L / R / U / H / V in the panes | -- | 3.3 |
| Lossless JPEG | a JPEG's blocks turned or flipped: Windows' way if it has one, else Imostra's own | -- | 3.4 |
| Partial edge blocks | a JPEG whose sides are not whole blocks: the setting Refuse, Ask, Drop the edge | Lossless JPEG | 3.5 |
| Other types | PNG, TIFF, BMP with the same pixels; RAW, HEIC, WebP, AVIF by the tag only; the rest refused | -- | 3.6 |
| Correct orientation | the pixels turned to match the tag, the tag set to normal | Lossless JPEG | 3.7 |
| Following | thumbnails, media store, read-ahead, preview, full screen show the result | Lossless JPEG | 3.8 |
| Full screen | the same chords for the picture shown | Keys | 3.9 |
| Tests | unit and test copy | all | 3.10 |

## 3. Details

### 3.1 The ribbon

- The Home tab has no Edit group yet: its groups are Clipboard, Organize, Open, Find, Go, Filter and Show
  (`src/defaults/ribbon.json`). A group Edit comes after Organize: Rotate left and Rotate right stacked, Rotate 180
  under them, Flip horizontal and Flip vertical stacked, and Correct orientation. A ribbon of your own (Customize)
  gets them through the ribbon's change mode, as any button.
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
  own). The status line says how far it is and, at the end, how many were done and which were refused, each with its
  reason.
- The files' dates (created and modified) are kept: read before, set back after the write, as plan 11's Save does.
- A file is written to a new file beside it first and put in its place only when the write succeeded, so a failure
  leaves the original as it was.

### 3.3 The keys

- Imostra's keys have chords already (the frame's, from Foldex: `src/web/frame/keys.js`, `src/Frame/KeysFile.cs`;
  keys.json writes one as "Ctrl+K, K"). The first key waits for the second without a time limit, the status line
  shows it ("Ctrl+E, ..."), Esc drops it; the second key never types.
- Ctrl+E starts the edit chords (Ctrl+E is free, `src/defaults/keys.json`): Ctrl+E, L rotate left; Ctrl+E, R rotate
  right; Ctrl+E, U rotate 180 (upside down); Ctrl+E, H flip horizontal; Ctrl+E, V flip vertical. Ctrl+R (Fit name
  column) and Ctrl+F (Find) keep what they do.
- Correct orientation has no key; one can be set in your keys.json.

### 3.4 Lossless JPEG

- A JPEG is turned or flipped in its compressed blocks, not decoded and encoded again: nothing of the picture is
  lost. A turn or flip that cannot be done that way is refused, never done lossy.
- What Windows offers: WIC's flip-and-rotate (`IWICBitmapFlipRotator`, `IWICBitmapSourceTransform`) works on decoded
  pixels, so encoding them again would be lossy. WIC's JPEG encoder has a `BitmapTransform` encoder option
  (`WICBitmapTransformOptions`), which .NET's `JpegBitmapEncoder` sets for its Rotation and Flip properties; whether
  it turns a frame from the JPEG decoder in its compressed blocks, without encoding it again, is `[not yet checked]`
  (Microsoft's JPEG format overview does not say so; JPEG XR's encoder documents such a compressed-domain transform).
  The first step of the build checks it: a JPEG turned that way and back four times must decode to exactly the same
  pixels and keep its size class.
- Where Windows has no lossless way, Imostra brings its own: libjpeg-turbo's lossless transform (its `transupp` code,
  as `jpegtran` and its TurboJPEG `tjTransform` use), bundled as a native library. That is the one exception to
  "Windows' handlers only" (plan 11 3.7): lossless turning is a format operation Windows does not offer, and the user
  asked for lossless only. The library only moves blocks; it never encodes pixels.
- After the turn the orientation tag is set to normal (1). The picture's other metadata (EXIF, XMP, GPS, the comment,
  its rating) is kept; the small thumbnail inside its EXIF is made again or dropped `[not yet checked]` which.

### 3.5 Partial edge blocks

- A JPEG is stored in blocks (MCUs) of 8 or 16 pixels a side, by its colour sampling. Camera pictures nearly always
  have sides that are whole blocks (the JPEGs on the test stick, 3264 x 2176: 204 x 136 blocks of 16), so the problem
  rarely shows.
- A picture whose width or height is not a whole number of blocks has partial blocks at its right or bottom edge.
  They cannot be moved like the others: flipping horizontally, rotating 180 and rotating left are imperfect when the
  right edge has partial blocks; flipping vertically, rotating 180 and rotating right are imperfect when the bottom
  edge has them (libjpeg-turbo's `jpegtran` manual and `transupp`).
- What lossless tools do: `jpegtran` by default leaves the partial blocks where they are (the edge looks wrong),
  `-perfect` refuses the transform, `-trim` drops the partial blocks (up to 15 pixels go from one edge; not
  reversible). FastStone: a review says it drops the partial blocks as IrfanView does `[not yet checked]` from
  FastStone's own documentation, and which edge loses them differs between programs.
- Turns that are perfect for a file always go: a picture with partial blocks only at the bottom can be flipped
  horizontally. For a turn that would be imperfect for that file, the setting **jpegPartialEdge** (Settings > Media,
  "JPEG sides that are not whole blocks") decides:
  - **Refuse**: the file is left as it is and named in the status line with the reason ("its width is not a whole
    number of 16-pixel blocks").
  - **Ask** (proposed default; the user named the three choices, not the default): one question for all such files
    of the action, before any of them is turned, listing each file with how many pixels would go from which edge
    ("IMG_0012.jpg: 7 pixels from the right edge"), with Drop the edges, Skip these and Cancel. One question for the
    whole action, not one per file: pictures turned together mostly come from one camera and share their size, so a
    question per file would ask the same thing many times.
  - **Drop the edge**: done without asking. The whole blocks are turned losslessly and the partial edge rows or
    columns are dropped (as `jpegtran -trim`: fewer than one block, at most 15 pixels, from one edge); never encoded
    again. The status line names each file and what went.
- The warning in each case says what goes and that the rest stays lossless; a trimmed picture is not turned back to
  its old size by the opposite turn (the dropped pixels are gone).
- Sources for 3.4 and 3.5: libjpeg-turbo's jpegtran manual (man.archlinux.org/man/extra/libjpeg-turbo/jpegtran.1.en) and transupp.c; Microsoft Learn, WIC's JPEG format overview and IWICBitmapSourceTransform; a review on FastStone's and IrfanView's lossless rotation (whatsoftware.com).

### 3.6 Other types

- PNG, TIFF, BMP: lossless by nature. Decoded through WIC, turned (`IWICBitmapFlipRotator`), encoded again through
  WIC with the same pixel format and, for TIFF, the same compression: the same pixels, turned. Their metadata carried
  over through WIC's metadata `[not yet checked]` per format. The orientation tag (TIFF has one) set to normal.
- RAW: its pixels are never touched. When Windows can write its orientation (`System.Photo.Orientation` through the
  property system, plan 11's way, asked per file), only the tag changes; else refused, named. Correct orientation
  leaves a RAW as it is (its pixels must not change).
- HEIC, WebP, AVIF: encoding them again loses quality, so their pixels are not touched either: as a RAW, only the
  orientation tag changes when Windows can write it (`[not yet checked]` per type), else refused, named. Correct
  orientation leaves them as they are.
- GIF: refused (an animated one has several frames; turning them is not done).

### 3.7 Correct orientation

- For each selected picture whose orientation tag is not normal (`System.Photo.Orientation`, EXIF values 2 to 8:
  turned, mirrored, or both): its pixels turned and flipped as the tag says (3.4 to 3.6), and the tag set to normal.
  It then looks the same in Imostra and Explorer as before, and right in programs that ignore the tag.
- A picture with a normal tag (or none) is left as it is. One that cannot be turned losslessly (partial blocks, a
  type whose pixels are not touched): refused, named.

### 3.8 What follows

- Imostra's thumbnails come from Windows (`Thumbnails.Make`, the shell's thumbnail of the file), which shows a
  picture as its orientation tag says `[not yet checked]` on this machine; the browser turns a JPEG by its tag too
  (CSS `image-orientation: from-image`, Chromium's default). After a turn the tag is normal and the pixels turned (or,
  for a RAW, the tag changed), so both show the result.
- The media store: the file's entry is dropped (`Library.InfoWritten`, as plan 11's Save), so its thumbnail is made
  again and its values read again. Read-ahead lets go of the picture (`Preload.Forget`, in the same call).
- The panes: with the dates kept, a turned file may keep its size and date, so neither the page's thumbnail stamp
  (`thumbStamp` in `src/web/frame/thumbs.js`: size and date) nor the host's thumbnail address (its date,
  `MediaServer.ThumbUrl`, cached by the browser as immutable) would change. The host tells every window which files
  changed; the pages drop those thumbnails (`thumbStore`) and ask again, with an address that carries a change count,
  so the browser does not show the old one.
- The preview and full screen showing a picture that changed: shown again.

### 3.9 Full screen

- The same chords in full screen, on the picture shown: Ctrl+E then L, R, U, H or V. Full screen has its own keys
  (`fullscreen.js`), without chords so far: it gets the same chord handling (the first key waits, a note says
  "Ctrl+E, ...", Esc drops it). Ctrl+E is free there.
- While plan 11's information panel has changes not saved, a turn waits for them: they are saved or discarded first
  (its question), as stepping does.
- After the turn the picture shown is shown again, at the same size mode; a refusal shows as a note with its reason.

### 3.10 Tests

- Unit: each operation on a small JPEG whose sides are whole blocks: decoded pixels compared with the original turned
  in memory, the orientation tag normal after, its dates kept; four turns right give back the same file contents
  `[not yet checked]` whether byte for byte or pixel for pixel; Correct orientation on each of the tags 2 to 8; a JPEG
  with partial blocks at the right: Flip vertical done, and Flip horizontal refused, asked, or done with the right
  edge's partial columns dropped as the setting says; a PNG turned: the same pixels; a RAW:
  only its tag changed, or refused.
- Host: a read-only file: named, unchanged; a write that fails half way: the original unchanged.
- In the test copy over CDP: three pictures selected and turned right by the button and by Ctrl+E, R: their
  thumbnails show them turned, also with the dates kept; the preview and full screen show the turn; Ctrl+E, U in full
  screen; a folder and a text file in the selection are left out.

## 4. Open questions

None.

## 5. (not used)
