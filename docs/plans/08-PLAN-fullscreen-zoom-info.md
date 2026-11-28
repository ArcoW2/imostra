# Plan 08: Full screen: zooming, moving through a picture, and information over it

Status: partly executed; see Status and As built.

- 2026-11-28: draft.
- 2026-11-28: partly executed: everything but the checks with a HEIC or RAW, a picture with GPS, the place name
  online and Alt+Space with real keys; the place names online and Alt+Space since tried by the user.

Builds on plan 01 3.12 (full screen: the size modes Enlarge, Shrink, Fit, Stretch; Left / Right; Z) and 6.4 (how it
is built: `src/web/fullscreen.js`, `src/Media/FullScreenForm.cs`). Plan 04 (slideshow) uses full screen's keys.

## 1. What this is about

Full screen shows a picture in one of four size modes and steps through the pane's pictures, nothing more: no zooming
in on a detail, no way to move through a picture larger than the screen, no information about the picture shown.

## 2. The solution, in brief

Full screen gets zoom levels: 0 is the real size (100%), 1 is always fitted, 2 to 9 go up
from fitted by a factor; zooming goes from 1% to 50000% of the picture's own size; zoomed in, its pixels blend smoothly or show as
squares, as a setting says. + and - and the wheel zoom by a factor, a region drawn with the right button is zoomed to fill
the screen (Escape cancels it while it is drawn), a left drag moves the picture; each picture keeps its zoom and the part shown while Imostra runs. While the picture does not fit on the screen, the arrows, Page Up / Page Down
and Home / End move through it; Escape first takes it back to the size it opened in (the size mode: stretched when that is the setting); Escape at that
size or fitted closes. Ctrl+Left / Ctrl+Right always step to the pane's previous or next picture,
Ctrl+Home / Ctrl+End to its first and last; when the picture fits, the plain keys do that as well. Information about
the picture (name, path, GPS, place, ...) is shown over it as Settings > Media > Full screen says: which fields, in
which order, each with or without its name, where (at the top or bottom next to each other, at the left or right
under each other), in which colours. Alt+Space shows or hides it, remembered while Imostra runs. A GPS place name is
looked up online only when a setting allows it, and kept once found. A zoom
shows its percentage three quarters down the screen for a while, if the setting says so and for as long as it says; a
small frame of the whole picture shows which part is on the screen, where and for as long as the setting says.

## Status

### Built

| Part | What | Reference |
|---|---|---|
| Zoom levels | 0 real size; 1 fitted; 2 to 9 by a factor from fitted; 1% to 50000%; smooth or square pixels; + and -, the wheel | 3.1; 6.1 |
| P for the pixels | P switches smooth and square pixels at once, kept as the setting | 3.1; 6.1 |
| Zoom kept per picture | stepping away and back shows a picture as it was left, the last 200; Escape and Z forget it | 3.1; 6.1 |
| Zoom percentage | the percentage three quarters down the screen after a zoom; on or off, how long | 3.1; 3.7; 6.1 |
| Mouse | a right drag zooms a region to fill the screen, Escape cancels it; a left drag moves the picture | 3.2; 6.1 |
| Moving through | arrows, Page Up / Down, Home / End while the picture does not fit; Escape back to the size opened in | 3.3; 6.1 |
| Overview frame | the small frame of the whole picture, the part shown in it; on or off, its place, how long | 3.3; 3.7; 6.2 |
| Stepping | Ctrl+Left / Right, Ctrl+Home / End always; the plain keys when the picture fits | 3.4; 6.1 |
| Full resolution | HEIC, TIFF, RAW at their own size when zoomed past the screen | 3.5; 6.1 |
| Information | the fields over the picture: which, their order, names, place and colours; Alt+Space on and off (tried by the user) | 3.6; 6.3 |
| GPS place | the place name: from what was found before, online only when allowed; tried by the user online | 3.6; 6.4 |
| Settings | Settings > Media > Full screen: the zoom, the overview frame, the information and how it is shown | 3.7; 6.5 |
| Tests | the levels (the table of 3.1), the limits, the wheel, a region, moving, Escape, the fields; the test copy | 3.8; 6.6 |

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Checks with real pictures | a HEIC or RAW zoomed past the screen (its own size asked); a picture with GPS on the share or from a camera (its place kept) | test pictures with them | 3.8 |

## 3. Details

### 3.1 Zoom levels

- **0**: the real size (100%: the picture's own pixels).
- **1**: fitted to the screen, always, also when the size mode is Stretch (stretched is no level; Escape goes back to
  it, 3.3).
- **2 to 9**: from fitted upward, each level the one before times the zoom factor (a setting, 3.7). A picture larger
  than the screen so has levels between fitted and 100% (zoomed out from the real size); 100% itself is level 0.
- The digit keys 0 to 9 go to that level. The picture opens in its size mode (Enlarge, Shrink, Fit, Stretch, as now),
  which may be no level at all (Shrink of a small picture: 100%, which is level 0).
- The levels as a percentage of the picture's own size, with a zoom factor of 1.5 (an example; the default is not
  decided, 3.7) on a screen of 1920 x 1080 (an example; the columns' pictures have the screen's proportions, so the
  percentages depend only on how much larger or smaller the picture is than the screen). "fit" marks fitted:

  | Level | Small (an icon), 128 x 72 | Medium, 1600 x 900 | Fit, 1920 x 1080 | Large, 2400 x 1350 | Very large, 3840 x 2160 | Enormous, 9600 x 5400 |
  |---|---|---|---|---|---|---|
  | 0 | 100 | 100 | 100 fit | 100 | 100 | 100 |
  | 1 | 1500 fit | 120 fit | 100 fit | 80 fit | 50 fit | 20 fit |
  | 2 | 2250 | 180 | 150 | 120 | 75 | 30 |
  | 3 | 3375 | 270 | 225 | 180 | 113 | 45 |
  | 4 | 5063 | 405 | 338 | 270 | 169 | 68 |
  | 5 | 7594 | 608 | 506 | 405 | 253 | 101 |
  | 6 | 11391 | 911 | 759 | 608 | 380 | 152 |
  | 7 | 17086 | 1367 | 1139 | 911 | 570 | 228 |
  | 8 | 25629 | 2050 | 1709 | 1367 | 854 | 342 |
  | 9 | 38443 | 3075 | 2563 | 2050 | 1281 | 513 |
- **The highest zoom**: 50000% of the picture's own size (one picture pixel 500 x 500 screen pixels), for every
  picture; a level, +, the wheel or a region that would go past it stops at it. It is not a matter of memory: the
  picture is decoded once at its own size, whatever the zoom, and only the part on the screen is drawn (the browser's
  tiles) [not yet checked in Imostra: the memory in the bottom bar while zooming in]. The picture is scaled by a
  transform, not by its element's size, so its laid-out size stays the picture's own [not yet checked: how a 50000%
  transform of an enormous picture draws].
- **Pixels zoomed in** (a setting, 3.7): "Smooth" blends each pixel into its neighbours; "Squares" shows each pixel as
  a square of its colour (no interpolation; CSS `image-rendering: pixelated`). Only above 100%; at 100% and below the
  picture is always scaled smoothly. P in full screen switches between the two at once, and keeps
  the choice as the setting (as Z keeps the size mode).
- **+ and -** (the main keys and the numeric keypad's) zoom in and out by the same factor, around the middle of the
  screen. The smallest zoom is 1% of the picture's own size, for every picture: - and the wheel stop there (a small
  picture is then a dot, or nothing to see; that is fine).
- **The wheel** zooms in and out by a factor of its own (a setting, 3.7; small, such as 5% a notch), around the point
  under the mouse. It no longer steps through the pictures (3.4).
- The size mode (Z, the setting) is what a picture opens in the first time. A picture zoomed or moved keeps its zoom
  and the part shown while Imostra runs, for the last 200 pictures zoomed or shown so (the one longest ago forgotten
  first; nothing kept after Imostra closes): stepping away and back (Ctrl+Left / Ctrl+Right) shows it as it was left, so
  the same part of several pictures can be compared. Escape (back to the size mode) and Z make it forget that.
- Zooming keeps the point under the middle of the screen (the keys) or under the mouse (the wheel) where it was, and
  draws in one step, from the picture already loaded (the browser scales it; 3.5 for the types it cannot show).
- **The zoom percentage**: after every zoom (+, -, the wheel, a digit, a region, Escape back) the new size shows centred,
  three quarters down the screen (not in the middle, where it would cover a small picture), as a percentage of the real size (100%: the picture's own pixels), and fades after the time set (3.7); a zoom
  meanwhile replaces it and starts the time again. Stretched, width and height differ: both are shown (120% x 95%).
  Switched off in the settings, nothing shows.

### 3.2 The mouse

- Drawing a rectangle with the right button over the picture (pressed, dragged, released) zooms so that the rectangle fills
  the screen, its proportions kept (the longer side fits; more of the picture shows on the other).
- While dragging, the rectangle is drawn; a drag smaller than [not yet decided] px is a click, not a region. Escape
  while drawing cancels the region (nothing zooms, full screen stays).
- A drag with the left button moves the picture while it does not fit (a click without moving does nothing; a
  double click closes full screen, as before). Full screen has no menu: a right click does nothing.
- The wheel zooms (3.1).

### 3.3 Moving through a picture that does not fit

When the picture is larger than the screen (zoomed in, or Enlarge showing a large picture at its own size):

- Left / Right / Up / Down: move it by [not yet decided] of the screen; Page Up / Page Down by a screen's height (a
  screen's width when it is only too wide); Home / End to its top-left and bottom-right.
- Escape: back to the size the picture opened in, as the size mode says (Enlarge: a large picture at its own size,
  part of it on the screen; Stretch: stretched). Escape at that size, or fitted (level 1), closes full screen as now.
- **The overview frame**: a small frame of the whole picture with the part on the screen marked in it, shown while the
  picture does not fit, after every zoom or move, at the place set (top or bottom; left, centre or right); it fades
  after the time set, a zoom or move meanwhile starting the time again. Time 0: it stays as long as the picture does
  not fit. Switched off in the settings, it never shows. At the same edge as the information (3.6): the frame goes
  nearest the corner, the information beside it.

### 3.4 Stepping through the pane's pictures

- Always, fitting or not: Ctrl+Left / Ctrl+Right the previous and next picture, Ctrl+Home / Ctrl+End the pane's first
  and last.
- When the picture fits: Left / Right, Page Up / Page Down and Home / End do so as well (as now).
- The wheel zooms (3.1); it does not step.

### 3.5 Full resolution for the types the browser cannot show

- HEIC, TIFF and RAW come from the host as a JPEG of the screen's size (plan 01 6.4). Zoomed past that size, the host
  is asked for the picture at its own size, decoded in the background; meanwhile the screen-sized one is shown scaled
  up. Plan 07 (preloading) keeps the screen-sized one; the full one only while shown.
- Very large pictures (more pixels than the browser handles well: [not yet measured]) are decoded at a size the
  screen can use at the level asked, not larger.

### 3.6 Information over the picture

- **Fields**: file name; full path; its number in the pane and how many (12 / 240); date taken; pixel size and file
  size; camera and lens; exposure; GPS coordinates; GPS place (below); rating; the zoom level. Read from the
  media store (plan 01 3.7), so showing them reads nothing from the disk.
- **Per field**: shown or not; with its name before it or not ("GPS: 52.1, 5.1" or "52.1, 5.1"); its place in the
  order. The fields shown appear in that order.
- **A field without a value** (no GPS in the picture, no rating): left out; or, when the setting "Show fields without
  information" is on and the field shows its name, shown as "unknown" ("GPS: unknown"). A field shown without its name
  and without a value is always left out (a bare "unknown" says nothing).
- **Place**: one block for all fields shown.
  - At the top or the bottom of the screen (aligned left, centre or right): the fields next to each other, wrapping to
    a next line when the screen's width is used.
  - At the left or the right of the screen (at its top, middle or bottom): the fields under each other.
  - Between two fields a clear divider: next to each other a vertical bar with space on both sides, under each other a
    thin line.
- **Look**: text colour, a background (none with a shadow behind the text, or a band of a colour and transparency),
  text size.
- **Alt+Space** shows or hides the information, remembered while Imostra runs (back to the setting "Show information"
  at the next start), for every full screen. Space keeps pausing a video, and the slideshow (plan 04). Alt+Space is
  also Windows' key for a window's system menu: the page takes the key first, so the menu does not open [not yet
  checked in WebView2: if Windows still opens it, `FullScreenForm` stops it (WM_SYSCOMMAND SC_KEYMENU)].
- **GPS place**: a place name for the picture's coordinates.
  - Offline first: a name found once is kept (in the media store, by coordinates rounded to [not yet decided]
    decimals, so pictures taken nearby share it); kept names are used without asking anything.
  - Online only when the setting "Look up place names online" is on (on by default) and Imostra may go online at
    all (App > Internet > "Allow Imostra to go online", off by default, the one switch for everything online): so by
    default nothing goes out, and allowing Imostra online is enough to get place names: a name not kept is asked of an
    online service (OpenStreetMap's Nominatim, its usage rules: one request a second, the app named, results kept),
    in the background; the field shows when the answer is in. Off, a place not kept shows as no value (3.6, a field
    without a value). Everything else of Imostra stays offline.

### 3.7 Settings

- Settings > Media > Full screen, below the size mode: "Show the zoom percentage" (on or off) and "for ... seconds"
  (how long it stays), default [not yet decided]; "Show the overview frame" (on or off), its place (top or bottom;
  left, centre or right) and "for ... seconds" (0: always while the picture does not fit), defaults [not yet
  decided]; the zoom factor (levels, + and -) and the wheel's factor, defaults [not yet decided]; "Pixels zoomed in": Smooth or Squares, default
  [not yet decided]; "Show information"
  (at start); "Look up place names online" (on; it needs the master switch; before the fields, as GPS place uses
  it); the fields in a list that can be put in order (up and down, or dragged),
  each with "Show" and "With its name"; "Show fields without information"; the place (top, bottom, left, right) and
  its alignment; the colours and text size. No preview of the layout in the settings: it is
  tried in full screen.

### 3.8 Tests

- Page (fitBox and its zoomed sibling, plain functions): the levels for a picture fitted below and above 100% (the
  examples of 3.1), + and -, the wheel at a point, a region on a wide and a tall
  picture; moving clamped at the edges; Escape from each state; every way of zooming in stopping at 50000%, - and the
  wheel out stopping at 1%.
- Pixels zoomed in: Smooth and Squares above 100%, smooth at 100% and below.
- Keys per state: fits / does not fit, Ctrl or not; the first and last picture.
- The zoom percentage: the text per level and for a stretched picture; shown for the time set, a second zoom
  restarting it; not shown when switched off.
- The overview frame: at each place; its marked part following zooms and moves; faded after the time set, kept with
  time 0, never shown when switched off or when the picture fits.
- In the test copy, over CDP: a large JPEG zoomed by keys and by a region, moved through, Escape; a HEIC zoomed past
  the screen gets its full resolution; the information shown and placed as set (at the bottom wrapping on a narrow
  screen, at the right one under the other, the dividers between), in the order set, names shown per field, a field
  without a value left out or "unknown" as set, Alt+Space hiding it and still hidden in
  the next full screen; a GPS place kept, and none asked online with the setting off.

## 4. Open questions

None.

## 5. (not used)

## 6. As built

### 6.1 Zoom, moving, stepping

- `src/web/fullscreenzoom.js`: the sizes as plain functions (levels, zoom by a factor around a point, a region, moving,
  the percentage, the part shown), so the tests run them; `src/web/fullscreen.js` uses them. A picture is laid out at
  its own size (its pixels / the screen's scale) and scaled by a transform; a video keeps its box and does not zoom.
- Chosen in the build, not measured: a drag smaller than 8 px is a click; an arrow moves a tenth of the screen; the
  zoom percentage shows one decimal below 10% ("2.5%").
- A level makes the zoom the same across and down (a stretched picture loses its stretch); +, - and the wheel keep it.
- Escape: back to the view the picture opened in (its size mode), unless it is that view or fitted: then it closes.
  Z sets the opened view anew.
- Zoom kept per picture: in the full screen page (it stays loaded while Imostra runs, one per window), by the
  picture's path: its zoom and the point of the picture in the middle of the screen (`keepView`, `keptView`), so it
  comes back the same on a screen of another size. A picture shown in its size mode keeps nothing. At most 200
  pictures (`KeptMax`), the one used longest ago dropped first. When a picture
  opens zoomed, the zoom percentage shows.
- P: `fullscreen.js` switches the setting it has and draws again; the host writes `fullScreenPixels` (`pixels`), as
  `size` for Z. The note at the bottom says which.
- The wheel no longer steps; on a video it does nothing. Right click has no menu.
- Full resolution: the host says per item whether the browser shows the type; for one it does not, the picture's own
  size comes with its details (Windows' pixel size), and zoomed past what was loaded, the host is asked for it at that
  size (`~media/file` with the picture's own width and height; the host's limit of 8192 px a side holds). Checked
  with a RAW on the share (Minolta MRW, 3272 x 2456) on a 3440 x 1440 screen: the host's picture came at its own
  3272 x 2456, the information said that size, the zoom 59% (1440 / 2456). [Not yet checked: a HEIC, and a RAW larger
  than the screen, where zooming past the screen asks the host again.]
- Memory while zooming, in the test copy (a 6000 x 3375 JPEG on a 3440 x 1440 screen, the bottom bar's figure after
  ten seconds each): 897 MB fitted, 817 MB at 50000%, 851 MB fitted again. Zooming in does not take memory.

### 6.2 The overview frame

- 200 CSS px on its longer side [chosen, not measured], the store's largest thumbnail in it, the part on the screen
  marked. Shown also when a picture opens without fitting (Enlarge). At the information's edge, the information moves
  aside while the frame is shown.

### 6.3 The information

- The fields and their values: `infoValues` and `infoLines` (fullscreenzoom.js). Number: "3 / 12"; Size: "6000 x 3375,
  950 KB"; Camera: the maker left out when the model starts with it; Exposure: time, f-number, ISO, focal length;
  Rating: stars.
- The values come from the host (`details`): Windows' property values through the media store (`Library.Props`, on an
  STA thread), asked when a picture is shown and for its neighbours.
- Alt+Space: kept in the host (`FullScreenForm`, static) while Imostra runs; until the first Alt+Space the setting
  "Show information" holds. Pressed for real, the key never reached the page: Windows' system keys go from WebView2
  to the window (`AcceleratorKeyPressed`), which the WinForms control raises as its `KeyDown`. `FullScreenForm` takes
  Alt+Space there (handled, so not on to Windows) and tells the page (`toggleInfo`); the page's own handler stays for
  a key that does reach it. `FullScreenForm` also drops Windows' system menu key (WM_SYSCOMMAND SC_KEYMENU with a
  space). Checked by the user with real keys: Alt+Space shows and hides the information.

### 6.4 The GPS place

- `src/Media/Places.cs`: kept in the central media store (a table `places`) by the coordinates rounded to 2 decimals,
  about a kilometre [chosen, not measured], and in memory. Online only with the setting "Look up place names online"
  (on by default, but only with the master switch on, which is off by default): Nominatim's reverse lookup, one request a second at most, the app named in the request
  ("Imostra/1.0"), the system's language asked; "Town, Country" from its answer. Nothing was sent online in the build
  or the tests; the user switched it on and the place names came.

- The master switch: `allowOnline` (Settings > App > Internet), off by default. Off, no place name is asked whatever
  "Look up place names online" says; the settings window greys that row and says why, and the field list's warning
  under GPS place names the switch that is off. The same switch covers the frame's remote images in previews
  (`previewRemoteImages`; `app.js`, marked `Imostra:`).

- The Info pane (Alt+I) shows the place too: a "Place" row in its Image group (`Places.AddTo`, from the frame's
  `fileInfo` in `MainForm`, marked `Imostra:`): the name kept, or asked online when both switches allow it, waiting at
  most 2 s [chosen, not measured] (a name that comes later is kept for the next time); otherwise it says why it is
  unknown. Tried in the test copy: the row after Longitude, "unknown (Allow Imostra to go online ...)".

### 6.5 Settings

- Settings > Media > Full screen, after the size mode: the zoom step (50%), the wheel's zoom (5%), pixels zoomed in
  (Smooth), the zoom percentage (on, 1.5 s), the overview frame (on, bottom right, 3 s), information at start (on), the
  fields (name, number, date taken, GPS coordinates
  and GPS place shown), fields without information (off), the place (bottom, at the start), the
  text colour (white), the background (a black band at 50%), the text size (14 px), place names online (on, with the master switch
  off). The numbers are starting values, not measured.
- The fields: a list of their own in the settings window (`settings.js`, kind `infoFields`, marked `Imostra:`): Show,
  With its name (disabled while Show is off: it changes nothing then), Up and Down per field. GPS place shown while
  "Look up place names online" is off: a warning under it that only names found before show.

### 6.6 Tests

- Unit (`tests/Imostra.Tests/FullScreenZoomTests.cs`): the levels are the table of 3.1, every column; zooming stops
  at 50000% (a level and a region too) and at 1%; the wheel keeps the point under the mouse; a wide and a tall region,
  a click; moving inside the edges (Home, End, an arrow, Page Down, only too wide), a picture that fits stays in the
  middle; the opened and the fitted view for Escape; a kept view back the same, and on a screen of another size the same zoom and middle; the percentage, stretched too; the fields in their order, with
  and without name and value; the values of a picture. `PlacesTests`: the rounding, south and west, the name.
- In the test copy (over CDP, a 6000 x 3375 JPEG): opened fitted with the information at the bottom; 0 to 100% with
  the percentage and the overview frame (its mark at the bottom right after End); 50000% with square pixels; Escape
  back to fitted, then closed; Right moving the zoomed picture, Ctrl+Right and Ctrl+End stepping, Home on a fitted
  one going to the first; a region to 489%, the wheel, a picture dragged; a picture zoomed to 100% at its end, the next one zoomed
  to level 3 at its start: Ctrl+Left and Ctrl+Right showing each as left, Escape making the second open fitted again;
  Alt+Space hiding the information and still
  hidden in the next full screen; a JPEG with GPS and a camera in its EXIF: "GPS: 52.01253 N, 4.35837 E",
  the camera, the place "unknown" (none kept, online off); the size from the picture's details; GPS and place "unknown" with that setting on.
  The settings' field list: Down and Reset. The settings' search for "online": only the matching rows (a row the
  search left out stayed visible before: `.st-row`'s display, fixed in `settings.css`, marked `Imostra:`; Foldex has
  the same); the online rows greyed with the master switch off, enabled with it on.
- The whole suite: everything passes but Foldex's `FolderSizesTests.WhatARecordTakes` (plan 01 6.6).
