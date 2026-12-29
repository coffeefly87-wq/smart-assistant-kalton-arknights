using System;
using System.IO;

// Offline position based cloth. Units are source pixels and seconds.
// The chest carries the top row. The flared panels have fixed warp/weft
// lengths, weaker shear diagonals and soft two-step bending constraints.
class Drape {
    const int W=19,H=10,N=W*H;
    struct Link {public int a,b; public double rest,tension;}
    readonly Link[] links=new Link[6*N];
    readonly double[] x=new double[N],y=new double[N],z=new double[N],
        X=new double[N],Y=new double[N],Z=new double[N],vx=new double[N],vy=new double[N],vz=new double[N],
        baseX=new double[N],baseY=new double[N],baseZ=new double[N],
        mass=new double[N],hx=new double[N],hy=new double[N],hz=new double[N];
    int length;
    double maxStretch;
    void Edge(int i,int j,double tension){
        double a=x[i]-x[j],b=y[i]-y[j],c=z[i]-z[j];
        links[length++]=new Link{a=i,b=j,rest=Math.Sqrt(a*a+b*b+c*c),tension=tension};
    }
    Drape(){
        for(int i=0;i<N;i++){
            int r=i/W,c=i%W;
            double u=c/9.0-1,v=r/9.0;
            X[i]=x[i]=(52+20*v)*u;
            Y[i]=y[i]=132+v*(69-18*u*u*u*u);
            Z[i]=z[i]=(1-u*u)*(14+6*v)+v*(12+3.1*Math.Cos(3.3*Math.PI*u+.25));
            mass[i]=r==0?0:1-.12*v;
            if(r==0)continue;
            Edge(i,i-W,.995);
            if(c>0)Edge(i,i-1,.994);
            if(c>0)Edge(i,i-W-1,.29);
            if(c<W-1)Edge(i,i-W+1,.29);
            if(r>1)Edge(i,i-2*W,.14);
            if(c>1)Edge(i,i-2,.105);
        }
    }
    void Step(double dt,double time,double tx,double ty,double turn,double floor,double wind){
        double c=Math.Cos(turn),s=Math.Sin(turn),decay=Math.Exp(-dt*7.8);
        for(int i=0;i<N;i++){
            double v=(i/W)/9.0;
            double rootX=tx+X[i]*c,rootY=ty+X[i]*s;
            hx[i]=x[i];hy[i]=y[i];hz[i]=z[i];
            if(i<W){
                x[i]=rootX;y[i]=Y[i]+rootY;z[i]=Z[i];continue;
            }
            // Gravity, a soft obstacle for the body below the cloth, and
            // forces from relative air velocity (a smooth gust front).
            double gust=wind*(.68+.37*Math.Cos(5.07*time-.011*X[i])+.18*Math.Sin(8.36*time-.022*X[i]));
            double edge=X[i]/72;
            double exposure=1+.57*v*edge*edge;
            double air=198*gust*exposure-vx[i],normal=151*gust*exposure-vz[i];
            double dx=X[i]*c+tx*(1-.76*v)-x[i];
            double dy=Y[i]+floor+(rootY-floor)*(1-v*.68)-y[i];
            double dz=Z[i]-z[i];
            double stiffness=148-101*v;
            double ax=stiffness*dx+2.95*air;
            double ay=1480+stiffness*dy-1.9*vy[i]-.009*normal*Math.Abs(normal)*v
                -.014*Math.Max(0,edge*air)*Math.Abs(air)*v;
            double az=stiffness*dz+4.8*normal+Math.Max(0,dz-1.0)*880;
            vx[i]=vx[i]*decay+dt*ax;
            vy[i]=vy[i]*decay+dt*ay;
            vz[i]=vz[i]*decay+dt*az;
            x[i]+=dt*vx[i];y[i]+=dt*vy[i];z[i]+=dt*vz[i];
        }
        // Alternate sweep directions to avoid a left-right solver bias.
        for(int pass=0;pass<19;pass++){
            for(int k=0;k<length;k++){
                Link link=links[(pass&1)==0?k:length-1-k];
                int i=link.a,j=link.b;
                double a=x[i]-x[j],b=y[i]-y[j],d=z[i]-z[j];
                double len=Math.Sqrt(a*a+b*b+d*d+1e-15);
                double q=link.tension*(1-link.rest/len)/(mass[i]+mass[j]);
                double r=mass[i]*q,t=mass[j]*q;
                x[i]-=a*r;y[i]-=b*r;z[i]-=d*r;
                x[j]+=a*t;y[j]+=b*t;z[j]+=d*t;
            }
        }
        for(int i=W;i<N;i++){
            vx[i]=(x[i]-hx[i])/dt;vy[i]=(y[i]-hy[i])/dt;vz[i]=(z[i]-hz[i])/dt;
        }
    }
    void Save(BinaryWriter output){
        for(int k=0;k<length;k++){
            Link link=links[k];if(link.tension<.99)continue;
            int i=link.a,j=link.b;
            double a=x[i]-x[j],b=y[i]-y[j],d=z[i]-z[j];
            maxStretch=Math.Max(maxStretch,Math.Abs(Math.Sqrt(a*a+b*b+d*d)/link.rest-1));
        }
        for(int i=0;i<N;i++){
            output.Write((float)(x[i]-baseX[i]));output.Write((float)(y[i]-baseY[i]));
            output.Write((float)(z[i]-baseZ[i]));
        }
    }
    static void Main(){
        using(var input=new BinaryReader(Console.OpenStandardInput()))
        using(var output=new BinaryWriter(Console.OpenStandardOutput())){
            int n=input.ReadInt32(),cycles=input.ReadInt32();
            double dt=input.ReadDouble();
            var drive=new double[n,5];
            for(int j=0;j<n;j++)for(int k=0;k<5;k++)drive[j,k]=input.ReadSingle();
            var model=new Drape();
            int steps=Math.Max(3,(int)Math.Ceiling(dt*456));
            for(int i=0;i<340;i++)model.Step(dt/steps,0,0,0,0,0,0);
            Array.Copy(model.x,model.baseX,N);Array.Copy(model.y,model.baseY,N);Array.Copy(model.z,model.baseZ,N);
            // A clip can start at the bottom of a breath or in the middle
            // of a stroke. Establish that rest state before sampling.
            if(Math.Abs(drive[0,1])+Math.Abs(drive[0,0])>.001)
                for(int i=0;i<215;i++)
                    model.Step(dt/steps,0,drive[0,0],drive[0,1],drive[0,2],drive[0,3],0);
            var v=new double[5];
            for(int p=0;p<cycles;p++)for(int j=0;j<n;j++){
                int last=j==0?(p>0?n-1:0):j-1;
                for(int i=1;i<=steps;i++){
                    double u=(double)i/steps;
                    for(int k=0;k<5;k++)v[k]=(1-u)*drive[last,k]+u*drive[j,k];
                    model.Step(dt/steps,(j+u-1)*dt,v[0],v[1],v[2],v[3],v[4]);
                }
                if(p==cycles-1)model.Save(output);
            }
            output.Write(model.maxStretch);
        }
    }
}
