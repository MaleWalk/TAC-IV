"""How wide the stony bed is on both sides of every river, from ESA WorldCover -> StreamingAssets/Taiwan/riverbeds.bin.
Use: python riverbeds.py <folder with wc_*.tif> ../../Assets/StreamingAssets/Taiwan"""
import glob, struct, sys, zlib
import numpy as np, rasterio
from geo import to_geo

tifs, out = sys.argv[1], sys.argv[2] + '/'
raw = open(out + 'rivers.bin', 'rb').read()
d = zlib.decompress(raw[8:], -15)
n, total = struct.unpack('<ii', d[:8])
counts = np.frombuffer(d, '<i4', n, 8)
P = np.frombuffer(d, '<f4', total * 4, 8 + n * 4).reshape(-1, 4)
tiles = []
for f in glob.glob(tifs + '/wc_*.tif'):
    r = rasterio.open(f)
    tiles.append((r.bounds, r))

STEP, MOST = 10.0, 900.0
of = np.arange(0, MOST + 1, STEP)
arrays = [(b, r.read(1)) for b, r in tiles]

def cover(x, z):
    lo, la = to_geo(x, z)
    o = np.zeros(len(x), np.uint8)
    for b, a in arrays:
        m = (lo >= b.left) & (lo < b.right) & (la > b.bottom) & (la <= b.top)
        if m.any():
            o[m] = a[((b.top - la[m]) / (b.top - b.bottom) * a.shape[0]).astype(int).clip(0, a.shape[0] - 1), ((lo[m] - b.left) / (b.right - b.left) * a.shape[1]).astype(int).clip(0, a.shape[1] - 1)]
    return o

bed = np.zeros((total, 2), np.float32)
at = 0
for c in counts:
    p = P[at:at + c].astype(float)
    t = np.gradient(p[:, :2], axis=0) if c > 1 else np.array([[0, 1.0]])
    t /= np.maximum(np.hypot(*t.T), 1e-6)[:, None]
    side = np.stack([t[:, 1], -t[:, 0]], 1)
    for s in (0, 1):
        sign = 1 if s == 1 else -1                                  # 0 = left, 1 = right
        X = p[:, 0:1] + side[:, 0:1] * of * sign
        Z = p[:, 1:2] + side[:, 1:2] * of * sign
        k = cover(X.ravel(), Z.ravel()).reshape(c, -1)
        stony = (k == 60) | (k == 80)                               # bare ground or water
        # Walk outwards; three other spots in a row end the bed
        reach = np.zeros(c)
        misses = np.zeros(c, int)
        for j in range(len(of)):
            going = misses < 3
            reach = np.where(going & stony[:, j], of[j] + STEP * 0.5, reach)
            misses = np.where(stony[:, j], np.where(going, 0, misses), misses + 1)
        r = np.maximum(reach, p[:, 3] * 1.04)
        # Smooth along the river
        if c > 4:
            w = np.array([1, 2, 3, 2, 1]) / 9
            r = np.convolve(np.pad(r, 2, 'edge'), w, 'valid')
        bed[at:at + c, s] = np.maximum(r, p[:, 3] * 1.02)
    at += c
print('points', total, 'bed wider than 1.5 x the water:', round(float((bed.max(1) > P[:, 3] * 1.5 + 5).mean()), 3), 'percentiles', np.percentile(bed.sum(1), [50, 75, 90, 97, 99.5]).round())
q = np.round(bed.clip(0, 1000) * 10).astype('<u2').tobytes()
z = zlib.compressobj(9, zlib.DEFLATED, -15)
q2 = z.compress(q) + z.flush()
open(out + 'riverbeds.bin', 'wb').write(struct.pack('<q', len(q)) + q2)
print(len(q) // 1000, '->', len(q2) // 1000, 'KB')
