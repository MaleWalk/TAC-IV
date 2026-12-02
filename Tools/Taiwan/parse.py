"""Reads OpenStreetMap once and keeps what the game needs."""
import osmium, numpy as np, pickle, sys, collections, time
from geo import to_map
ROADS = ['motorway', 'motorway_link', 'trunk', 'trunk_link', 'primary', 'primary_link', 'secondary', 'secondary_link', 'tertiary', 'tertiary_link',
         'unclassified', 'residential', 'living_street', 'service', 'road', 'track']
CLS = {n: i for i, n in enumerate(ROADS)}
roads, rivers, builds, places, junctions = [], [], [], [], []
nodes_xy = {}
t0 = time.time()

def num(s, d=0.0):
    try: return float(str(s).split(';')[0].replace('m', '').strip())
    except Exception: return d

class H(osmium.SimpleHandler):
    def node(self, o):
        t = o.tags
        if len(t) == 0: return
        if t.get('highway') == 'motorway_junction':
            junctions.append((o.id, o.location.lon, o.location.lat, t.get('name', ''), t.get('name:en', ''), t.get('ref', '')))
        p = t.get('place')
        if p in ('city', 'town', 'village', 'suburb', 'county') or t.get('natural') == 'peak' and num(t.get('ele', '0')) > 3000:
            places.append((p or 'peak', o.location.lon, o.location.lat, t.get('name', ''), t.get('name:en', ''), int(num(t.get('population', '0').replace(',', ''))), num(t.get('ele', '0'))))

    def way(self, w):
        t = w.tags
        h = t.get('highway')
        if h in CLS:
            if t.get('area') == 'yes': return
            try: ids = np.array([n.ref for n in w.nodes], dtype=np.int64); ll = np.array([(n.lon, n.lat) for n in w.nodes])
            except osmium.InvalidLocationError: return
            if len(ids) < 2: return
            sv = t.get('service', '')
            br, tu = t.get('bridge', 'no'), t.get('tunnel', 'no')
            roads.append(dict(id=w.id, c=CLS[h], ids=ids, ll=ll, lanes=num(t.get('lanes', '0')), one={'yes': 1, '1': 1, 'true': 1, '-1': -1}.get(t.get('oneway', ''), 1 if h.startswith('motorway') or t.get('junction') == 'roundabout' else 0),
                              bridge=br not in ('no', ''), tunnel=tu not in ('no', '', 'building_passage'), layer=int(num(t.get('layer', '0'))), width=num(t.get('width', '0')), sv=sv,
                              surf=t.get('surface', ''), name=t.get('name', ''), en=t.get('name:en', ''), ref=t.get('ref', ''), dest=t.get('destination', ''), foot=t.get('motor_vehicle', '') == 'no', round=t.get('junction') == 'roundabout'))
            return
        ww = t.get('waterway')
        if ww in ('river', 'canal', 'stream') and t.get('tunnel', 'no') == 'no':
            if ww == 'stream' and not t.get('name'): return
            try: rivers.append(dict(k=ww, name=t.get('name', ''), ids=np.array([n.ref for n in w.nodes], dtype=np.int64), ll=np.array([(n.lon, n.lat) for n in w.nodes]), width=num(t.get('width', '0'))))
            except osmium.InvalidLocationError: pass
            return
        b = t.get('building')
        if b and b != 'no' and t.get('location') != 'underground':
            try: ll = np.array([(n.lon, n.lat) for n in w.nodes], dtype=np.float64)
            except osmium.InvalidLocationError: return
            if len(ll) >= 4: builds.append((ll, b, num(t.get('building:levels', '0')), num(t.get('height', '0')), t.get('amenity', '') or ('shop' if t.get('shop') else ''), t.get('name:en', '') or t.get('name', '')))

H().apply_file(sys.argv[1], locations=True, idx='flex_mem')
print('parsed', time.time() - t0, 's roads', len(roads), 'rivers', len(rivers), 'buildings', len(builds), 'places', len(places), 'junctions', len(junctions))
print(collections.Counter(ROADS[r['c']] for r in roads)); print('road nodes', sum(len(r['ids']) for r in roads))
print('bridges', sum(r['bridge'] for r in roads), 'tunnels', sum(r['tunnel'] for r in roads), 'with lanes', sum(r['lanes'] > 0 for r in roads))
print('service kinds', collections.Counter(r['sv'] for r in roads if ROADS[r['c']] == 'service').most_common(8))
print(collections.Counter(b[1] for b in builds).most_common(15), 'levels', sum(b[2] > 0 for b in builds), 'height', sum(b[3] > 0 for b in builds))
print(collections.Counter(p[0] for p in places))
pickle.dump((roads, rivers, builds, places, junctions, ROADS), open('osm.pkl', 'wb'), protocol=5)
