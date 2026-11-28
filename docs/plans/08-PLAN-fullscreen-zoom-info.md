# Plan 08: Full screen: zooming, moving through a picture, and information over it

Status: not started; see Status.

- 2026-11-28: draft.

Builds on plan 01 3.12 (full screen: the size modes Enlarge, Shrink, Fit, Stretch; Left / Right; Z) and 6.4 (how it
is built: `src/web/fullscreen.js`, `src/Media/FullScreenForm.cs`). Plan 04 (slideshow) uses full screen's keys.

## 1. What this is about

Full screen shows a picture in one of four size modes and steps through the pane's pictures, nothing more: no zooming
in on a detail, no way to move through a picture larger than the screen, no information about the picture shown.

## 2. The solution, in brief

Full screen gets zoom levels: 0 is the picture's real size, 1 fitted (or stretched, as the setting says), 2, 3, 4 and
on further in; + and - zoom in and out, and a region drawn with the mouse is zoomed to fill the screen. While the
picture does not fit on the screen, the arrows, Page Up / Page Down and Home / End move through it; Escape first takes
it back to fitted or stretched, then closes. Ctrl+Left / Ctrl+Right always step to the pane's previous or next picture,
Ctrl+Home / Ctrl+End to its first and last; when the picture fits, the plain keys do that as well. Information about
the picture (name, path, GPS, place, ...) is shown over it as Settings > Media > Full screen says: which fields, in
which order, each with or without its name, where (at the top or bottom next to each other, at the left or right
under each other), in which colours. Space shows or hides it, remembered while Imostra runs. A zoom
shows its percentage in the middle of the screen for a while, if the setting says so and for as long as it says; a
small frame of the whole picture shows which part is on the screen, where and for as long as the setting says.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Zoom levels | 0 real size, 1 fitted or stretched, 2 and on further in; + and - | open questions 1, 2 | 3.1 |
| Zoom percentage | the percentage in the middle of the screen after a zoom; on or off, how long | zoom levels | 3.1; 3.7 |
| Region | a region drawn with the mouse zoomed to fill the screen | open question 3 | 3.2 |
| Moving through | arrows, Page Up / Down, Home / End while the picture does not fit; Escape back to fitted | zoom levels | 3.3 |
| Overview frame | the small frame of the whole picture, the part shown in it; on or off, its place, how long | moving through | 3.3; 3.7 |
| Stepping | Ctrl+Left / Right, Ctrl+Home / End always; the plain keys when the picture fits | -- | 3.4 |
| Full resolution | HEIC, TIFF, RAW at their own size when zoomed past the screen | zoom levels | 3.5 |
| Information | the fields over the picture: which, their order, names, place and colours; Space on and off | open questions 4, 5, 6 | 3.6 |
| Settings | Settings > Media > Full screen: the information and how it is shown | information | 3.7 |
| Tests | the level and box per key; the keys per state; the fields | -- | 3.8 |

## 3. Details

### 3.1 Zoom levels

- **0**: the picture at its real size, one pixel of it on one pixel of the screen (as Enlarge shows a larger one now).
- **1**: fitted to the screen, or stretched when the size mode setting is Stretch. Enlarge and Shrink open as now; 1
  takes them to fitted.
- **2, 3, 4, ...**: further in, each larger than the one before: open question 1. The digit keys 0 to 9 go to that
  level.
- **+ and -** (the main keys and the numeric keypad's) zoom in and out by a step (open question 2), around the middle
  of the screen; at fitted, - goes no smaller than [open question 2].
- The size mode (Z, the setting) stays what the picture opens in; a zoom lasts for the picture shown: the next picture
  opens in the size mode again.
- Zooming keeps the point under the middle of the screen where it was (+, -, digits) and draws in one step, from the
  picture already loaded (the browser scales it; 3.5 for the types it cannot show).
- **The zoom percentage**: after every zoom (+, -, a digit, a region, Escape back to fitted) the new size shows in the
  middle of the screen as a percentage of the real size (100% is level 0), and fades after the time set (3.7); a zoom
  meanwhile replaces it and starts the time again. Stretched, width and height differ: both are shown (120% x 95%).
  Switched off in the settings, nothing shows.

### 3.2 A region zoomed in

- Drawing a rectangle with the mouse over the picture (pressed, dragged, released) zooms so that the rectangle fills
  the screen, its proportions kept (the longer side fits; more of the picture shows on the other).
- While dragging, the rectangle is drawn; a drag smaller than [not yet decided] px is a click, not a region.
- Moving the picture with the mouse while zoomed in: open question 3.

### 3.3 Moving through a picture that does not fit

When the picture is larger than the screen (zoomed in, or Enlarge showing a large picture at its own size):

- Left / Right / Up / Down: move it by [not yet decided] of the screen; Page Up / Page Down by a screen's height (a
  screen's width when it is only too wide); Home / End to its top-left and bottom-right.
- Escape: back to level 1, fitted or stretched, also when the size mode is Enlarge (which would show part of a large
  picture). Escape at level 1, or with a picture that fits, closes full screen as now.
- **The overview frame**: a small frame of the whole picture with the part on the screen marked in it, shown while the
  picture does not fit, after every zoom or move, at the place set (top or bottom; left, centre or right); it fades
  after the time set, a zoom or move meanwhile starting the time again. Time 0: it stays as long as the picture does
  not fit. Switched off in the settings, it never shows. At the same edge as the information (3.6): the frame goes
  nearest the corner, the information beside it.

### 3.4 Stepping through the pane's pictures

- Always, fitting or not: Ctrl+Left / Ctrl+Right the previous and next picture, Ctrl+Home / Ctrl+End the pane's first
  and last.
- When the picture fits: Left / Right, Page Up / Page Down and Home / End do so as well (as now).
- The wheel steps as now.

### 3.5 Full resolution for the types the browser cannot show

- HEIC, TIFF and RAW come from the host as a JPEG of the screen's size (plan 01 6.4). Zoomed past that size, the host
  is asked for the picture at its own size, decoded in the background; meanwhile the screen-sized one is shown scaled
  up. Plan 07 (preloading) keeps the screen-sized one; the full one only while shown.
- Very large pictures (more pixels than the browser handles well: [not yet measured]) are decoded at a size the
  screen can use at the level asked, not larger.

### 3.6 Information over the picture

- **Fields**: file name; full path; its number in the pane and how many (12 / 240); date taken; pixel size and file
  size; camera and lens; exposure; GPS coordinates; GPS place (open question 5); rating; the zoom level. Read from the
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
- **Space** shows or hides the information (open question 4 for the video's and the slideshow's use of Space);
  remembered while Imostra runs, for every full screen, starting from the setting "Show information" (open question
  6).

### 3.7 Settings

- Settings > Media > Full screen, below the size mode: "Show the zoom percentage" (on or off) and "for ... seconds"
  (how long it stays), default [not yet decided]; "Show the overview frame" (on or off), its place (top or bottom;
  left, centre or right) and "for ... seconds" (0: always while the picture does not fit), defaults [not yet
  decided]; "Show information" (at start); the fields in a list that can be put in order (up and down, or dragged),
  each with "Show" and "With its name"; "Show fields without information"; the place (top, bottom, left, right) and
  its alignment; the colours and text size. A preview of the layout in the settings: [not yet decided whether wanted].

### 3.8 Tests

- Page (fitBox and its zoomed sibling, plain functions): the box for each level, + and -, a region on a wide and a tall
  picture; moving clamped at the edges; Escape from each state.
- Keys per state: fits / does not fit, Ctrl or not; the first and last picture.
- The zoom percentage: the text per level and for a stretched picture; shown for the time set, a second zoom
  restarting it; not shown when switched off.
- The overview frame: at each place; its marked part following zooms and moves; faded after the time set, kept with
  time 0, never shown when switched off or when the picture fits.
- In the test copy, over CDP: a large JPEG zoomed by keys and by a region, moved through, Escape; a HEIC zoomed past
  the screen gets its full resolution; the information shown and placed as set (at the bottom wrapping on a narrow
  screen, at the right one under the other, the dividers between), in the order set, names shown per field, a field
  without a value left out or "unknown" as set, Space hiding it and still hidden in
  the next full screen.

## 4. Open questions

1. **What 2, 3, 4 are.** Multiples of the fitted size (2 is twice fitted), or of the real size (2 is 200%)? For a large
   photo fitted at a third of its size, 2 x fitted is still smaller than real size; for a small picture enlarged to fit,
   200% is smaller than fitted. Suggestion: multiples of the fitted size.
2. **The step of + and -.** A factor per press (suggestion: 1.25, so three presses about double), or from level to
   level? And how far out - goes: suggestion, down to fitted or real size, whichever is smaller.
3. **The mouse while zoomed in.** A left drag draws a region (3.2); moving the picture by mouse then needs another
   button: suggestion, a drag with the right or middle button moves it. And Ctrl+wheel zooms at the mouse pointer?
   Suggestion: yes.
4. **Space.** Space now pauses a video, and plan 04's slideshow pauses with it. With Space for the information: a
   video pauses by a click on it or with K, and the slideshow with P? Suggestion: yes.
5. **GPS place.** A place name from coordinates needs a list of places. Online (a service such as OpenStreetMap's sends
   every picture's coordinates out) or offline (a free list of places, GeoNames, downloaded once into the data folder,
   looked up locally)? Suggestion: offline; downloaded when the field is first switched on.
6. **"Per session".** Remembered while Imostra runs (back to the setting at the next start), or kept with the project
   and its session as the layout is? Suggestion: while Imostra runs.
