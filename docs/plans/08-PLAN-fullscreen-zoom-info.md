# Plan 08: Full screen: zooming, moving through a picture, and information over it

Status: not started; see Status.

- 2026-11-28: draft.

Builds on plan 01 3.12 (full screen: the size modes Enlarge, Shrink, Fit, Stretch; Left / Right; Z) and 6.4 (how it
is built: `src/web/fullscreen.js`, `src/Media/FullScreenForm.cs`). Plan 04 (slideshow) uses full screen's keys.

## 1. What this is about

Full screen shows a picture in one of four size modes and steps through the pane's pictures, nothing more: no zooming
in on a detail, no way to move through a picture larger than the screen, no information about the picture shown.

## 2. The solution, in brief

Full screen gets zoom levels: 0 is fitted (or stretched, as the setting says); 1, 2, 3 and on go up by a factor from
the smaller of fitted and real size, so a large picture has zoomed-out levels between fitted and 100%, and 100% and
fitted are always levels themselves. + and - and the wheel zoom by a factor, a region drawn with the mouse is zoomed
to fill the screen, a right drag moves the picture. While the
picture does not fit on the screen, the arrows, Page Up / Page Down and Home / End move through it; Escape first takes
it back to fitted or stretched, then closes. Ctrl+Left / Ctrl+Right always step to the pane's previous or next picture,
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
| Zoom levels | 0 fitted or stretched; 1 and on by a factor from the smaller of fitted and 100%; + and -, the wheel | open question 1 | 3.1 |
| Zoom percentage | the percentage in the middle of the screen after a zoom; on or off, how long | zoom levels | 3.1; 3.7 |
| Mouse | a left drag zooms a region to fill the screen; a right drag moves the picture | zoom levels | 3.2 |
| Moving through | arrows, Page Up / Down, Home / End while the picture does not fit; Escape back to fitted | zoom levels | 3.3 |
| Overview frame | the small frame of the whole picture, the part shown in it; on or off, its place, how long | moving through | 3.3; 3.7 |
| Stepping | Ctrl+Left / Right, Ctrl+Home / End always; the plain keys when the picture fits | -- | 3.4 |
| Full resolution | HEIC, TIFF, RAW at their own size when zoomed past the screen | zoom levels | 3.5 |
| Information | the fields over the picture: which, their order, names, place and colours; Alt+Space on and off | -- | 3.6 |
| GPS place | the place name: from what was found before, online only when allowed | information | 3.6 |
| Settings | Settings > Media > Full screen: the information and how it is shown | information | 3.7 |
| Tests | the level and box per key; the keys per state; the fields | -- | 3.8 |

## 3. Details

### 3.1 Zoom levels

- **0**: fitted to the screen, or stretched when the size mode setting is Stretch. Enlarge and Shrink open as now; 0
  takes them to fitted. Escape goes back to it (3.3).
- **1, 2, 3, ...**: from the smaller of fitted and real size (100%) upward, each level the one before times the zoom
  factor (a setting, 3.7). The level that would pass 100% or fitted is that size exactly, so both are always a level.
  With a factor of 1.5: a picture fitted at 50% has 1 = 50%, 2 = 75%, 3 = 100%, 4 = 150%; a picture fitted at 200% has
  1 = 100%, 2 = 150%, 3 = 200%, 4 = 300%. A large picture so has zoomed-out levels between fitted and 100%. The digit
  keys 0 to 9 go to that level.
- **+ and -** (the main keys and the numeric keypad's) zoom in and out by the same factor, around the middle of the
  screen; - goes no smaller than the smaller of fitted and real size.
- **The wheel** zooms in and out by a factor of its own (a setting, 3.7; small, such as 5% a notch), around the point
  under the mouse. It no longer steps through the pictures (3.4).
- The size mode (Z, the setting) stays what the picture opens in; a zoom lasts for the picture shown: the next picture
  opens in the size mode again.
- Zooming keeps the point under the middle of the screen (the keys) or under the mouse (the wheel) where it was, and
  draws in one step, from the picture already loaded (the browser scales it; 3.5 for the types it cannot show).
- **The zoom percentage**: after every zoom (+, -, the wheel, a digit, a region, Escape back to fitted) the new size shows in the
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
- Escape: back to level 0, fitted or stretched, also when the size mode is Enlarge (which would show part of a large
  picture). Escape at level 0, or with a picture that fits, closes full screen as now.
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
  decided]; the zoom factor (levels, + and -) and the wheel's factor, defaults [not yet decided]; "Show information"
  (at start); the fields in a list that can be put in order (up and down, or dragged),
  each with "Show" and "With its name"; "Show fields without information"; the place (top, bottom, left, right) and
  its alignment; the colours and text size; "Look up place names online" (off). A preview of the layout in the settings: [not yet decided whether wanted].

### 3.8 Tests

- Page (fitBox and its zoomed sibling, plain functions): the levels for a picture fitted below and above 100% (the
  examples of 3.1), + and -, the wheel at a point, a region on a wide and a tall
  picture; moving clamped at the edges; Escape from each state.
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

1. **Level 0.** The first description had 0 as real size and 1 as fitted; the examples have 0 as fitted and 1 as the
   smaller of fitted and 100%. The plan takes the examples (3.1): 0 fitted, so Escape and 0 are the same, and 100% is
   always one of 1, 2, 3, ... Right?
