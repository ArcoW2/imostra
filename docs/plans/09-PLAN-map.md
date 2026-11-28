# Plan 09: A map of the pictures, in the preview and in full screen

Status: not started; see Status.

- 2026-11-28: draft.

Builds on plan 01 (the media store, full screen 3.12, the preview) and plan 08 (full screen's keys, the GPS fields
and place names, 3.6). Nothing waits on the disk (plan 01 3.13).

## 1. What this is about

Pictures with a GPS location can only be seen one by one, as coordinates in full screen's information. There is no
way to see where the pictures of a folder, or a selection of them, were taken, nor to go from picture to picture by
where they were taken.

## 2. The solution, in brief

A map shows the pictures of the active pane's folder, or only the selected ones when several are selected, each at
its location as a small picture, zoomed so they all fit; it zooms and moves as maps do. It shows in the preview and
in full screen. Hovering over a picture on the map shows it larger in a popup; clicking it opens it in full screen,
and Escape there goes back to the map. The arrow keys go from picture to picture by their place on the map. The
selection in the pane stays as it is. The map itself works offline; map detail from the internet only as a setting
allows (open question 1).

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| The pictures | the folder's or the selected ones; their locations from the media store, in the background | -- | 3.1 |
| The map | the pictures on it, zoomed to fit; zoom and move; pictures at one place | open questions 1, 2 | 3.2 |
| Hover and click | a larger popup on hover; a click opens full screen, Escape back to the map | open question 3 | 3.3 |
| Arrow keys | from picture to picture by place on the map | -- | 3.4 |
| In the preview | the preview showing the map, following the active pane | open question 4 | 3.5 |
| In full screen | the map in full screen; from the map to a picture and back | open questions 3, 4 | 3.6 |
| Map detail | an offline base map; tiles from the internet only when allowed, kept on disk | open question 1 | 3.7 |
| Settings | Settings > Media > Map | open question 1 | 3.8 |
| Tests | the pictures chosen, the fit, the arrow keys' next picture, offline | -- | 3.9 |

## 3. Details

### 3.1 The pictures on the map

- **Which**: those of the active pane. Two or more selected: only the selected ones. Otherwise every picture and video
  of its folder as the pane shows them (its filter applies). The selection is not changed by the map.
- **Their locations**: Windows' GPS values (`System.GPS.LatitudeDecimal`, `LongitudeDecimal` and their N/S, E/W, as
  plan 08), through the media store (`Library.Props`): read once and kept, so a folder seen before shows its map at
  once. Read in the background; a picture comes onto the map when its location is in.
- **Without a location**: not on the map. The map says how many of the pictures have none ("12 of 240 without a
  location"), so a map with few pictures is not mistaken for all of them.
- **None with a location**: the map says so, instead of an empty map.

### 3.2 The map

- **The pictures on it**: each as a small square thumbnail (the store's smallest size) at its location, with a thin
  frame; the focused one (3.4) marked.
- **Fit**: opened, the map is zoomed and centred so every picture on it fits, with a margin. One picture alone, or all
  at one spot: a zoom showing its surroundings [the zoom: not yet decided].
- **Zoom and move**: the wheel zooms around the point under the mouse, + and - around the middle; a left drag moves
  the map; a key to fit everything again [the key: not yet decided; F?].
- **Pictures at the same place, or too close to tell apart at this zoom**: open question 2.
- **The library**: Leaflet (a small map library, used offline from Imostra's own files, as pdf.js is now:
  `src/web/frame/vendor`, its version in `versions.json`) [its size and licence: not yet checked; Leaflet is
  BSD-2-Clause as far as known, to be checked].

### 3.3 Hover and click

- **Hover**: a popup with the picture larger (the store's largest thumbnail, 384 px), its name and date taken, next
  to it on the map; it goes when the mouse leaves. Shown after a short rest of the mouse [how long: not yet decided],
  so moving across the map does not flash popups.
- **Click**: the picture opens in full screen, with the map's pictures as the list it steps through (Ctrl+Left,
  Ctrl+Right, plan 08 3.4), in the pane's order. Escape in full screen goes back to the map (open question 3 for
  Escape on the map itself).
- **Enter** on the focused picture (3.4) does what a click does.

### 3.4 The arrow keys

- One picture on the map has the focus (marked); at first the one the pane focuses, if it is on the map, else the
  one nearest the middle.
- An arrow key moves the focus to the next picture in that direction by its place on the map: among the pictures
  that lie in that direction (within 45 degrees either side of it), the nearest; with none there, the focus stays.
  The map moves when the focused picture would leave the screen.
- Pictures at one place (open question 2): the arrow keys go through them one by one before leaving the place
  [how: with the answer to question 2].
- The hover popup shows for the focused picture too, so the keys alone are enough.

### 3.5 In the preview

- The preview (Alt+P) can show the map instead of the focused item (open question 4 for how it is switched). It
  follows the active pane: its folder, or its selection when several are selected; the pane's focused picture is the
  focused one on the map.
- The map stays as zoomed while the pane's focus moves within the same pictures; another folder, or another
  selection, fits the map again.

### 3.6 In full screen

- Full screen can show the map of its pictures (the list it was opened with: the folder's, or the selection) instead
  of the picture (open question 4 for the key); the picture that was shown is the focused one on the map.
- A click (or Enter) on a picture opens it full screen; Escape goes back to the map, as zoomed and placed as it was.
- The pane's selection stays as it is throughout.
- Escape on the map itself: open question 3.

### 3.7 Map detail: offline and online

Imostra must be able to stay wholly offline (plan 08 3.6). A map needs map detail (land, borders, roads, place
names), which normally comes from the internet as tiles. Open question 1; the plan's proposal:

- **Offline, always there**: a simple world map that ships with Imostra (coastlines, countries, larger towns, from
  Natural Earth, public domain) [its size in the exe: not yet measured]. Enough to see in which country and region
  pictures were taken; not streets.
- **Online, only when allowed**: map tiles from OpenStreetMap when the setting "Map detail from the internet" is on
  (off by default) and Imostra may go online at all (App > Internet > "Allow Imostra to go online", the master
  switch, plan 08 6.4), as OpenStreetMap's tile usage policy asks (the app named, tiles kept, no bulk download). Tiles
  are kept on disk in the data folder (a budget, a setting), so a region seen before has its detail offline.
- What goes out when it is on: which tiles are asked, so roughly where the pictures were taken; nothing else. The
  setting's hint says so.

### 3.8 Settings

- Settings > Media > Map: "Map detail from the internet" (off); the disk kept for map tiles [default: not yet
  decided]; the thumbnail size on the map [default: not yet decided]. With the answers to the open questions, more.

### 3.9 Tests

- Unit (the map's plain functions, as plan 08's): which pictures (none, one or several selected); the fit of a set of
  locations (one, several, across the date line); the arrow keys' next picture (each direction, none there, ties);
  locations from Windows' values (south, west).
- In the test copy (over CDP): a folder of JPEGs with GPS (made as in plan 08's test: written into their EXIF), some
  without; the map in the preview and in full screen; fitted; hover popup; a click to full screen and Escape back;
  arrows; two selected; offline with the online setting off (no request leaves Imostra: the host's log of requests).

## 4. Open questions

1. **Map detail.** The plan proposes a simple world map shipped with Imostra (works offline, countries and larger
   towns, no streets) plus OpenStreetMap tiles only when a setting allows it (off by default, kept on disk once
   fetched). Is that right, or should the map go online by default, or stay offline only?
2. **Pictures at one place.** Several pictures at the same spot, or too close at the zoom shown: one marker with
   their number that spreads them out when clicked or zoomed in (as most photo maps do), or each picture drawn
   slightly apart around the spot?
3. **Escape on the map in full screen.** Escape on a picture goes back to the map. Escape on the map: closes full
   screen, or goes back to the picture shown before the map was opened?
4. **How the map is opened.** Proposal: M in full screen switches between the picture and the map (full screen has
   no typing); in the preview a Map button on the preview's bar, and Ctrl+M while a pane has the keyboard (a plain M
   there types to find an item; Ctrl+M is free in keys.json). Right?
