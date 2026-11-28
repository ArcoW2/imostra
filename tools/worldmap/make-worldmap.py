"""Imostra's shipped world map (docs/plans/executed/09-PLAN-map.md 3.7): one picture of the world in Web Mercator (the map's
projection, so OpenStreetMap's tiles line up with it), drawn from Natural Earth's data (public domain): land, lakes,
coastlines, country borders; and the cities with the zoom level from which each is shown.

    python make-worldmap.py <folder with Natural Earth's GeoJSON> <out folder> [width]

Needs, from https://github.com/nvkelso/natural-earth-vector/tree/master/geojson: ne_50m_land, ne_50m_lakes,
ne_50m_admin_0_boundary_lines_land, ne_10m_populated_places_simple (.geojson). Writes world.jpg and cities.json.
"""
import json, math, os, sys
from PIL import Image, ImageDraw

MAX_LAT = 85.0511287798   # Web Mercator's edge
SEA, LAND, LAKE, COAST, BORDER = (170, 211, 223), (242, 239, 233), (170, 211, 223), (120, 150, 165), (150, 135, 150)
CITY_ZOOM = 7             # the cities shown from at most this zoom level (Natural Earth's min_zoom)

def project(lon, lat, size):
    lat = max(-MAX_LAT, min(MAX_LAT, lat))
    x = (lon + 180) / 360 * size
    y = (1 - math.log(math.tan(math.radians(lat)) + 1 / math.cos(math.radians(lat))) / math.pi) / 2 * size
    return x, y

def rings(geometry):
    t, c = geometry['type'], geometry['coordinates']
    if t == 'Polygon': return [c]
    if t == 'MultiPolygon': return c
    return []

def lines(geometry):
    t, c = geometry['type'], geometry['coordinates']
    if t == 'LineString': return [c]
    if t == 'MultiLineString': return c
    return []

def main(src, out, width):
    load = lambda name: json.load(open(os.path.join(src, name + '.geojson'), encoding='utf-8'))['features']
    # Drawn 2x and scaled down: smooth edges.
    big = width * 2
    im = Image.new('RGB', (big, big), SEA)
    d = ImageDraw.Draw(im)
    pt = lambda p: project(p[0], p[1], big)
    for f in load('ne_50m_land'):
        for poly in rings(f['geometry']):
            d.polygon([pt(p) for p in poly[0]], fill=LAND, outline=COAST)
            for hole in poly[1:]: d.polygon([pt(p) for p in hole], fill=SEA)
    for f in load('ne_50m_lakes'):
        for poly in rings(f['geometry']):
            d.polygon([pt(p) for p in poly[0]], fill=LAKE, outline=COAST)
    for f in load('ne_50m_admin_0_boundary_lines_land'):
        for line in lines(f['geometry']):
            d.line([pt(p) for p in line], fill=BORDER, width=max(1, big // 8192))
    im = im.resize((width, width), Image.LANCZOS)
    os.makedirs(out, exist_ok=True)
    im.save(os.path.join(out, 'world.jpg'), quality=82, optimize=True, progressive=True)
    cities = [[p['name'], round(p['latitude'], 4), round(p['longitude'], 4), round(p['min_zoom'], 1)]
              for p in (f['properties'] for f in load('ne_10m_populated_places_simple')) if p.get('min_zoom', 99) <= CITY_ZOOM]
    cities.sort(key=lambda c: c[3])
    with open(os.path.join(out, 'cities.json'), 'w', encoding='ascii') as f:
        json.dump(cities, f, separators=(',', ':'), ensure_ascii=True)
    print(f'world.jpg {width} px: {os.path.getsize(os.path.join(out, "world.jpg"))} bytes; '
          f'cities.json {len(cities)} cities: {os.path.getsize(os.path.join(out, "cities.json"))} bytes')

if __name__ == '__main__':
    main(sys.argv[1], sys.argv[2], int(sys.argv[3]) if len(sys.argv) > 3 else 8192)
