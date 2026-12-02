"""Roads: simplify, work out heights, bridges, tunnels, barriers and signs."""
import numpy as np, pickle, time, collections
from numba import njit, prange
from scipy import sparse
from scipy.sparse.linalg import cg
from scipy.ndimage import gaussian_filter, map_coordinates
from geo import to_map
t0=time.time(); say=lambda *a: print(f'{time.time()-t0:6.0f}s',*a,flush=True)
roads,rivers,builds,places,junctions,NAMES=pickle.load(open('osm.pkl','rb'))
say('loaded')
CL={n:i for i,n in enumerate(NAMES)}
# game class: 0 motorway 1 motorway ramp 2 trunk 3 trunk ramp 4 primary 5 secondary 6 tertiary 7 unclassified 8 residential 9 service 10 alley 11 track
G={'motorway':0,'motorway_link':1,'trunk':2,'trunk_link':3,'primary':4,'primary_link':5,'secondary':5,'secondary_link':6,'tertiary':6,'tertiary_link':7,'unclassified':7,'residential':8,'living_street':8,'service':9,'road':8,'track':11}
SKIP={'parking_aisle','drive-through','emergency_access','driving_learning','driving_exercise'}
ways=[]
for r in roads:
    n=NAMES[r['c']]
    if r['sv'] in SKIP or r['foot']: continue
    g=G[n]
    if n=='service' and r['sv'] in('alley','driveway'): g=10
    one=r['one']; L=int(r['lanes']); ids=r['ids']; ll=r['ll']
    if one==-1: ids=ids[::-1]; ll=ll[::-1]; one=1
    link=n.endswith('_link')
    if L==0: L={0:3 if n=='motorway' else 1,1:1,2:2 if one else 4,3:1,4:2 if one else 4,5:1 if link else 2,6:1 if link and one else 2,7:1 if one else 2,8:1 if one else 2,9:1,10:1,11:1}[g]
    L=min(L,8)
    if g==0: w=L*3.65+4.2
    elif g==1: w=L*3.65+2.6
    elif g in(2,3): w=L*3.5+(2.4 if one else 2.0)
    elif g in(4,5): w=L*3.4+1.4+(0 if one else .6)
    elif g==6: w=max(L*3.2+1.0,5)
    elif g==7: w=max(L*2.9,4.5)
    elif g==8: w=max(L*2.8,4.6)
    else: w={9:4.4,10:3.4,11:3.0}[g]
    if 2.5<r['width']<40 and g>=4: w=r['width']
    ways.append([g,one,L,w/2,bool(r['bridge']) and g!=11,bool(r['tunnel']),r['layer'],ids,ll,r['name'],r['en'],r['ref'],r['dest'],r['id']])
del roads
say('ways',len(ways))
# Number the nodes
allid=np.concatenate([w[7] for w in ways]); ll=np.concatenate([w[8] for w in ways])
uid,inv,cnt=np.unique(allid,return_inverse=True,return_counts=True)
lon=np.zeros(len(uid)); lat=np.zeros(len(uid)); lon[inv]=ll[:,0]; lat[inv]=ll[:,1]
X,Z=to_map(lon,lat); P=np.stack([X,Z],1)
ok=(X>2000)&(X<522000)&(Z>2000)&(Z<522000)
start=np.cumsum([0]+[len(w[7]) for w in ways])
joint=cnt>1
isend=np.zeros(len(uid),bool); isend[inv[start[:-1]]]=True; isend[inv[start[1:]-1]]=True
keep_always=joint|isend
jn=np.array([j[0] for j in junctions]); jk=np.searchsorted(uid,jn); jgood=(jk<len(uid)); jgood[jgood]=uid[jk[jgood]]==jn[jgood]
keep_always[jk[jgood]]=True
h32=np.load('h32.npy',mmap_mode='r'); urban=np.load('urban.npy')
print('loading heights'); H=np.array(h32); Hs=gaussian_filter(H,1.2)
def ground(p,a=None): return map_coordinates(Hs if a is None else a,[p[:,1]/32,p[:,0]/32],order=1,mode='nearest')

@njit(cache=True)
def simplify(p,keep,tol):
    n=len(p); out=np.zeros(n,np.bool_); out[0]=out[n-1]=True
    stack=[(0,0)]; stack.pop()
    a=0
    for i in range(1,n):
        if keep[i] or i==n-1: out[i]=True; stack.append((a,i)); a=i
    while len(stack)>0:
        i,j=stack.pop()
        if j-i<2: continue
        dx=p[j,0]-p[i,0]; dz=p[j,1]-p[i,1]; l2=dx*dx+dz*dz; best=-1.0; bi=-1
        for k in range(i+1,j):
            ax=p[k,0]-p[i,0]; az=p[k,1]-p[i,1]
            t=0.0 if l2<1e-9 else min(1.0,max(0.0,(ax*dx+az*dz)/l2))
            d=(ax-t*dx)**2+(az-t*dz)**2
            if d>best: best=d; bi=k
        if best>tol*tol: out[bi]=True; stack.append((i,bi)); stack.append((bi,j))
    return out
# New node list: kept nodes and extra ones on long pieces
newid=-np.ones(len(uid),np.int64); pts=[]; W=[]; extra=0
def node(k):
    if newid[k]<0: newid[k]=len(pts); pts.append((P[k,0],P[k,1]))
    return newid[k]
for wi,w in enumerate(ways):
    k=inv[start[wi]:start[wi+1]]
    if not ok[k].all(): continue
    if (k[1:]==k[:-1]).any(): k=k[np.concatenate([[True],k[1:]!=k[:-1]])]
    if len(k)<2: continue
    g=w[0]; p=P[k]
    m=simplify(p,keep_always[k],0.35 if g<4 else .6 if g<9 else .9)
    k=k[m]; p=p[m]
    step=34 if g<7 or w[4] or w[5] else 48
    seq=[node(k[0])]
    for a,b,pa,pb in zip(k[:-1],k[1:],p[:-1],p[1:]):
        d=np.hypot(*(pb-pa)); n=int(np.ceil(d/step)) if d>step*1.4 else 1
        for q in range(1,n):
            c=pa+(pb-pa)*q/n; seq.append(len(pts)); pts.append((c[0],c[1]))
        seq.append(node(b))
    W.append((w,np.array(seq,np.int64)))
pts=np.array(pts); say('nodes',len(pts),'ways',len(W))
# Segments
sw=np.concatenate([np.full(len(s)-1,i) for i,(w,s) in enumerate(W)]); A=np.concatenate([s[:-1] for w,s in W]); B=np.concatenate([s[1:] for w,s in W])
wg=np.array([w[0] for w,s in W]); whalf=np.array([w[3] for w,s in W],np.float32); wbr=np.array([w[4] for w,s in W]); wtu=np.array([w[5] for w,s in W]); wlay=np.array([w[6] for w,s in W])
wlay=np.where(wbr&(wlay<=0),1,np.where(wtu&(wlay>=0),-1,wlay))
wbr&=~wtu
d=pts[B]-pts[A]; ln=np.maximum(np.hypot(d[:,0],d[:,1]),.3)
wlen=np.bincount(sw,ln,len(W))
say('segs',len(A),'km',ln.sum()/1000)
gr=ground(pts)
N=len(pts)
free=np.ones(N,bool)           # only touched by bridges/tunnels
nb=wbr[sw]|wtu[sw]
free[A[~nb]]=False; free[B[~nb]]=False
# Length of a connected run of bridge, so that short ones stay straight
from scipy.sparse.csgraph import connected_components
def runlen(mask):
    s=mask[sw]; a,b=A[s],B[s]; m=free[a]|free[b]
    g_=sparse.coo_matrix((np.ones(m.sum()),(a[m],b[m])),shape=(N,N)); _,lab=connected_components(g_,False)
    L_=np.zeros(N); np.add.at(L_,lab[a],ln[s]); return L_[lab]
brun=runlen(wbr); trun=runlen(wtu)
anchor=np.zeros(N); target=gr.copy()
Lsc=np.array([130,60,90,50,55,45,35,28,22,16,14,18.])
S=Lsc[wg[sw]]**2
deg=np.zeros(N); np.add.at(deg,A,ln/2); np.add.at(deg,B,ln/2)
anchor=np.where(free,0,deg)
isb=np.zeros(N,bool); isb[A[wbr[sw]]]=True; isb[B[wbr[sw]]]=True
lay=np.zeros(N); np.maximum.at(lay,A[wbr[sw]],wlay[sw][wbr[sw]]); np.maximum.at(lay,B[wbr[sw]],wlay[sw][wbr[sw]])
longb=free&isb&(brun>110)
wide=gaussian_filter(H,5)
gb=np.maximum(gr,ground(pts,wide)-2)
target[longb]=gb[longb]+np.where(lay[longb]>=2,12.5,7.0); anchor[longb]=deg[longb]*.35
short=free&isb&~longb
anchor[short]=deg[short]*.01; target[short]=gr[short]+3
anchor[free&~isb]=deg[free&~isb]*1e-7
extra_t=np.zeros(N); extra_w=np.zeros(N)
def solve(x0):
    k=S/ln
    n=N; dg=anchor+extra_w+1e-9; D=dg.copy(); np.add.at(D,A,k); np.add.at(D,B,k)
    M=sparse.coo_matrix((np.concatenate([D,-k,-k]),(np.concatenate([np.arange(n),A,B]),np.concatenate([np.arange(n),B,A]))),shape=(n,n)).tocsr()
    b=anchor*target+extra_w*extra_t+1e-9*target
    x,info=cg(M,b,x0=x0,rtol=1e-7,maxiter=2500,M=sparse.diags(1/D)); say('solve',info,'mean |cut|',np.abs(x-gr)[~free].mean()); return x
lv=solve(gr)
# Crossings at different layers
@njit(cache=True)
def crossings(ax,az,bx,bz,A,B,lay,br,tu,cell):
    n=len(ax); G=int(524288//cell); keys=np.zeros(0,np.int64)
    # count entries
    tot=0
    for p in range(2):
        if p==1: ks=np.empty(tot,np.int64); vs=np.empty(tot,np.int32)
        c=0
        for i in range(n):
            x0=int(min(ax[i],bx[i])//cell); x1=int(max(ax[i],bx[i])//cell); z0=int(min(az[i],bz[i])//cell); z1=int(max(az[i],bz[i])//cell)
            for z in range(z0,z1+1):
                for x in range(x0,x1+1):
                    if p==1: ks[c]=z*G+x; vs[c]=i
                    c+=1
        tot=c
    o=np.argsort(ks); ks=ks[o]; vs=vs[o]
    res=[]
    i=0
    while i<tot:
        j=i
        while j<tot and ks[j]==ks[i]: j+=1
        for p in range(i,j):
            a=vs[p]
            if not(br[a] or tu[a]): continue
            for q in range(i,j):
                b=vs[q]
                if b==a or ((br[b] or tu[b]) and b<a): continue
                if lay[a]==lay[b] or A[a]==A[b] or A[a]==B[b] or B[a]==A[b] or B[a]==B[b]: continue
                d1x=bx[a]-ax[a]; d1z=bz[a]-az[a]; d2x=bx[b]-ax[b]; d2z=bz[b]-az[b]
                den=d1x*d2z-d1z*d2x
                if abs(den)<1e-6: continue
                ox=ax[b]-ax[a]; oz=az[b]-az[a]
                t=(ox*d2z-oz*d2x)/den; u=(ox*d1z-oz*d1x)/den
                if t<0 or t>1 or u<0 or u>1: continue
                mx=ax[a]+t*d1x; mz=az[a]+t*d1z
                if int(mz//cell)*G+int(mx//cell)!=ks[i]: continue
                if lay[a]>lay[b]: res.append((a,b,t,u))
                else: res.append((b,a,u,t))
        i=j
    return res
sl=wlay[sw].astype(np.int64); sb=wbr[sw]; st=wtu[sw]; sl=np.where(sb|st,sl,0)
cr=crossings(pts[A,0],pts[A,1],pts[B,0],pts[B,1],A,B,sl,sb,st,64.)
ca=np.array([c[0] for c in cr]); cb=np.array([c[1] for c in cr]); ct=np.array([c[2] for c in cr]); cu=np.array([c[3] for c in cr])
say('crossings',len(ca))
GAP=6.4
for it in range(6):
    la=lv[A[ca]]*(1-ct)+lv[B[ca]]*ct; lb=lv[A[cb]]*(1-cu)+lv[B[cb]]*cu
    miss=GAP-(la-lb)
    up=sb[ca]; bad=miss>.2
    say('pass',it,'too low',bad.sum(),'worst',miss.max())
    for who,sgn in ((up,1),(~up&st[cb],-1)):
        m=bad&who; s=ca[m] if sgn>0 else cb[m]
        for nd in (A[s],B[s]):
            t_=lv[nd]+sgn*miss[m]*1.05
            old=extra_w[nd]>0
            cur=np.where(old,extra_t[nd],t_)
            v=np.maximum(cur,t_) if sgn>0 else np.minimum(cur,t_)
            f_=free[nd]
            # ramps keep their joints with the ground
            extra_t[nd]=v; extra_w[nd]=np.maximum(extra_w[nd],np.where(f_,80.,12.*4**it))
    lv=solve(lv)
# No road steeper than it should be
@njit(cache=True)
def grades(lv,A,B,ln,mx,it):
    for k in range(it):
        for q in range(len(A)):
            i=q if k%2==0 else len(A)-1-q
            d=lv[B[i]]-lv[A[i]]; m=mx[i]*ln[i]
            e=abs(d)-m
            if e>0:
                e*=.5 if d>0 else -.5
                lv[A[i]]+=e; lv[B[i]]-=e
mx=np.array([.055,.08,.07,.085,.1,.12,.14,.16,.18,.2,.22,.24])[wg[sw]]
over=lambda: (np.abs(lv[B]-lv[A])>mx*ln+.05).sum()
say('steep before',over()); grades(lv,A,B,ln,mx,60); say('steep after',over())
la=lv[A[ca]]*(1-ct)+lv[B[ca]]*ct; lb=lv[A[cb]]*(1-cu)+lv[B[cb]]*cu; say('bridges too low at the end (<4.5 m)',((la-lb)<4.5).sum(),'of',len(ca))
g_=lambda c,n: say('  ',n,'grade 95%/99%/max',np.percentile(np.abs(lv[B]-lv[A])[wg[sw]==c]/ln[wg[sw]==c],[95,99,100]).round(3),'cut 99%',np.percentile(np.abs(lv-gr)[A[(wg[sw]==c)&~nb]],99).round(1))
g_(0,'motorway'); g_(1,'ramp'); g_(4,'primary'); g_(8,'residential')
# Sides that are free for a barrier; also how far bridges are above the ground
@njit(cache=True,parallel=True)
def sides(ax,az,bx,bz,la,lb,half,sw,grp,ks,vs,starts,G,cell,need):
    n=len(ax); out=np.zeros(n,np.uint8)
    for i in prange(n):
        if not need[i]: continue
        dx=bx[i]-ax[i]; dz=bz[i]-az[i]; l=max(np.sqrt(dx*dx+dz*dz),.1); dx/=l; dz/=l
        for side in range(2):
            s=-1.0 if side==0 else 1.0
            good=True
            for k in range(3):
                t=.12+.38*k
                off=half[i]+.45
                px=ax[i]+(bx[i]-ax[i])*t+dz*s*off; pz=az[i]+(bz[i]-az[i])*t-dx*s*off; pl=la[i]+(lb[i]-la[i])*t
                c=int(pz//cell)*G+int(px//cell)
                for q in range(starts[c],starts[c+1]):
                    j=vs[q]
                    if j==i: continue
                    ex=bx[j]-ax[j]; ez=bz[j]-az[j]; l2=max(ex*ex+ez*ez,.01)
                    u=((px-ax[j])*ex+(pz-az[j])*ez)/l2
                    u=min(1.0,max(0.0,u))
                    dd=np.sqrt((px-ax[j]-u*ex)**2+(pz-az[j]-u*ez)**2)
                    if dd<half[j]+.1 and abs(la[j]+(lb[j]-la[j])*u-pl)<3: good=False; break
                if not good: break
            if good: out[i]|=1<<side
    return out
@njit(cache=True)
def grid(ax,az,bx,bz,half,cell,G):
    for p in range(2):
        if p==0: st=np.zeros(G*G+1,np.int64)
        else: vs=np.empty(st[-1],np.int32); pos=st.copy()
        for i in range(len(ax)):
            r=half[i]+1
            x0=int((min(ax[i],bx[i])-r)//cell); x1=int((max(ax[i],bx[i])+r)//cell); z0=int((min(az[i],bz[i])-r)//cell); z1=int((max(az[i],bz[i])+r)//cell)
            for z in range(z0,z1+1):
                for x in range(x0,x1+1):
                    c=z*G+x
                    if p==0: st[c+1]+=1
                    else: vs[pos[c]]=i; pos[c]+=1
        if p==0: st=np.cumsum(st)
    return st,vs
hf=whalf[sw].astype(np.float64); ax,az=pts[A].T; bx,bz=pts[B].T
gs,gv=grid(ax,az,bx,bz,hf,64.,8192)
need=np.isin(wg[sw],[0,1,2,3,4,5])|sb
side=sides(ax,az,bx,bz,lv[A],lv[B],hf,sw,wg[sw],gv,gv,gs,8192,64.,need); say('sides done',(side>0).sum())
# Minor roads on gentle ground just lie on it
m=pts; eps=10.
sx=(ground(m+[eps,0],H)-ground(m-[eps,0],H))/(2*eps); sz=(ground(m+[0,eps],H)-ground(m-[0,eps],H))/(2*eps)
slope=np.hypot(sx,sz); flat=(slope<.05)&(np.abs(lv-ground(m,H))<.8)
noshape=(wg[sw]>=7)&flat[A]&flat[B]&~nb
say('no shaping needed',noshape.sum(),'of',len(A),'bridges',sb.sum(),'tunnels',st.sum())
ub=np.clip((pts/128).astype(int),0,4095); urb=gaussian_filter(urban.astype(np.float32),.8)[ub[:,1],ub[:,0]]>70
np.savez('roads.npz',pts=pts,lv=lv,A=A,B=B,sw=sw,side=side,noshape=noshape,urb=urb,wg=wg,whalf=whalf,wbr=wbr,wtu=wtu,wone=np.array([w[1] for w,s in W]),wlanes=np.array([w[2] for w,s in W]),ln=ln,gs=gs,gv=gv)
pickle.dump(([(w[9],w[10],w[11],w[12],w[13]) for w,s in W],{int(uid[k]):int(newid[k]) for k in jk[jgood] if newid[k]>=0}),open('waynames.pkl','wb'))
say('saved')
