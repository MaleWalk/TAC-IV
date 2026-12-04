"""Makes the two ground texture sheets from the photos (get.py) and some textures made in code.
Use: python pack.py <folder with the photos> "../../Assets/Terrain/Textures"
Every layer is 1024 x 1024, stacked from top to bottom. Colour sheet: colour. Shape sheet: normal x, normal y, height."""
import os, sys
import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter, zoom
D, OUT = sys.argv[1] + '/', sys.argv[2] + '/'
S = 1024
lin = lambda a: np.where(a <= 0.04045, a / 12.92, ((a + 0.055) / 1.055) ** 2.4)
srgb = lambda a: np.where(a <= 0.0031308, a * 12.92, 1.055 * np.maximum(a, 1e-6) ** (1 / 2.4) - 0.055)

def load(name, rgb=True):
    im = Image.open(D + name + '.jpg')
    a = np.asarray(im.convert('RGB')).astype(np.float32) / 255
    return a if rgb else a[..., 0]

def stretch(h):
    lo, hi = np.percentile(h, (0.5, 99.5))
    return np.clip((h - lo) / max(hi - lo, 1e-6), 0, 1)

def photo(name, mean=None, colour=1.0, contrast=1.0, flatten=0.0):
    """mean = the average colour it gets (linear). colour = how much of its own colours stay. flatten = takes away big light and dark areas."""
    c = lin(load(name + '_diff'))
    if flatten > 0:
        big = gaussian_filter(c.mean(2), 90, mode='wrap')
        c = c * (((1 - flatten) + flatten * big.mean() / big)[..., None])
    grey = c.mean(2, keepdims=True)
    c = grey + (c - grey) * colour
    m = c.mean((0, 1))
    c = c / np.maximum(m, 1e-4)
    if contrast != 1: c = np.maximum(c, 0.02) ** contrast; c /= c.mean((0, 1))
    c = c * (np.array(mean) if mean is not None else m)
    arm = load(name + '_arm'); n = load(name + '_nor')
    return c, stretch(load(name + '_disp', False)), n[..., :2], arm[..., 1], arm[..., 0]

def noise(cells, seed):
    """Smooth noise that repeats. About -1..1"""
    r = np.random.default_rng(seed).standard_normal((cells, cells))
    r = np.pad(r, 4, 'wrap')
    z = zoom(r, S / cells, order=3, mode='grid-wrap', grid_mode=True)
    o = int(4 * S / cells)
    return z[o:o + S, o:o + S]

def normals(h, strength):
    gx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5 * strength
    gy = (np.roll(h, 1, 0) - np.roll(h, -1, 0)) * 0.5 * strength            # rows run down, v runs up
    l = np.sqrt(gx * gx + gy * gy + 1)
    return np.stack([-gx / l, -gy / l], 2) * 0.5 + 0.5

def canopy(metres=64.0, seed=5):
    """A forest seen from above: round crowns in many sizes."""
    rng = np.random.default_rng(seed)
    px = S / metres
    h = np.zeros((S, S), np.float32); tint = np.zeros((S, S, 3), np.float32)
    crowns = [(rng.random() * S, rng.random() * S, r) for r in sorted(np.clip(rng.gamma(6, 0.55, 420), 1.2, 6.5))]
    for x, y, r in crowns:
        R = int(r * px * 1.25) + 2
        xs, ys = np.arange(int(x) - R, int(x) + R + 1), np.arange(int(y) - R, int(y) + R + 1)
        X, Y = np.meshgrid(xs - x, ys - y)
        a = np.arctan2(Y, X); d = np.hypot(X, Y) / (r * px)
        k = rng.random(6) * 6.28
        d = d / (1 + 0.10 * np.sin(3 * a + k[0]) + 0.07 * np.sin(5 * a + k[1]) + 0.05 * np.sin(8 * a + k[2]))
        dome = np.sqrt(np.clip(1 - d * d, 0, 1)) * (0.55 + 0.45 * r / 5) + rng.normal(0, 0.10) + 0.25
        dome[d >= 1] = 0
        I = np.ix_(ys % S, xs % S)
        m = dome > h[I]
        hh = h[I]; hh[m] = dome[m]; h[I] = hh
        hue = rng.normal(0, 1, 3)
        col = np.array([1 + 0.16 * hue[0] + 0.10 * hue[1], 1 + 0.12 * hue[1], 1 + 0.10 * hue[1] - 0.12 * hue[0]])
        if rng.random() < 0.05: col = col * np.array([1.5, 1.25, 0.9])                 # a tree in flower or dying
        t = tint[I]; t[m] = col; tint[I] = t
    # Leaves: clumps on clumps
    leaf = noise(128, 1) * 0.5 + noise(256, 2) * 0.35 + noise(64, 3) * 0.4
    h2 = h + leaf * 0.07 * (h > 0)
    low = gaussian_filter(h2, 14, mode='wrap')
    ao = np.clip(0.55 + (h2 - low) * 0.9, 0.12, 1) * np.clip(0.45 + h2 * 0.8, 0.25, 1)
    tint[h <= 0] = (0.55, 0.6, 0.5)
    c = tint * (0.55 + 0.55 * np.clip(ao, 0, 1))[..., None] * (1 + 0.16 * leaf)[..., None]
    return np.maximum(c / c.mean((0, 1)), 0.02), stretch(h2), normals(gaussian_filter(h2, 1.2, mode='wrap'), 26), np.full((S, S), 0.85), ao

TINT = 0.30                          # average of layers that get their colour from the place they are in
def tinted(t, colour=0.6):
    c, *rest = t
    c = c / c.mean((0, 1))
    g = c.mean(2, keepdims=True)
    return (np.clip((g + (c - g) * colour) * TINT, 0, 1), *rest)

def snow():
    c, h, n, r, ao = photo('snow_02')
    return np.array([0.80, 0.83, 0.87]) * (0.94 + 0.06 * stretch(gaussian_filter(h, 2, mode='wrap')))[..., None], h, n, np.full((S, S), 0.55), np.ones((S, S))

layers = [
    tinted(photo('leafy_grass', flatten=0.8), 0.45),                                   # 0 grass
    tinted(photo('forrest_ground_01', flatten=0.6), 0.45),                              # 1 wild grass
    tinted(photo('withered_grass', flatten=0.6), 0.8),                                 # 2 dry grass
    photo('brown_mud_leaves_01', (0.070, 0.058, 0.026), 0.8, 1.0, 0.4),                # 3 forest floor
    photo('farm_soil', (0.105, 0.070, 0.042), 0.8, 1.0, 0.5),                          # 4 soil
    photo('ganges_river_pebbles', (0.215, 0.205, 0.185), 0.45, 1.0, 0.3),              # 5 river stones
    photo('river_small_rocks', (0.200, 0.185, 0.155), 0.6, 1.0, 0.5),                  # 6 gravel
    photo('marble_cliff_05', (0.215, 0.205, 0.188), 0.7, 1.25, 0.3),                   # 7 cliff
    photo('rock_face_03', (0.185, 0.165, 0.138), 0.5, 1.1, 0.3),                       # 8 rock
    photo('mossy_rock', (0.120, 0.125, 0.078), 0.8, 1.0, 0.3),                         # 9 mossy rock
    photo('coast_sand_04', (0.330, 0.285, 0.205), 0.5, 0.8, 0.6),                      # 10 sand
    snow(),                                                                            # 11 snow
    photo('worn_asphalt', (0.072, 0.072, 0.074), 0.25, 0.9, 0.5),                      # 12 tarmac
    photo('concrete_floor_worn_02', (0.270, 0.262, 0.245), 0.35, 0.9, 0.5),            # 13 concrete
    tinted(canopy(), 0.65),                                                            # 14 forest from above
]
os.makedirs(OUT, exist_ok=True)
A = np.zeros((S * len(layers), S, 3), np.uint8); B = A.copy()
q = lambda a: np.clip(np.round(a * 255), 0, 255).astype(np.uint8)
for i, (c, h, n, r, ao) in enumerate(layers):
    c = np.clip(c, 0, 1) * (0.7 + 0.3 * np.clip(ao / np.mean(ao), 0, 1.4))[..., None]          # a little shade in the hollows
    c *= 1 / (0.7 + 0.3 * float(np.mean(np.clip(ao / np.mean(ao), 0, 1.4))))
    A[i * S:(i + 1) * S] = q(srgb(np.clip(c, 0, 1)))
    B[i * S:(i + 1) * S] = q(np.dstack([n[..., 0], n[..., 1], h]))
    print(i, 'colour', np.round(np.clip(c, 0, 1).mean((0, 1)), 3), 'height', round(float(h.mean()), 2), 'rough', round(float(np.mean(r)), 2), 'hollows', round(float(np.mean(ao)), 2))
Image.fromarray(A, 'RGB').save(OUT + 'GroundColour.jpg', quality=92, subsampling=0)
Image.fromarray(B, 'RGB').save(OUT + 'GroundShape.jpg', quality=92, subsampling=0)
print(os.path.getsize(OUT + 'GroundColour.jpg') // 1000, os.path.getsize(OUT + 'GroundShape.jpg') // 1000, 'KB')
