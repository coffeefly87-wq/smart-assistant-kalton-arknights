"""Face controls in unposed cloth coordinates. The bridge, nose and seam
are part of the original ink. Only the eye sockets and mouth are repainted."""
import numpy as np
import cv2 as cv
from heart import path,smooth

# Local supersampled colour layer covering x=56..121, y=92..139.
Y,X=np.mgrid[92:140,56:122].astype('float32')
origin=np.float32([55.625,91.625])
ink=(48,44,55)
smile=path((78,124),(78,130,85,129,90,125),(95,128.8,102,128.1,102,123))
grin=path((78,124),(78,128,85,128,90,124),(95,127.8,101,127.1,101,123))
frown=path((82,128.2),(85,127,87,123.4,90,125.6),(93,127,94,123.2,98,127.8))
openmouth=path((82,126),(87,125,93,125,98,125),(97,139,84,140,82,126))
tongue=path((85,131),(88,128,92,128,95.4,130.4),(93,135.2,87.7,136,85,131))
def face(skin,mood,amount,blink=0,look=0,down=0,breath=0):
    if amount<.001:return skin
    amount=min(1.,amount)
    blink=min(1.,blink)
    s=skin.copy()
    tex=s[104:152,68:134,:3]
    src=tex.copy()
    silk=np.float32([245,242,237])+.045*(X-90)[:,:,None]+.08*(Y-114)[:,:,None]
    happy=mood=='joy'
    sad=mood=='sad'
    bright=mood in ('peek','glance','cheer','follow','purr')
    surprised=mood in ('ask','low')
    for x,y,side in ((75.5,111.3,-1),(102,110,1)):
        u,v=X-x,Y-y
        erase=np.clip((1.2-((u+.07*v)**2/36+v*v/83))*4,0,1)
        tex+=(silk-tex)*erase[:,:,None]
        if happy or sad or bright:
            blush=np.exp(-((u-6*side)/6.8)**2-((v-8.6+.97*breath)/3.1)**2)
            blushLevel={'joy':.68,'sad':.27,'peek':.39,'glance':.08,'cheer':.43,'follow':.39,'purr':.75}[mood]
            cheek=amount*(.89+.15*breath+.14*look*side) if mood=='purr' else amount
            tex+=(np.float32([255,119,143])-tex)*(blush*cheek*blushLevel)[:,:,None]
    # A tight mask keeps the original bridge, nose and cheek shading intact.
    erase=np.clip(np.minimum(15-abs(X-90),5.1-abs(Y-126)),0,1)
    tex+=(silk-tex)*erase[:,:,None]
    layer=np.zeros((192,264,4),np.uint8)
    def mark(pts,color=ink,width=0):
        a=np.rint((np.float32(pts)-origin)*4).astype('int32')
        if width:cv.polylines(layer,[a],False,color+(255,),max(1,round(width*4)),cv.LINE_AA)
        else:cv.fillPoly(layer,[a],color+(255,),cv.LINE_AA)
    def oval(x,y,w,h,color):
        cv.ellipse(layer,tuple(np.rint((np.float32([x,y])-origin)*4).astype('int32')),
                   (max(1,round(4*w)),max(1,round(4*h))),0,0,360,color+(255,),-1,cv.LINE_AA)
    for x,y,side in ((75.5,111.3,-1),(102,110,1)):
        x+=look*1.65
        y+=down*2.3
        y-=breath*(.54+.32*side)
        if mood=='purr' and amount>.34:
            for i in range(3):
                xx=x+(3.6+2.65*i)*side
                mark([(xx-amount,y+7.5),(xx,y+9.7)],(202,105,125),amount*.92)
        if happy and amount>=.49:
            # Keep the apex of each squeezed eye on the inside.
            q=smooth((amount-.49)/.51)*(.94+.13*breath)
            mark([(x+5.1*side,y-3.7*q),(x-4.6*side,y+.2),(x+5.1*side,y+3.5*q)],ink,2.2)
            for i in range(2 if q>.12 else 0):
                xx=x+(5.2+3*i)*side
                mark([(xx-q,y+8.6-1.1*q),(xx,y+8.6+q)],(200,101,121),.86*q)
            continue
        if sad:
            if amount>.13:
                mark(path((x-side*5,y-10+2*amount),(x-side*1,y-10+5.5*amount,x+side*3,y-10+5*amount,x+side*6,y-10+5.6*amount)),ink,1.8*amount)
            y+=1.5*amount
        elif mood=='ask' and look*side>0:
            mark(path((x-side*3,y-10),(x,y-12,x+side*3,y-12.5,x+side*5,y-10.5)),ink,1.6*abs(look))
        closure=blink if mood!='peek' or side==1 else blink*.17
        closure=np.clip(closure+side*.29*closure*(1.-closure),0,1)
        h=(6.1+amount*(-2.05 if sad else .5))*(1-closure)
        if happy:h*=1-smooth(amount/.53)
        if h>.55:
            oval(x,y,3.25+.45*amount if surprised else 3.25,h,(59,56,70))
            if h>2.5:
                oval(x-.9-.52*look,y-(.38+.055*breath)*h,1.11+.17*breath,min(1.4,.26*h),(255,255,252))
                oval(x+.6,y+.58*h,1.4,.62,(133,134,155))
        closing=amount*2 if happy else closure
        if closing>.5:
            arc=-1.22-.52*breath-.39*side*look if bright else 1
            mark(path((x-5,y-arc),(x-2,y+1.9*arc,x+2,y+1.9*arc,x+5,y-arc)),ink,2.1*smooth(2*closing-1))
    if happy:
        stretch=[.47+.53*amount,amount*(.94+.16*breath)]
        mark((openmouth-[90,126])*stretch+[90,126])
        if amount>.22:mark((tongue-[90,126])*stretch+[90,126],(247,140,154))
        mark(smile+amount*(grin-smile),ink,1.95)
    elif sad:
        mark(smile+amount*(frown-smile),ink,2.2)
    elif bright:
        curve=smile.copy()
        curve[:,1]-=amount*np.abs(curve[:,0]-90)*((.164 if mood in ('peek','cheer','purr') else .079)+.095*breath)
        if mood=='purr':
            curve[:,1]-=.103*look*(curve[:,0]-90)
            curve[:,0]+=1.22*look
        mark(curve,(57,52,64),1.46)
    elif surprised:
        if amount<.8:mark((smile-[90,126])*(1-amount)+[90,126],ink,2.1)
        oval(90,126,(4.8 if mood=='ask' else 3.8)*amount,(4.6 if mood=='ask' else 3.5)*amount,ink)
        if amount>.22:oval(90,126+1.5*amount,(2.5 if mood=='ask' else 1.9)*amount,1.25*amount,(246,154,165))
    patch=cv.resize(layer,(66,48),interpolation=cv.INTER_AREA)
    tex[:]=src+smooth(amount/.245)*(patch[:,:,:3]+tex*(1-patch[:,:,3:4]/255.)-src)
    return s
