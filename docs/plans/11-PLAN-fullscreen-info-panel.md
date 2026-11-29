# 11 Full screen: the information panel

Status: not started; see Status below.
- 2026-11-28: draft.

Builds on plan 08 (full screen, its zoom and the information over the picture with Alt+Space) and plan 09 (the
places of GPS locations).

## 1. What the plan is about

In full screen there is no way to see everything known of a picture, nor to change it. The information of plan 08
(Alt+Space) shows a few chosen fields over the picture, read-only. Wanted: a key, I, that opens a panel at the right
side with tabs: all of the picture's information, its histogram, and its description. Everything in it can be
changed and is written to the file only with a Save button, never by itself.

## 2. The solution, in brief

I opens or closes a panel at the right edge of full screen, and the mouse pushed against the screen's right edge opens
it too; opened by I it stays until I again or the end of full screen, opened by the mouse it closes as soon as the
mouse leaves it. It never outlives full screen. The picture fits in the space left of it. The panel has
three tabs: Information (every property Windows' property system knows of the file, grouped as Explorer's Details
tab, the place of plan 09 under GPS), Histogram (drawn by the page from the picture shown), and Description (the
picture's title, subject and comments as text boxes). A field Windows can write is editable; one it cannot is shown
greyed. Changes are kept in the panel, marked, until Save writes them all at once through the property system off
the window's thread; Revert drops them.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Panel | I opens/closes it at the right; the mouse at the right edge opens it until it leaves; the picture fits beside it; tabs; width | -- | 3.1 |
| Information | Every property of the file, grouped, read off the window's thread | -- | 3.2 |
| Histogram | Luminance and RGB from the picture shown | Open question 3 | 3.3 |
| Description | Title, subject, comments, tags as text | Open question 1 | 3.4 |
| Editing | Writable fields editable, changes marked, Revert | Panel | 3.5 |
| Save | Changed properties written in one commit, off the window's thread; errors shown | Editing | 3.6 |
| Keys | Full screen's keys kept out of the fields | Panel | 3.7 |

## 3. Details

### 3.1 The panel

- Part of full screen's window: docked at its right edge only, not floating (it belongs to the picture shown and
  goes with full screen).
- Two ways to open it, and the panel remembers which one opened it:
  - **I** (no Ctrl, Alt or Shift): it stays open until I is pressed again or full screen ends.
  - **The mouse pushed against the right edge** (on the screen's last column of pixels): it opens there and closes
    as soon as the mouse leaves the panel, or when full screen ends.
- Full screen ending always closes it: the next full screen starts without it. It opens on the tab last used.
- The picture fits in the screen's width less the panel's (the zoom's fit of plan 08 with a smaller area); zoomed,
  the view keeps its centre. The overview frame and the information of Alt+Space move to the area left of the panel.
- Width: dragged at its left edge, kept as a setting (Settings > Media > Full screen); a default
  `[not yet checked]` against a 1920 px screen.
- Stepping to another picture (arrows, Ctrl+arrows, the map's Enter) shows that picture's information in the panel.
  A video: Information and Description as for a picture; Histogram says it is for pictures only.
- Colours: the panel uses the look's colours (the frame's `look.js` variables), not full screen's black, so its
  fields read as the rest of Imostra's.

### 3.2 Information

- The host reads every property of the file's property store (`IPropertyStore`, `GetCount`/`GetAt`), with each
  one's display name, its group (the property description's `PKEY_PropGroup`-ordered list as Explorer's Details tab
  shows: Description, Origin, Image, Camera, Advanced photo, GPS, File) and whether it is writable
  (`IPropertyStoreCapabilities.IsPropertyWritable`). The store is opened for writing only by Save (3.6); reading
  opens it as now. On the STA worker (`Frame.Shell.StaWorker`), never the window's thread.
- Values shown as Explorer shows them (`PSFormatForDisplay`), the raw value kept for editing.
- Under GPS: the place of plan 09 (`Places`), when known; it is not a property and is not editable.
- Not the media store's cache: the panel asks the file itself, so what it shows is what Save writes against.
- The fields of plan 08's `DetailNames` keep coming as they do; the panel's read is separate and only while it is
  open.

### 3.3 Histogram

- Drawn by the page: the picture shown (already decoded in full screen) drawn to a canvas scaled to at most
  `[not yet checked]` pixels on its long side, its pixels counted per channel in 256 bins, off the page's main
  work with `createImageBitmap` and a worker. HEIC and RAW: from the picture the host gives full screen (smaller
  than the file; said under the histogram).
- Shown: luminance filled, R, G and B as lines over it; under it the share of clipped pixels at 0 and at 255 per
  channel.
- Not editable (it is the picture's, not its information); "All the info can be changed" applies to tabs 1 and 3.

### 3.4 Description

- The text properties that describe the picture, each as a text box: Title (`System.Title`: in a JPEG, EXIF's
  ImageDescription and XMP's dc:title, which Windows writes together), Subject (`System.Subject`), Comments
  (`System.Comment`), Tags (`System.Keywords`, one per line), Authors (`System.Author`), Copyright
  (`System.Copyright`).
- The same properties also show in Information; editing either is one change.

### 3.5 Editing

- A writable field is edited in place: text as text, a number as a number box, a date as a date and time, Rating as
  five stars, a list (Tags, Authors) one per line. A field Windows cannot write for this file type is greyed, with
  the reason as hint ("Windows cannot write this for .cr2").
- GPS: the decimal latitude and longitude are what is edited; Save writes them as Windows wants
  (`System.GPS.Latitude`/`Longitude` as degrees, minutes, seconds and `LatitudeRef`/`LongitudeRef`), the decimal
  ones being read-only in the property system.
- A changed field is marked, and the tab with it; Save and Revert at the panel's bottom are enabled while there is a
  change. Revert puts every field back to what was read.

### 3.6 Save

- Save sends the changed properties (name, raw value) to the host, which opens the file's store `GPS_READWRITE` on
  the STA worker, sets each one, and commits once. The panel shows "Saving..." meanwhile, then reads the file again.
- A failure (file read-only, in use, the handler refusing a value) is shown in the panel with Windows' message; the
  changes stay so they can be saved again or reverted.
- The file's date changes with the write; the media store and the thumbnails pick it up as any changed file
  (Library's cache keys on size and date). Whether to keep the file's modified date: open question 2.
- Writing goes through Windows' handlers only (WIC for JPEG, TIFF, PNG; the HEIF extension for HEIC; Media
  Foundation for MP4); Imostra writes no format itself. Which file types turn out writable: `[not yet checked]`,
  tested per type during the build.

### 3.7 Keys

- While the focus is in a field, the keys go to the field: I, M, P, Z, Space, the arrows, + and - do not act on full
  screen. Escape in a field leaves the field (the focus back to the picture), it does not close full screen. Ctrl+S
  is Save while the panel has a change.
- With the focus on the picture, the keys of plan 08 and 09 work as before; I closes the panel (open question 6 for
  a panel the mouse opened).

### 3.8 Tests

- Unit: the GPS decimal to degrees, minutes, seconds and back; the histogram's bins of a known small picture
  (fullscreenzoom.js's plain functions, Jint, as plan 08's).
- Host: a JPEG copy in the test folder: Title, Rating, Tags and GPS written, read back by the property system;
  a read-only file: the error shown, nothing lost.
- In the test copy over CDP: I opens and closes; the mouse at the right edge opens it and leaving it closes it; full
  screen ended and opened again: no panel; the picture refits; stepping shows the next picture's
  information; a change marked, Revert; Save and the pane's column showing the new value; keys typed in a field do
  not step or zoom.

## 4. Open questions

1. "The jpeg description": is that only Title (EXIF ImageDescription, what Explorer calls Title), or the set of 3.4
   (Title, Subject, Comments, Tags, Authors, Copyright)?
2. Save changes the file's modified date. Keep it as it was (Imostra sets it back after the write), or let it change?
3. The histogram: luminance with RGB lines as in 3.3, or a choice (luminance, RGB, each channel)?
4. Unsaved changes and stepping to another picture or closing full screen: ask (Save, Discard, Cancel), or drop them
   silently, or save them?
5. Several selected pictures: should the panel also edit a field for all selected at once (as Explorer does for a
   selection), or is it one picture at a time?
6. The panel opened by the mouse, then I pressed: does I close it (I always toggles), or keep it open as if I had
   opened it, so it no longer closes when the mouse leaves?

## 5. (not used)
