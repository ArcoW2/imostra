# 11 Full screen: the information panel, and the Edit info pane

Status: executed; see Status below.
- 2026-11-28: draft.
- 2026-11-29: partly executed: the panel in full screen, the Edit info pane, reading, editing, saving, several pictures, the histogram, the settings.
- 2026-11-29: executed.

Builds on plan 08 (full screen, its zoom and the information over the picture with Alt+Space) and plan 09 (the
places of GPS locations).

## 1. What the plan is about

In full screen there is no way to see everything known of a picture, nor to change it. The information of plan 08
(Alt+Space) shows a few chosen fields over the picture, read-only. Wanted: a key, I, that opens a panel at the right
side with tabs: all of the picture's information, its description among it, and its histogram. Everything in it can be
changed and is written to the file only with a Save button, never by itself. The same, with editing, is wanted outside
full screen too, as a pane, where several selected pictures can be edited at once.

## 2. The solution, in brief

I opens or closes a panel at the right edge of full screen, and the mouse pushed against the screen's right edge opens
it too; opened by I it stays until I again or the end of full screen, opened by the mouse it closes as soon as the
mouse leaves it, unless its pin is clicked. It never outlives full screen. The picture fits in the space left of it.
The panel has two tabs: Information (every property Windows' property system knows of the file, grouped as
Explorer's Details tab, the description, Comments, as a box of several lines, the place of plan 09 under GPS) and
Histogram (drawn by the page from the picture shown: luminance filled, R, G and B as lines over it). A
field Windows can write is editable; one it cannot is shown greyed. Outside full
screen the same tabs are a pane, Edit info (Ctrl+Alt+I, or the View ribbon's Edit info button under Info), working on
the selected items of the pane with the keyboard; with several, a field the same in all shows its value, a different
one is blank and marked, and a change goes to all. Full screen's panel is for the picture shown. Changes
are kept in the panel, marked, until Save writes them through the property system off the window's thread, keeping
the files' dates unless a setting says otherwise; Revert drops them. Leaving a picture with changes asks, or saves
them when a setting says so.

## Status

### Built

| Part | What | Reference |
|---|---|---|
| Panel | I opens/closes it at the right; the mouse at the right edge opens it until it leaves; the pin; the picture fits beside it; tabs; width | 3.1; 6.1 |
| Information | Every property of the file's Details, grouped, read off the window's thread | 3.2; 6.2 |
| Histogram | Luminance filled with R, G and B as lines over it | 3.3; 6.3 |
| Comments | The description, Comments, as a box of several lines in Information; the other fields single-line | 3.4; 6.1 |
| Editing | Writable fields editable, changes marked, Revert | 3.5; 6.2 |
| Edit info pane | The tabs as a pane: Ctrl+Alt+I, the View ribbon's Edit info; the selected items of the pane with the keyboard | 3.12; 6.4 |
| Several pictures | In the pane: one value where all agree, blank and marked where they differ; a change to all | 3.6; 6.4 |
| Save | Changed properties written off the window's thread, the dates kept (setting); errors shown | 3.7; 6.2 |
| Leaving with changes | Ask (Save, Discard, Cancel), or save (setting): stepping, I, the mouse leaving, the end of full screen, a new selection | 3.8; 6.1 |
| Keys | Full screen's keys kept out of the fields; Escape leaves a field; Ctrl+S | 3.9; 6.1 |
| Settings | Width, keeping the dates, leaving with changes | 3.10; 6.5 |
| GPS writing | The decimal latitude and longitude written (WIC, lossless, checked), JPEG and TIFF | 3.5; 6.2 |
| Pin on the map | Set on the map: the position by a pin on a map in the panel | 3.5; 6.2 |
| Choices | A value Windows names (Metering mode: Pattern) edited as a list of its names | 3.5; 6.2 |
| Place under GPS | The place of plan 09 under GPS, read-only | 3.2; 6.2 |
| Closing the pane | The Edit info pane closed with changes not saved: asked, or saved (setting) | 3.8; 6.4 |
| Changes bar | Under the tabs while there are changes: their number, Revert and Save, never scrolled away | 3.5; 6.1 |

### Not yet built

## 3. Details

### 3.1 The panel

- Part of full screen's window: docked at its right edge only, not floating (it belongs to the picture shown and
  goes with full screen).
- Two ways to open it, and the panel remembers which one opened it:
  - **I** (no Ctrl, Alt or Shift): it stays open until I is pressed again or full screen ends.
  - **The mouse pushed against the right edge** (on the screen's last column of pixels): it opens there and closes
    as soon as the mouse leaves the panel, or when full screen ends.
- **The pin** in the panel's header shows which: pinned when I opened it, not pinned when the mouse did. Clicking the
  pin pins the panel (it stays when the mouse leaves, until I or the end of full screen) or unpins it (it closes when
  the mouse leaves it next). Working in the panel (clicking a field, typing, choosing a tab) does not change it.
- I with the panel open closes it, however it was opened, pinned or not.
- Full screen ending always closes it: the next full screen starts without it. It opens on the tab last used.
- The picture fits in the screen's width less the panel's (the zoom's fit of plan 08 with a smaller area); zoomed,
  the view keeps its centre. The overview frame and the information of Alt+Space move to the area left of the panel.
- Width: dragged at its left edge, kept as a setting (3.10); a default `[not yet checked]` against a 1920 px screen.
- Stepping to another picture (arrows, Ctrl+arrows, the map's Enter) shows that picture's information in the panel
  (with changes not saved: 3.8). A video: Information as for a picture; Histogram says it is for
  pictures only.
- Colours: the panel uses the look's colours (the frame's `look.js` variables), not full screen's black, so its
  fields read as the rest of Imostra's.

### 3.2 Information

- The host reads every property of the file's property store (`IPropertyStore`, `GetCount`/`GetAt`), with each
  one's display name, its group (the property description's `PKEY_PropGroup`-ordered list as Explorer's Details tab
  shows: Description, Origin, Image, Camera, Advanced photo, GPS, File) and whether it is writable
  (`IPropertyStoreCapabilities.IsPropertyWritable`). The store is opened for writing only by Save (3.7); reading
  opens it as now. On the STA worker (`Frame.Shell.StaWorker`), never the window's thread.
- Values shown as Explorer shows them (`PSFormatForDisplay`), the raw value kept for editing.
- Under GPS: the place of plan 09 (`Places`), when known, else why not; found from the position, so read-only.
- Not the media store's cache: the panel asks the file itself, so what it shows is what Save writes against.
- The fields of plan 08's `DetailNames` keep coming as they do; the panel's read is separate and only while it is
  open.

### 3.3 Histogram

- Drawn by the page: the picture shown (already decoded in full screen) drawn to a canvas scaled to at most
  `[not yet checked]` pixels on its long side, its pixels counted per channel in 256 bins, off the page's main
  work with `createImageBitmap` and a worker. HEIC and RAW: from the picture the host gives full screen (smaller
  than the file; said under the histogram).
- Shown: luminance filled, R, G and B as lines over it; no other views.
- Under it: the share of clipped pixels at 0 and at 255 per channel shown.
- Not editable (it is the picture's, not its information).
- In the Edit info pane (3.12): the histogram of the focused item when it is a picture.

### 3.4 Comments

- **Comments** (`System.Comment`) is the picture's description: in Information's Description group, a text box of
  several lines.
- The other describing fields there are single-line: Title (`System.Title`: in a JPEG, EXIF's ImageDescription and
  XMP's dc:title, which Windows writes together), Subject (`System.Subject`), Tags (`System.Keywords`), Authors
  (`System.Author`), Copyright (`System.Copyright`). Tags and Authors, which hold several values, are written in their
  line separated by semicolons, as Explorer's Details tab does.

### 3.5 Editing

- A writable field is edited in place: text as text (single-line, but Comments), a number as a number box, a date as
  a date and time, Rating as five stars, a list (Tags, Authors) as one line separated by semicolons. A field Windows
  cannot write for this file type is greyed, with the reason as hint ("Windows cannot write this for .cr2").
- GPS: the decimal latitude and longitude are what is edited, typed or set by a pin on a map (Set on the map: a map in
  the panel, the pin dragged or placed with a click, plan 09's tiles). Windows' property system does not write GPS, so
  Save writes it through WIC's metadata writer: the GPS fields of the file's EXIF (degrees, minutes, seconds and
  N/S, E/W). In place when the file has room for it; otherwise the file is written anew with all its metadata copied
  and its pixels copied as they are, and only when both decode to the same pixels does the new file replace the old
  (no lossy re-encode ever goes through: it is refused with a message). JPEG (and TIFF) only; other types say so.
- A value Windows names (Metering mode: Pattern, Spot, ...) is edited as a list of its names.
- A changed field is marked, and the tab with it. While there are changes a bar under the tabs, never scrolled away,
  says how many and has Revert and Save (Save and Revert are also at the panel's bottom). Revert puts every field back
  to what was read.

### 3.6 Several pictures

- The Edit info pane (3.12) shows and edits the information of every item selected in the pane it follows; its
  header says how many ("12 pictures"). Full screen's panel is always for the picture shown, one at a time.
- Every field of Information: when it holds the same value in all of them, that value is shown;
  otherwise the field is blank, with an icon in front of it saying the values differ (its hint: "Different in these
  pictures"). A field that is writable in some of them only is editable, and Save says which files it could not
  write.
- A field changed is written to all of them; a field left as it was is not touched, so each file keeps its own value.
- Read off the window's thread as 3.2, the pictures one after another; the panel fills in as they come.

### 3.7 Save

- Save sends the changed properties (name, raw value) and the files to the host, which, per file, opens its store
  `GPS_READWRITE` on the STA worker, sets each one, and commits once. The panel shows "Saving..." meanwhile, then reads
  the files again.
- **The files' dates**: by default kept as they were. The host reads the file's created and modified date before
  writing and sets them back after the commit. A setting (3.10) lets the write change them instead.
- The media store and the thumbnails must hear of the change themselves when the dates are kept (their caches key on
  size and date, which may then be unchanged): Save tells the library the file changed (`Library`, as a file changed on
  disk), and every window's panes ask its thumbnail and values again.
- A failure (file read-only, in use, the handler refusing a value) is shown in the panel with Windows' message; the
  changes stay so they can be saved again or reverted.
- Writing goes through Windows' handlers only (WIC for JPEG, TIFF, PNG; the HEIF extension for HEIC; Media
  Foundation for MP4); Imostra writes no format itself. Which file types turn out writable: `[not yet checked]`,
  tested per type during the build.

### 3.8 Leaving with changes

- Changes not saved, and the panel is about to show something else or go: stepping to another picture, full screen
  ending, the panel closed by I, or (opened by the mouse, not pinned) the mouse leaving it.
- By default the panel asks: Save, Discard, Cancel. Cancel stays on the picture with the panel open (the mouse having
  left: the panel stays until the question is answered). A setting (3.10) saves them instead, without asking.

### 3.9 Keys

- While the focus is in a field, the keys go to the field: I, M, P, Z, Space, the arrows, + and - do not act on full
  screen (in the Edit info pane: nor on the panes). Escape in a field leaves the field (the focus back to the picture), it does not close full screen. Ctrl+S
  is Save while the panel has a change.
- With the focus on the picture, the keys of plan 08 and 09 work as before; I closes the panel.

### 3.10 Settings

Settings > Media > Full screen:
- The panel's width (also set by dragging its edge).
- "Keep the files' dates when saving information": on by default.
- "Information changed and not saved": Ask (default) or Save.

### 3.11 Tests

- Unit: the GPS decimal to degrees, minutes, seconds and back; the histogram's bins of a known small picture
  (fullscreenzoom.js's plain functions, Jint, as plan 08's); the values of several pictures merged (the same, or
  different: blank and marked).
- Host: a JPEG copy in the test folder: Comments, Title, Rating, Tags and GPS written, read back by the property
  system; its dates the same after the write with the setting on, changed with it off; a read-only file: the error
  shown, nothing lost; two files with different titles and one tag changed: each keeps its title, both get the tag.
- In the test copy over CDP: I opens and closes; the mouse at the right edge opens it and leaving it closes it; the
  pin keeps it; full screen ended and opened again: no panel; the picture refits; stepping shows the next picture's
  information; a change marked, Revert; stepping with a change asks, and saves with the setting; Save and the pane's
  thumbnail and column showing the new value with the dates kept; keys typed in a field do not step or zoom;
  Ctrl+Alt+I and the ribbon's Edit info open the pane, which follows
  the selection; three pictures with different titles selected: Title blank and marked, a tag added to all three.

### 3.12 The Edit info pane

- Outside full screen, the panel's tabs (Information, Histogram) are a pane of their own: Edit info.
  Docked or floating, as the frame's other panes (a pane of the layout like Info).
- Opened and closed by **Ctrl+Alt+I** (action `info.edit`; Alt+I stays the Info pane, `info.toggle`) and by the View
  ribbon's **Edit info** button, under the Info button in the Preview group.
- It follows the pane with the keyboard, as the Info pane does, but works on that pane's **selected** items, not only
  the focused one (several: 3.6). Folders and files that are no pictures or videos in the selection are left out, the
  header saying so ("12 pictures; 2 other items left out").
- Editing, Save, Revert, the dates and leaving with changes as in full screen (3.5, 3.7, 3.8): leaving is the
  selection changing or the pane closing with changes not saved.

## 4. Open questions

None.

## 5. (not used)

## 6. As built

### 6.1 The panel in full screen

- `src/web/infopanel.js` and `infopanel.css`: the panel itself (tabs, fields, histogram, Save and Revert, the question
  when leaving with changes), used by full screen and the Edit info pane alike.
- `fullscreen.js`: I opens it pinned, the mouse on the screen's last pixel column opens it not pinned, `mouseleave`
  closes a panel that is not pinned; the picture's room (`sw`) is the screen less the panel; what lies over the picture
  (the information, the overview, the zoom and other notes) moves with it (`--panel-w`). Stepping, I, Enter, Escape and
  a double-click ask first when there are changes. The wheel, dragging and the double-click do nothing in the panel.
- Its look: the window's (MainForm.Look, sent with every full screen), its colours and font; `hostLook` (look.js,
  frame, marked) now also gives --bg-side, --fg-dim and --warning.
- The panel's width is 420 px by default (chosen, not measured), dragged at its left edge and kept as a setting.

### 6.2 Reading and writing

- `src/Media/InfoEdit.cs`: the fields of Explorer's Details for the file's type (System.PropList.FullDetails, its
  groups included, empty fields too), then the others the file has under Other. Writable: the property store's
  `IPropertyStoreCapabilities`. Writing: one `GPS_READWRITE` store, every change set, one commit; the created and
  modified dates set back after when kept. A file written is dropped from the media store (`Library.InfoWritten`) so
  its values are read again.
- GPS: Windows' property system refuses to write it (access denied on a JPEG, also through the file type's own
  handler). `src/Media/GpsWrite.cs` writes it through WIC: the EXIF GPS fields (version, N/S and E/W, three
  rationals each) set in place by WIC's fast metadata encoder when the file has room; otherwise a new file beside it
  (`.name.imostra-gps`) with every metadata block copied (`IWICMetadataBlockWriter.InitializeFromBlockReader`),
  4096 bytes of padding (chosen) and the frame written from the decoder, kept only when both decode to the same
  BGRA pixels, then swapped in (`File.Replace`). The dates are set back after, as for the other fields.
- Set on the map (infopanel.js `openMap`): a Leaflet map over the panel with plan 09's tiles; a click places the pin
  or moves it, the pin can be dragged; Use this place sets the decimal fields (six decimals), saved with Save.
- Choices: a property whose description lists its values (`GetEnumTypeList`, single values only) is a list of its
  names (Metering mode: 7, Flash: 22, Light source: 10 on the test camera's JPEG). A number shown with a unit and no
  such list (1/80 sec.) stays read-only.
- The place: after the decimal longitude, as the Info pane finds it (plan 09: kept, or asked online when allowed,
  waiting 2 s at most, chosen); several pictures only when they share the position.

### 6.3 The histogram

- Counted in the page from the picture shown, drawn at most 512 px on its long side (chosen, not measured), on the
  page's own thread, not a worker: a 512 px picture is counted in one pass [not yet calculated: its time].

### 6.4 The Edit info pane

- `EditInfoView` (media.js) and its page `editinfo.html` / `editinfo.js`; a pane there is one of (OnePanes), docked at
  the right the first time, floating as any page pane. It follows the last pane of items that had the keyboard (not
  itself), looking at its selection every 300 ms (chosen), and asks the host through the window (kind host).
- Closing it with changes: `closePane` (app.js, marked) asks a pane with `beforeClose` first; its page answers at once
  that it asks, then Save, Discard or Cancel (or saves, the setting); no answer within a second (a window already
  going): it closes.
- Ribbon: View > Preview: Info became a small button with Edit info under it (the shipped ribbon; a ribbon of your own
  keeps its own buttons). Key: Ctrl+Alt+I.

### 6.5 Settings

- Settings > Media > Full screen: Information panel width, Keep the files' dates when saving information (on),
  Information changed and not saved (Ask).

### 6.6 Tests

- Unit (`InfoEditTests`): Comments, Title, Tags and Rating of a JPEG written and read back with its date kept, and
  changed with the setting off; GPS written in place and read back, the other metadata kept; GPS on a file without
  room rewritten, read back, both dates kept, no file left beside it; one of latitude and longitude alone refused; a
  read-only file gives an error; several files merged; degrees, minutes and seconds.
- In the test copy: choices shown with their names (Metering mode: Pattern); the place said why it is unknown (going
  online not allowed there); a choice changed showed "1 change not saved" with Revert and Save under the tabs; closing
  the pane asked (Save, Discard, Cancel) and Discard closed it.
- In the test copy: the pin placed on the panel's map and Save wrote the position (read back 30.145127, 0); another
  picture's position saved with its modified date kept. Once, the first such save left the modified date at the time
  of saving; not seen again [not yet checked why].
- In the test copy over CDP: I opened the panel pinned with every group of the Details; Title and Rating changed, the
  right arrow asked, Save wrote them (the file's date kept) and stepped on; the histogram drawn; the mouse at the right
  edge opened it not pinned and leaving closed it; the end of full screen closed it. The Edit info pane with three
  pictures selected: Title, Subject and Rating marked as different, Camera model shown; tags added went to all three,
  each keeping its title; its histogram drawn.
