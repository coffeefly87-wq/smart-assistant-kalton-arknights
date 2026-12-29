"""Bake a 3-D flared cloth panel and the two independent ear hinges.
Screen-space coordinates come from the supplied GIF. A single material lookup
per output pixel keeps the outline and the embroidered seam together."""
import numpy as np
from pathlib import Path
import subprocess,struct,os
import cv2 as cv
from math import pi,sin,cos
from anchors import anchors
from cloth import seconds
root=Path(__file__).resolve().parent
binary=root/'Drape.exe'
def compile_solver():
    src=root/'Drape.cs'
    if not binary.exists() or src.stat().st_mtime>binary.stat().st_mtime:
        csc=Path(os.environ['SystemRoot'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
        subprocess.run([str(csc),'/nologo','/target:exe','/optimize+','/platform:x64','/out:'+str(binary),str(src)],check=True)
def ease(t):
    t=np.clip(t,0,1)
    return t*t*(3-2*t)
def run(driver,dt,cycles=1):
    compile_solver()
    pack=struct.pack('<iid',len(driver),cycles,dt)+np.array(driver,'<f').tobytes()
    output=subprocess.run([str(binary)],input=pack,stdout=subprocess.PIPE,check=True,creationflags=subprocess.CREATE_NO_WINDOW).stdout
    return np.frombuffer(output[:-8],'<f').reshape(len(driver),10,19,3).copy(),struct.unpack('<d',output[-8:])[0]
def controls(poses,bind,c):
    d=poses-bind
    foot=np.maximum(d[:,18,1],d[:,19,1])
    # Move head and facial features as a unit. A separate, narrower pivot
    # at the shoulder drives the kinematic top row.
    center=.42*d[:,2]+.38*d[:,7:9].mean(axis=1)+.20*d[:,5:7].mean(axis=1)
    a=np.arctan2(poses[:,4,1]-poses[:,3,1],poses[:,4,0]-poses[:,3,0])-np.arctan2(3.,84.)
    a=np.clip(1.32*a,-.205,.205)
    if c==2:a*=.55
    dx=(center[:,0]-6*a)*.93
    dy=foot+(center[:,1]-foot)*(.94 if c==2 else .87)
    return np.column_stack([dx,dy,a,foot]).astype('float32')
stats={}
def gaze_basis(keys,bind):
    # Pointer direction is a spatial index. Relax the mesh at eight compass
    # directions independently, then interpolate neighbouring equilibria.
    poses=[]
    for x,y,a,floor in controls(keys,bind,7):
        out,err=run([[.74*x-12*a,.72*y,.62*a,0,0]],1/144)
        stats[7]=max(stats.get(7,0),err)
        mesh=out[0]
        mesh[:,:,1]-=.43*mesh[:,:,2]
        mesh[:,:,0]+=mesh[:,:,2]*np.linspace(-.26,.26,19)[None,:]
        poses.append(mesh)
    return np.stack(poses)
def solve(c,poses,bind):
    head=controls(poses,bind,c)
    n=len(head)
    t=np.linspace(0,1,n,endpoint=c!=2)
    dt=seconds[c]/(n if c==2 else n-1)
    x,y,angle,floor=head.T
    env=ease(t/.22)*ease((1-t)/.24)
    # Air velocity acts on the panel, never prescribed motion of an edge.
    strength={1:.20,2:.47,3:.95,4:.75,5:1.2,6:.84,8:1.05,9:.78,10:.38,
              11:.57,12:.35,13:.21,14:.35,15:.1,18:.42,19:.32,20:.88,
              21:1.09,22:.58,23:.18,24:.24,25:.29}[c]
    wind=env*strength*(-1 if c in (4,5,9,19,22) else 1)
    driver=np.column_stack([.74*x-12*angle,floor+.72*(y-floor),.62*angle,floor,wind])
    if c==18:
        # Stroke direction is a position index. Both halves start at the same
        # central frame. Do not run a simulation from one extreme to the other.
        m=n//2
        left=driver[m::-1].copy();right=driver[m:].copy()
        left[:,4]*=ease(np.linspace(0,1,m+1)/.42)
        right[:,4]*=-ease(np.linspace(0,1,m+1)/.42)
        l,a=run(left,dt)
        r,b=run(right,dt)
        delta=np.concatenate((l[::-1],r[1:]))
        err=max(a,b)
    else:delta,err=run(driver,dt,3 if c==2 else 1)
    stats[c]=err
    # Match rest keys between actions, retain full weight through the middle
    # of the motion. Keep the simulation continuous over the nod cycle.
    if c==18:
        join=ease(np.abs(t-.5)/.119)
    else:
        join=ease(t/min(.22,.108/seconds[c]))*ease((1-t)/min(.26,.16/seconds[c]))
        if c==1:join=ease((1-t)/.122)
        if c==13:join*=ease((.151-t)/.081)+ease((t-.733)/.081)
    # Inclined viewing direction. The near side lifts slightly as it blows out.
    delta[:,:,:,1]-=delta[:,:,:,2]*.43
    delta[:,:,:,0]+=delta[:,:,:,2]*np.linspace(-.26,.26,19)[None,None,:]
    carrier=np.zeros_like(delta)
    carrier[:,:,:,1]=floor[:,None,None]
    delta=carrier+(delta-carrier)*join[:,None,None,None]
    # The hem can move in front of the shoes. With a strong downdraft,
    # keep the lower band clear of the floor without pinning a single vertex.
    h=delta[:,:,:,1]-floor[:,None,None]
    q=ease(np.linspace(0,1,10)[None,:,None])*(1-.56*np.linspace(-1,1,19)[None,None,:]**2)
    delta[:,:,:,1]+=q*(9*np.tanh(h/9)-h)
    return head,delta.astype('float32')
# Use the two front views to recover the sweep of the flexible ear in
# head coordinates. The seam-bearing ear is much less mobile.
a=anchors[:,0:2]-anchors[:,5:6]
pivot=np.float32([[-23,7],[23,9]])
v0=a[0]-pivot;v1=a[24]-pivot
sweep=np.arctan2(v0[:,0]*v1[:,1]-v0[:,1]*v1[:,0],(v0*v1).sum(axis=1))
# The more upright ear reaches its extremes one sample either side of
# the two frontal views. Measure that arc in the same local coordinates.
near=a[[-1,1,23,25],0]-pivot[0]
left=np.arctan2(v0[0,0]*near[:,1]-v0[0,1]*near[:,0],near@v0[0])
sweep[0]=np.copysign(np.ptp(np.r_[0.,sweep[0],left]),sweep[0])
# A coarse smooth inverse field is upsampled once. Coordinates are always
# in the original material, never in an already deformed bitmap.
def ear_angles(c,t,b,bind,head,drift):
    dx,dy,roll,floor=head
    tip=b[:2]-bind[:2]
    local=tip-np.array([dx,dy])-roll*np.array([[58,-36],[56,41]])
    outward=np.array([-1.,1.])*local[:,0]*.64+.45*local[:,1]
    load=.48*(dy-floor)+.39*drift[:,1]+.28*drift[:,0]*np.array([-1.,1.])
    if c in (18,19):load+=1.6*(1. if c==18 else ease(t))
    base=outward+load
    # The left ear can twitch but its seam never fans out with the skirt.
    return sweep*np.tanh(base/[11.5,13.5])
def field(grid,head,mesh,angles):
    dx,dy,turn,floor=head
    x,y=grid[:,:,0],grid[:,:,1]
    # Direct rigid inverse around the bridge of the face.
    ax=x-86-dx;ay=y-110-dy
    u=86+ax*cos(turn)+ay*sin(turn)
    v=110-ax*sin(turn)+ay*cos(turn)
    us=u.copy();vs=v.copy()
    for j,sign in enumerate((-1,1)):
        px,py=pivot[j]+[85.,81.]
        # Spread rotation over distance from the hinge. A height-only mask
        # compresses the outside of the ear when it folds below its crown.
        distance=np.hypot(u-px,v-py)
        weight=ease((distance+5)/43)*ease((102-v)/29.)*ease((sign*(u-85)+1)/24.)
        bend=angles[j]*weight
        cs=np.cos(bend);sn=np.sin(bend)
        us+=(u-px)*(cs-1)+(v-py)*sn
        vs+=(v-py)*(cs-1)-(u-px)*sn
    # Project the 3-D cloth using a normalized coordinate along each gore.
    # Iterate from the current displacement estimate to the rest coordinates.
    cu=x-dx*.4
    cvv=y-floor
    if mesh is None:
        w=ease((200-cvv)/75.)
        cu=x-dx*w
        cvv=y-floor-(dy-floor)*w-turn*(x-86)*w*.48
    else:
        for _ in range(5):
            z=np.clip((cvv-132.)/69.,0,1)
            s=np.clip((cu-86)/(52+20*z),-1,1)
            z=np.clip((cvv-132.)/(69.-18.*s**4),0,1)
            s=np.clip((cu-86)/(52+20*z),-1,1)
            disp=cv.remap(mesh,(9+9*s).astype('float32'),(9*z).astype('float32'),cv.INTER_CUBIC,borderMode=cv.BORDER_REPLICATE)
            cu=x-disp[:,:,0];cvv=y-disp[:,:,1]
    # Filter the inverse displacement, never the ink or the stitch texture.
    offset=np.stack((cu-x,cvv-y),axis=-1)
    smooth=cv.GaussianBlur(offset,(0,0),2.45,borderType=cv.BORDER_REPLICATE)
    cu=x+smooth[:,:,0]
    cvv=y+smooth[:,:,1]
    mix=ease((v-115)/33)
    return np.stack((us+(cu-us)*mix,vs+(cvv-vs)*mix),axis=-1).astype('float32')


# Split the underskirt and shoes from the traced hem. Work in signed
# distances so an occlusion never duplicates an outline or reveals a gap.
def split(skin):
    v,u=np.mgrid[-12:256,-12:182].astype('float32')
    cloth=skin.copy()
    hem=np.interp(u,[39,50,54,60,68,76,84,92,98,100,104,111,120,124,129,136,140],
                  [198,201,202,203,204,204.5,204,203,201.7,201.7,203.4,204,203,202,201,199,198])
    cloth[:,:,3]=np.minimum(cloth[:,:,3],hem-v)
    feet=skin.copy()
    # Reconstruct the small area hidden behind the cloth in the rest key.
    behind=feet[:,:,3]
    lower=np.minimum(np.minimum(behind,v-202.1),np.minimum(u-55.0,126.1-u))
    inside=np.minimum(np.minimum(u-55.4,125.4-u),np.minimum(v-177,204.5-v))
    feet[:,:,3]=np.maximum(lower,inside)
    mask=v<204
    feet[mask,:3]=[66,60,78]
    return cloth,feet

def light(body,mesh):
    if mesh is None:return body
    # A directional key light on the change in surface normals. Preserve
    # the original painted shadows, the outline and the seam underneath.
    depth=mesh[:,:,2]
    slope=np.gradient(depth,axis=1)*1.9+np.gradient(depth,axis=0)*.81
    v,u=np.mgrid[130:206,10:166].astype('float32')
    z=np.clip((v-132.)/69.,0,1)
    s=np.clip((u-86)/(52+20*z),-1,1)
    shade=cv.remap(slope,9+9*s,9*z,cv.INTER_CUBIC,borderMode=cv.BORDER_REPLICATE)
    out=body.copy()
    fabric=out[142:218,22:178,:3]
    gain=ease((fabric[:,:,1]-112)/95)*ease(z/.42)
    fabric[:]=np.clip(fabric+(shade*gain)[:,:,None]*np.float32([1.,.97,.87]),0,255)
    return out

def render(body,shoes,front,back,paint,read):
    # All visible ink is sampled at most once on each independent part.
    upper=paint(read(body,front))
    lower=paint(read(shoes,back))
    upper[:]=np.minimum(255,upper.astype('uint16')+((255-upper[:,:,3:4].astype('uint16'))*lower+127)//255)
    return upper
