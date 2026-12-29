using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Index the embedded poses in place. Read only the compressed frame in use.
sealed class Motion {
    public const int W=192,H=244;
    sealed class Pose {
        public int Top,Foot,Size;
        public long Offset;
        public byte X0,Y0,X1,Y1;
    }
    readonly Pose[][] clips=new Pose[27][];
    readonly Stream source=Assembly.GetExecutingAssembly().GetManifestResourceStream("motion.dat");
    // The assembly resource is memory mapped. Bound each decoder to one
    // record without copying it to an intermediate array on the UI thread.
    sealed class FrameInput:Stream {
        readonly Stream data;
        int left;
        public FrameInput(Stream data){this.data=data;}
        public void Select(Pose frame){data.Position=frame.Offset;left=frame.Size;}
        public override int Read(byte[] dst,int offset,int count){
            if(left==0)return 0;
            int n=data.Read(dst,offset,Math.Min(count,left));
            left-=n;
            return n;
        }
        public override bool CanRead{get{return true;}}
        public override bool CanWrite{get{return false;}}
        public override bool CanSeek{get{return false;}}
        public override long Length{get{throw new NotSupportedException();}}
        public override long Position{get{throw new NotSupportedException();}set{throw new NotSupportedException();}}
        public override void Flush(){}
        public override void SetLength(long length){throw new NotSupportedException();}
        public override long Seek(long offset,SeekOrigin origin){throw new NotSupportedException();}
        public override void Write(byte[] src,int offset,int count){throw new NotSupportedException();}
    }
    readonly FrameInput input;
    readonly double[] floor=new double[576];
    // Subpixel trajectory of the two revolutions. Do not chase the integer
    // alpha bounds of whichever toe happens to be visible in this frame.
    void ReadTrack(){
        int count=clips[0].Length;
        if(count!=floor.Length)throw new InvalidDataException("Spin sample count");
        for(int i=0;i<count;i++){
            double sum=0,weight=0;
            for(int d=-9;d<=9;d++){
                double w=Math.Exp(-d*d/19.0);
                sum+=w*clips[0][(i+count+d)%count].Foot;weight+=w;
            }
            floor[i]=sum/weight;
        }
        double a=239-19.75*.94-floor[0],b=178-floor[288];
        for(int i=0;i<count;i++){
            double x=Math.Min(i,count-i),y=i-288;
            floor[i]+=a*Math.Exp(-x*x/340)+b*Math.Exp(-y*y/340);
        }
    }
    public double FloorAt(double phase){
        double q=(phase-2*Math.Floor(phase*.5))*288;
        int left=(int)q;
        return floor[left%576]+(q-left)*(floor[(left+1)%576]-floor[left%576]);
    }
    readonly byte[] buffer=new byte[W*H*4];
    readonly WriteableBitmap bitmap=new WriteableBitmap(W,H,96,96,PixelFormats.Pbgra32,null);
    readonly Int32Rect rect=new Int32Rect(0,0,W,H);
    Pose previous;
    public bool CriticalQuota;
    bool red;
    // Offline accents use gold on a dark rim. In the critical state change
    // just their warm fill. The cloth has no gold in these two outer strips.
    void TintArrows(){
        for(int y=163;y<236;y++)for(int x=6;x<26;x++)for(int side=0;side<2;side++){
            int i=4*(W*y+(side==0?x:W-1-x));
            int weight=Math.Max(0,buffer[i+1]-buffer[i]);
            if(weight<3)continue;
            buffer[i+1]=(byte)(buffer[i+1]-weight*78/111);
            buffer[i]=(byte)Math.Min(buffer[i+3],buffer[i]+weight*39/111);
        }
    }
    public Motion(){
        input=new FrameInput(source);
        using(var hits=new BinaryReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("stars.dat")))
        using(var r=new BinaryReader(source,System.Text.Encoding.UTF8,true)){
            if(hits.ReadUInt32()!=0x3148534b || r.ReadUInt32()!=0x33544c4b || r.ReadInt32()!=W || r.ReadInt32()!=H || r.ReadInt32()!=clips.Length)
                throw new InvalidDataException("Mismatched Kalton motion cache");
            for(int i=0;i<clips.Length;i++){
                int count=r.ReadInt32();
                if(count<=0 || count!=hits.ReadInt32())throw new InvalidDataException("Star frame count");
                clips[i]=new Pose[count];
                for(int j=0;j<count;j++){
                    var pose=new Pose{Top=r.ReadInt32(),Foot=r.ReadInt32()};
                    pose.Size=r.ReadInt32();pose.Offset=source.Position;
                    if(pose.Size<=0 || pose.Size>source.Length-pose.Offset)throw new InvalidDataException("Invalid pose");
                    pose.X0=hits.ReadByte();pose.Y0=hits.ReadByte();pose.X1=hits.ReadByte();pose.Y1=hits.ReadByte();
                    if(pose.X0>pose.X1 || pose.Y0>pose.Y1 || pose.X1>W || pose.Y1>H)
                        throw new InvalidDataException("Star bounds");
                    source.Seek(pose.Size,SeekOrigin.Current);
                    clips[i][j]=pose;
                }
            }
            if(source.Position!=source.Length || hits.BaseStream.Position!=hits.BaseStream.Length)
                throw new InvalidDataException("Extra data");
            ReadTrack();
        }
    }
    public ImageSource Image {get{return bitmap;}}
    public int Top{get{return previous.Top;}}
    public int Foot{get{return previous.Foot;}}
    public bool HitStar(double x,double y){
        var p=previous;
        return p!=null && p.X1>p.X0 && x>=p.X0-2 && x<p.X1+2 && y>=p.Y0-2 && y<p.Y1+2;
    }
    internal static int PoseIndex(int id,int n,double t,bool fast) {
        // A timestamp obtained by subtracting two stopwatch readings may
        // round a frame boundary just below the integer (e.g. 20.99999999).
        int k=Math.Max(0,Math.Min(n-1,(int)(n*t+1e-8)));
        if(!fast && k!=n-1 && id!=16 && id!=18 && id!=19 && id!=26) {
            int stride=id==0?12:id==7?8:6;
            int sample=k/stride*stride;
            k=id==21 && k>=94?Math.Max(94,sample):sample;
        }
        return k;
    }
    public bool Show(int id,double t,bool fast) {
        int k=PoseIndex(id,clips[id].Length,t,fast);
        var pose=clips[id][k];
        bool tint=id==11 && CriticalQuota;
        if(previous==pose&&red==tint)return false;
        input.Select(pose);
        using(var decoder=new DeflateStream(input,CompressionMode.Decompress,true)){
            int pos=0;
            while(pos<buffer.Length){
                int size=decoder.Read(buffer,pos,buffer.Length-pos);
                if(size<=0)throw new InvalidDataException("Invalid animation frame");
                pos+=size;
            }
        }
        if(tint)TintArrows();
        bitmap.WritePixels(rect,buffer,W*4,0);
        previous=pose;red=tint;
        return true;
    }
}
