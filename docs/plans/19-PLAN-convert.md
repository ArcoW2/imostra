# Plan 19: Converting pictures (format, size, cut, quality)

Status: not started; see Status.

- 2026-12-02: draft.

Builds on plan 13 (turning: the Windows Imaging Component in `src/Media/Wic.cs`, lossless JPEG in
`src/Media/LosslessJpeg.cs` with libjpeg-turbo, the files' dates kept), plan 14 (a RAW's .xmp sidecar,
`src/Media/Sidecar.cs`, `RawOrientation.cs`), plan 15 (the Rename dialog: a resizable modal window, its last settings
kept, the name tokens of `src/web/frame/renamer.js`) and plan 12 (a shot's files: a JPEG and its RAW, a stack). Foldex
has nothing like it: this dialog is Imostra's own.

## 1. What the plan is about

Imostra can show, turn, rename and edit the information of pictures, but cannot make a new picture from them: a HEIC
or RAW as a JPEG to send or upload, a set of large JPEGs smaller (a long side of 2000 px, half the size, a lower
quality), a picture with a part cut off (a border, a strip at the bottom, to a 16:9 or square shape), or a PNG or TIFF
as a JPEG. Today that takes another program, and the pictures' order, names and information get lost on the way.

## 2. The solution, in brief

A dialog, **Convert**, for the selected pictures (one or many): the format to write (JPEG, PNG, TIFF, HEIC, ... or the
same as each picture's own) with that format's settings, the size (as it is, a percentage, a width and/or height, a
long or short side, fit within a box), a cut (pixels or a percentage off each edge, or to a shape such as 16:9 or 1:1,
centred), whether the picture is turned upright first, what of its information goes along, the destination (the same
folder or another one) and the new names (as the Rename dialog's tokens, `$N` by default). A line under the settings
says what one picture becomes, live, before anything is written. Convert writes new files off the window's thread
with progress and Cancel; the originals are never changed. The settings are kept for the next time.

Imostra does not depend on the codecs a PC happens to have. It brings its own decoders and encoders for the formats it
offers (JPEG, PNG, TIFF, WebP, HEIC, AVIF, JPEG XL, the RAW types), bundled as libjpeg-turbo already is, and uses
Windows' codec only where Windows has one and does it as well. The same codecs show those pictures in the panes,
the preview and full screen, so a picture Imostra can write it can also show, on every PC.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| The dialog | the rows of 3.2, the live line, Convert and Cancel, its last settings kept | open questions 1, 4 | 3.1; 3.2 |
| Own codecs | Imostra's own decoders and encoders, bundled; one place that picks Windows' or Imostra's per format | open question 9 | 3.11 |
| Showing | thumbnails, preview and full screen through the same codecs, so a format without a Windows codec shows too | Own codecs | 3.11 |
| Formats | the formats offered and their settings | Own codecs; open questions 2, 7 | 3.3 |
| Size and cut | the size and cut rows worked out per picture, in the order cut, then size | open question 8 | 3.4 |
| Reading | every picture read whole, turned upright by its own orientation or its sidecar's, a RAW developed | Own codecs; open question 5 | 3.5 |
| Information | the picture's information written along, as chosen; the orientation set to normal | -- | 3.6 |
| Destination and names | the folder, the new names by tokens, a name already there | open question 3 | 3.7 |
| Running | off the window's thread, progress and Cancel, errors per picture, the panes see the new files | -- | 3.8 |
| Shots | a JPEG and its RAW, a stack: what of a shot is converted | open question 6 | 3.9 |
| Tests | unit, and the test copy | the parts above | 3.10 |

## 3. Details

### 3.1 Where it is offered and how it opens

- For the *selected* items that are pictures (not the focused one alone); with one picture selected, for that one.
  Videos and folders in the selection are left out, and the dialog says how many were.
- A modal floating window, as the Rename dialog (`dialogWindow`): floating only, not a docked pane, as every dialog.
  Resizable, its first size its smallest, its size kept (plan 15 3.1).
- Where in the ribbon and which key: open question 1.

### 3.2 The dialog's rows

Top to bottom, in the order a conversion is thought out:

1. **Format**: Same as the original, JPEG, PNG, TIFF, WebP, HEIC, AVIF, JPEG XL, BMP, GIF (3.3). Beside it the chosen
   format's own settings. "Same as the original" for a RAW (Imostra writes no RAW): said in the live line; open
   question 2 decides what that picture becomes.
2. **Cut**: None; Off each edge (top, right, bottom, left, in px or %); To a shape (1:1, 4:3, 3:2, 16:9, the other
   way round, or typed as `w:h`), centred. Before the size (3.4).
3. **Size**: As it is; Percentage; Width; Height; Width and height (stretched or fitted, a choice); Long side;
   Short side; Fit within a box (w x h). A check **Never larger**: a picture already smaller stays its size.
   Resampling: the high quality one by default (3.4).
4. **Upright**: turn the pixels by the picture's orientation (its own, or its sidecar's) and write orientation
   normal; on by default. Off: the pixels as stored, the orientation value copied.
5. **Information**: All of it; All but the GPS place; None. The colour profile kept (3.6).
6. **Destination**: The same folder; Another folder (a box with the path and a Browse button, the last folders in
   its list). A subfolder of each picture's own folder (`converted`) as a third choice: open question 4.
7. **Names**: the new name in tokens as the Rename dialog's Replace with (`$N`, `$N_small`, `${Date taken:yyyyMMdd}_$N`,
   a counter), the extension always the format's. A name already there: Ask, Number it (`name (2)`), Skip,
   Replace (3.7).
8. **Dates**: the new file's dates as the original's (the setting the Turn uses, plan 13), or now.
9. **The live line**: for the focused picture (or the first): `IMG_0412.HEIC 4032 x 3024 -> IMG_0412.jpg 2000 x 1500,
   JPEG 85`, and what is left out (a picture skipped, a format written as another). Below it, with more than one
   picture, how many will be written and how many skipped.
10. **Convert** and **Cancel**. Convert is disabled while a row is not understood (a size of 0, a folder that is not
    there), the row marked.

The last settings are kept as the Rename dialog's are (plan 15), in the settings. Named presets: open question 4.

### 3.3 Formats and their settings

The formats are the same on every PC: each is written by Imostra's own encoder (3.11), or by Windows' where Windows has
one that does it as well. What Windows has differs per PC: on the development PC (2026-12-02, by creating each WIC
encoder) JPEG, PNG, TIFF, BMP, GIF, JPEG XR and HEIF could be made, WebP could not
(`WINCODEC_ERR_COMPONENTNOTFOUND`), and a JPEG XL encoder was registered as a Store extension. A PC without the HEIF or
JPEG XL extension has neither; that is why Imostra brings its own.

Per format, its settings:

- **JPEG**: quality (1 to 100), chroma subsampling (4:2:0, 4:2:2, 4:4:4), progressive.
- **PNG**: compression level; interlaced or not.
- **TIFF**: compression (none, LZW, ZIP).
- **WebP**, **AVIF**, **HEIC**, **JPEG XL**: quality, or lossless where the format has it.
- **BMP**, **GIF**: none. GIF: 256 colours, said in the live line.

Which settings each codec really takes: [not yet checked] per codec, when the codecs are chosen (open question 9).

A JPEG to JPEG with only a cut on whole blocks and no size change can be done without loss with libjpeg-turbo
(`LosslessJpeg.Cropped`, plan 13). Whether Convert does that by itself in that case: open question 7.

### 3.4 Cut and size

- Worked out per picture, after it is turned upright (3.5): first the cut, then the size, so "to 16:9, long side
  1920" gives 1920 x 1080 from any picture.
- Off each edge in %: of that side's length. A cut that leaves nothing: that picture is skipped with the reason.
- A shape on a picture of the other orientation (16:9 on a portrait picture): open question 8.
- Size from percentage, width, height, sides and box: whole pixels, rounded; the proportions kept except with
  Width and height stretched.
- Scaling through WIC (`IWICBitmapScaler`, the high quality cubic mode); cutting through `IWICBitmapClipper`. Both
  stream, so a large picture is not held whole as a bitmap more than once [not yet checked for a RAW].

### 3.5 Reading the picture

- Every picture read whole at full size through the codecs of 3.11: Imostra's own decoder for its format, or Windows'
  where that is the one chosen for it.
- A RAW: developed by Imostra's own RAW decoder (3.11), so it does not need the Raw Image Extension; what that looks
  like against a RAW developer's: open question 5.
- Upright: by the sidecar's orientation when there is one, else the file's own (as `RawOrientation.Make` and
  `Turn` do).
- Read at the lowest rank of the reading priorities (plan 06), after everything the window shows.

### 3.6 Information

- All of it: the metadata blocks copied (EXIF, XMP, IPTC) through WIC's metadata query reader and writer, as far as
  the target format holds them (a PNG holds XMP and EXIF chunks; a BMP none: said in the live line). A RAW's .xmp
  sidecar values (title, rating, keywords: plan 14) go into the new file's XMP, over the RAW's own.
- The orientation written as normal when Upright is on; the picture's width and height in EXIF set to the new size.
- All but the GPS place: as All, the GPS block left out.
- None: nothing but what the format needs.
- The colour profile (ICC) copied when the target holds one; no conversion between colour spaces.

### 3.7 Destination and names

- The new names come from the Rename dialog's token engine (`renamer.js`), run per picture, with the counter over
  the selection in its order. The extension is the format's (`.jpg`, `.png`, `.tif`, `.bmp`, `.gif`, `.heic`).
- The same folder and the same name and format as the original (a JPEG made smaller under its own name): that is
  replacing the original, which open question 3 decides. Until then such a name is refused in the live line.
- A name already there (or made twice by the tokens): as the Names row says. Ask asks once per name with "for all"
  (the frame's conflict question for copying).
- Another folder that is not there: made, after asking.

### 3.8 Running

- On the host, off the window's thread (plan 01 3.13), one picture after the other; the bottom bar's progress as a
  copy has it, with Cancel. Cancel stops after the picture being written; a half-written file is removed.
- Each picture written to a temporary name in the destination, then moved to its name, so a failed write leaves
  nothing.
- At the end, in the status line: written, skipped and failed, the failures with their reasons in the Log.
- The panes showing the destination see the new files through their folder watch; nothing else to do.

### 3.9 The files of one shot

A JPEG and its RAW, or a stack, are one shot (plan 12). Selected as one item, converting all of their files gives
the same picture twice. What is converted of a shot: open question 6.

### 3.10 Tests

- Unit (xUnit, as `TurnTests`): size and cut worked out (percentages, sides, box, shapes on portrait pictures, Never
  larger, a cut that leaves nothing); names from tokens with the extension replaced; a name already there with each
  choice; a JPEG to JPEG smaller, PNG to JPEG, a picture with orientation 6 upright, the information kept, the GPS
  left out; Cancel removes the half-written file.
- The test copy (`D:\prive\_TestImg`): a HEIC, a RAW with a turned sidecar and a burst converted to JPEG at a long side
  of 2000 into another folder, checked by size, orientation and the information panel.

### 3.11 Imostra's own codecs, for converting and showing

- **Why**: what Windows decodes and encodes depends on the PC: the HEIF, WebP, AVIF, JPEG XL and RAW codecs are Store
  extensions, installed or not; WebP has no encoder in Windows at all (3.3). Imostra shows and writes the same formats
  on every PC.
- **What**: native libraries bundled in `src/lib` as libjpeg-turbo is (plan 13): a decoder and an encoder per format
  Imostra offers, and a RAW decoder. Candidates, each a library to check for its licence, its size, its build for
  x64 Windows and what it really does: libjpeg-turbo (have it), libpng or the PNG of a general library, libtiff,
  libwebp, libheif with its HEVC decoder and encoder, libavif with an AV1 codec, libjxl, LibRaw; or one library that
  holds most of them (ImageMagick through Magick.NET, libvips). Which: open question 9. Licences, sizes and what each
  writes: [not yet checked].
- **One place that picks**: per format, which codec reads it and which writes it (Imostra's own, or Windows' where
  it is installed and as good), in one class on the host, so the thumbnails, the preview, full screen, the turns and
  Convert all go through it. A format without either is not shown, as now (`MediaTypes`).
- **Showing**: the thumbnails (`Library.Thumb`, now Windows' thumbnail handlers), the preview's picture
  (`RawOrientation.Picture`) and full screen's (`MediaServer.FileAnswer`, now `RawOrientation.Make`) take a picture
  from the picking class when Windows has no codec for the file, so a HEIC, AVIF, JPEG XL or RAW shows on a PC without
  the extensions. What the browser shows itself (JPEG, PNG, GIF, WebP, AVIF) stays the browser's.
- **The media types**: `MediaTypes` (built from the codecs Windows has) adds the formats Imostra's own codecs read.
- **About**: lists each bundled library with its version and licence, as it lists libjpeg-turbo.

## 4. Open questions

1. Where is Convert offered: Home > Edit (beside the turns), a group of its own on Home, the item menu, and which key
   (Ctrl+Shift+C is Copy path's neighbour; [not yet checked] which keys are free)?
2. "Same as the original" for a RAW (Imostra writes no RAW): JPEG, TIFF, or skip that picture?
3. May Convert replace the original (the same folder, name and format: a JPEG made smaller in place)? If so, with
   the original to the Recycle Bin, and asked once?
4. Kept settings: only the last ones, or named presets as well ("Web 2000 px", "Mail 1024 px")? And a third
   destination choice, a subfolder of each picture's own folder?
5. A RAW developed by Imostra's own RAW decoder: its full development, its embedded JPEG preview (the camera's own
   rendering, smaller), or both as a choice?
6. A shot (JPEG with its RAW, a stack): convert only its first file (the JPEG, else the RAW), every file, or ask?
7. A JPEG to JPEG with only a cut on whole blocks: do it without loss by itself, or always re-encode as the quality
   says?
8. A shape on a picture of the other orientation (16:9 on a portrait picture): turned with it (9:16), or cut as
   given (a 16:9 strip out of the portrait picture)?
9. Which codecs: separate libraries per format (smaller, each its own licence and build), or one library that holds
   most of them (Magick.NET, libvips: one dependency, larger)? And Windows' codec first where it is installed, or
   Imostra's own always, so a picture looks the same on every PC?
