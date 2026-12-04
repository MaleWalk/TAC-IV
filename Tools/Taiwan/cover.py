"""What covers the land, 16 m per square, from ESA WorldCover 10 m -> StreamingAssets/Taiwan/cover.bin.
Use: python cover.py <folder with wc_*.tif> <folder with sea.npy> ../../Assets/StreamingAssets/Taiwan
0 nothing (sea), 1 trees, 2 bushes, 3 grass, 4 fields, 5 built-up, 6 bare, 7 snow, 8 water, 9 wetland, 10 mangroves"""
import glob, struct, sys, time, zlib
import numpy as np, rasterio
from scipy.ndimage import zoom
from geo import to_geo

tifs, work, out = sys.argv[1], sys.argv[2], sys.argv[3] + '/'
T, C = 8192.0, 16.0                                    # tile and square size
N = int(T / C)                                         # 512
sea = np.load(work + '/sea.npy', mmap_mode='r')        # 16384 x 16384, 32 m
arrays = []
for f in glob.glob(tifs + '/wc_*.tif'):
    r = rasterio.open(f)
    arrays.append((r.bounds, r.read(1)))
code = np.zeros(256, np.uint8)
for i, c in enumerate((10, 20, 30, 40, 50, 60, 70, 80, 90, 95)): code[c] = i + 1
code[100] = 3

def cover(lo, la):
    o = np.zeros(lo.shape, np.uint8)
    for b, a in arrays:
        m = (lo >= b.left) & (lo < b.right) & (la > b.bottom) & (la <= b.top)
        if m.any():
            o[m] = a[((b.top - la[m]) / (b.top - b.bottom) * a.shape[0]).astype(int).clip(0, a.shape[0] - 1),
                     ((lo[m] - b.left) / (b.right - b.left) * a.shape[1]).astype(int).clip(0, a.shape[1] - 1)]
    return o

t0 = time.time()
idx = np.full(64 * 64, -1, np.int32)
data = []
G = 33
for tz in range(64):
    for tx in range(64):
        if sea[tz * 256:tz * 256 + 256, tx * 256:tx * 256 + 256].all(): continue
        # Where the samples are: exact on a coarse grid, straight lines between
        e = np.linspace(0, T, G)
        Z, X = np.meshgrid(tz * T + e, tx * T + e, indexing='ij')
        lo, la = to_geo(X, Z)
        s = (np.arange(N * 2) + 0.5) * (C / 2) / T * (G - 1)
        i = s.astype(int).clip(0, G - 2); w = s - i
        def up(a):
            r = a[i] * (1 - w)[:, None] + a[i + 1] * w[:, None]
            return r[:, i] * (1 - w) + r[:, i + 1] * w
        k = code[cover(up(lo), up(la))]
        k = k.reshape(N, 2, N, 2).transpose(0, 2, 1, 3).reshape(N, N, 4)
        # The most common of the four
        best = np.zeros((N, N), np.uint8); top = np.zeros((N, N), np.uint8)
        for c in (3, 4, 1, 2, 5, 6, 7, 8, 9, 10):
            n = (k == c).sum(2).astype(np.uint8)
            m = n > top
            best[m] = c; top[m] = n[m]
        if not best.any(): continue
        idx[tz * 64 + tx] = len(data)
        data.append(best)
a = np.stack(data)
print(len(a), 'tiles', round(time.time() - t0), 's', {c: round(float((a == c).mean()), 3) for c in range(11)})
packed = (a[:, :, 0::2] | (a[:, :, 1::2] << 4)).astype(np.uint8)
def save(name, *arrs):
    raw = b''.join(np.ascontiguousarray(x).tobytes() for x in arrs)
    z = zlib.compressobj(9, zlib.DEFLATED, -15)
    q = z.compress(raw) + z.flush()
    open(out + name, 'wb').write(struct.pack('<q', len(raw)) + q)
    print(name, len(raw) // 1000, '->', len(q) // 1000, 'KB')
save('cover.bin', np.array([len(a)], np.int32), idx, packed)
