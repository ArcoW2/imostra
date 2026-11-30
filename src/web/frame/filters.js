// From Foldex src/web/filters.js at d7e916d; plan numbers in it are Foldex's plans.
'use strict';
// Imostra: filter sets removed (docs/plans/executed/05-PLAN-frame-trim.md 3.2). What stays is what the columns and the dialogs use:
// which fields are slow (and their mark), and whether an item has a GPS location.

// Fields read per item after the listing (Windows' properties, the Git status, GPS, a file's contents): slow in a large
// folder; Contents slower than any (docs/plans/executed/20-PLAN-extended-search.md 3.2).
const slowField = id => id.includes('.') || id === 'git' || id === 'gps' || id === 'gpsLocation';
// Their mark in a list of fields or columns: a tortoise, on the 16-unit grid of the ribbon's icons, stroked in the text
// colour (app.css .fl-slow).
const TortoiseSvg = '<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.3" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">' +
  '<path d="M2 10.5a5.5 4.6 0 0 1 11 0zM5.5 6.3l2 2 2-2M7.5 8.3v2.2M4 10.5v2M11 10.5v2M2 10.5l-1.2 1"/><circle cx="14" cy="8.7" r="1.3"/></svg>';

// A GPS location (the filter field, the GPS column, the thumbnails' mark): a latitude and a longitude, as numbers; both
// 0 (a camera writing an empty location) is none.
function hasGps(x) {
  const lat = x.props?.['System.GPS.LatitudeDecimal']?.[1], lon = x.props?.['System.GPS.LongitudeDecimal']?.[1];
  return Number.isFinite(lat) && Number.isFinite(lon) && (Math.abs(lat) > 1e-7 || Math.abs(lon) > 1e-7);
}
