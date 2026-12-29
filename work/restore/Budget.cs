using System;
using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Reflection;
class Budget {
    const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
    static object pet;
    static Type kind;
    static object Get(string name){return kind.GetField(name,flags).GetValue(pet);}
    static void Set(string name,object value){kind.GetField(name,flags).SetValue(pet,value);}
    static object Call(string name,params object[] args){return kind.GetMethod(name,flags).Invoke(pet,args);}
    [STAThread] public static void Main(string[] args){
        var app=new Application();
        kind=Assembly.LoadFrom(Path.GetFullPath(args[0])).GetType("Kalton");
        foreach(int key in new[]{0,1,18,21,24,13}){
            pet=Activator.CreateInstance(kind,new object[]{true});
            var stage=(Canvas)Get("stage");
            Set("tasks",key==0||key==24?1:0);
            Set("unread",3);
            if(key==24)Set("focusMode",true);
            var draw=(Action<double>)Delegate.CreateDelegate(typeof(Action<double>),pet,kind.GetMethod("Draw",flags));
            var target=new RenderTargetBitmap(224,416,96,96,PixelFormats.Pbgra32);
            var rgb=new byte[224*416*4];
            int n=args.Length>1?int.Parse(args[1]):2880;
            double[] dt=new double[n],full=new double[n];
            int g0=0,g1=0,g2=0;
            if(key==0){
                object m=Get("motion");
                Console.WriteLine("stream="+m.GetType().GetField("source",flags).GetValue(m).GetType());
            }
            for(int j=-48;j<dt.Length;j++){
                double now=5+j/144.0;
                if(j>=0 && ((key==18&&j%322==0)||(key==21&&j%198==0)))Call("Preview",key,now);
                if(key==13 && j>=0 && j%361==0)Set("pair",now);
                if(j==0){g0=GC.CollectionCount(0);g1=GC.CollectionCount(1);g2=GC.CollectionCount(2);}
                long a=Stopwatch.GetTimestamp();draw(now);long b=Stopwatch.GetTimestamp();
                stage.Measure(new Size(224,416));stage.Arrange(new Rect(0,0,224,416));stage.UpdateLayout();
                target.Clear();target.Render(stage);target.CopyPixels(rgb,224*4,0);long c=Stopwatch.GetTimestamp();
                if(j>=0){dt[j]=(b-a)*1000.0/Stopwatch.Frequency;full[j]=(c-a)*1000.0/Stopwatch.Frequency;}
            }
            g0=GC.CollectionCount(0)-g0;g1=GC.CollectionCount(1)-g1;g2=GC.CollectionCount(2)-g2;
            Array.Sort(dt);Array.Sort(full);
            int a95=(int)Math.Ceiling(n*.95)-1,a99=(int)Math.Ceiling(n*.99)-1;
            Console.WriteLine("clip={0} samples={1} draw_p95/p99/max_ms={2:F3}/{3:F3}/{4:F3} render_copy_p95/p99/max_ms={5:F3}/{6:F3}/{7:F3} >6.94ms={8} GC={9}/{10}/{11}",
                key,n,dt[a95],dt[a99],dt[n-1],full[a95],full[a99],full[n-1],Array.FindAll(full,d=>d>1000.0/144).Length,g0,g1,g2);
        }
        GC.KeepAlive(app);
    }
}
