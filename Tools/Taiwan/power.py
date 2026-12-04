"""Real power lines of Taiwan from OpenStreetMap -> StreamingAssets/Taiwan/power.bin.
Use: python power.py taiwan.osm.pbf h32.npy ../../Assets/StreamingAssets/Taiwan/power.bin"""
import collections, struct, sys, zlib
import numpy as np, osmium
from geo import to_map

BIG, MIDDLE, SMALL, TUBE, POLE, PORTAL = range(6)            # 345 kV, 161 kV and 69 kV towers, steel tube, street pole, frame at a substation
TALL = [56., 42., 31., 31., 11.6, 15.]
MOST = [92., 72., 56., 48., 14., 18.]
LOWEST = [0.60, 0.58, 0.56, 0.60, 0.80, 0.95]                 # height of the lowest wires, share of the height
CLEAR = [11., 9., 8., 8., 5.5, 6.]

nodes, lines, yards = {}, [], []

class Read(osmium.SimpleHandler):
    def node(self, o):
        p = o.tags.get('power') if len(o.tags) else None
        if p in ('tower', 'pole', 'portal', 'terminal'): nodes[o.id] = p

    def way(self, w):
        t = w.tags
        p = t.get('power')
        try:
            if p in ('line', 'minor_line') and t.get('location') not in ('underground', 'underwater') and t.get('disused') != 'yes':
                volt = 0
                for v in t.get('voltage', '').split(';'):
                    if v.strip().isdigit(): volt = max(volt, int(v))
                lines.append((p, np.array([n.ref for n in w.nodes], dtype=np.int64), np.array([(n.lon, n.lat) for n in w.nodes]), volt))
            elif p in ('substation', 'plant', 'sub_station'):
                ll = np.array([(n.lon, n.lat) for n in w.nodes])
                x, z = to_map(ll[:, 0], ll[:, 1])
                yards.append((x.min(), x.max(), z.min(), z.max()))
        except osmium.InvalidLocationError: pass

Read().apply_file(sys.argv[1], locations=True, idx='flex_mem')
H = np.load(sys.argv[2], mmap_mode='r')
print(len(nodes), 'supports', len(lines), 'lines', len(yards), 'substations')
yard = np.array(yards)

def ground(x, z):
    """The land, or the sea where there is none."""
    x, z = np.asarray(x) / 32, np.asarray(z) / 32
    x0, z0 = np.floor(x).astype(int).clip(0, H.shape[1] - 2), np.floor(z).astype(int).clip(0, H.shape[0] - 2)
    fx, fz = x - x0, z - z0
    g = (H[z0, x0] * (1 - fx) + H[z0, x0 + 1] * fx) * (1 - fz) + (H[z0 + 1, x0] * (1 - fx) + H[z0 + 1, x0 + 1] * fx) * fz
    return np.maximum(g, 0)

def by_yard(x, z): return bool(len(yard)) and bool(((yard[:, 0] - 40 < x) & (x < yard[:, 1] + 40) & (yard[:, 2] - 40 < z) & (z < yard[:, 3] + 40)).any())

# Which points of each line hold it up
ways = []
for p, ids, ll, volt in lines:
    x, z = to_map(ll[:, 0], ll[:, 1])
    if np.ptp(x) + np.ptp(z) < 5: continue
    keep = []
    for i in range(len(ids)):
        tag = nodes.get(int(ids[i]))
        if tag is None:
            end = i in (0, len(ids) - 1)
            last = np.hypot(x[i] - x[keep[-1][0]], z[i] - z[keep[-1][0]]) if keep else 1e9
            nxt = np.hypot(x[i] - x[i + 1], z[i] - z[i + 1]) if i + 1 < len(ids) else 1e9
            far = min(last, nxt) > (45 if p == 'line' else 22)
            if end and p == 'line' and by_yard(x[i], z[i]) and min(last, nxt) > 12: tag = 'portal'
            elif far: tag = 'tower' if p == 'line' else 'pole'
            else: continue
        keep.append((i, tag))
    if len(keep) < 2: continue
    span = np.median([np.hypot(x[a[0]] - x[b[0]], z[a[0]] - z[b[0]]) for a, b in zip(keep, keep[1:])])
    ways.append([p, [(int(ids[i]), float(x[i]), float(z[i]), tag) for i, tag in keep], volt, span])

# Lines without a voltage: same as the line they continue, else judged by how far apart the towers are
seen = {}
for w in ways:
    if w[2]:
        for e in (w[1][0][0], w[1][-1][0]): seen[e] = max(seen.get(e, 0), w[2])
for _ in range(6):
    for w in ways:
        if w[2] or w[0] != 'line': continue
        v = max(seen.get(w[1][0][0], 0), seen.get(w[1][-1][0], 0))
        if v:
            w[2] = v
            for e in (w[1][0][0], w[1][-1][0]): seen[e] = max(seen.get(e, 0), v)
for w in ways:
    if not w[2]: w[2] = 11000 if w[0] == 'minor_line' or w[3] < 85 else 69000 if w[3] < 230 else 161000 if w[3] < 340 else 345000

ids, xs, zs, volts, tags, edges = {}, [], [], [], [], {}
def add(n, volt):
    i = ids.get(n[0])
    if i is None:
        i = ids[n[0]] = len(xs)
        xs.append(n[1]); zs.append(n[2]); volts.append(volt); tags.append(n[3])
    volts[i] = max(volts[i], volt)
    return i
fake = -1
for p, pts, volt, _ in ways:
    for a, b in zip(pts, pts[1:]):
        d = np.hypot(a[1] - b[1], a[2] - b[2])
        if d < 6: continue
        if d > 2600 and volt < 69000: continue
        # A line drawn roughly: put towers in between
        n = 1 if d < (1300 if volt >= 69000 else 110) else int(np.ceil(d / (330 if volt >= 69000 else 45)))
        i = add(a, volt)
        for k in range(1, n + 1):
            if k < n:
                fake -= 1
                q = (fake, a[1] + (b[1] - a[1]) * k / n, a[2] + (b[2] - a[2]) * k / n, 'tower' if volt >= 69000 else 'pole')
            else: q = b
            j = add(q, volt)
            e = (min(i, j), max(i, j))
            if i != j: edges[e] = max(edges.get(e, 0), volt)
            i = j
n = len(xs)
x, z, E = np.array(xs), np.array(zs), np.array(list(edges))
ev = np.array(list(edges.values()))
L = np.hypot(x[E[:, 0]] - x[E[:, 1]], z[E[:, 0]] - z[E[:, 1]])
print(n, 'supports used', len(E), 'spans', round(L.sum() / 1000), 'km, longest', round(L.max()))

kind = np.zeros(n, np.uint8)
for i in range(n):
    v, t = volts[i], tags[i]
    k = BIG if v >= 300000 else MIDDLE if v >= 120000 else SMALL if v >= 60000 else POLE
    if k < POLE and t == 'pole': k = TUBE
    if t == 'portal': k = PORTAL
    kind[i] = k

# Direction of the arms: across the line
touch = collections.defaultdict(list)
for (a, b) in E: touch[a].append(b); touch[b].append(a)
angle = np.zeros(n, np.float32)
for i in range(n):
    u = [np.array([x[j] - x[i], z[j] - z[i]]) / np.hypot(x[j] - x[i], z[j] - z[i]) for j in touch[i]]
    if len(u) == 1: d = u[0]
    else:
        a, b = min(((a, b) for a in range(len(u)) for b in range(a)), key=lambda s: np.dot(u[s[0]], u[s[1]]))
        d = u[a] - u[b]
    angle[i] = np.arctan2(d[0], d[1])

# Heights: longer spans need taller towers, and wires must stay clear of the ground
rng = np.random.default_rng(5)
reach = np.zeros(n)
for (a, b), l in zip(E, L): reach[a] = max(reach[a], l); reach[b] = max(reach[b], l)
base = np.array(TALL)[kind]
tall = base * (0.92 + 0.14 * rng.random(n) + np.where(kind < TUBE, 0.22 * np.clip((reach - 260) / 320, 0, 1), 0))
most = np.array(MOST)[kind]
low, clear = np.array(LOWEST)[kind], np.array(CLEAR)
g = ground(x, z)
want = np.where(ev >= 60000, 0.02 * L + 4e-5 * L * L, 0.014 * L)
want = np.minimum(want, 0.055 * L)
least = want * 0.28
T = np.linspace(0.08, 0.92, 22)
A, B = E[:, 0], E[:, 1]
G = np.stack([ground(x[A] + (x[B] - x[A]) * t, z[A] + (z[B] - z[A]) * t) for t in T], 1)
C = clear[np.minimum(kind[A], kind[B])][:, None]
bow = (4 * T * (1 - T))[None]
def line(): return (g[A] + tall[A] * low[A])[:, None] * (1 - T)[None] + (g[B] + tall[B] * low[B])[:, None] * T[None]
for _ in range(8):
    need = (C + bow * least[:, None] + G - line()).max(1)
    up = np.zeros(n)
    for end in (A, B): np.maximum.at(up, end, np.maximum(need, 0) / low[end] * 0.75)
    tall = np.minimum(tall + up, np.maximum(most, tall))
room = ((line() - G - C) / bow).min(1)
sag = np.clip(want, least, np.maximum(room, least))
print('tall', [(k, round(float(tall[kind == k].mean()), 1), int((kind == k).sum())) for k in range(6)], 'too low', int((room < least * 0.8).sum()), 'of', len(E))

wires = np.where(ev >= 60000, 1, 0).astype(np.uint8)
raw = struct.pack('<ii', n, len(E)) + x.astype('<f4').tobytes() + z.astype('<f4').tobytes() + angle.astype('<f4').tobytes() + tall.astype('<f4').tobytes() + kind.tobytes()
raw += E.astype('<i4').T.tobytes() + sag.astype('<f4').tobytes() + wires.tobytes()
c = zlib.compressobj(9, zlib.DEFLATED, -15)
out = c.compress(raw) + c.flush()
open(sys.argv[3], 'wb').write(struct.pack('<q', len(raw)) + out)
print(len(raw) // 1000, '->', len(out) // 1000, 'KB')
