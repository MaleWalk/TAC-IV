"""Ground heights (32 m) and land cover (128 m) for the whole game map."""
import numpy as np, rasterio, glob, time, os
from scipy import ndimage as nd
from geo import to_map, to_geo
t0=time.time(); say=lambda *a: print(f'{time.time()-t0:6.0f}s',*a,flush=True)
N=16384; C=32.0; SEA=400.0
tiles={}
for f in glob.glob('dl/Copernicus*.tif'):
    k=os.path.basename(f).split('_'); lat=int(k[4][1:]); lon=int(k[6][1:])
    if (lat,lon) in ((24,118),(25,118),(25,119),(26,118),(26,119),(26,120)): continue
    with rasterio.open(f) as r: tiles[lat,lon]=r.read(1).astype(np.float32)
say('tiles',len(tiles),{v.shape for v in tiles.values()})
def dem(lon,lat):
    out=np.zeros(lon.shape,np.float32)
    for (la,lo),a in tiles.items():
        H,W=a.shape
        m=(lon>=lo)&(lon<lo+1)&(lat>la)&(lat<=la+1)
        if not m.any(): continue
        u=(lon[m]-lo)*W; v=(la+1-lat[m])*H
        x=np.clip(u.astype(int),0,W-2); y=np.clip(v.astype(int),0,H-2); fx=np.clip(u-x,0,1); fy=np.clip(v-y,0,1)
        out[m]=(a[y,x]*(1-fx)+a[y,x+1]*fx)*(1-fy)+(a[y+1,x]*(1-fx)+a[y+1,x+1]*fx)*fy
    return out
h=np.zeros((N,N),np.float32)
for r in range(0,N,256):
    z,x=np.meshgrid(np.arange(r,r+256)*C,np.arange(N)*C,indexing='ij')
    lo,la=to_geo(x,z); h[r:r+256]=dem(lo,la)
say('sampled', h.max())
low=h<0.6
lab,_=nd.label(low); edge=np.unique(np.concatenate([lab[0],lab[-1],lab[:,0],lab[:,-1]])); edge=edge[edge>0]
sea=np.isin(lab,edge); del lab,low
sea=nd.binary_opening(sea,iterations=1)|(h<=0)&sea
say('land km2',(~sea).sum()*C*C/1e6)
# Leave only ground: take away houses and trees on flat land
op=nd.grey_opening(h,size=(7,7)); op=nd.gaussian_filter(op,1.6)
g=nd.gaussian_filter(h,6); gz,gx=np.gradient(g,C); sl=np.hypot(gx,gz); del g,gx,gz
w=np.clip((0.075-sl)/0.05,0,1); w=w*w*(3-2*w)
h=h*(1-w)+op*w; del op,w,sl
h=nd.gaussian_filter(h,0.55)
h[~sea]=np.maximum(h[~sea],1.0)
# Sea bed: shallow in the west, dropping fast in the east
d,(iz,ix)=nd.distance_transform_edt(sea,return_indices=True); d=d.astype(np.float32)*C
xx=np.arange(N)[None,:]
east=(xx-ix>0.35*d/C).astype(np.float32)*(ix>8200); del iz,ix
east=nd.gaussian_filter(east[::4,::4],24); east=nd.zoom(east,4,order=1)[:N,:N]
depth=0.8+np.minimum(d,400)*0.012+np.clip(d-400,0,None)*(0.0016+0.075*east)
depth=np.minimum(depth,np.where(east>0.02,60+335*np.clip(east,0,1),60))
h=np.where(sea,-depth,h).astype(np.float32); del d,depth,east
say('sea bed',h.min())
np.save('h32.npy',h); np.save('sea.npy',sea)
# Land cover
wcs=[rasterio.open(f) for f in glob.glob('dl/wc_*.tif')]
def cover(lon,lat):
    out=np.zeros(lon.shape,np.uint8)
    for r in wcs:
        b=r.bounds; m=(lon>=b.left)&(lon<b.right)&(lat>b.bottom)&(lat<=b.top)
        if not m.any(): continue
        u=((lon[m]-b.left)/(b.right-b.left)*r.width).astype(int).clip(0,r.width-1); v=((b.top-lat[m])/(b.top-b.bottom)*r.height).astype(int).clip(0,r.height-1)
        win=((int(v.min()),int(v.max())+1),(int(u.min()),int(u.max())+1)); a=r.read(1,window=win)
        out[m]=a[v-win[0][0],u-win[1][0]]
    return out
M=4096; tree=np.zeros((M,M),np.uint8); urban=np.zeros((M,M),np.uint8)
land4=nd.maximum_filter((~sea).astype(np.uint8),5)[::4,::4].astype(bool)
K=8; off=(np.arange(K)+.5)/K*128
B=64
for r in range(0,M,B):
    for c in range(0,M,B):
        if not land4[r:r+B,c:c+B].any(): continue
        z=(np.arange(r,r+B)[:,None]*128+off[None]).ravel(); x=(np.arange(c,c+B)[:,None]*128+off[None]).ravel()
        Z,X=np.meshgrid(z,x,indexing='ij'); lo,la=to_geo(X,Z); a=cover(lo,la)
        f=lambda v:((a==v).reshape(B,K,B,K).mean((1,3))*255).astype(np.uint8)
        tree[r:r+B,c:c+B]=f(10); urban[r:r+B,c:c+B]=f(50)
np.save('tree.npy',tree); np.save('urban.npy',urban)
say('cover', (tree>128).sum()*.016384,'km2 forest',(urban>128).sum()*.016384,'km2 built')
