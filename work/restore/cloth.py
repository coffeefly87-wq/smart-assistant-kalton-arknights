"""Passive ear joints and action lengths. The garment solver lives in Drape.cs."""
import numpy as np
from math import pi

seconds={1:1.26,2:.48,3:.75,4:.84,5:.72,6:1.2,8:1.625,9:1.5,10:1.5,
         11:1.5,12:2.1,13:2.5,14:4.5,15:.158}
seconds.update({18:.65,19:.235,20:1.10,21:1.36,22:2.25,23:3.4,24:2.75,25:1.0})

def lag(track,hz,damping,dt,loop):
    # Simulate a damped follower of each anchor. Settle cyclic input before
    # sampling it so a repeated nod is continuous at its loop boundary.
    h=dt/3
    w=2*pi*hz
    x=track[0].copy()
    v=x*0
    out=np.empty_like(track)
    last=track[0]
    for _ in range(4 if loop else 1):
        for i,goal in enumerate(track):
            for j in (1,2,3):
                target=last+(goal-last)*(j/3)
                v+=h*(w*w*(target-x)-2*damping*w*v)
                x+=h*v
            out[i]=x-goal
            last=goal
    return out

def ease(x):
    x=np.clip(x,0,1)
    return x*x*(3-2*x)

def solve(c,poses,bind):
    n=len(poses)
    loop=c==2
    t=np.arange(n)/(n if loop else n-1.)
    dt=seconds[c]/(n if loop else n-1.)
    edge=min(.16,.094/seconds[c])
    env=np.ones(n) if loop else ease(t/edge)*ease((1-t)/edge)
    if c==18:env*=ease(np.abs(t-.5)/.257)
    if c==13:
        # Never alter the join with the original pair of spinning drawings.
        env*=ease((.151-t)/.066)+ease((t-.733)/.046)
    # Falling asleep, a long watch and small breaths should stay quiet.
    strength={1:.46,2:.59,3:.85,5:.86,8:.90,10:.66,12:.73,14:.59,15:.22,
              18:.83,19:.73,20:.94,21:1.03,22:.85,23:.58,24:.56,25:.49}.get(c,1.)
    d=poses.astype('float64')-bind
    change=np.zeros_like(d)
    chest=d[:,[2,5,6,9]].mean(1)
    breath=chest[:,1]
    for j,side in enumerate((-1,1)):
        tip=d[:,j,:]
        ear=lag(.65*tip+.35*chest,5.9-.38*side,.49,dt,loop)
        ex=ear[:,0]*.57+side*(.41*ear[:,1]+.21*breath)
        ey=.49*ear[:,1]+side*.22*ear[:,0]+.085*breath
        response=np.column_stack((5.9*np.tanh(ex/5.9),5.3*np.tanh(ey/5.3)))
        change[:,j]=response
    # Even during a held expression an ear can listen and relax by itself.
    def twitch(at,width):
        u=(t-at)/width
        return np.exp(-u*u)-.46*np.exp(-((u-1.58)/1.09)**2)
    for ear,at,w,size in {
        1:[(0,.27,.084,3.9),(1,.69,.069,2.9)],
        4:[(0,.382,.091,4.9),(1,.452,.084,5.7)],
        6:[(0,.624,.054,4.7)],8:[(1,.819,.043,4.6)],
        9:[(1,.281,.038,3.2),(0,.68,.046,4.1)],
        11:[(0,.488,.051,3.9)],12:[(1,.357,.045,2.7)],
        14:[(0,.203,.024,5.8),(1,.579,.026,6.4),(0,.85,.02,3.8)],
        18:[(0,.168,.087,5.6),(1,.825,.088,5.9)],19:[(1,.57,.179,4.3)],
        20:[(1,.343,.065,6.1),(0,.65,.055,4.4)],21:[(0,.32,.056,4.0),(1,.692,.061,5.5)],
        22:[(1,.46,.033,4.3),(0,.772,.04,6.9)],23:[(1,.318,.037,5.0),(0,.723,.031,5.4)],
        24:[(0,.265,.036,6.1),(1,.723,.027,5.9)],25:[(1,.508,.078,5.2)]
    }.get(c,[]):
        pulse=twitch(at,w)*size
        change[:,ear,0]+=pulse*(2*ear-1)
        change[:,ear,1]-=pulse*.85
    return (change[:,:2]*(strength*env)[:,None,None]).astype('float32')
