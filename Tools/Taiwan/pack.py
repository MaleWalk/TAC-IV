import numpy as np, pickle, time, zlib, struct, os, rasterio, glob, collections, sys
from numba import njit
from scipy.ndimage import gaussian_filter, map_coordinates
from geo import to_map,to_geo
t0=time.time(); say=lambda *a: print(f'{time.time()-t0:6.0f}s',*a,flush=True)
OUT=os.path.join(os.path.dirname(os.path.abspath(__file__)),'../../Assets/StreamingAssets/Taiwan/'); os.makedirs(OUT,exist_ok=True)
def save(name,*arrs):
    raw=b''.join(a if isinstance(a,bytes) else np.ascontiguousarray(a).tobytes() for a in arrs)
    c=zlib.compressobj(9,zlib.DEFLATED,-15); z=c.compress(raw)+c.flush(); open(OUT+name,'wb').write(struct.pack('<q',len(raw))+z); say(name,len(raw)//1000,'->',len(z)//1000,'KB')
H=np.load('h32.npy'); sea=np.load('sea.npy'); tree=np.load('tree.npy'); urban=np.load('urban.npy')
def G(p,a=H): return map_coordinates(a,[p[:,1]/32,p[:,0]/32],order=1,mode='nearest')
# --- heights: 64x64 tiles of 256, only those with something in them
if 'heights' not in sys.argv[1:] and len(sys.argv)>1: pass
else:
    q=np.round((H+400)*10).clip(0,65535).astype(np.uint16); T=q.reshape(64,256,64,256).transpose(0,2,1,3)
    flat=T.reshape(64,64,-1); use=flat.max(2)>3400            # a sea bed deeper than 60 m everywhere is made by rule
    near=use.copy()
    for a in(-1,0,1):
        for b in(-1,0,1): near|=np.roll(use,(a,b),(0,1))
    idx=np.full((64,64),-1,np.int32); idx[near]=np.arange(near.sum())
    data=T[near].astype(np.int32)
    # store the change from what the two neighbours suggest: packs far smaller
    pr=np.zeros_like(data); pr[:,:,1:]=data[:,:,:-1]; pr[:,1:,0]=data[:,:-1,0]; df=(data-pr).astype(np.int16).astype(np.uint16)
    zz=((df.astype(np.int16)<<1)^(df.astype(np.int16)>>15)).astype(np.uint16)
    low=flat.mean(2).astype(np.uint16)
    save('heights.bin',struct.pack('<i',near.sum()),idx,low,(zz&255).astype(np.uint8),(zz>>8).astype(np.uint8)); say('height tiles',near.sum())
    save('land.bin',tree,urban)
roads,rivers,builds,places,junctions,NAMES=pickle.load(open('osm.pkl','rb')); del roads
R=np.load('roads.npz'); pts,lv,A,B,sw,wg,whalf=[R[k] for k in('pts','lv','A','B','sw','wg','whalf')]
names,jnode=pickle.load(open('waynames.pkl','rb'))
first=np.searchsorted(sw,np.arange(len(wg))); cnt=np.bincount(sw,minlength=len(wg))
if len(sys.argv)<2 or 'roads' in sys.argv:
    ok=cnt>0
    info=(wg.astype(np.uint32)|(R['wone'].astype(np.uint32)&1)<<4|R['wlanes'].astype(np.uint32)<<5|R['wbr'].astype(np.uint32)<<9|R['wtu'].astype(np.uint32)<<10)
    o=np.arange(len(wg))
    qx=np.round(pts[:,0]*10).astype(np.int32); qz=np.round(pts[:,1]*10).astype(np.int32); ql=np.round((lv+400)*50).astype(np.int32)
    s=A[first]; D=lambda q:(q[B]-q[A]).astype(np.int16)
    sp=lambda v:(lambda u:((u&255).astype(np.uint8),(u>>8).astype(np.uint8)))(((v<<1)^(v>>15)).astype(np.uint16))
    seg=(R['side']|R['noshape'].astype(np.uint8)<<2|R['urb'][A].astype(np.uint8)<<3).astype(np.uint8)
    assert (cnt>0).all()
    save('roads.bin',struct.pack('<ii',len(wg),len(A)),cnt.astype(np.int32),info,np.round(whalf*100).astype(np.int32),qx[s],qz[s],ql[s],*sp(D(qx)),*sp(D(qz)),*sp(D(ql)),seg)
# --- signs
if len(sys.argv)<2 or 'signs' in sys.argv:
    mot=np.where((wg==0))[0]; segof={}; prev={}
    for w in mot:
        for k in range(first[w],first[w]+cnt[w]): segof.setdefault(int(A[k]),k); prev[int(B[k])]=k
    wbr=R['wbr']; signs=[]; texts=[]
    for (jid,lo,la,nm,en,ref) in junctions:
        n=jnode.get(jid)
        if n is None or n not in prev or not nm and not ref: continue
        def back(dist):
            k=prev[n]; left=dist
            for _ in range(400):
                l=np.hypot(*(pts[B[k]]-pts[A[k]]))
                if left<=l: t=1-left/l; p=pts[A[k]]*(1-t)+pts[B[k]]*t; d=(pts[B[k]]-pts[A[k]])/l; return p,lv[A[k]]*(1-t)+lv[B[k]]*t,d,whalf[sw[k]]
                left-=l; a=int(A[k])
                if a not in prev: return None
                k=prev[a]
        nm=nm.replace('交流道','').replace('出口','') or en; en=en.replace('Interchange','').replace('(Southbound)','').strip()
        for dist,tag in((12,'出口 EXIT'),(1000,'1 公里 1 km'),(2000,'2 公里 2 km')):
            b=back(dist)
            if b is None: continue
            key=(ref,nm,en,tag)
            if key not in texts: texts.append(key)
            signs.append((*b[0],b[1],*b[2],b[3],texts.index(key)))
    say('signs',len(signs),'texts',len(texts))
    from PIL import Image,ImageDraw,ImageFont
    f1=ImageFont.truetype('C:/Windows/Fonts/msjhbd.ttc',60); f2=ImageFont.truetype('C:/Windows/Fonts/msjhbd.ttc',30); f3=ImageFont.truetype('C:/Windows/Fonts/msjhbd.ttc',38)
    CW,CH,NX,NY=512,160,8,25; per=NX*NY; layers=(len(texts)+per-1)//per
    im=Image.new('L',(CW*NX,CH*NY*layers),0); d=ImageDraw.Draw(im)
    def fit(t,f,w):
        x=d.textbbox((0,0),t,font=f); s=min(1,w/max(x[2]-x[0],1)); return f.font_variant(size=int(f.size*s)) if s<1 else f
    for i,(ref,nm,en,tag) in enumerate(texts):
        x=(i%NX)*CW; y=(i//NX)*CH
        ci=Image.new('L',(CW,CH),0); dd=ImageDraw.Draw(ci)
        dd.rounded_rectangle((4,4,CW-5,CH-5),14,outline=255,width=4)
        if ref: dd.text((72,46),ref,font=fit(ref,f1,110),fill=255,anchor='mm')
        dd.text((72,108),tag.split()[0] if '公里' not in tag else tag.split()[0]+' km',font=f3,fill=255,anchor='mm'); dd.line((140,18,140,CH-18),fill=255,width=3)
        dd.text((326,62),nm,font=fit(nm,f1,340),fill=255,anchor='mm')
        if en: dd.text((326,122),en,font=fit(en,f2,340),fill=255,anchor='mm')
        im.paste(ci,(x,y))
    im.resize((im.width//2,im.height//2),Image.LANCZOS).save('signs.png'); a=np.array(im)[::1]
    save('signs.bin',struct.pack('<iiiiii',len(signs),CW,CH,NX,NY,layers),np.array(signs,np.float32),a)
    say('atlas',a.shape)
# --- rivers
if len(sys.argv)<2 or 'rivers' in sys.argv:
    rv=[r for r in rivers if r['k']=='river']
    ids=np.concatenate([r['ids'] for r in rv]); ll=np.concatenate([r['ll'] for r in rv]); u,inv=np.unique(ids,return_inverse=True)
    lo=np.zeros(len(u)); la=lo.copy(); lo[inv]=ll[:,0]; la[inv]=ll[:,1]; P=np.stack(to_map(lo,la),1)
    nxt=collections.defaultdict(list); pre=collections.defaultdict(list); s=0
    for r in rv:
        k=inv[s:s+len(r['ids'])]; s+=len(k)
        for a,b in zip(k[:-1],k[1:]):
            if a!=b: nxt[a].append(b); pre[b].append(a)
    heads=[a for a in nxt if not(len(pre[a])==1 and len(nxt[a])==1)]; chains=[]; done=set()
    for a in heads:
        for b in nxt[a]:
            c=[a,b]; 
            while len(nxt[b])==1 and len(pre[b])==1: b=nxt[b][0]; c.append(b)
            chains.append(c)
    say('river chains',len(chains))
    out=[]; gnd=G(P)
    # walk from high to low: never uphill, and how much river is above
    lev=gnd-.4; up=np.zeros(len(u)); indeg={n:len(pre[n]) for n in range(len(u))}; st=[n for n in range(len(u)) if indeg[n]==0]
    while st:
        n=st.pop()
        for m in nxt[n]:
            lev[m]=min(lev[m],lev[n]); up[m]+= (up[n]+np.hypot(*(P[m]-P[n])))/max(len(nxt[n]),1); indeg[m]-=1
            if indeg[m]==0: st.append(m)
    wcs=[rasterio.open(f) for f in glob.glob('dl/wc_*.tif')]; arr=[(r.bounds,r.read(1)) for r in wcs]
    def cover(p):
        lo,la=to_geo(p[:,0],p[:,1]); o=np.zeros(len(p),np.uint8)
        for b,a in arr:
            m=(lo>=b.left)&(lo<b.right)&(la>b.bottom)&(la<=b.top)
            o[m]=a[((b.top-la[m])/(b.top-b.bottom)*a.shape[0]).astype(int).clip(0,a.shape[0]-1),((lo[m]-b.left)/(b.right-b.left)*a.shape[1]).astype(int).clip(0,a.shape[1]-1)]
        return o
    tot=0; fl=[]; hdr=[]
    for c in chains:
        p=P[c]; seg=np.hypot(*np.diff(p,axis=0).T); L=np.concatenate([[0],np.cumsum(seg)])
        if L[-1]<60: n=2
        else: n=max(2,int(L[-1]/45)+1)
        q=np.linspace(0,L[-1],n); x=np.stack([np.interp(q,L,p[:,0]),np.interp(q,L,p[:,1])],1); 
        if not((x>3000)&(x<521000)).all(): continue
        l=np.minimum(np.interp(q,L,lev[c]),G(x)-.3); l=np.minimum.accumulate(l); ups=np.interp(q,L,up[c])
        l[0]=lev[c[0]]; l[-1]=min(lev[c[-1]],l[-2]); l=np.minimum.accumulate(l)
        for _ in range(3):
            if n>3: l[1:-1]=(l[:-2]+2*l[1:-1]+l[2:])/4
        base=np.clip(1.6+1.15*np.sqrt(ups/1000),1.6,24)
        t=np.gradient(x,axis=0); t/=np.maximum(np.hypot(*t.T),1e-6)[:,None]; sd=np.stack([t[:,1],-t[:,0]],1)
        of=np.arange(-160,161,10); w=np.stack([cover(x+sd*o)==80 for o in of])
        mid=len(of)//2; wid=np.zeros(n)
        for i in range(n):
            j=mid
            if not w[j,i]:
                z=[k for k in(mid-1,mid+1,mid-2,mid+2) if w[k,i]]
                if not z: continue
                j=z[0]
            a=j
            while a>0 and w[a-1,i]: a-=1
            b=j
            while b<len(of)-1 and w[b+1,i]: b+=1
            wid[i]=min(mid-a+.5,b-mid+.5)*10 if a<=mid<=b else 0
        wid=np.convolve(np.pad(wid,3,'edge'),np.ones(7)/7,'valid')
        hw=np.maximum(base,np.minimum(wid,150)); 
        if hw.max()<2.2: continue
        hdr.append(n); fl.append(np.column_stack([x,l+400,hw,np.full(n,0)]).astype(np.float32)); tot+=n
    say('rivers',len(hdr),tot,'widest',max(f[:,3].max() for f in fl))
    save('rivers.bin',struct.pack('<ii',len(hdr),tot),np.array(hdr,np.int32),np.concatenate(fl)[:,:4])
# --- buildings
if len(sys.argv)<2 or 'buildings' in sys.argv:
    ll=np.concatenate([b[0] for b in builds]); X,Z=to_map(ll[:,0],ll[:,1]); off=np.cumsum([0]+[len(b[0]) for b in builds])
    @njit(cache=True)
    def rects(X,Z,off):
        n=len(off)-1; o=np.zeros((n,7))
        for i in range(n):
            s,e=off[i],off[i+1]-1; area=0.0; cx=X[s]; cz=Z[s]
            for k in range(s,e): area+=(X[k]-cx)*(Z[k+1]-cz)-(X[k+1]-cx)*(Z[k]-cz)
            area=abs(area)/2; best=1e18
            for k in range(s,e):
                dx=X[k+1]-X[k]; dz=Z[k+1]-Z[k]; l=np.sqrt(dx*dx+dz*dz)
                if l<.5: continue
                dx/=l; dz/=l; a0=b0=1e18; a1=b1=-1e18
                for q in range(s,e):
                    a=(X[q]-cx)*dx+(Z[q]-cz)*dz; b=(X[q]-cx)*dz-(Z[q]-cz)*dx
                    a0=min(a0,a); a1=max(a1,a); b0=min(b0,b); b1=max(b1,b)
                ar=(a1-a0)*(b1-b0)
                if ar<best:
                    best=ar; m=(a0+a1)/2; w=(b0+b1)/2
                    o[i,0]=cx+m*dx+w*dz; o[i,1]=cz+m*dz-w*dx; o[i,2]=(b1-b0)/2; o[i,3]=(a1-a0)/2; o[i,4]=dx; o[i,5]=dz
            o[i,6]=area
        return o
    r=rects(X,Z,off); rng=np.random.default_rng(5)
    good=(r[:,6]>12)&(r[:,0]>3000)&(r[:,0]<521000)&(r[:,1]>3000)&(r[:,1]<521000)
    fill=np.clip(r[:,6]/np.maximum(4*r[:,2]*r[:,3],1),.2,1); sc=np.where(fill<.85,np.sqrt(fill/.9),1); r[:,2]*=sc; r[:,3]*=sc
    d=gaussian_filter(urban.astype(np.float32)/255,7); dens=d[(r[:,1]/128).astype(int).clip(0,4095),(r[:,0]/128).astype(int).clip(0,4095)]
    kind=[b[1] for b in builds]; levels=np.array([b[2] for b in builds]); hts=np.array([b[3] for b in builds]); u=rng.random(len(r)); ar=r[:,6]
    style=np.zeros(len(r),int); fl=np.zeros(len(r))
    for i,k in enumerate(kind):
        a=ar[i]; de=dens[i]
        if k in('industrial','warehouse','storage_tank','hangar','greenhouse','farm','barn','farm_auxiliary','roof','outbuilding','shed','garage','garages','carport','factory','manufacture','cowshed'): style[i]=4; fl[i]=1.6+u[i]*1.2 if a>150 else 1.1
        elif k in('temple','shrine','church','chapel','pavilion'): style[i]=0; fl[i]=1.8+u[i]
        elif k in('office','commercial','hotel','hospital','government','retail','supermarket','department_store','civic','public','train_station','parking'): style[i]=2; fl[i]=2+u[i]*(3+8*de) if a>250 else 3+u[i]*2
        elif k in('school','university','college','kindergarten','dormitory'): style[i]=1; fl[i]=3+u[i]*2
        elif k in('house','terrace','detached','semidetached_house','hut','cabin','bungalow'): style[i]=3 if u[i]<.4 else 1; fl[i]=2+u[i]*2.2
        elif k in('apartments','residential','dormitory') or k=='yes':
            if a<110: style[i]=3 if u[i]<.45 else 1; fl[i]=2+u[i]*2+de*1.5
            elif a<500: style[i]=1 if u[i]<.85 else 2; fl[i]=(3+u[i]*u[i]*9*max(de,.15)+2*de) if k!='apartments' else 5+u[i]*9
            else: 
                if k=='yes' and de<.35: style[i]=4; fl[i]=2
                else: style[i]=2 if u[i]<.3 else 1; fl[i]=3+u[i]*10*max(de,.2)+(3 if k=='apartments' else 0)
        else: style[i]=1; fl[i]=2+u[i]*2
    fl=np.where(levels>0,levels,np.round(fl)); ht=np.where(hts>2,hts,fl*3.15+.6); ht=np.where((style==4)&(hts<=2)&(levels<=0),fl*3.2+1.5,ht); ht=np.clip(ht,2.6,510)
    t101=np.array(['101' in b[5] and h>400 for b,h in zip(builds,ht)]); ht=np.where((ht>300)&~t101,30,ht)
    small=np.minimum(r[:,2],r[:,3])
    bb=np.column_stack([r[:,0],r[:,1],r[:,2],r[:,3],r[:,4],r[:,5],ht,style])[good&(small>1.2)&(np.maximum(r[:,2],r[:,3])<240)]; 
    nm=[(b[5],round(h)) for b,h in zip(builds,ht) if h>240]; say('tallest',nm[:12])
    tt=bb[bb[:,6]>400]; bb=bb[bb[:,6]<=400]; say('tower',tt)
    for t in tt: bb=np.concatenate([bb,np.array([[t[0],t[1],hw,hw,t[4],t[5],hh,2] for hw,hh in((31,28),(27,95),(23,392),(15,425),(8,448),(2.2,508))])])
    bb=bb[np.argsort(-bb[:,2]*bb[:,3])]
    # Extra houses along streets, where satellites see a built-up place but nobody has drawn houses
    wcs=[rasterio.open(f) for f in glob.glob('dl/wc_*.tif')]; arr=[(x.bounds,x.read(1)) for x in wcs]
    def cover(p):
        o=np.zeros(len(p),np.uint8)
        for s in range(0,len(p),2000000):
            q=p[s:s+2000000]; lo,la=to_geo(q[:,0],q[:,1])
            for b,a in arr:
                m=(lo>=b.left)&(lo<b.right)&(la>b.bottom)&(la<=b.top)
                o[s:s+2000000][m]=a[((b.top-la[m])/(b.top-b.bottom)*a.shape[0]).astype(int).clip(0,a.shape[0]-1),((lo[m]-b.left)/(b.right-b.left)*a.shape[1]).astype(int).clip(0,a.shape[1]-1)]
        return o
    g=wg[sw]; m=(g>=4)&(g<=10)&~R['wbr'][sw]&~R['wtu'][sw]&(np.abs(lv[A]-G(pts[A]))<2.5); ub=urban[(pts[A][:,1]/128).astype(int),(pts[A][:,0]/128).astype(int)]>60; e=np.where(m&ub)[0]
    @njit(cache=True)
    def lots(ax,az,bx,bz,half,cls,seed):
        np.random.seed(seed); out=[]
        for i in range(len(ax)):
            dx=bx[i]-ax[i]; dz=bz[i]-az[i]; l=np.sqrt(dx*dx+dz*dz)
            if l<7: continue
            dx/=l; dz/=l
            for s in(-1.0,1.0):
                t=.6
                while t<l-5:
                    w=min(9+np.random.random()*(16 if cls[i]>6 else 22),l-t)
                    dep=5+np.random.random()*(3 if cls[i]>6 else 6)
                    o=half[i]+(1.6 if cls[i]>7 else 3.6)+dep
                    if cls[i]<10 or np.random.random()<.45: out.append((ax[i]+dx*(t+w/2)+dz*s*o,az[i]+dz*(t+w/2)-dx*s*o,dep,w/2-.05,dx,dz,float(cls[i])))
                    t+=w
                    t+=.4 if np.random.random()<.55 else 5
        return out
    c=np.array(lots(*pts[A[e]].T,*pts[B[e]].T,whalf[sw[e]].astype(float),g[e],3)); say('lots',len(c))
    cv=cover(c[:,:2])==50; c=c[cv]; say('on built ground',len(c))
    c=c[np.random.default_rng(2).permutation(len(c))]; c=c[np.argsort(c[:,6],kind='stable')]
    dc=d[(c[:,1]/128).astype(int),(c[:,0]/128).astype(int)]; u=rng.random(len(c)); v=rng.random(len(c))
    f=np.round(1.6+u*1.8+dc*2.6+np.where(c[:,6]<=5,u*u*7*dc+1,0)+np.where((v<.04)&(dc>.5),6*u,0)); st=np.where(c[:,6]<=6,np.where(v<.7,3,np.where(v<.85,1,2)),np.where(v<.3,3,1)); ind=(dc<.35)&(v>.9); st=np.where(ind,4,st); f=np.where(ind,2,f)
    extra=np.column_stack([c[:,:6],f*3.15+.6,st])
    allb=np.concatenate([bb,extra]); 
    gs,gv=R['gs'],R['gv']
    @njit(cache=True)
    def place(b,nreal,ax,az,bx,bz,half,lva,gnd,skip,gs,gv):
        Gn=8192; head=np.full(Gn*Gn,-1,np.int32); nx=np.full(len(b)*2+10,-1,np.int32); who=np.empty(len(b)*2+10,np.int32); n=0; keep=np.zeros(len(b),np.bool_); R_=0
        for i in range(len(b)):
            okk=False
            for tr in range(4 if i<nreal else 1):
                cx,cz,hx,hz,dx,dz=b[i,0],b[i,1],b[i,2],b[i,3],b[i,4],b[i,5]
                bad=False; rad=np.sqrt(hx*hx+hz*hz)
                # roads: closest point of each piece, tested at 5 places along it
                x0=int((cx-rad)//64); x1=int((cx+rad)//64); z0=int((cz-rad)//64); z1=int((cz+rad)//64)
                for z in range(z0,z1+1):
                    for x in range(x0,x1+1):
                        c=z*Gn+x
                        for q in range(gs[c],gs[c+1]):
                            j=gv[q]
                            if skip[j]: continue
                            L=np.sqrt((bx[j]-ax[j])**2+(bz[j]-az[j])**2); k=int(L//4)+2
                            for s in range(k):
                                t=s/(k-1); px=ax[j]+(bx[j]-ax[j])*t-cx; pz=az[j]+(bz[j]-az[j])*t-cz
                                al=abs(px*dx+pz*dz)-hz; ac=abs(px*dz-pz*dx)-hx
                                if max(al,ac)<half[j]+.3: bad=True; break
                            if bad: break
                        if bad: break
                    if bad: break
                if not bad: okk=True; break
                b[i,2]*=.86; b[i,3]*=.86
            if not okk: continue
            if i>=nreal:
                r=max(hx,hz)
                x0=int((cx-60)//64); x1=int((cx+60)//64); z0=int((cz-60)//64); z1=int((cz+60)//64); hit=False
                for z in range(z0,z1+1):
                    for x in range(x0,x1+1):
                        k=head[z*Gn+x]
                        while k>=0 and not hit:
                            o=who[k]; ex=cx-b[o,0]; ez=cz-b[o,1]
                            ac=abs(ex*b[o,5]-ez*b[o,4]); al=abs(ex*b[o,4]+ez*b[o,5])
                            co=abs(dx*b[o,4]+dz*b[o,5]); si=abs(dx*b[o,5]-dz*b[o,4])
                            if ac<b[o,2]+hx*co+hz*si+.0 and al<b[o,3]+hz*co+hx*si+.0:
                                ac2=abs(ex*dz-ez*dx); al2=abs(ex*dx+ez*dz)
                                if ac2<hx+b[o,2]*co+b[o,3]*si-.3 and al2<hz+b[o,3]*co+b[o,2]*si-.3: hit=True
                            k=nx[k]
                        if hit: break
                    if hit: break
                if hit: continue
            keep[i]=True
            c=int(cz//64)*Gn+int(cx//64); who[n]=i; nx[n]=head[c]; head[c]=n; n+=1
            # long buildings are also found from their far ends
            if max(b[i,2],b[i,3])>50 and n<len(who)-1:
                pass
        return keep
    skip=(R['wtu'][sw])|(R['wbr'][sw]&(lv[A]-G(pts[A])>25)); hf=whalf[sw].astype(float)
    keep=place(allb,len(bb),*pts[A].T,*pts[B].T,hf,lv[A],lv[A],skip,gs,gv); say('drawn kept',keep[:len(bb)].sum(),'of',len(bb),'extra',keep[len(bb):].sum())
    b=allb[keep]; gy=G(b[:,:2])
    wet=(gy<.4); b=b[~wet]; gy=gy[~wet]
    cell=(b[:,1]//256).astype(np.int64)*2048+(b[:,0]//256).astype(np.int64); o=np.argsort(cell,kind='stable'); b=b[o]; gy=gy[o]; cell=cell[o]
    cnts=np.bincount(cell,minlength=2048*2048).astype(np.uint16)
    ang=np.round((np.arctan2(b[:,4],b[:,5])%np.pi)/np.pi*255).astype(np.uint8)
    qx=np.round((b[:,0]%256)*256).clip(0,65535).astype(np.uint16); qz=np.round((b[:,1]%256)*256).clip(0,65535).astype(np.uint16)
    qh=lambda v:np.round(v*20).clip(1,65535).astype(np.uint16)
    parts=[qx,qz,qh(b[:,2]),qh(b[:,3]),np.round((gy+400)*10).astype(np.uint16),np.round(b[:,6]*10).clip(1,65535).astype(np.uint16)]
    save('buildings.bin',struct.pack('<i',len(b)),cnts,*[x for p in parts for x in((p&255).astype(np.uint8),(p>>8).astype(np.uint8))],ang,b[:,7].astype(np.uint8))
# --- names
if len(sys.argv)<2 or 'places' in sys.argv:
    L=[]
    for (k,lo,la,nm,en,pop,ele) in places:
        if k=='peak': continue
        x,z=to_map(lo,la)
        if 3000<x<521000 and 3000<z<521000 and k in('city','town','county'): L.append((k,x,z,nm,en or nm,pop))
    L.sort(key=lambda t:-t[5]); open(OUT+'places.txt','w',encoding='utf-8').write('\n'.join(f'{k}\t{x:.0f}\t{z:.0f}\t{n}\t{e}\t{p}' for k,x,z,n,e,p in L)); say('places',len(L),[l[4] for l in L[:14]])
