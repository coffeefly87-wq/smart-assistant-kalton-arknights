"""Floating, pulsing heart and sparkles. There is no limb or fabric overlay."""
import numpy as np,cv2 as cv
from math import cos,sin,pi,exp
def smooth(t):
    t=min(1.,max(0.,t));return t*t*(3.-2.*t)
def pulse(t,c,w):return exp(-((t-c)/w)**2)
def state(t):
    live=smooth(t/.052)*smooth((1-t)/.09)
    squeeze=(pulse(t,.311,.048)+.85*pulse(t,.503,.055))*live
    turn=live*(-.088*pulse(t,.102,.065)+.133*pulse(t,.277,.089)
        -.137*pulse(t,.48,.102)+.076*pulse(t,.604,.055)
        -.104*pulse(t,.764,.107)+.037*pulse(t,.924,.061))
    rise=live*(7.5*pulse(t,.207,.065)+3.4*pulse(t,.396,.057)+11.8*pulse(t,.641,.067))
    press=live*(10*pulse(t,.092,.044)+5.9*squeeze+6.3*pulse(t,.737,.042)-2.3*pulse(t,.822,.056))
    return squeeze,turn,rise,press
def follow(t):
    return smooth((t-.555)/.161)*smooth((.99-t)/.133)
def path(start,*curves):
    knots=[np.array(start)]
    t=np.linspace(0.,1.,25)[1:,None]
    for row in curves:
        a=knots[-1];b,c,d=np.array(row).reshape(3,2)
        knots.extend((1-t)**3*a+3*t*(1-t)**2*b+3*t*t*(1-t)*c+t**3*d)
    return np.array(knots,np.float32)
outline=path((0,-.54),(-.36,-1.21,-1.08,-.98,-.997,-.29),
             (-.94,.18,-.38,.67,0,.96),(.39,.67,.94,.18,.997,-.29),
             (1.08,-.98,.36,-1.21,0,-.54))
shine=path((-.74,-.31),(-.74,-.53,-.56,-.71,-.40,-.62))
shade=path((0,.79),(.38,.53,.96,-.04,.911,-.39),(.95,.22,.39,.65,0,.96),
           (-.31,.71,-.74,.4,-.92,.02),(-.67,.31,-.26,.51,0,.79))
def shape(a,p,col,stroke=0,close=True):
    p=np.round(p*4).astype('int32')
    if len(col)==3:col=col+(255,)
    if stroke:cv.polylines(a,[p],close,col,max(1,round(stroke*4)),cv.LINE_AA)
    else:cv.fillPoly(a,[p],col,cv.LINE_AA)
def heart(a,x,y,r,sy,angle=0,small=False):
    if r<1:return
    center=np.float32([x,y])
    basis=np.float32([[cos(angle)*r,sin(angle)*r],[-sy*sin(angle),sy*cos(angle)]])
    def T(p):return p@basis+center
    shape(a,T(outline),(251,109,142) if not small else (255,147,170))
    if not small:
        shape(a,T(shade),(216,56,101))
        shape(a,T(shine),(255,224,221),.101*r,False)
        p=T(np.float32([[-.72,-.14]]))[0]
        cv.circle(a,tuple(np.int32(p*4)),round(r*.135),(255,231,226,255),-1,cv.LINE_AA)
    shape(a,T(outline),(60,36,53),min(r*.159,1.95))
def flutter(a,x,y,scale,rotation):
    points=[]
    for i in range(8):
        ang=i*pi/4+rotation
        r=scale*(1 if i%2==0 else .27)
        points.append((x+r*cos(ang),y+1.27*r*sin(ang)))
    if scale<.6:return
    shape(a,np.float32(points),(255,221,119))
    shape(a,np.float32(points),(65,45,60),min(1.12,scale*.34))
def float_heart(frame,t):
    z,turn,rise,press=state(t)
    if t<.053 or t>.997:return
    H,W=frame.shape[:2]
    a=np.zeros((H*4,W*4,4),np.uint8)
    # Two pulses stretch the heart along different axes. It leaves the chest
    # on an arc that clears the face, slows near the ear, and breaks into two.
    unfold=smooth((t-.053)/.155)
    send=smooth((t-.523)/.185)
    flight=smooth((t-.583)/.339)
    x=96-40*turn*(1-send)+65*send-14*flight*flight
    y=192+14*(1-unfold)+(.5*press-.79*rise-2*z)*(1-send)-115*flight
    swell=unfold*(1+.126*pulse(t,.216,.051)+.095*z-.096*pulse(t,.542,.045))
    swell*=(1-.43*send+.092*pulse(t,.822,.037))*smooth((.889-t)/.068)
    stretch=.112*pulse(t,.159,.045)-.072*z+.144*pulse(t,.689,.072)
    rot=turn+.31*pulse(t,.654,.075)-.19*pulse(t,.814,.075)
    heart(a,x,y,30.5*swell*(1-stretch),26*swell*(1+stretch),rot)
    for side,time,rx,ry,r in [(-1,.19,55,115,8),(1,.256,61,115,9),(-1,.401,68,146,5.8)]:
        f=(t-time)/.325
        if not (0<f<1):continue
        k=sin(f*pi)**.7
        hx=96+side*(rx+14*sin(pi*.85*f));hy=ry+17-56*f
        heart(a,hx,hy,r*k,.94*r*k,side*(.18+.34*sin(f*5)),True)
    for side,delay in [(-1,.239),(1,.304),(-1,.469)]:
        f=(t-delay)/.24
        if 0<f<1:flutter(a,96+side*(77+6*f),165-22*f,5*sin(f*pi),f*.8)
    for j,start in enumerate([.611,.679,.721]):
        f=(t-start)/.158
        if 0<f<1:flutter(a,136+10*j,188-24*j-18*f,4.5*sin(pi*f),.6*f)
    for side in (-1,1):
        u=(t-.818)/.174
        if 0<u<1:
            k=sin(pi*u)**.78
            gap=side*(3+20*(1-(1-u)**2))
            heart(a,150+gap,89-35*u+side*4,7.1*k,6.5*k,side*.35,True)
            flutter(a,150+gap*1.33,87+12*u,4.4*k,u*.66)
            flutter(a,150-gap*.27,82-30*u,3.3*k,u*.35)
    tile=cv.resize(a,(W,H),interpolation=cv.INTER_AREA)
    frame[:]=np.minimum(255,tile.astype('uint16')+((255-tile[:,:,3:4].astype('uint16'))*frame+127)//255)
