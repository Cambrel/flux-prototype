"""Builds the holographic hand (right hand) from math only: smooth-union capsules -> marching cubes.
Axes: +z = fingers, +y = thumb side, -x = palm side. Units: metres. Writes assets/hand.bin
layout: int32 nVerts, int32 nTris, int32 nBones, bones[nBones]{int32 parent, float3 pos},
        verts[nVerts]{float3 pos, float3 normal, int32 boneA, int32 boneB, float weightB}, tris int32*3"""
import numpy as np, struct, sys
from skimage import measure
V=0.0046
def cap(p,a,b,ra,rb):
    a=np.array(a);b=np.array(b);ab=b-a
    t=np.clip(((p-a)@ab)/(ab@ab),0,1)
    return np.linalg.norm(p-(a+t[...,None]*ab),axis=-1)-(ra+(rb-ra)*t)
def rbox(p,c,h,r):
    q=np.abs(p-np.array(c))-(np.array(h)-r)
    return np.linalg.norm(np.maximum(q,0),axis=-1)+np.minimum(q.max(-1),0)-r
def smin(a,b,k):
    h=np.clip(.5+.5*(b-a)/k,0,1); return b*(1-h)+a*h-k*h*(1-h)
# fingers: base point, unit direction, segment lengths, radii
F=[ # index, middle, ring, pinky
 ((0.000, 0.0315,0.046),(0,.10,1),(.043,.026,.021),(.0098,.0086,.0076)),
 ((0.001, 0.0105,0.050),(0,.02,1),(.047,.030,.022),(.0100,.0088,.0078)),
 ((0.000,-0.0105,0.047),(0,-.06,1),(.043,.028,.021),(.0095,.0084,.0074)),
 ((-0.002,-0.0300,0.039),(0,-.16,1),(.034,.021,.018),(.0084,.0074,.0066)),
 ((-0.010, 0.0300,-0.026),(-.30,.62,.72),(.040,.032,.026),(.0135,.0112,.0092)), # thumb
]
bones=[(-1,(0,0,0))]; segs=[]
for base,d,ls,rs in F:
    d=np.array(d,float);d/=np.linalg.norm(d);p=np.array(base,float);parent=0;chain=[]
    for i,l in enumerate(ls):
        bones.append((parent,tuple(p)));parent=len(bones)-1
        q=p+d*l; r2=rs[i+1] if i<2 else rs[i]*.92
        chain.append((parent,p.copy(),q.copy(),rs[i],r2)); p=q
        if len(segs)==4: d=d+np.array((.02,-.22,.12));d/=np.linalg.norm(d) # thumb bends in
    segs.append(chain)
lo=np.array((-.062,-.062,-.135));hi=np.array((.034,.105,.166))
n=np.ceil((hi-lo)/V).astype(int)
g=np.stack(np.meshgrid(*[lo[i]+np.arange(n[i])*V for i in range(3)],indexing='ij'),-1)
def field(p):
    palm=rbox(p,(0,0,.002),(.0135,.041,.050),.0125)
    palm=smin(palm,cap(p,(-.004,.018,-.030),(-.010,.034,-.012),.016,.013),.012)
    palm=smin(palm,cap(p,(-.004,-.026,-.030),(-.004,-.026,.010),.014,.012),.010)
    q=p.copy();q[...,0]*=1.32
    arm=cap(q,(0,0,-.045),(0,0,-.128),.0262,.0300)/1.15
    body=smin(palm,arm,.022)
    f=None
    for i,ch in enumerate(segs):
        c=None
        for _,a,b,ra,rb in ch:
            d=cap(p,a,b,ra,rb); c=d if c is None else np.minimum(c,d)
        # root the finger inside the palm
        a=ch[0][1]; c=np.minimum(c,cap(p,a-np.array((0,0,.012)),a,ch[0][3],ch[0][3]))
        f=c if f is None else np.minimum(f,c)
    return smin(body,f,.009)
d=field(g)
v,t,_,_=measure.marching_cubes(d,0,spacing=(V,)*3); v=v+lo
e=5e-4
nrm=np.stack([field(v+np.eye(3)[i]*e)-field(v-np.eye(3)[i]*e) for i in range(3)],-1); nrm/=np.linalg.norm(nrm,axis=1,keepdims=True)+1e-9
# weights
best=np.full(len(v),1e9);A=np.zeros(len(v),int);B=np.zeros(len(v),int);W=np.zeros(len(v))
for ch in segs:
    for k,(bone,a,b,ra,rb) in enumerate(ch):
        ab=b-a;L=np.linalg.norm(ab);t0=((v-a)@ab)/(L*L);tc=np.clip(t0,0,1)
        dist=np.linalg.norm(v-(a+tc[:,None]*ab),axis=1)-ra
        m=dist<best-1e-5
        along=t0*L; prev=bones[bone][0]
        w=np.clip((along+.007)/.014,0,1); w=w*w*(3-2*w)   # 0 = previous bone, 1 = this bone
        best[m]=dist[m];A[m]=prev;B[m]=bone;W[m]=w[m]
palmd=rbox(v,(0,0,.002),(.0135,.041,.044),.0125); m=(palmd<best-.001)|(v[:,2]<-.03)&(v[:,1]<.03)
A[m]=0;B[m]=0;W[m]=0
print('verts',len(v),'tris',len(t),'bones',len(bones),'size',v.min(0),v.max(0))
with open(sys.argv[1],'wb') as f:
    f.write(struct.pack('<iii',len(v),len(t),len(bones)))
    for p,pos in bones:f.write(struct.pack('<i3f',p,*pos))
    for i in range(len(v)):f.write(struct.pack('<6f2if',*v[i],*nrm[i],A[i],B[i],W[i]))
    f.write(t.astype('<i4').tobytes())
# preview
from PIL import Image,ImageDraw
im=Image.new('RGB',(900,450),(8,8,20));dr=ImageDraw.Draw(im)
for k,(ax,ay,s) in enumerate([(1,2,1),(0,2,1)]):
    o=[0,2,1][0]
    dep=v[:,3-ax-ay]*(-1 if k==0 else 1)
    order=np.argsort(dep[t].mean(1))
    for tri in t[order]:
        nn=abs(nrm[tri].mean(0)[3-ax-ay]);c=int(60+190*(1-nn));pts=[(225+450*k+v[i,ax]*1350,235-v[i,ay]*1350) for i in tri]
        dr.polygon(pts,fill=(c//5,int(c*.85),c))
im.save('/tmp/hand_preview.png')
