"""Companion poses: one rig with ears, fixed feet, cheek, gaze and cloth controls.
Its texture is the front key of the locally supplied rotating GIF, including the
asymmetry of the ears, original shadows, stitches, nose, smile and feet.
"""
from turn import *
import heart
import express
import cloth
import affect
import drape
from face import face
from math import sin,cos,pi
TAU=2*pi
def sat(x):return min(1.,max(0.,x))
def ease(x):
    x=sat(x);return x*x*(3-2*x)
def bell(t,center,sigma):return math.exp(-((t-center)/sigma)**2)
nod=[np.array(q.convert('L')) for q in ImageSequence.Iterator(Image.open(src/'nod.gif'))]
assert len(nod)==12
# Real bounding boxes from each of the held keys, converted to front-pose scale.
def nodref(k):
    f=nod[k]
    x,y,w,h=cv.boundingRect((f<180).astype('uint8'))
    components=cv.connectedComponentsWithStats((f<65).astype('uint8'))[2][1:]
    eyes=sorted([(u+s*.5,v+t*.5,s,t) for u,v,s,t,a in components if 25<=s<45 and 40<t<60 and v<400])
    assert len(eyes)==2
    l,r=eyes
    toes=[int(np.nonzero(f[:,j:j+425]<128)[0].min()) for j in (0,425)]
    return np.float32([x,x+w,*toes,(l[0]+r[0])/2,(r[0]-l[0])/2,(l[1]+r[1])*.5,l[3]])
markers=np.stack([nodref(i) for i in (0,1,3,6,8,11,0)])
markers=(markers-markers[0])*169/714
# Centre each change inside its original hold. Preserve the compressed and
# extended beats of the 12x40ms source cycle without staccato duplicates.
timing=np.array([0.,1.55,4.,6.55,9.,12.])
keys=markers[[0,1,2,3,4,6]]
# Periodic slope-limited cubic. The nod passes through the intermediate
# drawings at speed and only stops at the top and bottom of the stroke.
rates=np.diff(keys,axis=0)/np.diff(timing)[:,None]
last=np.roll(rates,1,axis=0)
tangents=np.divide(2*last*rates,last+rates,out=np.zeros_like(rates),where=(last*rates>0))
tangents=np.vstack((tangents,tangents[0]))
def offsets(t):
    t=12*(t%1.)
    i=max(0,np.searchsorted(timing,t)-1)
    h=timing[i+1]-timing[i]
    s=(t-timing[i])/h
    return keys[i]+(keys[i+1]-keys[i])*ease(s)+h*s*(1-s)*((1-s)*tangents[i]-s*tangents[i+1])
# Independent eye material. A continuous lash closes over each eye socket.
skin,shoes=drape.split(skins[0])
gy,gx=np.mgrid[-12:256,-12:182].astype('float32')
def expression(blink,sleep):
    if blink<.002:return skin
    s=skin.copy()
    for ex,ey,sign in [(75.5,111.3,-1),(102,110,1)]:
        x0,y0=int(ex)-9+12,int(ey)-11+12
        tex=s[y0:y0+22,x0:x0+18,:3]
        u=gx[y0:y0+22,x0:x0+18]-ex
        v=gy[y0:y0+22,x0:x0+18]-ey
        patch=np.clip((1.1-((u+.08*v)**2/38+v*v/90))*4,0,1)
        silk=np.float32([244,241,236])+.14*v[:,:,None]+.07*u[:,:,None]
        openeye=tex.copy()
        tex+=(silk-tex)*patch[:,:,None]
        amt=.5*(1+math.cos(blink*pi))
        dx=np.maximum(0,abs(u)-5.0)
        dy=v-1-(1 if sleep else -1)*(1.8-2.1*np.minimum(abs(u)/5.,1.)**2)
        lid=np.clip(1.75-np.hypot(dx,dy),0,1)
        if amt>.025:
            q=np.stack((u+(ex+12-x0),v/max(amt,.15)+(ey+12-y0)),axis=-1)
            eyelayer=read(openeye,q)
            scl=np.clip((amt*7.5-abs(v)+1.5)/2.,0,1)*np.clip((amt-.08)*4,0,1)
            tex+=(eyelayer-tex)*scl[:,:,None]
        tex+=(np.float32([53,50,61])-tex)*(lid*ease((blink-.36)/.55))[:,:,None]
    return s
# Physical landmarks. The shoes are separate controls so a nod doesn't make them slide.
bind=np.float32([(50,52),(127,54),(86,81),(43,86),(127,89),(41,118),(133,118),
        (75.5,111.3),(102,110),(89,117),(90,126),(34,140),(140,140),
        (17,184),(155,179),(49,198),(96,201),(144,193),
        (64,219),(119,218),(65,205),(117,204),(86,156),(124,157),(48,158)])
secondary={}
def prepare(c):
    if c==26:
        if c not in secondary:
            # Keep the first hop's momentum and solve only the changed
            # choreography with the same integration clock and wind.
            keys=np.stack([rig(21,k/197,True,True) for k in range(198)])
            secondary[c]=(cloth.solve(21,keys,bind),)+drape.solve(21,keys,bind)
        return
    if c in (7,16):
        if 7 not in secondary:
            keys=np.stack([rig(7,k/8,True) for k in range(8)])
            secondary[7]=drape.gaze_basis(keys,bind)
        return
    if c in secondary or c not in cloth.seconds:return
    n,loop=spec[c-1]
    keys=np.stack([rig(c,k/(n if loop else n-1),True) for k in range(n)])
    secondary[c]=(cloth.solve(c,keys,bind),)+drape.solve(c,keys,bind)
def rig(c,t,points_only=False,settle=False,hit=None):
    if c==26:return rig(21,(94+36*t)/197,points_only,True,hit)
    if c==17:return land_front(t)
    if c==9 and t==0 and not points_only:return rig(6,0)
    lift=press=blink=tilt=star=sleep=dx=dy=0
    mood=None
    feeling=look=down=0
    if c==1:
        sleep=.5+.5*cos(pi*t)
        blink=1.
    if c==3:
        # Crouch, push off, hang for an instant, land on the toes and recover.
        live=ease(t/.063)*ease((1-t)/.107)
        crouch=bell(t,.135,.08)*live
        landing=bell(t,.742,.064)*live
        air=bell(t,.443,.199)*live
        f=sat((t-.163)/.554)
        # Blend the endpoint velocity into the ballistic arc. Multiplying
        # the height by a second easing curve causes a speed spike at impact.
        w=.128
        if f<w:f=f*f/(2*w*(1-w))
        elif f>1-w:f=1-(1-f)**2/(2*w*(1-w))
        else:f=(f-w*.5)/(1-w)
        lift=26.7*4*f*(1-f)
        press=12.9*crouch+10.4*landing-4.1*bell(t,.844,.068)*live-4.3*bell(t,.278,.068)*live
        tilt=-.075*crouch+.155*air-.078*landing+.028*bell(t,.877,.059)*live
        blink=ease((t-.183)/.147)*ease((.724-t)/.197)
        mood='cheer';feeling=live*(.45+.55*air);look=.57*(air-crouch)
    if c==4:
        star=ease(t/.34)*ease((1-t)/.34)*(.955+.075*sin(3*pi*t-.9))
        blink=ease((t-.18)/.16)*ease((.82-t)/.16)
        env=ease(t/.116)*ease((1-t)/.124)
        press=(5*bell(t,.13,.08)+3*bell(t,.84,.09))*env
        lift=5.7*bell(t,.426,.158)*env
        tilt=-.064*env*sin(TAU*t)
        mood='cheer';feeling=env;down=-.69*env
    if c==5:
        # Double-click greets with a body sway. Only tilt and lift are used,
        # leaving the complete cloak contour intact throughout.
        sway=ease(t/.137)*ease((1-t)/.215)
        swing=sin(TAU*(1.36*t+.138*t*t))*sway*(1.17-.56*t)
        tilt=.193*swing
        lift=3.7*swing*swing
        press=sway*(5.5*bell(t,.345,.076)+4.4*bell(t,.688,.073))
        blink=ease((t-.108)/.126)*ease((.855-t)/.165)
        mood='cheer';feeling=sway;look=.52*swing
    if c==6:
        tilt=(.229+.037*bell(t,.36,.069)-.012*bell(t,.487,.054))*ease(t/.38)*ease((1-t)/.32)
        mood='peek';feeling=ease(t/.334)*ease((1-t)/.275)
        blink=bell(t,.559,.062);look=.67*feeling
    if c in (7,16):
        # 32 compass directions x 13 radii for moving in/out of a gaze.
        if c==16:
            ray,r=divmod(round(t*416),13)
            t=ray/32
            radius=(r+1)/14
        else:radius=1.
        dx=sin(t*TAU)*radius;dy=-cos(t*TAU)*radius
        tilt=-dx*.073
        mood='glance';feeling=.86*radius;look=.78*dx;down=.61*dy
    if c==8:
        z,tilt,lift,press=heart.state(t)
        mood='joy'
        feeling=ease((t-.106)/.124)*ease((.701-t)/.117)
        tracking=heart.follow(t)
        if t>.7:
            mood='follow';feeling=tracking*ease((t-.7)/.052)
            look=tracking;down=tracking*(.23-1.08*ease((t-.71)/.136))
            blink=.87*bell(t,.894,.032)
    env=ease(t/.155)*ease((1-t)/.18)
    if c==9:
        # Eyes lead the turn. The raised ear listens after the eyes stop.
        scan=env*(1-2*ease((t-.345)/.207))
        look=env*(1-2*ease((t-.324)/.117))
        tilt=-.118*scan+.026*env*sin(5*pi*t)
        blink=bell(t,.429,.038)
        lift=8*bell(t,.173,.078)*ease(t/.047)+5.8*bell(t,.561,.079)
        press=4.6*bell(t,.08,.043)*ease(t/.048)+3.6*bell(t,.338,.045)+2.7*bell(t,.708,.061)
        mood='ask';feeling=env
    if c==10:
        env=ease((t-.055)/.178)*ease((1-t)/.203)
        sag=env*(.88+.25*bell(t,.276,.071)-.086*bell(t,.383,.059))
        press=env*(8.8+3.85*bell(t,.24,.073)+1.8*bell(t,.6,.065))
        lift=4.8*bell(t,.091,.048)*ease(t/.042)
        tilt=env*(-.084+.047*sin(11*pi*t)*bell(t,.40,.145))
        blink=bell(t,.255,.067)+bell(t,.707,.045)
        mood='sad';feeling=ease(t/.135)*ease((1-t)/.165)
    if c==11:
        dip=.85*env+.33*bell(t,.318,.07)+.24*bell(t,.649,.077)
        press=7.6*dip
        tilt=.058*env*cos(3*pi*t)
        blink=bell(t,.429,.039)
        mood='low';feeling=env;down=env
        look=env*(1-2*ease((t-.36)/.14))
    if c==12:
        sleep=.5-.5*cos(t*TAU)
        blink=1
        tilt=.079*env*sin(t*TAU)
        lift=4.5*bell(t,.784,.028)
        press=4.4*bell(t,.836,.032)
    if c==13:
        if .18<t<.709:return bind.copy() if points_only else express.duet(t,None)
        launch=bell(t,.049,.028)*ease(t/.029)
        land=bell(t,.954,.023)*ease((1-t)/.032)
        press=8.7*launch+6.7*land
        mood='joy';feeling=ease((t-.735)/.056)*ease((.925-t)/.055)
    if c==14:
        # Quiet, alert breathing between the two glances at the user.
        env=ease(t/.15)*ease((1-t)/.148)
        scan=.56*env*sin(TAU*(t+.02))
        tilt=-.044*env+.064*scan
        press=env*(1.6-1.6*cos(4*pi*t))
        blink=bell(t,.262,.016)+bell(t,.746,.014)
        mood='glance';feeling=.8*env;look=scan;down=-.43*env
    if c==15:
        # Shallow sleep, played forwards or backwards at a state change.
        blink=ease(t)
        press=1.6*sin(pi*t)**2
    b=bind.copy()
    m=np.clip((205-b[:,1])/149,0,1)
    b[:,1]-=lift
    b[:,1]+=m*(8.2*sleep+press)
    b[:,0]+=(b[:,0]-86)*(.046*sleep+.008*press)*np.clip(m*3.6,0,1)
    if c==2:
        l,r,le,re,fx,gap,fy,fh=offsets(t)
        fabric=offsets(t-.054)
        ears=offsets(t-.036)
        for k in [3,5,11,13,15,24]:
            b[k,0]+=l*(.85 if k in (3,15) else 1.)
        for k in [4,6,12,14,17,23]:
            b[k,0]+=r*(.85 if k in (4,17) else 1.)
        b[0,1]+=.68*le+.32*ears[2];b[1,1]+=.54*re+.46*ears[3]
        b[0,0]+=.25*ears[0];b[1,0]+=.24*ears[1]
        b[2,1]+=(le+re)*.42
        b[3:7,1]+=fy*1.03
        b[7:11,1]+=fy
        b[7:11,0]+=fx
        b[7,0]-=gap;b[8,0]+=gap
        b[11:13,1]+=fy*.69;b[13:15,1]+=fy*.2
        b[13:15,0]+=.65*(fabric[:2]-[l,r])
        b[13:15,1]+=.24*(fabric[6]-fy)
        b[22:,1]+=fy*.55
        blink=.36*bell(t,.328,.098)
        b[10,1]+=1.15*sin(TAU*t)
        # The start and end are shared with the standing key. Ease out
        # the residual pull of the previous stroke near that boundary.
        gate=ease(abs(sin(pi*t))/.48)
        b=bind+(b-bind)*gate
        blink*=gate
    if c==4:
        b[7:11,1]-=6.3*env*bell(t,.376,.215)
        b[2,1]-=3.1*env
        b[0,1]-=3.7*bell(t,.292,.083)*env
        b[1,1]-=4.1*bell(t,.354,.075)*env
        b[13:15,0]+=np.array([-3.3,3.3])*star
    if c==3:
        b[7:11]+=[4.9*air,4.1*crouch-4.7*air+3.9*landing]
        b[2,0]+=3.4*air
        b[3:7,0]+=2.8*air
        lag=live*(bell(t,.223,.076)-.75*bell(t,.405,.102)+.88*bell(t,.786,.068)-.4*bell(t,.89,.066))
        b[0]+=[-5.2*lag,6.8*lag]
        b[1]+=[6.1*lag,5.3*lag+2.6*air]
        # The corners trail the upward movement and float on descent.
        drift=live*(bell(t,.297,.10)-bell(t,.628,.128))
        b[13:15,1]+=7.1*drift+np.array([-2.1,2.1])*air
        b[13:15,0]+=np.array([1,-1])*(4.7*drift-3.6*landing)
        b[18,0]-=4.3*air;b[19,0]+=3.6*air
        b[18,1]-=4.3*air;b[19,1]-=1.3*air
    if c==5:
        lag=math.sin(TAU*1.44*(t-.083))*sway
        b[7:11]+=[8.4*swing,-2.6*abs(swing)]
        b[2,0]+=6.4*swing
        b[3:7,0]+=6.8*swing
        b[11:13,0]+=3.6*swing
        b[13:15,0]-=5.4*lag
        b[13:15,1]+=np.array([3.9,-3.9])*lag
        b[0,1]-=4.1*lag;b[1,1]+=4.1*lag
    if c==6:
        b[1,1]-=4.7*bell(t,.573,.046)
        b[0,0]-=3.8*bell(t,.412,.055)
    if c in (7,16):
        b[7:11]+=[16*dx,12*dy]
        b[2]+=[9*dx,6*dy]
        b[3:7]+=[3.2*dx,1.7*dy]
        b[0:2]+=[2*dx,-4*dy]
        b[22]+=[3*dx,1.2*dy]
        b[0]+=[-3.7*abs(dx),4.5*dx]
        b[1]+=[3.7*abs(dx),-4.5*dx]
        b[13:15,0]-=4.8*dx
        b[13:15,1]+=np.array([-4.4,4.4])*dx+1.6*dy
    if c==8:
        wind=heart.state(t-.047)[0]
        wave=heart.state(t-.043)[1]*ease((1-t)/.082)
        flick=bell(t,.664,.05)-.65*bell(t,.778,.054)
        b[0]+=[-5*wind+3*flick,6*wind-5*bell(t,.246,.047)+4*flick]
        b[1]+=[5*wind+5*flick,6*wind-4*bell(t,.289,.049)-6*flick]
        b[7:11]+=[11.9*tracking+35*tilt,3.2*z-2.7*feeling-9.5*tracking*ease((t-.656)/.15)]
        b[2]+=[6*tracking+22*tilt,-4.2*tracking]
        b[3:7,0]+=22*tilt+3.5*tracking
        b[13:15,0]-=38*wave
        b[13:15,1]+=np.array([20,-20])*wave+3.3*flick
        b[18,1]-=4*max(0,flick)*tracking
        b[19,1]-=3.3*bell(t,.227,.06)
    if c==9:
        b[7:11]+=[12*scan,-5*env]
        b[2,0]+=5.3*scan
        b[0]+=[-5*bell(t,.586,.056),4*scan-4*bell(t,.61,.044)]
        b[1]+=[5*bell(t,.182,.055),-4*scan-4*bell(t,.193,.049)]
        b[13:15,0]-=4.7*env*(1-2*ease((t-.404)/.236))
    if c==10:
        b[0]+=[-12*sag,17*sag-3*bell(t,.716,.039)]
        b[1]+=[13*sag,20*sag-4*bell(t,.77,.039)]
        b[7:11,1]+=6*sag
        b[7:11,0]+=env*1.7*sin(9*pi*t)
        b[13:15,0]+=3.3*env*sin(7*pi*t)
    if c==11:
        b[7:11]+=[4.8*look,11*dip]
        b[2,1]+=4.7*dip
        b[0]+=[-2*dip,7*dip];b[1]+=[2*dip,6*dip]
    if c==12:
        flick=bell(t,.765,.032)-.45*bell(t,.82,.037)
        b[0]+=[-5.9*bell(t,.497,.045),4*env-6*flick]
        b[1]+=[6.7*flick,7*env-8*flick]
    if c==14:
        b[7:11]+=[8.4*scan,-4.1*env]
        b[2,0]+=5*scan
        b[0,1]+=3*scan-3.2*bell(t,.362,.023)
        b[1,1]-=3*scan+2.9*bell(t,.683,.025)
    fade=ease((130-197*t)/33) if settle else 1.
    if c>=18:
        tilt,blink,mood,feeling,look,down,star=affect.joints(c,t,b,settle)
        if settle and fade<1:
            b=bind+(b-bind)*fade
            tilt*=fade;feeling*=fade;star*=fade
    if tilt:
        a=tilt*m
        x=b[:,0]-86;y=b[:,1]-129
        b[:,0]=86+x*np.cos(a)-y*np.sin(a)
        b[:,1]=129+x*np.sin(a)+y*np.cos(a)
    if points_only:return b
    drift=np.zeros((2,2),np.float32)
    mesh=None
    if c in cloth.seconds:
        track=26 if settle else c
        prepare(track)
        samples,heads,panels=secondary[track]
        idx=t*(len(samples) if c==2 else len(samples)-1)
        j=int(idx)
        def interp(a):
            return a[j%len(a)]*(1-(idx-j))+a[(j+1)%len(a)]*(idx-j)
        drift=interp(samples)
        if c==2:drift*=gate
        head=interp(heads)
        mesh=interp(panels)
        if settle:
            drift*=fade
            mesh*=ease((130-197*t)/21)
    else:
        head=drape.controls(b[None],bind,c)[0]
        prepare(c)
        bank=secondary[7]
        pos=t*8
        k=int(pos)
        a0,a1,a2,a3=(bank[(k+d)%8] for d in [-1,0,1,2])
        r=pos-k
        mesh=radius*(a1+.5*r*(a2-a0+r*(2*a0-5*a1+4*a2-a3+r*(3*(a1-a2)+a3-a0))))
    ears=drape.ear_angles(c,t,b,bind,head,drift)
    grid=uv.copy()
    grid[:,:,1]-=19.75
    grid[:,:,0]+=1.5
    sample_grid=grid[::2,::2]+.5/scale
    delta=drape.field(sample_grid,head,mesh,ears)-sample_grid
    q=grid+cv.resize(delta,(W,H),interpolation=cv.INTER_CUBIC)+12
    material=face(skin,mood,feeling,blink,look,down,affect.expression_phase(c,t)) if mood else expression(blink,c in (1,12,15,22,23))
    if c==22:material=affect.yawn(material,t)
    foot_grid=grid+12
    foot_grid[:,:,1]-=head[3]
    # A toe can tuck on the way up. The sole does not inherit skirt motion.
    for side,idx in ((-1,18),(1,19)):
        weight=np.clip(.5+side*(grid[:,:,0]-90)/30,0,1)*np.clip((grid[:,:,1]-head[3]-196)/19,0,1)
        foot_grid[:,:,1]-=weight*(b[idx,1]-bind[idx,1]-head[3])
        foot_grid[:,:,0]-=weight*(b[idx,0]-bind[idx,0])
    frame=drape.render(drape.light(material,mesh),shoes,q,foot_grid,paint,read)
    if c==13:return express.duet(t,frame)
    if star>.02:award(frame,star,17 if c==21 else 8 if c==20 else 0,hit)
    if c==8:heart.float_heart(frame,t)
    if 9<=c<=12:express.adorn(frame,c,t,b)
    if c in (18,19,23):
        # Attach the small accents to the *rotated* tips, not the raw rig.
        for j in (0,1):
            axis=drape.pivot[j]+[85.,81.]
            p=bind[j]-axis
            cs,sn=cos(ears[j]),sin(ears[j])
            x,y=axis+[cs*p[0]-sn*p[1],sn*p[0]+cs*p[1]]-[86.,110.]
            cs,sn=cos(head[2]),sin(head[2])
            b[j]=[86+head[0]+cs*x-sn*y,110+head[1]+sn*x+cs*y]
    if c>=18:affect.adorn(frame,c,t,b,fade)
    return frame
def award(frame,amount,clearance=0,hit=None):
    # A bright completion flash, separate from the permanent unread counters.
    a=np.zeros((62*4,62*4,4),'uint8')
    r=20*amount
    ang=np.arange(10)*pi/5-.08*(1-amount)
    d=np.array([1,.53]*5)*r
    line=np.rint(4*np.stack([31+d*np.sin(ang),31-d*np.cos(ang)],axis=-1)).astype('int32')
    cv.fillPoly(a,[line],(255,205,66,255))
    for k in range(0,10,2):
        cv.fillPoly(a,[np.int32([[124,124],line[k-1],line[k]])],(255,236,152,255))
    cv.polylines(a,[line],True,(51,42,55,255),max(1,round(10*amount)),cv.LINE_AA)
    img=cv.resize(a,(62,62),interpolation=cv.INTER_AREA)
    row=max(1,round(47-(24+clearance)*amount))
    # Bake bounds of the separate award layer in local WPF image units.
    if hit is not None and r>=2:
        y,x=np.nonzero(img[:,:,3]>=96)
        hit[:]=bytes([68+int(x.min()),row+int(y.min()),69+int(x.max()),row+1+int(y.max())])
    target=frame[row:row+62,68:130]
    target[:]=np.minimum(255,img.astype('uint16')+((255-img[:,:,3:4].astype('uint16'))*target+127)//255)
def land_front(t):
    """Register the two different forward views of the spinning GIF.
    The high one has a raised right toe, an inclined hem and a bent ear.
    Solve the moving fabric in garment coordinates before sampling the ink."""
    start=np.float32([0,61/scale])
    end=np.float32([-1.5,19.75])
    if t>=1:return rig(6,0)
    a=np.concatenate((anchors[24],extent(24),np.float32([[88,80],[53,46],[133,60],[82,120],[64,136],[116,84],[92,152],[119,151]])))+start
    b=np.concatenate((anchors[0],extent(0),np.float32([[90,126],[46,96],[132,114],[83,168],[65,184],[114,134],[96,201],[119,202]])))+end
    a[9]=[96,106]+start
    # The far toe unfolds before the ear settles.
    blend=np.full((len(a),1),ease(t),np.float32)
    blend[7]=ease(t/.901)
    blend[1]=ease((t-.056)/.944)
    track=a+blend*(b-a)
    def material(i,pts,offset):
        d=warp(track,pts,uv[1::4,1::4]+.5/scale)
        return read(skins[i],uv+cv.resize(d,(W,H),interpolation=cv.INTER_CUBIC)-offset+12)
    u=material(24,a,start)
    v=material(0,b,end)
    s=ease(t)
    edge=np.clip((np.abs(u[:,:,:3]-v[:,:,:3]).max(axis=2,keepdims=True)-28)/144,0,1)
    f=s+(ease((t-.27)/.46)-s)*edge
    layer=u+(v-u)*f
    layer[:,:,3]=u[:,:,3]+s*(v[:,:,3]-u[:,:,3])
    return paint(layer)
spec=[(183,False),(72,True),(108,False),(122,False),(104,False),(174,False),(128,True),(234,False)]
spec.extend([(216,False),(216,False),(216,False),(304,False),(360,False),(649,False),(24,False),(416,True)])
spec.append((32,False))
spec.extend([(193,False),(36,False),(160,False),(198,False),(326,False),
             (492,False),(402,False),(146,False),(37,False)])
def bake():
    express.load_turn()
    live=here.parent/'live'
    with (live/'motion.dat').open('wb') as f,(live/'stars.dat').open('wb') as stars:
        f.write(b'KLT3'+struct.pack('<iii',W,H,1+len(spec)))
        turn=(here/'turn.bin').read_bytes()
        f.write(turn)
        stars.write(b'KSH1'+turn[:4]+bytes(4*struct.unpack_from('<i',turn)[0]))
        with ThreadPoolExecutor(max_workers=5) as pool:
            for c,(count,loop) in enumerate(spec,1):
                prepare(c)
                f.write(struct.pack('<i',count))
                stars.write(struct.pack('<i',count))
                def make(i):
                    hit=bytearray(4)
                    return record(rig(c,i/(count if loop else count-1),hit=hit)),hit
                for part,hit in pool.map(make,range(count)):
                    f.write(part)
                    stars.write(hit)
                print('Pose',c,count,f.tell(),'strain',drape.stats.get(c,0),flush=True)
if __name__=='__main__':
    if 'preview' in sys.argv:
        board([(rig(c,t),f'{c} {t:.2f}') for c in range(1,8) for t in [0,.18,.33,.5,.75,.89]],'poses.png',6)
    else:bake()
