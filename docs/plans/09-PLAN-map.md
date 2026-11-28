# Plan 09: A map of the pictures, in full screen

Status: not started; see Status.

- 2026-11-28: draft.

Builds on plan 01 (the media store, full screen 3.12) and plan 08 (full screen's keys, the GPS fields and place
names, 3.6; the master switch for going online, 6.4). Nothing waits on the disk (plan 01 3.13).

## 1. What this is about

Pictures with a GPS location can only be seen one by one, as coordinates in full screen's information. There is no
way to see where the pictures of a folder, or a selection of them, were taken, nor to go from picture to picture by
where they were taken.

## 2. The solution, in brief

A map in full screen shows the pictures of the active pane's folder, or only the selected ones when several are
selected, each at its location as a small picture, zoomed so they all fit; it zooms and moves as maps do. It opens
from the ribbon (Home > Map), with Ctrl+M in a pane, and with M from a picture in full screen (that picture focused
on the map). Pictures too close together show as a circle with their number, spread out with lines to their places
on hover or a click. Hovering over a picture shows it larger; a click or Enter opens it full screen, and Escape there
goes back to the map as it was left. The arrow keys go from picture to picture by their place on the map. One picture
of the world, with the large cities, ships with Imostra, so the map works offline; when Imostra may go online, the
tiles of the place zoomed to come from OpenStreetMap and are kept on disk, within a size set in the settings (at
least the Netherlands in a reasonable quality), with a button to empty that store.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| The pictures | the folder's or the selected ones; their locations from the media store, in the background | -- | 3.1 |
| The map | the pictures on it, zoomed to fit; zoom and move | -- | 3.2 |
| Close together | a circle with the number; spread out with lines on hover or click | -- | 3.3 |
| Hover, click, Enter | a larger picture on hover; a click or Enter opens it full screen, Escape back to the map as left | -- | 3.4 |
| Arrow keys | from picture to picture by place on the map | -- | 3.5 |
| Opening and Escape | Home > Map, Ctrl+M, M in full screen; Escape closes a spread circle, then the map | -- | 3.6 |
| The shipped map | one picture of the world (Natural Earth) with the large cities, in Imostra | -- | 3.7 |
| Tiles online | the tiles of a place zoomed to, from OpenStreetMap when allowed | -- | 3.8 |
| The tile store | kept on disk within a size (at least the Netherlands), offline too; Empty | -- | 3.8 |
| Settings | Settings > Media > Map | -- | 3.9 |
| Tests | the pictures chosen, the fit, the circles, the arrow keys' next picture, offline | -- | 3.10 |

## 3. Details

### 3.1 The pictures on the map

- **Which**: those of the active pane. Two or more selected: only the selected ones. Otherwise every picture and video
  of its folder as the pane shows them (its filter applies). The selection is not changed by the map, whatever is
  done on it.
- **Their locations**: Windows' GPS values (`System.GPS.LatitudeDecimal`, `LongitudeDecimal` and their N/S, E/W, as
  plan 08 6.4 `Places.Position`), through the media store (`Library.Props`): read once and kept, so a folder seen
  before shows its map at once. Read in the background; a picture comes onto the map when its location is in.
- **Without a location**: not on the map. The map says how many of the pictures have none ("12 of 240 without a
  location"), so a map with few pictures is not mistaken for all of them.
- **None with a location**: the map says so, instead of an empty map.

### 3.2 The map

- **In full screen only**, in full screen's window (plan 01 3.12): not in the preview (the preview is for pictures,
  and would need a bar of its own).
- **The pictures on it**: each as a small square thumbnail (the store's smallest size) at its location, with a thin
  frame; the focused one (3.5) marked.
- **Fit**: opened, the map is zoomed and centred so every picture on it fits, with a margin. One picture alone, or all
  at one spot: a zoom showing its surroundings [the zoom: not yet decided].
- **Zoom and move**: the wheel zooms around the point under the mouse, + and - around the middle; a left drag moves
  the map (as a left drag moves a picture in full screen, plan 08 3.2); a key to fit everything again [the key: not yet
  decided; 0, as full screen's level 0 is a reset? or F].
- **The library**: Leaflet, with its cluster add-on for 3.3 (used offline from Imostra's own files, as pdf.js is now:
  `src/web/frame/vendor`, their versions in `versions.json`) [their sizes and licences: not yet checked; Leaflet is
  BSD-2-Clause and Leaflet.markercluster MIT as far as known, to be checked].

### 3.3 Pictures close together

- **A circle with the number**: pictures closer together on the screen than [not yet decided] px at the zoom shown
  are one circle with their number; zooming in, a circle splits as its pictures come apart.
- **Spread out**: on hover over a circle, or a click on it, its pictures are drawn at some distance around it, each
  with a line to its exact location.
  - **Hover**: spread while the mouse is over the circle or its pictures; closed again when it leaves.
  - **Click**: spread until a click anywhere outside its pictures (a click on one of its pictures opens it, 3.4); the
    circle stays open meanwhile, whatever the mouse does.
- **Escape** closes a circle opened by a click (3.6).
- Pictures at exactly one spot (a burst, a tripod) are spread the same way at any zoom.

### 3.4 Hover, click, Enter

- **Hover** over a picture on the map (or the focused one, 3.5): the picture larger (the store's largest thumbnail,
  384 px), its name and date taken, beside it; it goes when the mouse leaves. Shown after a short rest of the mouse
  [how long: not yet decided], so moving across the map does not flash pictures.
- **Click**, or **Enter** on the focused picture: the picture full screen, with the map's pictures as the list it
  steps through (Ctrl+Left, Ctrl+Right, plan 08 3.4), in the pane's order.
- **Escape** in that full screen picture: back to the map exactly as it was left: its zoom and place, a circle that
  was open still open, the picture just shown the focused one (when the user stepped on to another picture, that
  one).

### 3.5 The arrow keys

- One picture on the map has the focus (marked); at first the one the pane focuses (or the picture M was pressed on,
  3.6), if it is on the map, else the one nearest the middle.
- An arrow key moves the focus to the next picture in that direction by its place on the map: among the pictures
  that lie in that direction (within 45 degrees either side of it), the nearest; with none there, the focus stays.
  The map moves when the focused picture would leave the screen.
- Into a circle: the focus going to a circle opens it (as a click) and goes to its picture in that direction; the
  arrows then go through its spread pictures, and out of it to the next picture on the map.
- The hover picture (3.4) shows for the focused picture too, so the keys alone are enough.

### 3.6 Opening the map, and Escape

- **Home > Map** on the ribbon, and **Ctrl+M** while a pane has the keyboard (a plain M there types to find an item;
  Ctrl+M is free in keys.json): the map of the active pane's pictures (3.1) in full screen.
- **M in full screen** on a picture: the map of the pictures full screen goes through, that picture focused on it;
  when full screen came from the map, M goes back to the map as it was left (as Escape does, 3.4).
- **Escape on the map**: a circle open (3.3): it closes. Nothing open: the map closes, and with it full screen (back
  to the pane, its cursor on the picture focused on the map).

### 3.7 The map that ships with Imostra

Imostra must be able to stay wholly offline (plan 08 6.4).

- **One picture of the world** ships with Imostra: land and water, coastlines and country borders, drawn once from
  Natural Earth's data (public domain) in the map's projection (Web Mercator), so the map's tiles line up with it.
  Offline, and wherever no tile is kept (3.8), the map shows this picture, enlarged as far as is zoomed in: coarse up
  close, enough to see the country and the region.
- **No detailed world ahead**: OpenStreetMap's tile servers may not be used to fetch the world ahead (their usage
  policy forbids bulk downloading), so no detailed map is fetched beforehand; detail comes only as places are looked
  at online (3.8).
- **The large cities**: drawn over the picture as points with their names (Natural Earth's populated places, public
  domain), sharp at any zoom, so the large cities show where they are when, for instance, the whole of the Netherlands
  is on the screen.
- **Its size**: [the picture's width and its size in the exe: not yet decided; a few thousand pixels, measured in the
  build].
- **The attribution**: "Natural Earth" for the picture; "(c) OpenStreetMap contributors" whenever OpenStreetMap's
  tiles are shown, as their licence asks.

### 3.8 Tiles from OpenStreetMap, and the tile store

- **Online, when allowed**: a place zoomed to beyond what the shipped map has, or where it is coarse, gets its tiles
  from OpenStreetMap's tile servers when "Map detail from the internet" is on and Imostra may go online at all (App >
  Internet > "Allow Imostra to go online", the master switch, off by default). As the tile usage policy asks: only
  the tiles on the screen and just around it, the app named in the request, the tiles kept and not asked again
  while kept, nothing fetched ahead in bulk.
- **What goes out**: which tiles are asked, so roughly where the pictures were taken; nothing else. The setting's hint
  says so.
- **The tile store**: every tile fetched is kept on disk in the data folder (`Map\`), and stays usable offline: a
  place seen before has its detail when Imostra is offline or not allowed online.
  - **Its size**: a setting, "Disk for map tiles". When it is full, the tiles used longest ago go first, as the media
    store does (plan 01 3.9).
  - **Its least**: enough for at least the Netherlands in a reasonable quality: the setting cannot go below that [what
    "reasonable" is (a zoom level for the whole country) and the size it takes: not yet calculated; the tiles of the
    Netherlands down to that level, counted from its bounds].
  - **Empty**: a button beside the setting empties the tile store (the shipped map stays), with its size now shown
    beside it, as the media store's status (plan 01 3.9).

### 3.9 Settings

- Settings > Media > Map: "Map detail from the internet" (on; it needs the master switch, as place names do);
  "Disk for map tiles" (the least as 3.8; default [not yet decided]), with what it holds now and Empty; the thumbnail
  size on the map [default: not yet decided].

### 3.10 Tests

- Unit (the map's plain functions, as plan 08's): which pictures (none, one or several selected); the fit of a set of
  locations (one, several, across the date line); circles at a zoom (which pictures join, a circle splitting when
  zoomed in); the arrow keys' next picture (each direction, none there, ties, into and out of a circle); locations
  from Windows' values (south, west).
- In the test copy (over CDP): a folder of JPEGs with GPS (written into their EXIF, as plan 08's test), some close
  together, some without; the map from the ribbon, Ctrl+M and M; fitted; a circle spread on hover and on a click, a
  click outside closing it; the hover picture; a click to full screen and Escape back with the circle still open and
  the picture focused; Escape closing the circle, then the map; arrows; two selected; offline with the online
  settings off (no request leaves Imostra: the host's log of requests): the shipped map; online allowed, a place
  zoomed to fetches its tiles once; offline again, those tiles still shown; the tile store over its size letting the
  oldest go; Empty; the attribution on the map.

## 4. Open questions

None.
