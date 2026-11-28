'use strict';
// The map in full screen (docs/plans/executed/09-PLAN-map.md): the pictures of a pane (its folder, or its selection) at their
// GPS locations, on the shipped picture of the world (web/map) and, where kept or allowed online, OpenStreetMap's
// tiles (the host's /~media/tile). Pictures close together are a circle with their number, spread out with lines to
// their places on hover (while the mouse is there) or a click (until a click outside them). A picture: larger on hover,
// full screen on a click or Enter (Escape there comes back here as it was). The arrows go from picture to picture by
// their place; Escape closes a spread circle, then full screen. Uses Leaflet and Leaflet.markercluster (web/vendor).

const MapMaxLat = 85.0511287798;
const MapSingleZoom = 12;      // one picture, or all at one spot: this zoom [chosen, not measured]
const MapHoverMs = 350;        // the mouse resting this long on a picture shows it larger [chosen, not measured]
const MapUnspreadMs = 300;     // a circle spread by hover closes this long after the mouse left [chosen, not measured]
const NoTile = 'data:image/gif;base64,R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7';   // a transparent pixel

let map = null;            // Leaflet's map, made once
let mapMode = false;       // the map on the screen (not a picture)
let mapItems = [];         // the pictures the map is of (the list full screen was opened with)
let mapThumb = 56;         // px, a picture's side on the map
let fromMap = false;       // the picture on the screen was opened from the map: Escape and M go back to it
let mapFocus = null;       // the id of the focused picture
let mapMoved = false;      // the user zoomed or moved: no more fitting as locations come in
const located = new Map(); // id -> [lat, lon], or null: none
const mapMarkers = new Map();   // id -> marker
let cluster = null, pinned = null, spreadTimer = 0, hoverTimer = 0, cities = null, cityLayer = null;

function mapMake() {
  if (map) return;
  map = L.map('map', { zoomControl: false, keyboard: false, minZoom: 1, maxZoom: 19, worldCopyJump: false,
    maxBounds: [[-MapMaxLat, -200], [MapMaxLat, 200]], zoomSnap: 0.25, wheelPxPerZoomLevel: 90 });
  map.attributionControl.setPrefix(false);
  // The shipped world below, OpenStreetMap's tiles over it where there are any.
  map.createPane('world').style.zIndex = 150;
  L.imageOverlay('map/world.jpg', [[-MapMaxLat, -180], [MapMaxLat, 180]], { pane: 'world', attribution: 'Natural Earth' }).addTo(map);
  L.tileLayer('/~media/tile?z={z}&x={x}&y={y}', { maxZoom: 19, errorTileUrl: NoTile, attribution: '(c) OpenStreetMap contributors' }).addTo(map);
  // The cities under the pictures: their points and names in a pane of their own, below the markers.
  map.createPane('cities').style.zIndex = 450;
  cityLayer = L.layerGroup().addTo(map);
  cluster = L.markerClusterGroup({ maxClusterRadius: 36, showCoverageOnHover: false, zoomToBoundsOnClick: false, spiderfyOnMaxZoom: false,
    spiderfyDistanceMultiplier: 2.4, spiderLegPolylineOptions: { weight: 1.5, color: '#fff', opacity: 0.9 },
    iconCreateFunction: c => L.divIcon({ className: 'map-cluster', html: `<span>${c.getChildCount()}</span>`, iconSize: [36, 36] }) });
  cluster.on('clusterclick', e => { spread(e.layer, true); L.DomEvent.stop(e.originalEvent ?? e); });
  cluster.on('clustermouseover', e => { if (!pinned) spread(e.layer, false); });
  cluster.on('clustermouseout', () => unspreadSoon());
  cluster.on('unspiderfied', e => { if (pinned === e.cluster) pinned = null; });
  map.addLayer(cluster);
  map.on('dragstart zoomstart', e => { if (e.type === 'dragstart' || mapUserZoom) mapMoved = true; });
  map.on('moveend zoomend', citiesShown);
  // Any zoom closes the pictures shown: the hover picture and a spread circle, pinned or not.
  map.on('zoomstart', () => { hoverHide(); clearTimeout(spreadTimer); if (pinned) pinned = null; cluster.unspiderfy(); });
  map.getContainer().addEventListener('wheel', () => { mapUserZoom = true; setTimeout(() => { mapUserZoom = false; }, 400); }, { passive: true });
  fetch('map/cities.json').then(r => r.json()).then(c => { cities = c; citiesShown(); }).catch(() => { cities = []; });
}
let mapUserZoom = false;

// The large cities in view: a point and the name, from Natural Earth's zoom on (cities.json).
function citiesShown() {
  if (!cities || !map) return;
  const b = map.getBounds();
  const shown = mapCities(cities, map.getZoom(), { south: b.getSouth(), north: b.getNorth(), west: b.getWest(), east: b.getEast() });
  cityLayer.clearLayers();
  for (const [name, lat, lon] of shown)
    L.circleMarker([lat, lon], { radius: 3, weight: 1, color: '#333', fillColor: '#fff', fillOpacity: 1, interactive: false, pane: 'cities' })
      .bindTooltip(name, { permanent: true, direction: 'right', className: 'map-city', offset: [4, 0], pane: 'cities' }).addTo(cityLayer);
}

// The map of `list` (full screen's items), `focusId` focused. Locations asked of the host; pictures come on as they do.
function mapOpen(list, focusId) {
  mapMake();
  const same = list.length === mapItems.length && list.every((x, i) => x.id === mapItems[i].id);
  mapMode = true;
  fromMap = false;
  document.body.classList.add('map-mode');
  map.invalidateSize();
  if (!same) {
    mapItems = list;
    mapMoved = false;
    pinned = null;
    cluster.clearLayers();
    mapMarkers.clear();
    const ask = list.filter(x => !located.has(x.id)).map(x => x.id);
    if (ask.length) post({ op: 'locations', ids: ask });
    mapAdd(list.filter(x => located.has(x.id)));
    if (!located.size || !list.some(x => located.get(x.id))) map.fitWorld();
  }
  mapFocus = focusId ?? mapFocus;
  mapFocusShown(true);
  mapNote();
}

// Locations told by the host (FullScreenForm.Locations): kept, and the map's pictures among them put on it.
function mapLocations(found) {
  const now = [];
  for (const [id, at] of Object.entries(found)) {
    located.set(id, at?.length === 2 ? at : null);
    const item = mapItems.find(x => x.id === id);
    if (item) now.push(item);
  }
  mapAdd(now);
  mapNote();
}

function mapAdd(list) {
  const added = [];
  for (const item of list) {
    const at = located.get(item.id);
    if (!at || mapMarkers.has(item.id)) continue;
    const icon = L.divIcon({ className: 'map-pic', html: `<img src="${item.thumb}" alt="" draggable="false">`, iconSize: [mapThumb, mapThumb] });
    const m = L.marker(at, { icon, keyboard: false, riseOnHover: true });
    m.on('click', e => { L.DomEvent.stop(e); mapOpenPicture(item.id); });
    m.on('mouseover', () => { clearTimeout(spreadTimer); hoverSoon(item, m); });
    m.on('mouseout', () => { hoverHide(); unspreadSoon(); });
    mapMarkers.set(item.id, m);
    added.push(m);
  }
  if (added.length) cluster.addLayers(added);
  if (!mapMoved && mapMarkers.size) mapFit();
  mapFocusShown(false);
}

function mapFit() {
  const all = [...mapMarkers.values()].map(m => m.getLatLng());
  if (!all.length) return map.fitWorld();
  const b = L.latLngBounds(all);
  if (b.getNorthEast().distanceTo(b.getSouthWest()) < 50) map.setView(b.getCenter(), MapSingleZoom);
  else map.fitBounds(b, { padding: [mapThumb * 1.5, mapThumb * 1.5] });
}

// How many have no location (3.1), or that none has; while locations are being read, how far.
function mapNote() {
  const el = $('map-note');
  const known = mapItems.filter(x => located.has(x.id)).length, without = mapItems.filter(x => located.has(x.id) && !located.get(x.id)).length;
  el.textContent = known < mapItems.length ? `Reading the locations: ${known} of ${mapItems.length}`
    : without === mapItems.length ? 'None of these pictures has a location.'
    : without ? `${without} of ${mapItems.length} without a location` : '';
  el.hidden = !el.textContent;
}

// ---------- Circles spread out (3.3) ----------

function spread(c, pin) {
  clearTimeout(spreadTimer);
  if (pin) pinned = c;
  c.spiderfy();
}

function unspreadSoon() {
  clearTimeout(spreadTimer);
  spreadTimer = setTimeout(() => {
    if (pinned) return;   // spread by a click: until a click outside
    cluster.unspiderfy();
  }, MapUnspreadMs);
}

// ---------- The hover picture (3.4) ----------

function hoverSoon(item, m) {
  clearTimeout(hoverTimer);
  hoverTimer = setTimeout(() => hoverShow(item, m), MapHoverMs);
}

function hoverShow(item, m) {
  const el = $('map-hover');
  if (!mapMode || !m._map) return;
  const p = map.latLngToContainerPoint(m.getLatLng());
  el.querySelector('img').src = item.thumb;
  el.querySelector('.map-hover-name').textContent = name(item);
  el.hidden = false;
  const w = el.offsetWidth, h = el.offsetHeight;
  const x = p.x + mapThumb / 2 + 12 + w > innerWidth ? p.x - mapThumb / 2 - 12 - w : p.x + mapThumb / 2 + 12;
  Object.assign(el.style, { left: `${Math.max(4, x)}px`, top: `${Math.min(innerHeight - h - 4, Math.max(4, p.y - h / 2))}px` });
}

function hoverHide() {
  clearTimeout(hoverTimer);
  $('map-hover').hidden = true;
}

// ---------- The focus and the arrows (3.5) ----------

// The focused picture marked; out of a circle when it is in one (spread, as a click does); kept on the screen.
function mapFocusShown(reveal) {
  for (const [id, m] of mapMarkers) m.getElement()?.classList.toggle('focused', id === mapFocus);
  const m = mapMarkers.get(mapFocus);
  if (!m || !reveal) return;
  const parent = cluster.getVisibleParent(m);
  if (parent && parent !== m) spread(parent, true);
  setTimeout(() => {
    m.getElement()?.classList.add('focused');
    if (!map.getBounds().pad(-0.05).contains(m.getLatLng())) map.panTo(m.getLatLng());
  }, 50);
}

// Where each picture is on the screen now: its own place, or its circle's.
function mapPoints() {
  const list = [];
  for (const [id, m] of mapMarkers) {
    const parent = cluster.getVisibleParent(m) ?? m;
    const p = map.latLngToContainerPoint(parent.getLatLng());
    list.push({ id, x: p.x, y: p.y });
  }
  return list;
}

function mapArrow(key) {
  const points = mapPoints();
  let from = points.findIndex(p => p.id === mapFocus);
  if (from < 0) {
    // None focused yet: the one nearest the middle.
    const cx = innerWidth / 2, cy = innerHeight / 2;
    points.forEach((p, i) => { if (from < 0 || (p.x - cx) ** 2 + (p.y - cy) ** 2 < (points[from].x - cx) ** 2 + (points[from].y - cy) ** 2) from = i; });
    if (from >= 0) { mapFocus = points[from].id; mapFocusShown(true); }
    return;
  }
  const to = mapNeighbour(points, from, key);
  if (to < 0) return;
  mapFocus = points[to].id;
  mapFocusShown(true);
  const item = mapItems.find(x => x.id === mapFocus), m = mapMarkers.get(mapFocus);
  if (item && m) setTimeout(() => hoverShow(item, m), 80);
}

// ---------- To a picture and back (3.4, 3.6) ----------

function mapOpenPicture(id) {
  const i = mapItems.findIndex(x => x.id === id);
  if (i < 0) return;
  hoverHide();
  mapFocus = id;
  mapMode = false;
  document.body.classList.remove('map-mode');
  items = mapItems;
  fromMap = true;
  show(i);
}

// Back to the map as it was left, the picture shown now focused; from a picture not opened from the map: the map of
// full screen's pictures.
function mapBack() {
  const id = items[index]?.id;
  if (fromMap && map) {
    mapMode = true;
    fromMap = false;
    document.body.classList.add('map-mode');
    stage.querySelector('video')?.pause();
    map.invalidateSize();
    mapFocus = id;
    mapFocusShown(true);
    return;
  }
  mapOpen(items, id);
}

// A key on the map; true when it was the map's.
function mapKey(e) {
  const k = e.key;
  if (k === 'Escape') {
    if (pinned) { cluster.unspiderfy(); pinned = null; } else close();
  } else if (k === 'Enter') { if (mapFocus) mapOpenPicture(mapFocus); }
  else if (k.startsWith('Arrow') && !e.ctrlKey) mapArrow(k);
  else if (k === '+' || k === '=') { mapMoved = true; map.zoomIn(); }
  else if (k === '-' || k === '_') { mapMoved = true; map.zoomOut(); }
  else if (k === 'f' || k === 'F') { mapMoved = false; mapFit(); }
  else if (k === 'm' || k === 'M') { if (mapFocus) mapOpenPicture(mapFocus); }
  else return false;
  e.preventDefault();
  return true;
}
