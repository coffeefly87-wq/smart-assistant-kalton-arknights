"""Offline animation compiler. Original, hand-tracked keyframes for each turn.
Use the 48 source poses, not a resampled sprite sheet.
"""
from pathlib import Path
import sys,math,struct,zlib,os
from concurrent.futures import ThreadPoolExecutor
os.environ['OPENBLAS_NUM_THREADS']='1'
import numpy as np
from PIL import Image,ImageSequence,ImageDraw,ImageFont
from anchors import anchors
here=Path(__file__).resolve().parent
import cv2 as cv
cv.setNumThreads(1)
src=here.parents[1]/'assets'
angles=[np.array(q.convert('RGBA')) for q in ImageSequence.Iterator(Image.open(src/'spin.gif'))]
assert len(angles)==48
# Correct a single loose pixel and a stray hairline outside the cloak in the source file.
for i,a in enumerate(angles):
    if i==8:
        y,x=np.mgrid[:244,:170]
        a[(x<24)&(y>=158)&(x<18-.30*(y-158))]=0
    cnt,l,s,c=cv.connectedComponentsWithStats(a[:,:,3])
    a[l!=1+np.argmax(s[1:,4])]=0
    cnt,l,s,c=cv.connectedComponentsWithStats(255-a[:,:,3])
    for r in range(1,cnt):
        if s[r,4]<20:a[l==r]=[55,53,62,255]
# padded canvas. Scale 0.94 original, leaving space for full movement on all sides.
W,H=192,244
scale=.94
x,y=np.meshgrid(np.arange(W,dtype='float32'),np.arange(H,dtype='float32'))
uv=np.stack(((x-95.5)/scale+84.5,(y-128.0)/scale+121.5),axis=-1)
padded=[cv.copyMakeBorder(a,12,12,12,12,cv.BORDER_CONSTANT) for a in angles]
def sample(im,q):
    return cv.remap(im,q.astype('float32',copy=False),None,cv.INTER_LINEAR,borderMode=cv.BORDER_CONSTANT)
def smooth(a,sigma):
    return cv.GaussianBlur(a,(0,0),sigma)
def guide(img):
    g=img[:,:,3].astype(np.float32)
    gray=cv.cvtColor(img,cv.COLOR_RGBA2GRAY)
    # A mid-tone backdrop distinguishes the moving ink lines from transparency.
    return smooth(np.where(g>0,gray,130).astype('uint8'),.62)
def warp(src,dst,target):
    # Thin-plate-spline inverse skinning from artist specified joints.
    z=(src.astype(float)-85)*.045
    q=(target.astype(float)-85)*.045
    def kernel(v):
        d=(v[...,0:1]-z[:,0])**2+(v[...,1:2]-z[:,1])**2
        return d*np.log(d+1e-8)
    n=len(src)
    coeff=np.zeros((n+3,n+3))
    coeff[:n,:n]=kernel(z)+.027*np.eye(n)
    coeff[:n,n:]=np.column_stack((np.ones(n),z))
    coeff[n:,:n]=coeff[:n,n:].T
    b=np.zeros((n+3,2));b[:n]=dst-src
    a=np.linalg.solve(coeff,b)
    disp=kernel(q)@a[:n]+a[n]+q@a[n+1:]
    return disp.astype('float32')
def extent(idx):
    a=angles[idx]
    a0=anchors[idx]
    lo=min(a0[0,1],a0[1,1])
    hi=a0[6:8,1].max()
    ma=a[:,:,3]>0
    p=[]
    for r in (.355,.55,.71,.788):
        yp=round(lo+(hi-lo)*r)
        l=np.flatnonzero(ma[yp])
        p.extend([(l[0],yp),(l[-1],yp)])
    # Both flared corners should advance with the fabric.
    yp=int(lo+(hi-lo)*.7)
    yy,xx=np.nonzero(ma[yp:])
    for sign in [-1,1]:
        pos=(xx*sign+.42*yy).argmax()
        p.append((xx[pos],yy[pos]+yp))
    return np.float32(p)
def texture(a):
    # Signed distance for silhouette and a separate ink line. This keeps one hard
    # outer edge when the near ear crosses the far ear or a foot goes out of view.
    mask=(a[:,:,3]!=0).astype('uint8')
    dist=cv.distanceTransform(mask,cv.DIST_L2,5)-cv.distanceTransform(1-mask,cv.DIST_L2,5)
    dist=smooth(dist-np.sign(dist)*.45,.78)
    edge=(dist<2.7).astype('uint8')
    _,idx=cv.distanceTransformWithLabels(edge,cv.DIST_L2,5,labelType=cv.DIST_LABEL_PIXEL)
    palette=np.zeros((idx.max()+1,3),np.float32)
    palette[idx[edge==0]]=a[edge==0,:3]
    color=palette[idx]
    return np.dstack((color,dist))
skins=[texture(a) for a in padded]
def paint(v):
    dist=v[:,:,3:4]
    alpha=np.clip((dist+.76)*.76,0,1)
    f=np.clip((dist-1.25)*.68,0,1)
    ink=np.float32([14,12,21])
    c=(v[:,:,:3]-ink)*f+ink
    out=np.empty((H,W,4),dtype='uint8')
    out[:,:,:3]=np.rint(c*alpha)
    out[:,:,3]=np.rint(alpha[:,:,0]*255)
    return out
def read(s,q):
    return cv.remap(s,q,None,cv.INTER_LINEAR,borderMode=cv.BORDER_REPLICATE)
def midpoint(i):
    j=(i+1)%48
    a,b=anchors[i],anchors[j]
    common=(a[:,0]!=0)&(b[:,0]!=0)
    if i in (5,16,29,40):
        # Exchange depth order at profile, constrain only the visible ear.
        b=b.copy()
        b[[0,1]]=b[[1,0]]
        common[1]=False
    if i in (17,41):common[0]=False
    if i in (15,16,39,40):common[2]=False
    # Keep the last hidden toe / ear from dragging the whole silhouette across.
    P=np.concatenate((a[common],extent(i)))
    Q=np.concatenate((b[common],extent(j)))
    if i in (3,27,16,40):
        p,q={3:([111,130],[121,134]),27:([111,98],[125,108]),
             16:([46,102],[54,94]),40:([52,138],[61,134])}[i]
        P=np.vstack([P,p]);Q=np.vstack([Q,q])
    if i in (6,30,13,37):
        p,q={6:([110,122],[123,125]),30:([118,105],[132,115]),
             13:([47,99],[51,96]),37:([52,127],[60,124])}[i]
        P=np.vstack([P,p]);Q=np.vstack([Q,q])
    mid=.5*(P+Q)
    # Solve for the shared mid-pose. Refine the folds using small reciprocal displacements.
    grid=uv[1::4,1::4]
    d=warp(mid,Q,grid)
    # uv sampled every 4 pixels, pixel centre is +1.5px
    d=cv.resize(d,(W,H),interpolation=cv.INTER_CUBIC)
    d=np.clip(d,-25,25)
    forward=sample(guide(padded[i]),uv+12-d)
    reverse=sample(guide(padded[j]),uv+12+d)
    # densely re-register the shading, small silhouette details and stitches
    def flow(src,dst):
        return cv.calcOpticalFlowFarneback(src,dst,None,.5,2,13,5,5,1.15,0)
    f=flow(forward,reverse)
    r=flow(reverse,forward)
    adj=.25*(f-r)/scale
    adj=smooth(np.clip(adj,-4.5,4.5),1.2)
    return smooth(d+adj,1.1)
xy=np.stack((x,y),axis=-1)
def pose(i,m,t):
    if t==0:return paint(read(skins[i],uv+12))
    j=(i+1)%48
    # Invert midpoint->time with a bounded, convergent fixed point iteration.
    v=m
    for _ in range(3):
        s=xy+v*((1-2*t)*scale)
        v=cv.remap(m,s,None,cv.INTER_LINEAR,borderMode=cv.BORDER_REPLICATE)
    A=read(skins[i],uv+12-v*(2*t))
    B=read(skins[j],uv+12+v*(2-2*t))
    # As parts occlude each other, keep solid ink. Avoid half-transparent feet or seams.
    conf=np.clip((np.abs(A-B).max(axis=2,keepdims=True)-36)/140,0,1)
    wt=t*(1-conf)+conf*(t**3/(t**3+(1-t)**3))
    if i in (3,27,16,40,6,30,13,37):
        # Give the visible mouth priority at occlusion. Do not cross-dissolve
        # separate expressions or the disappearing far eye across the cheek.
        mx,my={3:(118,130),27:(118,100),16:(49,96),40:(54,137),
               6:(116,123),30:(125,110),13:(47,99),37:(56,125)}[i]
        falloff=np.clip(2-((uv[:,:,0]-mx)/14)**2-((uv[:,:,1]-my)/11)**2,0,1)
        delay=.21 if i in (3,27,6,30) else -.21
        tt=np.clip((t-.34-delay)/.32,0,1)
        wt=wt+(tt*tt*(3-2*tt)-wt)*falloff[:,:,None]
    target=A+(B-A)*wt
    target[:,:,3]=A[:,:,3]*(1-t)+B[:,:,3]*t
    return paint(target)
def record(im):
    # Remove sub-pixel islands only, preserve pre-multiplied colour at edges.
    a=im[:,:,3]
    nz=np.nonzero(a)
    cy=int(min(nz[0]))
    assert cy>0 and max(nz[0])<H-1 and min(nz[1])>0 and max(nz[1])<W-1,(cy,max(nz[0]),min(nz[1]),max(nz[1]))
    raw=im[:,:,[2,1,0,3]].tobytes()
    z=zlib.compress(raw,3)[2:-4]
    foot=int(max(nz[0]))
    return struct.pack('<iii',cy,foot,len(z))+z
def board(lst,name,cols=6):
    rows=(len(lst)+cols-1)//cols
    out=Image.new('RGB',(cols*W,rows*H),'#b7cddd')
    dr=ImageDraw.Draw(out)
    for k,(a,caption) in enumerate(lst):
        img=Image.fromarray(a,'RGBa').convert('RGBA')
        pos=(k%cols*W,k//cols*H)
        out.paste(img,pos,img)
        dr.text((pos[0]+3,pos[1]+3),str(caption),font=ImageFont.truetype('arial.ttf',15),fill='#10253b')
    out.save(here/name)
K=12
def turn(i):
    m=midpoint(i)
    def clean(a):
        # Isolated thread at the apex and tiny gaps between shoe and hem.
        mask=(a[:,:,3]>=128).astype('uint8')
        n,l,s,_=cv.connectedComponentsWithStats(mask)
        for j in range(1,n):
            if s[j,4]<12:a[l==j]=0
        n,l,s,_=cv.connectedComponentsWithStats(1-mask)
        for j in range(1,n):
            if s[j,4]<12:a[l==j]=[32,30,40,255]
        return a
    return b''.join(record(clean(pose(i,m,q/K))) for q in range(K))
if __name__=='__main__':
    if 'preview' in sys.argv:
        board([(pose(i,midpoint(i),.5),i) for i in range(24)],'turn1.png')
        board([(pose(i,midpoint(i),.5),i) for i in range(24,48)],'turn2.png')
    else:
        with ThreadPoolExecutor(max_workers=6) as pool,(here/'turn.bin').open('wb') as f:
            f.write(struct.pack('<i',48*K))
            for part in pool.map(turn,range(48)):f.write(part)
        print('Turn',48*K,f.tell() if not f.closed else (here/'turn.bin').stat().st_size)
