"""Where things are: longitude/latitude <-> game map metres (TWD97 TM2, true size)."""
import numpy as np
SIZE = 524288.0
EAST0, NORTH0 = 250000.0, 2613000.0      # these land on the middle of the game map
a, f, k0, lon0 = 6378137.0, 1 / 298.257222101, 0.9999, np.radians(121.0)
n = f / (2 - f)
A = a / (1 + n) * (1 + n**2 / 4 + n**4 / 64)
al = [0, n / 2 - 2 * n**2 / 3 + 5 * n**3 / 16, 13 * n**2 / 48 - 3 * n**3 / 5, 61 * n**3 / 240]
be = [0, n / 2 - 2 * n**2 / 3 + 37 * n**3 / 96, n**2 / 48 + n**3 / 15, 17 * n**3 / 480]
de = [0, 2 * n - 2 * n**2 / 3 - 2 * n**3, 7 * n**2 / 3 - 8 * n**3 / 5, 56 * n**3 / 15]
e2 = 2 * np.sqrt(n) / (1 + n)

def to_map(lon, lat):
    ph, la = np.radians(lat), np.radians(lon) - lon0
    s = np.sin(ph)
    t = np.sinh(np.arctanh(s) - e2 * np.arctanh(e2 * s))
    xi, et = np.arctan2(t, np.cos(la)), np.arctanh(np.sin(la) / np.sqrt(1 + t * t))
    E, N = et, xi
    for j in (1, 2, 3):
        E = E + al[j] * np.cos(2 * j * xi) * np.sinh(2 * j * et)
        N = N + al[j] * np.sin(2 * j * xi) * np.cosh(2 * j * et)
    return 250000 + k0 * A * E - EAST0 + SIZE / 2, k0 * A * N - NORTH0 + SIZE / 2

def to_geo(x, z):
    xi = (z - SIZE / 2 + NORTH0) / (k0 * A); et = (x - SIZE / 2 + EAST0 - 250000) / (k0 * A)
    X, E = xi, et
    for j in (1, 2, 3):
        X = X - be[j] * np.sin(2 * j * xi) * np.cosh(2 * j * et)
        E = E - be[j] * np.cos(2 * j * xi) * np.sinh(2 * j * et)
    chi = np.arcsin(np.sin(X) / np.cosh(E))
    ph = chi
    for j in (1, 2, 3): ph = ph + de[j] * np.sin(2 * j * chi)
    return np.degrees(lon0 + np.arctan2(np.sinh(E), np.cos(X))), np.degrees(ph)

if __name__ == '__main__':
    for nme, lo, la in (('Taipei 101', 121.5645, 25.0340), ('Eluanbi', 120.8530, 21.9020), ('Fugui', 121.5359, 25.2985), ('Yushan', 120.9573, 23.4700), ('Magong', 119.5664, 23.5650)):
        x, z = to_map(lo, la); print(nme, x, z, to_geo(x, z))
