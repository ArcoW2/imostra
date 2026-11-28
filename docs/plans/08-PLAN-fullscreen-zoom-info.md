# Plan 08: Full screen: zooming, moving through a picture, and information over it

Status: not started; see Status.

- 2026-11-28: draft.

Builds on plan 01 3.12 (full screen: the size modes Enlarge, Shrink, Fit, Stretch; Left / Right; Z) and 6.4 (how it
is built: `src/web/fullscreen.js`, `src/Media/FullScreenForm.cs`). Plan 04 (slideshow) uses full screen's keys.

## 1. What this is about

Full screen shows a picture in one of four size modes and steps through the pane's pictures, nothing more: no zooming
in on a detail, no way to move through a picture larger than the screen, no information about the picture shown.

## 2. The solution, in brief

Full screen gets zoom levels: 0 is the real size (100%), 1 is always fitted, 2 to 9 go up
from fitted by a factor; zooming goes from 1% to 50000% of the picture's own size; zoomed in, its pixels blend smoothly or show as
squares, as a setting says. + and - and the wheel zoom by a factor, a region drawn with the mouse is zoomed to fill the
screen, a right drag moves the picture. While the picture does not fit on the screen, the arrows, Page Up / Page Down
and Home / End move through it; Escape first takes it back to the size it opened in (the size mode: stretched when that is the setting); Escape at that
size or fitted closes. Ctrl+Left / Ctrl+Right always step to the pane's previous or next picture,
Ctrl+Home / Ctrl+End to its first and last; when the picture fits, the plain keys do that as well. Information about
the picture (name, path, GPS, place, ...) is shown over it as Settings > Media > Full screen says: which fields, in
which order, each with or without its name, where (at the top or bottom next to each other, at the left or right
under each other), in which colours. Alt+Space shows or hides it, remembered while Imostra runs. A GPS place name is
looked up online only when a setting allows it, and kept once found. A zoom
shows its percentage in the middle of the screen for a while, if the setting says so and for as long as it says; a
small frame of the whole picture shows which part is on the screen, where and for as long as the setting says.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Zoom levels | 0 real size; 1 fitted; 2 to 9 by a factor from fitted; 1% to 50000%; smooth or square pixels; + and -, the wheel | -- | 3.1 |
| Zoom percentage | the percentage in the middle of the screen after a zoom; on or off, how long | zoom levels | 3.1; 3.7 |
| Mouse | a left drag zooms a region to fill the screen; a right drag moves the picture | zoom levels | 3.2 |
| Moving through | arrows, Page Up / Down, Home / End while the picture does not fit; Escape back to the size opened in | zoom levels | 3.3 |
| Overview frame | the small frame of the whole picture, the part shown in it; on or off, its place, how long | moving through | 3.3; 3.7 |
| Stepping | Ctrl+Left / Right, Ctrl+Home / End always; the plain keys when the picture fits | -- | 3.4 |
| Full resolution | HEIC, TIFF, RAW at their own size when zoomed past the screen | zoom levels | 3.5 |
| Information | the fields over the picture: which, their order, names, place and colours; Alt+Space on and off | -- | 3.6 |
| GPS place | the place name: from what was found before, online only when allowed | information | 3.6 |
| Settings | Settings > Media > Full screen: the information and how it is shown | information | 3.7 |
| Tests | the level and box per key; the keys per state; the fields | -- | 3.8 |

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
  picture is always scaled smoothly.
- **+ and -** (the main keys and the numeric keypad's) zoom in and out by the same factor, around the middle of the
  screen. The smallest zoom is 1% of the picture's own size, for every picture: - and the wheel stop there (a small
  picture is then a dot, or nothing to see; that is fine).
- **The wheel** zooms in and out by a factor of its own (a setting, 3.7; small, such as 5% a notch), around the point
  under the mouse. It no longer steps through the pictures (3.4).
- The size mode (Z, the setting) stays what the picture opens in; a zoom lasts for the picture shown: the next picture
  opens in the size mode again.
- Zooming keeps the point under the middle of the screen (the keys) or under the mouse (the wheel) where it was, and
  draws in one step, from the picture already loaded (the browser scales it; 3.5 for the types it cannot show).
- **The zoom percentage**: after every zoom (+, -, the wheel, a digit, a region, Escape back) the new size shows in the
  middle of the screen as a percentage of the real size (100%: the picture's own pixels), and fades after the time set (3.7); a zoom
  meanwhile replaces it and starts the time again. Stretched, width and height differ: both are shown (120% x 95%).
  Switched off in the settings, nothing shows.

### 3.2 The mouse

- Drawing a rectangle with the mouse over the picture (pressed, dragged, released) zooms so that the rectangle fills
  the screen, its proportions kept (the longer side fits; more of the picture shows on the other).
- While dragging, the rectangle is drawn; a drag smaller than [not yet decided] px is a click, not a region.
- A drag with the right button moves the picture while it does not fit (a right click without moving does nothing;
  full screen has no menu).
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
  - Online only when the setting "Look up place names online" is on (off by default): a name not kept is asked of an
    online service (OpenStreetMap's Nominatim, its usage rules: one request a second, the app named, results kept),
    in the background; the field shows when the answer is in. Off, a place not kept shows as no value (3.6, a field
    without a value). Everything else of Imostra stays offline.

### 3.7 Settings

- Settings > Media > Full screen, below the size mode: "Show the zoom percentage" (on or off) and "for ... seconds"
  (how long it stays), default [not yet decided]; "Show the overview frame" (on or off), its place (top or bottom;
  left, centre or right) and "for ... seconds" (0: always while the picture does not fit), defaults [not yet
  decided]; the zoom factor (levels, + and -) and the wheel's factor, defaults [not yet decided]; "Pixels zoomed in": Smooth or Squares, default
  [not yet decided]; "Show information"
  (at start); the fields in a list that can be put in order (up and down, or dragged),
  each with "Show" and "With its name"; "Show fields without information"; the place (top, bottom, left, right) and
  its alignment; the colours and text size; "Look up place names online" (off). A preview of the layout in the settings: [not yet decided whether wanted].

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
