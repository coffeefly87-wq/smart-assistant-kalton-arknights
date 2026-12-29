using System;
using System.Diagnostics;
using System.Threading;
using System.Runtime.InteropServices;
using System.IO;
using System.Collections.Generic;
using System.Windows.Forms;

class MockHost {
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateWindowEx(
        uint style,string klass,string title,uint flags,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr param);
    [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr h,int cmd);
    [DllImport("user32.dll")]static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
    static IntPtr Make(){
        // Hidden until explicitly shown without activation and outside the working desktop.
        var w=CreateWindowEx(0x08000000,"Static","Kalton test",0x80020000,-26000,-26000,420,360,
            IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        if(w==IntPtr.Zero)throw new Exception("Could not create fixture");
        return w;
    }
    static void Pump(int ms){
        Stopwatch watch=Stopwatch.StartNew();
        do{Application.DoEvents();Thread.Sleep(30);}while(watch.ElapsedMilliseconds<ms);
    }
    static int Pet(){
        int id=0;
        foreach(Process proc in Process.GetProcessesByName("Kalton")){
            using(proc){
                try{
                    if(!String.Equals(proc.MainModule.FileName,Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Kalton.exe"),StringComparison.OrdinalIgnoreCase))continue;
                    if(id!=0)throw new Exception("duplicate pets");
                    id=proc.Id;
                }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception e){if(e.NativeErrorCode!=299 && !proc.HasExited)throw;}
            }
        }
        return id;
    }
    static int Check(string label,int expected){
        var watch=Stopwatch.StartNew();int id;
        do {
            Pump(100);id=Pet();
            if(expected<0 ? id>0 : id==expected){
                Console.WriteLine("PASS "+label+" (pet pid "+id+", "+watch.ElapsedMilliseconds+" ms)");
                return id;
            }
        }while(watch.ElapsedMilliseconds<5000);
        throw new Exception(label+" got "+id+" expected "+expected);
    }
    static Process Start(){
        return Process.Start(new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"KaltonLink.exe"),"--watch"){
            UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden});
    }
    static void Signal(string suffix){
        EventWaitHandle evt;
        if(EventWaitHandle.TryOpenExisting(@"Local\KaltonFollowTest_"+suffix,out evt))using(evt)evt.Set();
    }
    static int Main(){
        IntPtr a=Make(),b=Make();
        var p=Start();
        try{
            Pump(1050);Check("host hidden",0);
            ShowWindow(a,4);
            int same=Check("host opened",-1);
            Pump(1100);
            using(var duplicate=Start()){if(!duplicate.WaitForExit(2200)||duplicate.ExitCode!=0)throw new Exception("duplicate helper");}
            Check("single instance",same);
            ShowWindow(a,7);Pump(2550);
            if(!IsIconic(a))throw new Exception("minimize failed");
            Check("minimize keeps pet",same);
            ShowWindow(b,4);ShowWindow(a,0);Pump(2350);Check("remaining window keeps pet",same);
            ShowWindow(b,0);Check("last window hidden stops pet",0);
            ShowWindow(b,4);int reopened=Check("reopen while host process alive",-1);
            Pump(1200);Signal("ClosePet");Check("manual exit",0);
            Pump(2400);Check("no unwanted restart",0);
            ShowWindow(b,0);Pump(2450);ShowWindow(a,4);int final=Check("new host session restarts pet",-1);
            Pump(1250);DestroyWindow(a);a=IntPtr.Zero;Check("last window destroyed",0);
            return 0;
        }catch(Exception err){Console.Error.WriteLine(err);return 1;}
        finally{
            if(a!=IntPtr.Zero)DestroyWindow(a);DestroyWindow(b);
            Signal("StopHelper");p.WaitForExit(3000);p.Dispose();
            Signal("ClosePet");
        }
    }
}
