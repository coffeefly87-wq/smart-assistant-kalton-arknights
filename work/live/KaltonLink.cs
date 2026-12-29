using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

internal static class LinkNames {
#if LINK_TEST
    internal const string Prefix = @"Local\KaltonFollowTest_";
    internal const string Pet = Prefix+"Pet";
#else
    internal const string Prefix = @"Local\KaltonCodexLink_";
    internal const string Pet = @"Local\KaltonCodexLiveV1";
#endif
    internal const string Helper = Prefix+"Watcher";
    internal const string ClosePet = Prefix+"ClosePet";
    internal const string StopHelper = Prefix+"StopHelper";
    internal static string StartupPath {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "KaltonLink.lnk"); }
    }
    internal static bool Running(string name) {
        Mutex m;
        if(!Mutex.TryOpenExisting(name, out m))return false;
        m.Dispose();
        return true;
    }
    internal static bool Signal(string name) {
        EventWaitHandle e;
        if(!EventWaitHandle.TryOpenExisting(name, out e))return false;
        using(e)return e.Set();
    }
}

#if WATCHER
internal static class HostWindow {
    private delegate bool Visitor(IntPtr hwnd,IntPtr param);
    [DllImport("user32.dll",SetLastError=true)] private static extern bool EnumWindows(Visitor visit,IntPtr data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd,uint cmd);
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")] private static extern int Long(IntPtr hwnd,int index);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd,StringBuilder name,int max);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll",ExactSpelling=true,CharSet=CharSet.Unicode)]
    private static extern int GetPackageFamilyName(IntPtr process,ref uint length,StringBuilder result);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    private static extern bool QueryFullProcessImageName(IntPtr process,uint flags,StringBuilder path,ref uint size);
    const string Family="OpenAI.Codex_2p2nqsd0c76g0";
    private static bool OwnedByCodex(IntPtr hwnd){
        uint pid;
        if(GetWindowThreadProcessId(hwnd,out pid)==0 || pid==0)return false;
        IntPtr handle=OpenProcess(0x1000,false,pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if(handle==IntPtr.Zero)return false;
        try{
            var path=new StringBuilder(1024); uint size=(uint)path.Capacity;
            if(!QueryFullProcessImageName(handle,0,path,ref size))return false;
            string file=Path.GetFileName(path.ToString());
#if LINK_TEST
            return file.Equals("KaltonMockHost.exe",StringComparison.OrdinalIgnoreCase);
#else
            if(!file.Equals("ChatGPT.exe",StringComparison.OrdinalIgnoreCase) &&
               !file.Equals("Codex.exe",StringComparison.OrdinalIgnoreCase))return false;
            var family=new StringBuilder(256); uint len=(uint)family.Capacity;
            return GetPackageFamilyName(handle,ref len,family)==0 &&
                string.Equals(family.ToString(),Family,StringComparison.OrdinalIgnoreCase);
#endif
        }finally{CloseHandle(handle);}
    }
    // Minimized windows keep WS_VISIBLE. Hidden tray windows, tools and owned popups do not count.
    private static bool Candidate(IntPtr hwnd,StringBuilder buffer){
        if(!IsWindowVisible(hwnd)||GetWindow(hwnd,4)!=IntPtr.Zero)return false;
        int ext=Long(hwnd,-20);
        if((ext&0x80)!=0 || ((ext&0x40000)==0 && (Long(hwnd,-16)&0x20000)==0))return false;
        if(GetClassName(hwnd,buffer,buffer.Capacity)==0)return false;
#if LINK_TEST
        if(!buffer.ToString().Equals("Static",StringComparison.OrdinalIgnoreCase))return false;
#else
        if(!buffer.ToString().Equals("Chrome_WidgetWin_1",StringComparison.Ordinal))return false;
#endif
        return OwnedByCodex(hwnd);
    }
    private static IntPtr last=IntPtr.Zero;
    internal static bool? Present(){
        var buf=new StringBuilder(128);
        if(last!=IntPtr.Zero && Candidate(last,buf))return true;
        last=IntPtr.Zero;
        bool complete=EnumWindows(delegate(IntPtr h,IntPtr p){
            if(!Candidate(h,buf))return true;
            last=h;return false;
        },IntPtr.Zero);
        if(last!=IntPtr.Zero)return true;
        if(!complete)return null; // Do not infer a close when enumeration failed.
        return false;
    }
}

internal sealed class FollowWindow {
    // An intentional exit is respected until the next actual desktop window session.
    bool started;
    int absent;
    bool closing;
    internal void Tick(bool? host){
        if(!host.HasValue)return;
        if(host.Value){
            absent=0;
            if(started)return;
            if(closing && LinkNames.Running(LinkNames.Pet))return;
            closing=false;
            if(LinkNames.Running(LinkNames.Pet)){started=true;return;}
            string folder=AppDomain.CurrentDomain.BaseDirectory;
            string pet=Path.Combine(folder,"Kalton.exe");
            if(!File.Exists(pet))return;
            try{
                using(var child=Process.Start(new ProcessStartInfo(pet){
                    WorkingDirectory=folder, UseShellExecute=false
                })){started=child!=null;}
            }catch(System.ComponentModel.Win32Exception){started=false;}
            return;
        }
        if(!started)return;
        // Allow brief window recreation during startup, display changes or updates.
        if(++absent<3)return;
        if(LinkNames.Running(LinkNames.Pet)){
            if(!LinkNames.Signal(LinkNames.ClosePet))return;
            closing=true;
        }
        started=false;
    }
    [STAThread] public static int Main(string[] args){
        if(args.Length==1 && args[0]=="--detect")return HostWindow.Present()==true ? 0 : 1;
        if(args.Length!=1 || args[0]!="--watch")return 0;
        bool first;
        using(var single=new Mutex(false,LinkNames.Helper,out first)){
            if(!first)return 0;
            using(var stop=new EventWaitHandle(false,EventResetMode.ManualReset,LinkNames.StopHelper)){
                var state=new FollowWindow();
                do {
#if !LINK_TEST
                    if(!File.Exists(LinkNames.StartupPath))break;
#endif
                    state.Tick(HostWindow.Present());
                }while(!stop.WaitOne(700));
            }
            GC.KeepAlive(single);
        }
        return 0;
    }
}
#else
internal static class LinkSettings {
    private static string HelperPath {
        get {
            string installed=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs","Kalton","KaltonLink.exe");
            if(File.Exists(installed))return installed;
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"KaltonLink.exe");
        }
    }
    internal static bool Enabled {get {return File.Exists(LinkNames.StartupPath);}}
    internal static void Change(bool enable){
        string shortcut=LinkNames.StartupPath;
        string helper=HelperPath;
        string folder=Path.GetDirectoryName(helper);
        if(!enable && !Enabled){LinkNames.Signal(LinkNames.StopHelper);return;}
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
        dynamic link=shell.CreateShortcut(shortcut);
        if(Enabled && !String.Equals((string)link.TargetPath,helper,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("同名启动项指向其他文件，已保留原设置。");
        if(!enable){
            File.Delete(shortcut);
            LinkNames.Signal(LinkNames.StopHelper);
            return;
        }
        if(!File.Exists(helper)||!File.Exists(Path.Combine(folder,"Kalton.exe")))
            throw new FileNotFoundException("请把 Kalton.exe 和 KaltonLink.exe 放在同一个文件夹。");
        link.TargetPath=helper;
        link.Arguments="--watch";
        link.Description="打开Codex时启动卡尔顿，关闭最后一个Codex窗口后退出。";
        link.WorkingDirectory=folder;
        link.Save();
        if(!LinkNames.Running(LinkNames.Helper)){
            using(var child=Process.Start(new ProcessStartInfo(helper,"--watch"){
                WorkingDirectory=folder,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden
            })){ }
        }
    }
}
#endif
