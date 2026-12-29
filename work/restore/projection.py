"""Sample inverse field orientation and projected length at garment pixels."""
import sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
import bake
from bake import np,cv,drape,scale
def projected(id,t):
    result={}
    old=drape.field
    def check(g,h,m,e):
        q=old(g,h,m,e)
        grid=bake.uv.copy()
        grid[:,:,1]-=19.75
        grid[:,:,0]+=1.5
        final=grid+cv.resize(q-g,(bake.W,bake.H),interpolation=cv.INTER_CUBIC)
        x,y=final[:,:,0],final[:,:,1]
        vx,ux=np.gradient(x,1./scale)
        vy,uy=np.gradient(y,1./scale)
        det=ux*vy-vx*uy
        norm=ux**2+vx**2+uy**2+vy**2
        large=np.sqrt(.5*(norm+np.sqrt(np.maximum(0,norm**2-4*det**2))))
        stretch=large/np.maximum(.00001,det)
        mask=cv.remap(bake.skin[:,:,3],final+12,None,cv.INTER_LINEAR)>1.
        for region,zone in [('ears',y<91),('neck',(y>=115)&(y<148)),('skirt',y>=148)]:
            area=mask&zone
            if not area.any():continue
            result[region]=[float(det[area].min()),float(stretch[area].max()),float(np.percentile(stretch[area],99)),float(np.mean(stretch[area]>1.35))]
        return q
    drape.field=check
    try:bake.rig(id,t)
    finally:drape.field=old
    return result
if __name__=='__main__':
    bake.express.load_turn()
    for id in [2,3,5,6,8,10,18,19,20,21,22,23,24,26]:
        data={}
        for t in np.linspace(0,1,25):
            for key,row in projected(id,t).items():data.setdefault(key,[]).append(row)
        for key,ds in data.items():
            d=np.array(ds)
            print(id,key,'minDet %.4f peak %.3f p99max %.3f pctAbove35 %.2f'%(d[:,0].min(),d[:,1].max(),d[:,2].max(),d[:,3].max()*100),flush=True)
