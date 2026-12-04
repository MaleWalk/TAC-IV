"""Downloads the ground photos (Poly Haven, CC0: free to use for anything).
Use: python get.py <empty folder>"""
import json, os, sys, urllib.request
LAYERS = ['leafy_grass', 'withered_grass', 'brown_mud_leaves_01', 'farm_soil', 'ganges_river_pebbles', 'river_small_rocks',
          'marble_cliff_05', 'rock_face_03', 'mossy_rock', 'coast_sand_04', 'snow_02', 'worn_asphalt', 'concrete_floor_worn_02', 'forrest_ground_01']
MAPS = {'Diffuse': 'diff', 'nor_gl': 'nor', 'Displacement': 'disp', 'arm': 'arm'}

def get(url):
    return urllib.request.urlopen(urllib.request.Request(url, headers={'User-Agent': 'texture-fetch/1.0'}), timeout=120).read()

if __name__ == '__main__':
    out = sys.argv[1]
    for k in LAYERS:
        files = json.loads(get('https://api.polyhaven.com/files/' + k))
        for m, short in MAPS.items():
            f = os.path.join(out, f'{k}_{short}.jpg')
            if os.path.exists(f): continue
            if m not in files: print(k, 'has no', m, list(files)); continue
            data = get(files[m]['1k']['jpg']['url'])
            open(f, 'wb').write(data)
            print(k, short, len(data))
