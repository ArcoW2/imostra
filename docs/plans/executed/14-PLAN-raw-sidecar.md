# Plan 14: A RAW's information in its .xmp sidecar

Status: executed; see Status.

- 2026-11-29: draft.
- 2026-11-29: executed.

Builds on plan 11 (the information panel and the Edit info pane, `src/Media/InfoEdit.cs`) and plan 13 (a RAW turned
in its .xmp sidecar, `src/Media/RawOrientation.cs`, the setting rawOrientation).

## 1. What this is about

Windows' RAW handler only reads RAW files: a RAW's title, description, tags, rating or position cannot be changed, so
the information panel shows a RAW's fields read-only. RAW editors keep such changes in a .xmp sidecar beside the RAW.
Wanted: a RAW's information edited and kept in its sidecar, read back from it wherever Imostra shows it, by the same
setting that already says where a RAW's turn goes.

## 2. The solution, in brief

The setting "RAW changes" (Settings > Media > Files; it was RAW orientation) says where every change of a RAW goes: in
its .xmp sidecar (default) or in the RAW itself (only what Windows or Imostra can write there). With the sidecar, the
fields a sidecar can hold are editable for a RAW: title, description (comments), tags, authors, copyright, rating and
the GPS position; Save writes them to `name.xmp` as XMP (dc:title, dc:description, dc:subject, dc:creator, dc:rights,
xmp:Rating, exif:GPSLatitude/GPSLongitude), keeping the rest of the sidecar. Wherever Imostra shows a RAW's values (the
panel, the columns, the marks on thumbnails, full screen's information) the sidecar's values come before the RAW's
own. The stores already see a changed sidecar (plan 13: a RAW's date is the later of its own and its sidecar's).

## Status

### Built

| Part | What | Reference |
|---|---|---|
| Setting | rawOrientation becomes "RAW changes" (rawChanges), the old value read when the new one is not set | 3.1; 6.1 |
| XMP reading and writing | the fields to and from the sidecar's XMP, the rest of it kept | 3.2; 6.1 |
| The panel | a RAW's sidecar fields editable, its values the sidecar's; Save to the sidecar | 3.3; 6.1 |
| Everywhere else | the columns, the marks, full screen's information: a RAW's sidecar values first | 3.4; 6.1 |
| Tests | unit and test copy | 3.5; 6.2 |

### Not yet built

## 3. Details

### 3.1 The setting

- `rawChanges`: "xmp" (in a .xmp sidecar, default) or "raw" (in the RAW itself). Settings > Media > Files, "RAW
  changes". It takes the place of plan 13's `rawOrientation`; a settings file with only the old one keeps its value.
- In the RAW itself: the orientation as plan 13 writes it (its two bytes, checked); the other fields only where
  Windows' handler can write them (for the RAW types at hand it cannot: read-only, as before).

### 3.2 The sidecar's fields

- `name.xmp` beside the RAW (plan 13's), one `rdf:Description`; written as attributes for single values, as
  `rdf:Alt`, `rdf:Bag`, `rdf:Seq` for the language alternative and the lists, as RAW editors write them.

| Imostra's field | Windows' property | XMP |
|---|---|---|
| Title | System.Title | dc:title (rdf:Alt, x-default) |
| Description (comments) | System.Comment | dc:description (rdf:Alt, x-default) |
| Tags | System.Keywords | dc:subject (rdf:Bag) |
| Authors | System.Author | dc:creator (rdf:Seq) |
| Copyright | System.Copyright | dc:rights (rdf:Alt, x-default) |
| Rating | System.Rating (0 to 99) | xmp:Rating (0 to 5 stars: 1, 25, 50, 75, 99) |
| GPS position | the decimal latitude and longitude | exif:GPSLatitude, exif:GPSLongitude ("52,5.442N": degrees, minutes with decimals, N/S or E/W) |
| Orientation | System.Photo.Orientation | tiff:Orientation (plan 13) |

- A field emptied is taken out of the sidecar. A sidecar Imostra cannot read (not XML) is not written: the panel says
  why.

### 3.3 The panel

- For a RAW with the setting on the sidecar: the fields of 3.2 are editable (a field the RAW's Details do not list is
  added to its group: Description, GPS); their values are the sidecar's where it has them, else the RAW's own. Save
  writes them to the sidecar; with several pictures, each RAW to its own sidecar, the other files as before.
- The files' dates: the RAW is not written; the sidecar is a file of its own.

### 3.4 Everywhere else

- The media store's values of a RAW (`Library.Props`: the columns, the thumbnails' marks, full screen's information)
  take the sidecar's values for the fields of 3.2 over the RAW's own. The stores see a changed sidecar already (plan
  13 6.5), so a value saved shows at once.

### 3.5 Tests

- Unit: each field written to a new sidecar and read back; an existing sidecar's other content (a rating of another
  program, its own namespaces) kept; a field emptied taken out; the GPS text both ways; the RAW byte for byte the same.
- In the test copy: an MRW in the Edit info pane: its title, description, tags and rating editable; saved; the
  thumbnail's marks (T, pen, stars) show the new values; the columns too.

## 4. Open questions

None.

## 5. (not used)

## 6. As built

### 6.1 The sidecar

- `src/Media/Sidecar.cs`: the fields of 3.2 read from and written to `name.xmp` (System.Xml.Linq), the rest kept; a
  field emptied taken out wherever it was. `Sidecar.InRaw` reads rawChanges, else plan 13's rawOrientation.
- The panel: `InfoEdit.ReadMany` / `SaveMany` (sidecars unless the setting says the RAW itself): a RAW's sidecar fields
  editable with the sidecar's values; Save writes them there; a field a sidecar does not keep is refused, named.
- `Library.Props` gives the sidecar's values over a RAW's own (the stores keep the RAW's own; `Sidecar.Overlay`).
- After a Save every window asks the saved files' values and thumbnails again (`mediaChanged`): a sidecar keeps its
  RAW's date the same, so the page would keep what it had.

### 6.2 Tests

- Unit (`SidecarTests`, on a copy of an MRW of the test folder): every field written and read back, the RAW byte for
  byte the same, the panel's Title editable with the sidecar's value, the media store's values the sidecar's; an
  existing sidecar's other content (camera raw settings, the orientation) kept, a field emptied taken out, a field a
  sidecar does not keep refused; the GPS text both ways.
- In the test copy: an MRW in the Edit info pane: title, description, tags, rating and GPS editable; its title and
  rating saved to its sidecar; the thumbnail's T mark and stars showed them at once.
