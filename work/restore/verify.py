from turn import *
import io
def decode(file):
    f=io.BytesIO(file)
    def n():return struct.unpack('<i',f.read(4))[0]
    assert f.read(4)==b'KLT3' and n()==W and n()==H
    for c in range(n()):
        clip=[]
        for k in range(n()):
            top,foot=n(),n()
            im=np.frombuffer(zlib.decompress(f.read(n()),-15),'uint8').reshape(H,W,4)[:,:,[2,1,0,3]]
            assert np.nonzero(im[:,:,3])[0].min()==top
            assert np.nonzero(im[:,:,3])[0].max()==foot
            assert (im[:,:,:3]<=im[:,:,3:4]).all()
            clip.append(im)
        yield clip
    assert f.read()==b''
if __name__=='__main__':
    data=(here.parent/'live/motion.dat').read_bytes()
    turn=(here/'turn.bin').read_bytes()
    assert data[16:16+len(turn)]==turn
    hits=io.BytesIO((here.parent/'live/stars.dat').read_bytes())
    assert hits.read(4)==b'KSH1'
    total=0
    for c,clip in enumerate(decode(data)):
        assert struct.unpack('<i',hits.read(4))[0]==len(clip)
        boxes=np.frombuffer(hits.read(4*len(clip)),np.uint8).reshape(-1,4)
        live=boxes[:,2]>0
        assert bool(live.any())==(c in (4,20,21,25,26))
        assert not boxes[~live].any()
        assert (boxes[live,:2]<boxes[live,2:]).all() and (boxes[live,2:]<=[W,H]).all()
        total+=len(clip)
        if c==1:sleep=clip[-1]
        if c==2:neutral=clip[0]
        if c in (3,4,5,6,8,9,10,11,13,14,20,21,24,25):
            assert np.array_equal(clip[0],neutral) and np.array_equal(clip[-1],neutral)
        if c in (12,22,23):
            assert np.array_equal(clip[0],sleep) and np.array_equal(clip[-1],sleep)
        if c==15:assert np.array_equal(clip[0],neutral) and np.array_equal(clip[-1],sleep)
        if c==18:rub=clip[len(clip)//2]
        if c==19:assert np.array_equal(clip[0],neutral) and np.array_equal(clip[-1],rub)
        if c==21:touchdown,star=clip[94],boxes[94]
        if c==26:
            assert np.array_equal(clip[0],touchdown) and np.array_equal(clip[-1],neutral)
            assert np.array_equal(boxes[0],star) and not live[-1]
        holes=[];parts=[];stats=[];diffs=[]
        for i,q in enumerate(clip):
            m=(q[:,:,3]>=128).astype('uint8')
            n,l,s,_=cv.connectedComponentsWithStats(m)
            if n>2:parts.append((i,int(s[1:,4].sum()-max(s[1:,4]))))
            n,l,s,_=cv.connectedComponentsWithStats(1-m)
            if n>2:holes.append((i,int(s[2:,4].sum())))
            x,y,w,h=cv.boundingRect(m)
            stats.append((x,y,w,h,y+h))
            diffs.append(cv.absdiff(q,clip[i-1]).mean())
        st=np.array(stats)
        print('clip',c,len(clip),'unique',len(set(zlib.crc32(a.tobytes()) for a in clip)),'min/max',st.min(0),st.max(0))
        print('islands',len(parts),parts[:8],'holes',len(holes),holes[:8],'diff start/median/peak/index',round(diffs[0],3),round(np.median(diffs),3),round(max(diffs[1:]),3),np.argmax(diffs[1:])+1)
        if c==0:
            print('bob ratio',np.ptp(st[:,4])/np.median(st[:,3]))
            board([(clip[i*12],i) for i in [0,6,11,15,18,22,30,37,40,46]],'keys.png',5)
        if c==2:
            print('nod press, expand',1-min(st[:,3])/st[0,3],max(st[:,2])/st[0,2]-1)
    assert not hits.read()
    print('Spin, pose joins and star bounds verified for',total,'poses')
