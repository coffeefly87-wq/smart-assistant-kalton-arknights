"""Local choreography for petting, success streaks, drowsiness and focus.
All coordinates are body joints in the supplied GIF's front view."""
import numpy as np
from math import pi,cos,sin,exp
import cv2 as cv
import express,heart
from heart import smooth as ease

tau=2*pi
def pulse(t,c,w):
    return exp(-((t-c)/w)**2)
def env(t,a,b):
    return ease(t/a)*ease((1-t)/b)
def arc(t,start,end):
    u=min(1,max(0,(t-start)/(end-start)))
    return 16*u*u*(1-u)*(1-u)

def joints(c,t,b,settle=False):
    # All offsets return to the same front key, except the closed-eyed
    # sleep family and the shared midpoint of the two nuzzle tracks.
    weight=np.clip((205-b[:,1])/149,0,1)
    x=tilt=lift=press=blink=look=down=amount=star=0.
    mood=None
    e=env(t,.156,.193)
    if c in (18,19):
        # 19 closes the lids and leans into a touch, 18 is indexed by the
        # filtered horizontal position of the pointer, not by elapsed time.
        h=1. if c==18 else ease(t)
        u=2*t-1 if c==18 else 0.
        roll=sin(pi*u)
        tilt=.205*u
        x=12.6*u
        press=4.2*h-5.6*u*u+(.0 if c==18 else 3.4*sin(pi*t)**2)
        amount=h;blink=ease(h/.74);mood='purr'
        look=.72*u+.16*roll
        down=-.38*u*u
        b[7:11]+=[4.7*u,-5.8*h-2.2*u*u]
        b[0]+=[-4.2*h+4.4*u,3.2*h-3.8*u-2.5*roll]
        b[1]+=[4.4*h+1.5*u,3.3*h+4.1*u+2.3*roll]
        b[13:15,0]-=6.3*u
        b[13:15,1]+=np.array([1,-1])*(7.3*u+1.85*roll)
        b[22,0]+=2.6*u
    if c==20:
        # A small skip followed by a wink and a softened, asymmetric landing.
        hop=arc(t,.138,.53)
        lift=14.4*hop
        press=e*(7.8*pulse(t,.109,.066)+6.2*pulse(t,.538,.059)-2.6*pulse(t,.64,.077))
        tilt=e*(-.138*pulse(t,.28,.136)+.171*pulse(t,.66,.147))
        x=32*tilt
        mood='peek';amount=e;blink=pulse(t,.617,.07)
        look=.46*e*sin(6.1*t);down=-.66*e
        star=env(t,.268,.33)*(.94+.045*sin(5*pi*t))
        b[7:11,1]-=4.8*e
        b[18,1]-=4*hop;b[19,0]+=4*hop
        b[13:15,1]+=np.array([-1,1])*5.1*e*sin(2*pi*t)
        b[1,0]+=5*pulse(t,.574,.062)
    if c==21:
        a=arc(t,.112,.449);z=0. if settle else arc(t,.489,.845)
        lift=18.5*a+24*z
        press=e*(10.3*pulse(t,.094,.052)+11.1*pulse(t,.461,.049)+7.3*pulse(t,.851,.054))
        tilt=e*(.148*a-.187*z+.069*pulse(t,.895,.059))
        x=6.7*(a-z)
        mood='joy';amount=ease((t-.065)/.142)*ease((.934-t)/.183)
        star=env(t,.216,.228)*(.89+.14*a+.15*z)
        b[7:11,1]-=4.7*(a+z)
        b[0,1]-=5.6*pulse(t,.509,.051)
        b[1,1]-=5.4*pulse(t,.292,.047)
        b[18]+=[-5.3*(a+z),-6.0*a-1.9*z]
        b[19]+=[5.1*(a+z),-2.4*a-6.8*z]
        b[13:15,0]+=np.array([-1,1])*3.5*(a+z)
        b[13:15,1]+=np.array([1,-1])*6.1*(a-z)
    if c==22:
        # Stretch, yawn, exhale. The toes stay fixed during the stretch.
        yawn=ease((t-.204)/.16)*ease((.726-t)/.177)
        blink=1
        press=e*(6.3*pulse(t,.17,.093)-8.4*yawn+10.4*pulse(t,.773,.078)+3.1)
        tilt=e*(.057-.226*yawn+.064*pulse(t,.79,.093))
        x=28*tilt
        b[7:11,1]+=3*e-7.7*yawn
        b[0]+=[-7*e-5*yawn,8.7*e-5.1*yawn]
        b[1]+=[6*e+5*yawn,6.4*e-5.3*yawn]
        b[13:15,0]+=np.array([-1,1])*4.1*yawn
    if c==23:
        blink=1
        breath=sin(pi*t)**2
        press=12.1*breath
        tilt=-.108*breath+.032*sin(2*tau*t)*e
        x=-3.9*breath
        b[0]+=[-7.9*breath,10.7*breath]
        b[1]+=[6.9*breath,8.2*breath]
        b[7:11,1]+=2.9*breath
    if c==24:
        # Focus uses an eye scan and a small breath in place of a large turn.
        scan=sin(tau*t+.19)*e
        mood='glance';amount=.83*e
        blink=pulse(t,.42,.025)+.74*pulse(t,.81,.019)
        # Two saccades and a softer return at the end of the line.
        look=e*(-.79+.73*ease((t-.125)/.064)+.84*ease((t-.282)/.059)
                -1.65*ease((t-.409)/.068)+.81*ease((t-.572)/.057)+.81*ease((t-.716)/.062))
        down=e*(.64+.27*ease((t-.42)/.06))
        press=e*(3.7-1.6*cos(2*tau*t))
        tilt=-.041*scan
        b[7:11]+=[4*scan,3.9*e]
        b[0,1]+=3*scan;b[1,1]-=3*scan
    if c==25:
        star=.72*env(t,.322,.406)
        mood='cheer';amount=.62*e;blink=pulse(t,.512,.115)
        press=3.5*e*pulse(t,.49,.172)
        tilt=.034*sin(tau*t)*e
        b[7:11,1]-=1.9*e
    b[:,0]+=x*np.minimum(1,weight*1.55)
    b[:,0]+=(b[:,0]-86)*.0064*press*np.minimum(1,weight*3.5)
    b[:,1]+=weight*press-lift
    return tilt,blink,mood,amount,look,down,star

def expression_phase(c,t):
    if c==18:return .41+.46*sin(3*pi*(t-.5))+.1*sin(6*pi*(t-.5))
    if c==19:return .41*ease(t)+.49*sin(t*pi)**2
    if c==8:return .74*sin(6*pi*(t-.195))*env(t,.24,.315)
    if c==21:return .88*(arc(t,.16,.457)+arc(t,.534,.869))-.31*pulse(t,.472,.066)
    if c==20:return .89*pulse(t,.659,.099)
    if c in (3,4,5,6,9,14,24,25):
        return .77*env(t,.245,.238)*sin((4 if c in (14,24) else 2)*pi*t-.66)
    return 0.

def yawn(skin,t):
    u=ease((t-.205)/.178)*ease((.721-t)/.171)
    if u<.002:return skin
    s=skin.copy()
    # Retain both sleeping lids and the original bridge of the nose.
    patch=s[132:151,85:119,:3]
    yy,xx=np.mgrid[120:139,73:107]
    erase=np.minimum(15.5-abs(xx-90),5.2-abs(yy-126)).clip(0,1)
    # Match the gradient sampled above and below the original smile.
    # Narrow the smile before opening the mouth so two contours never coexist.
    blend=np.clip((yy-122)/9,0,1)[:,:,None]
    cloth=patch[2:3]*(1-blend)+patch[11:12]*blend
    patch+=(cloth-patch)*(erase*ease(u/.185))[:,:,None]
    dy=(yy-(126+1.7*u))
    width=2+5.5*u+u*.63*sin(5*pi*t)
    height=1+7.2*u+u*.62*sin(4*pi*t+.43)
    inside=np.clip((1-np.hypot((xx-90)/width,dy/height))*min(width,height)+.55,0,1)
    patch+=(np.float32([60,48,66])-patch)*(inside*ease((u-.078)/.21))[:,:,None]
    tongue=np.clip((1-np.hypot((xx-90)/(width*.74),(dy-.52*height)/(height*.36)))*3.1,0,1)
    patch+=(np.float32([248,150,162])-patch)*(tongue*ease((u-.31)/.42))[:,:,None]
    return s

def adorn(frame,c,t,b,fade=1.):
    if c==25 or fade<.01:return
    canvas=np.zeros((frame.shape[0]*4,frame.shape[1]*4,4),np.uint8)
    if c in (18,19):
        h=1 if c==18 else ease((t-.28)/.72)
        u=2*t-1 if c==18 else 0.
        # The heart is tethered to the outer ear and follows its recoil.
        x,y=express.point(b,1)
        size=(7.35+1.15*sin(3.6*u)-.81*sin(7*u))*h
        heart.heart(canvas,x+9-4*u,y-16-3*u,size,.96*size,.21+.28*u,True)
        heart.flutter(canvas,x+20,y-8,3.3*h,.26+u*.35)
    if c==20 or c==21:
        for j in range(2 if c==20 else 4):
            for sign in (-1,1):
                f=(t-.135-j*.158-(.053 if sign>0 else 0))/.307
                if 0<f<1:
                    r=sin(pi*f)**.8*fade
                    x=96+sign*(49+24*sin(f*2.33)+4*(j%2))
                    y=120-77*f+18*(j%2)
                    heart.flutter(canvas,x,y,(6.6 if c==20 else 8.1)*r,sign*(f-.52)*.91)
                    if c==21:
                        v=np.float32([sign*cos(3*f),-sin(3*f)])
                        p=np.float32([x+sign*5,y+17])
                        heart.shape(canvas,np.array([p-3.6*r*v,p+3.6*r*v]),(222,102,133) if j%2==0 else (95,121,185),2.75*r,False)
    if c==22:
        for i in (0,1):
            u=(t-.55-.071*i)/.263
            if 0<u<1:
                s=sin(pi*u)
                x=139+25*u;y=140-12*u+9*i
                curve=heart.path((-5,1),(-1,-4,6,3,9,-2))*s+[x,y]
                heart.shape(canvas,curve,(81,97,124),1.9*s,False)
    if c==23:
        f=env(t,.324,.336)
        if f>.036:
            p=express.point(b,0)+[-10,-17]
            crescent=heart.path((2,-9),(-11,-7,-11,8,0,9),(5,10,9,7,9,5),(-1,7,-5,-3,2,-9))*f+p
            heart.shape(canvas,crescent,(255,221,130))
            heart.shape(canvas,crescent,(71,62,84),1.45*f)
            heart.flutter(canvas,p[0]+9,p[1]-6,(2.7+.72*cos(4*tau*t))*f,.2)
    if c==24:
        for j in range(3):
            f=env(t,.172,.172)
            k=.5+.5*cos(3*tau*t-j*2.094)
            r=f*(2.04+1.19*k)
            if r>.37:
                pos=(4*(149+10*j),round(4*(134-2.6*k)))
                cv.circle(canvas,pos,round(4*r)+3,(58,55,78,255),-1,cv.LINE_AA)
                cv.circle(canvas,pos,round(4*r),(171,167,249,255),-1,cv.LINE_AA)
    express.compose(frame,canvas)
