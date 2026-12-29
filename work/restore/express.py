"""Hand-timed accents and the two-character choreography. Coordinates are
premultiplied RGBA throughout, including the fourfold supersampled ink."""
import numpy as np,struct,zlib,cv2 as cv
from math import sin,cos,pi,exp
import heart
from turn import here,H,W,scale
from heart import smooth
def bump(t,c,s):return exp(-((t-c)/s)**2)
def over(frame,src):
    frame[:]=np.minimum(255,src.astype(np.uint16)+((255-src[:,:,3:4].astype(np.uint16))*frame+127)//255)
def point(b,i):
    return (b[i]-[86.,121.5])*scale+[95.5,147.75]
def compose(frame,pad):
    over(frame,cv.resize(pad,(W,H),interpolation=cv.INTER_AREA))
def dream(pad,t,mouth):
    # Each letter is exhaled separately and grows as it drifts away.
    for i in range(2):
        u=(t-.035-i*.175)/.59
        if 0<u<1:
            k=smooth(u/.21)*smooth((1-u)/.23)
            r=(3.7+3.6*u)*k
            if r<.45:continue
            p=(146+21*u+5*sin(5.8*u+i*.5),133-90*u)
            a=-.18+.24*sin(u*5.4)
            basis=np.float32([[cos(a),sin(a)],[-sin(a),cos(a)]])
            heart.shape(pad,np.float32([[-r,-r],[r,-r],[-r,r],[r,r]])@basis+p,
                        (60,76,106),max(.4,.47*r),False)
    # The contact point follows the muzzle even during the ear flick.
    inflate=smooth((t-.035)/.38)
    r=(10.8+1.2*sin((t-.33)*13)+2.9*bump(t,.70,.055))*inflate*smooth((.766-t)/.037)
    a=2.35+.19*sin(t*10)
    p=mouth+np.float32([cos(a),sin(a)])*(r+.9)
    if r>.2:
        q=tuple(np.int32(np.rint(p*4)))
        cv.circle(pad,q,round(4*r),(96,138,169,176),-1,cv.LINE_AA)
        cv.circle(pad,q,round(4*r),(66,82,116,255),max(1,round(min(6,r))),cv.LINE_AA)
        cv.ellipse(pad,q,(round(3*r),round(3*r)),0,45,140,(184,221,244,255),max(1,round(.53*r)),cv.LINE_AA)
        cv.ellipse(pad,q,(round(2.4*r),round(2.4*r)),0,207,254,(250,254,255,255),max(1,round(.7*r)),cv.LINE_AA)
        cv.circle(pad,tuple(np.int32((p+[-.62*r,-.06*r])*4)),max(1,round(.36*r)),(255,255,255,255),-1,cv.LINE_AA)
    if .742<t<.893:
        u=(t-.742)/.151
        center=mouth+[-9,8]
        for i in range(5):
            a=.26+i*2*pi/5
            v=np.float32([cos(a),sin(a)])
            p=center+v*(4+15*smooth(u))
            k=sin(pi*u)
            heart.shape(pad,np.float32([p,p+v*5*k]),(71,104,137),1.9*k,False)
        for side in (-1,1):heart.flutter(pad,center[0]+side*(12+8*u),center[1]-11*u,3.7*sin(pi*u),u*.7)
def adorn(frame,c,t,b):
    pad=np.zeros((H*4,W*4,4),np.uint8)
    if c==12:
        dream(pad,t,point(b,10))
    if c==10:
        # A single tear forms just outside the eye and rolls down the cheek.
        u=(t-.235)/.56
        if 0<u<1:
            k=smooth(u/.23)*smooth((1-u)/.3)
            x,y=point(b,8)+[4+6*u,4+22*u*u]
            drop=heart.path((0,-6),(-1,-3,-5,0,-4.7,3),(-4,9,4,9,4.7,3),(5,0,1,-3,0,-6))*k+[x,y]
            heart.shape(pad,drop,(135,210,247))
            heart.shape(pad,drop,(54,62,90),1.55*k)
            if k>.1:cv.circle(pad,(round(4*x-6*k),round(4*y+6*k)),max(1,round(5*k)),(253,253,255,255),-1)
    if c==11:
        # Point towards the gauge, keeping the ink clear of the hem.
        for side in (-1,1):
            for delay in (.18,.52):
                u=(t-delay)/.32
                if 0<u<1:
                    for j in range(2):
                        f=(u-j*.17)/.83
                        if 0<f<1:
                            k=sin(pi*f)**.65
                            x=96+side*81
                            y=171+36*f+19*j
                            path=np.float32([[-6,-2.2],[0,2.5],[6,-2.2]])*k+[x,y]
                            heart.shape(pad,path,(64,51,62),5.3*k,False)
                            heart.shape(pad,path,(255,203,92),2.65*k,False)
    if c==9:
        for i in range(2):
            u=(t-.08-i*.402)/.31
            if 0<u<1:
                side=-1 if i else 1
                center=point(b,0 if i else 1)
                for j in range(3):
                    v=np.array([side*cos(.60*j-.44),sin(.60*j-.44)])
                    k=sin(pi*u)**.75
                    p=center+[side*5,8]+v*(6+7*u)
                    ray=np.array([p,p+v*k*(11 if j==1 else 7)])
                    heart.shape(pad,ray,(65,54,60),4.1*k,False)
                    heart.shape(pad,ray,(255,211,107),1.55*k,False)
    compose(frame,pad)
turns=[]
centers=[]
def load_turn():
    if turns:return
    with (here/'turn.bin').open('rb') as f:
        for _ in range(struct.unpack('<i',f.read(4))[0]):
            top,foot,n=struct.unpack('<iii',f.read(12))
            im=np.frombuffer(zlib.decompress(f.read(n),-15),np.uint8).reshape(H,W,4)[:,:,[2,1,0,3]].copy()
            turns.append(im)
            x,y,w,h=cv.boundingRect(im[:,:,3])
            centers.append((x+.5*(w-1),foot))
    # Filter pixel rounding out of both pivot coordinates before projection.
    track=np.float32(centers)
    soft=sum(np.roll(track,i,0)*exp(-.5*(i/4.5)**2) for i in range(-14,15))
    soft/=sum(exp(-.5*(i/4.5)**2) for i in range(-14,15))
    centers[:]=list(soft-soft[0]+[96.9,219.25])
def angle_at(u):
    # A short acceleration and deceleration with constant angular speed in between.
    a=.142
    u=max(0,min(u,1))
    if u<a:return u*u/(2*a*(1-a))
    if u>1-a:return 1-(1-u)**2/(2*a*(1-a))
    return (u-a*.5)/(1-a)
def spin(p):
    pos=p*len(turns)
    i=int(pos//1)
    f=pos-i
    i=i%len(turns)
    j=(i+1)%len(turns)
    return cv.addWeighted(turns[i],1-f,turns[j],f,0),centers[i]*(1-f)+centers[j]*f
def duet(t,front):
    a=np.zeros((H,W,4),np.uint8)
    split=smooth((t-.042)/.135)*smooth((.981-t)/.128)
    # A short crouch, a mirrored vault, two counter-rotations, a cheek-to-cheek
    # bounce and a shared landing. The seam stays on its original side.
    greet=bump(t,.818,.057)
    jump=bump(t,.152,.067)+.87*bump(t,.816,.053)
    for side in (1,-1):
        appear=smooth((t-.042)/.096)*smooth((.98-t)/.098) if side==1 else 1
        if appear<.001:continue
        start=.151 if side==-1 else .18
        end=.709 if side==-1 else .733
        u=(t-start)/(end-start)
        if 0<u<1:
            p=angle_at(u)
            im,origin=spin(-p*side)
        else:
            im=front
            origin=(95.5,239.)
        offset=sin(pi*max(0,min(1,u)))**2
        wave=sin(4*pi*(t-.15)/.575)
        k=(1-.405*split+.024*offset*wave*side)*appear
        cx=95.5+side*(42.6-6.6*greet+1.7*offset*cos(7*pi*t))*split
        base=239-split*(20+17*jump+offset*(8+side*wave*14))
        if side==1:base-=22*(1-appear)
        # Rotate the two ears towards each other at the shared accent.
        lean=side*split*(9*greet-6.7*bump(t,.166,.046)+offset*(3.8*cos(7*pi*t)))
        mat=cv.getRotationMatrix2D(tuple(origin),lean,k)
        mat[:,2]+=[cx-origin[0],base-origin[1]]
        # A low-pass prefilter protects the thin stitches during minification.
        if k<.91:
            im=cv.GaussianBlur(im,(5,5),min(1.2,.48*(1/k**2-1)**.5))
        layer=cv.warpAffine(im,mat,(W,H),flags=cv.INTER_LINEAR)
        over(a,layer)
    pad=np.zeros((4*H,4*W,4),np.uint8)
    for st,d,rx in [(.098,.225,8.7),(.371,.25,10.3),(.695,.264,14)]:
        f=(t-st)/d
        if 0<f<1:
            k=sin(pi*f)**.76
            x=96+sin(2*pi*f)*4
            y=108-52*f
            heart.heart(pad,x,y,rx*k,.93*rx*k,sin(2*pi*f)*.23,rx<12)
            for side in (-1,1):
                heart.flutter(pad,x+side*(rx+8+f*7),y+4+side*4,5.2*k,f*.75)
    compose(a,pad)
    return a
