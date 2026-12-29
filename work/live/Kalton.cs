using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Input;
using System.Reflection;
using System.Globalization;
using Path=System.IO.Path;

// The reader retains just the file offset, event time and activity state.
sealed class Limits {
    public DateTime Time;
    public double Five=-1,Week=-1;
    public long Reset5,Reset7;
    public static long Unix {get{return (long)(DateTime.UtcNow-new DateTime(1970,1,1)).TotalSeconds;}}
    public static Limits Read(string header){
        if(header.IndexOf("\"limit_id\":\"codex\"",StringComparison.Ordinal)<0)return null;
        DateTime t;
        if(!DateTime.TryParse(header.Split('"')[3],CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out t))return null;
        var a=new Limits{Time=t};
        foreach(Match m in Regex.Matches(header,@"""(?:primary|secondary)"":\{([^}]+)\}")){
            var s=m.Groups[1].Value;
            double used;long reset;int duration;
            if(!double.TryParse(Regex.Match(s,@"""used_percent"":([0-9.]+)").Groups[1].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out used)) continue;
            if(!int.TryParse(Regex.Match(s,@"""window_minutes"":([0-9]+)").Groups[1].Value,out duration))continue;
            long.TryParse(Regex.Match(s,@"""resets_at"":([0-9]+)").Groups[1].Value,out reset);
            double value=Math.Max(0,Math.Min(100,100-used));
            if(duration==300){a.Five=value;a.Reset5=reset;}
            if(duration==10080){a.Week=value;a.Reset7=reset;}
        }
        return a;
    }
    public double Remaining(bool week){
        long reset=week?Reset7:Reset5;
        return reset>0&&reset<=Unix?-1:(week?Week:Five);
    }
}
sealed class Meter {
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_open_v2(byte[] path,out IntPtr db,int flags,IntPtr vfs);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_prepare16_v2(IntPtr db,[MarshalAs(UnmanagedType.LPWStr)]string sql,int bytes,out IntPtr statement,IntPtr tail);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_step(IntPtr s);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern IntPtr sqlite3_column_text16(IntPtr s,int col);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_column_int(IntPtr s,int col);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_finalize(IntPtr s);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_close(IntPtr db);
    public static string Home=Environment.GetEnvironmentVariable("CODEX_HOME")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
    Dictionary<string,CursorState> cursors=new Dictionary<string,CursorState>(StringComparer.OrdinalIgnoreCase);
    public int Tasks,Unread,Completed; public Limits Quota=new Limits();
    public List<PetThread> Stars=new List<PetThread>(),Waiting=new List<PetThread>(),Failures=new List<PetThread>();
    public PetThread CompletedThread;
    DateTime start=DateTime.UtcNow;
    static string Text(IntPtr stmt,int col){return Marshal.PtrToStringUni(sqlite3_column_text16(stmt,col))??"";}
    public void Poll(){
        string path=Path.Combine(Home,"state_5.sqlite");
        const string query=@"SELECT t.rollout_path, r.first_unread_turn IS NOT NULL, t.updated_at, t.id,
        substr(COALESCE(NULLIF(t.name,''),NULLIF(t.title,''),'未命名会话'),1,72)
        FROM threads t LEFT JOIN thread_read_receipts r ON t.id=r.thread_id
        WHERE t.archived=0 AND t.originator='Codex Desktop' AND t.thread_source='user'
        AND t.creator_account_id IS (SELECT creator_account_id FROM threads WHERE originator='Codex Desktop' AND thread_source='user' ORDER BY updated_at_ms DESC LIMIT 1) ORDER BY t.updated_at_ms DESC,t.id";
        IntPtr db=IntPtr.Zero,stmt=IntPtr.Zero;
        var list=new List<PetThread>();var now=DateTime.UtcNow;
        int running=0,completed=0;
        try {
            if(sqlite3_open_v2(Encoding.UTF8.GetBytes(path+"\0"),out db,1,IntPtr.Zero)!=0) throw new Exception("数据库未就绪");
            if(sqlite3_prepare16_v2(db,query,-1,out stmt,IntPtr.Zero)!=0)throw new Exception("本地状态结构已变化");
            int rc;
            while((rc=sqlite3_step(stmt))==100){
                var info=new PetThread{Id=Text(stmt,3),Title=Regex.Replace(Text(stmt,4),@"\s+"," ").Trim(),
                    Unread=sqlite3_column_int(stmt,1)!=0,Updated=sqlite3_column_int(stmt,2)};
                list.Add(info);
                string p=Text(stmt,0);
                if(p.Length==0)continue;
                if(p.StartsWith(@"\\?\"))p=p.Substring(4); if(!Path.IsPathRooted(p))continue; p=Path.GetFullPath(p);
                if(!p.StartsWith(Path.GetFullPath(Path.Combine(Home,"sessions"))+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase) || !p.EndsWith(".jsonl",StringComparison.OrdinalIgnoreCase))continue;
                if(info.Updated>Limits.Unix-172800||cursors.ContainsKey(p)){info.Path=p;info.Recent=true;}
            }
            if(rc!=101)throw new Exception("等待状态更新");
        } finally { if(stmt!=IntPtr.Zero)sqlite3_finalize(stmt); if(db!=IntPtr.Zero)sqlite3_close(db); }
        var latest=new Limits();PetThread last=null;DateTime when=DateTime.MinValue;
        foreach(var item in list){
            if(!item.Recent)continue;
            string p=item.Path;
            CursorState c;
            bool known=cursors.TryGetValue(p,out c);
            if(!known)cursors[p]=c=new CursorState();
            int before=c.Done;
            try{c.Update(p);c.ReadNotice(item.Id,now);}catch(IOException){continue;}catch(UnauthorizedAccessException){continue;}
            if(c.Last!=null&&c.Last.Time>latest.Time)latest=c.Last;
            if(c.Done>before&&(known||c.FinishedAt>=start)&&c.FailedAt==DateTime.MinValue){
                completed+=known?c.Done-before:1;
                if(c.FinishedAt>when){last=item;when=c.FinishedAt;}
            }
            if(c.Active&&c.Seen>now.AddHours(-24)){
                if(c.WaitingAt!=DateTime.MinValue)item.WaitingAt=c.WaitingAt;else running++;
            }
            if(c.FailedAt>now.AddMinutes(-15))item.FailedAt=c.FailedAt;
        }
        Stars=list.Where(i=>i.Unread).ToList();
        Waiting=list.Where(i=>i.WaitingAt!=DateTime.MinValue).OrderByDescending(i=>i.WaitingAt).ToList();
        Failures=list.Where(i=>i.FailedAt!=DateTime.MinValue).OrderByDescending(i=>i.FailedAt).ToList();
        CompletedThread=last;Quota=latest;Tasks=running;Unread=Stars.Count;Completed=completed;
    }
    public static double Speed(int tasks){return tasks<=0?0:0.54+1.72*(tasks-1)/(tasks+3.0);}
}
sealed partial class Kalton : Window {
    readonly Border[] fills=new Border[2];
    readonly TextBlock[] percents=new TextBlock[2];
    Border gauge;
    Canvas board;
    readonly StackPanel[] lines=new StackPanel[2];
    readonly Motion motion=new Motion();
    bool highRate=true;
    int callbacks,swaps;
    double testStart=0;
    string measureFile;
    double[] renderGaps,drawTimes;
    double measuredAt,previousFrame;
    int measuredFrames;
    readonly int[] collections=new int[3];
    TimeSpan lastRender=TimeSpan.MinValue;
    readonly MenuItem fpsInfo=new MenuItem{IsEnabled=false, Header="正在测量动画帧率"};
    public void Measure(string path){
        measureFile=path;
        renderGaps=new double[16384];drawTimes=new double[renderGaps.Length];
    }
    void RecordFrame(double now){
        if(measuredAt==0){
            measuredAt=previousFrame=now;
            for(int i=0;i<3;i++)collections[i]=GC.CollectionCount(i);
            return;
        }
        drawTimes[measuredFrames]=(Now-now)*1000;
        renderGaps[measuredFrames++]=(now-previousFrame)*1000;previousFrame=now;
        if(now-measuredAt<30 && measuredFrames<renderGaps.Length)return;
        int count=measuredFrames,idx=(int)Math.Ceiling(.99*count)-1;
        int g0=GC.CollectionCount(0)-collections[0],g1=GC.CollectionCount(1)-collections[1],g2=GC.CollectionCount(2)-collections[2];
        Array.Sort(renderGaps,0,count);Array.Sort(drawTimes,0,count);
        string stats=String.Format(CultureInfo.InvariantCulture,
            "WPF {0} intervals in {1:F2}s mean_fps={2:F2} gap_p99_ms={3:F3} gap_max_ms={4:F3} draw_p99_ms={5:F3} draw_max_ms={6:F3} GC={7}/{8}/{9}",
            count,now-measuredAt,count/(now-measuredAt),renderGaps[idx],renderGaps[count-1],drawTimes[idx],drawTimes[count-1],g0,g1,g2);
        try{File.AppendAllText(measureFile,stats+Environment.NewLine);}catch(IOException){}catch(UnauthorizedAccessException){}
        measureFile=null;renderGaps=drawTimes=null;
    }
    void OnRender(object sender,EventArgs args){
        var rt=((RenderingEventArgs)args).RenderingTime;
        if(rt==lastRender)return;
        lastRender=rt;
        double now=Now;
        Draw(now);
        if(now<1.0){testStart=now;callbacks=swaps=0;return;}
        if(measureFile!=null)RecordFrame(now);
        callbacks++;
        double t=now-testStart;
        if(t<3.0)return;
        string value=String.Format("刷新 {0:0} 帧/秒　动作 {1:0} 帧/秒",callbacks/t,swaps/t);
        fpsInfo.Header=value;
        if(measureFile!=null){
            try{File.AppendAllText(measureFile,value+"  "+t.ToString("0.00")+"s"+Environment.NewLine);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        testStart=now;callbacks=swaps=0;
    }

    static SolidColorBrush Ink(string hex){return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));}
    void InitGauge(){
        board=new Canvas{Width=218,Height=36};
        gauge=new Border{CornerRadius=new CornerRadius(16),Background=Ink("#F4272933"),Child=board};
        Canvas.SetLeft(gauge,3);Canvas.SetTop(gauge,312);scene.Children.Add(gauge);
        for(int i=0;i<2;i++){
            var row=lines[i]=new StackPanel{Orientation=Orientation.Horizontal,Width=210,Height=24};
            board.Children.Add(row); Canvas.SetLeft(row,10);Canvas.SetTop(row,5);
            var lab=new TextBlock{Text=i==0?"5小时":"每周",FontSize=15,FontWeight=FontWeights.Medium,FontFamily=new FontFamily("Microsoft YaHei UI"),Foreground=Ink("#F4F6FD")};
            lab.Width=50; lab.VerticalAlignment=VerticalAlignment.Center;row.Children.Add(lab);
            var track=new Border{Width=89,Height=8,CornerRadius=new CornerRadius(4),Background=Ink("#555864")};
            var bars=new Grid{Width=89,Height=8,VerticalAlignment=VerticalAlignment.Center};bars.Children.Add(track);row.Children.Add(bars);
            var fill=fills[i]=new Border{Width=0,Height=8,CornerRadius=new CornerRadius(4),Background=Ink(i==0?"#8BE6CD":"#B7B5FF")};
            fill.HorizontalAlignment=HorizontalAlignment.Left;bars.Children.Add(fill);
            var pct=percents[i]=new TextBlock{Width=54,TextAlignment=TextAlignment.Right,FontSize=15,FontWeight=FontWeights.Medium,Foreground=Brushes.White,Text="—",FontFamily=new FontFamily("Microsoft YaHei UI")};
            pct.Width=57;pct.VerticalAlignment=VerticalAlignment.Center;row.Children.Add(pct);
            row.Visibility=i==0?Visibility.Collapsed:Visibility.Visible;
        }
    }
    void UpdateGauge(){
        var source=meter.Quota;
        int rows=0;
        for(int i=0;i<2;i++){
            bool present=i==0?source.Five>=0:source.Week>=0||source.Five<0;
            lines[i].Visibility=present?Visibility.Visible:Visibility.Collapsed;
            if(present)Canvas.SetTop(lines[i],5+25*rows++);
        }
        board.Height=11+25*rows;
        gauge.CornerRadius=new CornerRadius(rows==1?13:16);
        string tip="Codex 剩余额度";
        for(int i=0;i<2;i++){
            double left=source.Remaining(i==1);
            long reset=i==0?source.Reset5:source.Reset7;
            bool expired=reset>0&&reset<=Limits.Unix;
            fills[i].Width=left<0?0:left*0.89;
            percents[i].Text=left<0?(expired?"待更新":"未提供"):left.ToString("0.#")+"%";
            int level=Severity(left);
            string color=level==2?"#FF7476":level==1?"#FFD46C":(i==0?"#8BE6CD":"#B7B5FF");
            fills[i].Background=Ink(color);percents[i].Foreground=Ink(left<0?"#BDC1CE":level==0?"#FFFFFF":color);
            CheckLevel(i,level,reset);
            if(left>=0&&reset>0)tip+="\n"+(i==0?"5小时":"周额度")+"重置于 "+new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(reset).ToLocalTime().ToString("M月d日 HH:mm");
        }
        if(source.Time!=DateTime.MinValue)tip+="\n上次上报 "+source.Time.ToLocalTime().ToString("M月d日 HH:mm");
        if((string)gauge.ToolTip!=tip)gauge.ToolTip=tip;
    }
    readonly Meter meter=new Meter();
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly Image main=new Image();
    readonly Canvas scene=new Canvas{Width=224,Height=376};
    readonly List<TextBlock> stars=new List<TextBlock>();
    readonly TextBlock more=new TextBlock{Foreground=Brushes.White,Background=new SolidColorBrush(Color.FromRgb(51,50,61)),Padding=new Thickness(4,1,4,1),FontSize=15};
    readonly MenuItem status=new MenuItem{IsEnabled=false};
    readonly TranslateTransform floating=new TranslateTransform();
    readonly ScaleTransform touch=new ScaleTransform(1,1,95.5,239);
    readonly Random chance=new Random();
    const double HeartDuration=1.625, MaxLead=1.45;
    double heart=-10,spinStart=-10,settleAt=-10,arrival=0,destination=0,look=0;
    bool turning=false;
    double Ready(double at){
        if(turning)return at+PlanLength(phase,turnRate);
        if(settleAt+settleLength>at)return settleAt+settleLength;
        if(exitAt+exitLength>at)return exitAt+exitLength;
        return at+ExitDuration(at);
    }
    void Heart(){heart=Ready(Now);pair=sway=jump=peek=-10;}
    void Pair(){pair=Ready(Now);heart=sway=jump=peek=-10;}
    void SingleTap(){
        int choice=chance.Next(4);
        if(choice==0)Heart();
        else if(choice==1)Pair();
        else {jump=Ready(Now);heart=pair=sway=peek=-10;}
    }
    int tasks=0,unread=-1,gesture=-1;
    double prev=0,phase=0,burst=-10,sway=-10,manualUntil=-1,turnRate;
    double pressedAt=-10,releasedAt=-10,dragAt=-10,nodRelease=-10,nodFrom,nodTime,pressBase;
    void ReleaseNod(double now){
        releasedAt=Math.Min(releasedAt,now);
        if(!moved||dragAt<0||now-dragAt<.045)return;
        nodFrom=Wrap((now-dragAt)/.48,1);
        nodRelease=now;
        nodTime=Math.Min(.275,.51*(1-nodFrom));
    }
    const double PressDepth=.015;
    void PressFeedback(double now){
        double age=now-pressedAt;
        // Respond on contact even if the spin is still settling. Anchor the
        // pressure at the toes so a tap never shifts the desktop position.
        double up=Math.Max(pressedAt+.054,releasedAt);
        double amount=(pressBase+(1-pressBase)*Ease(age/.065))*(1-Ease((now-up)/.138));
        if(amount==0&&touch.ScaleY==1)return;
        touch.CenterY=motion.Foot;
        // An isotropic contact response leaves all cloth lengths in proportion.
        touch.ScaleX=touch.ScaleY=1-PressDepth*amount;
    }
    bool busy=false,dragging=false; double held=0,jump=-10,peek=-10; bool follow=true;
    string problem="";
    static MenuItem Item(string label,Action fn){var it=new MenuItem{Header=label};it.Click+=delegate{fn();};return it;}
    Point grab;bool moved;
    double Now{get{return clock.Elapsed.TotalSeconds;}}
    public Kalton(bool sampling=false){
        Title="卡尔顿 · Codex";WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=null;
        Topmost=true;ShowInTaskbar=false;ShowActivated=false;ResizeMode=ResizeMode.NoResize;
        Width=168;Height=312;
        Left=SystemParameters.WorkArea.Right-Width-26;Top=SystemParameters.WorkArea.Bottom-Height-18;
#if LINK_TEST
        Left=-24000; Top=-24000;Topmost=false;
#endif
        InitStage();
        Content=new Viewbox{Child=stage};
        main.Width=Motion.W;main.Height=Motion.H;Canvas.SetLeft(main,16);Canvas.SetTop(main,61);
        var placement=new TransformGroup();
        placement.Children.Add(touch);placement.Children.Add(floating);
        main.RenderTransform=placement;main.Source=motion.Image;scene.Children.Add(main);
        scene.Children.Add(more);Canvas.SetLeft(more,177);Canvas.SetTop(more,6);
        for(int i=0;i<12;i++){
            var t=new TextBlock{Text="✧",FontFamily=new FontFamily("Segoe UI Symbol"),FontSize=31,FontWeight=FontWeights.Bold,Foreground=new SolidColorBrush(Color.FromRgb(44,42,49)),Effect=new System.Windows.Media.Effects.DropShadowEffect{Color=Colors.White,Opacity=1,BlurRadius=3,ShadowDepth=0},RenderTransformOrigin=new Point(0.5,0.5)};
            t.RenderTransform=new ScaleTransform(1,1);stars.Add(t);scene.Children.Add(t);
        }
        BindTargets();InitGauge();var menu=new ContextMenu();menu.Items.Add(status);menu.Items.Add(fpsInfo);menu.Items.Add(new Separator());
        SetupCompanion(menu,sampling);
        menu.Items.Add(Item("预览睡觉、点头、加速和星星",delegate{StopRub();CancelAward();previewClip=0;manualUntil=Now+10;}));
        menu.Items.Add(Item("恢复实时联动",delegate{StopRub();manualUntil=-1;previewClip=0;pair=heart=sway=jump=peek=-10;}));
        menu.Items.Add(Item("显示或隐藏额度",delegate{gauge.Visibility=gauge.Visibility==Visibility.Visible?Visibility.Hidden:Visibility.Visible;}));
        SetupAlerts(menu);
        menu.Items.Add(Item("双人转转转",delegate{BeginPreview();Pair();}));
        menu.Items.Add(Item("预览爱心",delegate{BeginPreview();Heart();}));
        menu.Items.Add(Item("逗一下 · 歪头",delegate{BeginPreview();peek=Ready(Now);heart=pair=sway=jump=-10;}));
        menu.Items.Add(Item("切换鼠标唤醒",delegate{follow=!follow;}));
        menu.Items.Add(Item("切换大小",delegate{double bottom=Top+Height;Width=Width==168?224:Width==224?128:168;Height=Width*416/224;Top=bottom-Height;}));
        var smooth=new MenuItem{Header="高帧率动画",IsCheckable=true,IsChecked=true};
        smooth.Click+=delegate{highRate=smooth.IsChecked;};
        menu.Items.Add(smooth);
        menu.Items.Add(Item("切换置顶",delegate{Topmost=!Topmost;}));
        menu.Items.Add(new Separator());
        var sync=new MenuItem{Header="随Codex启动和退出",IsCheckable=true,IsChecked=LinkSettings.Enabled};
        menu.Opened+=delegate{sync.IsChecked=LinkSettings.Enabled;};
        sync.Click+=delegate{
            try{LinkSettings.Change(sync.IsChecked);}
            catch(Exception ex){MessageBox.Show(this,ex.Message,"卡尔顿",MessageBoxButton.OK,MessageBoxImage.Warning);}
            sync.IsChecked=LinkSettings.Enabled;
        };
        menu.Items.Add(sync);
        menu.Items.Add(Item("退出卡尔顿",delegate{Close();}));
        ContextMenu=menu;
        MouseLeftButtonDown+=delegate(object o,MouseButtonEventArgs e){
            if(e.Handled)return;
            StopRub();Active(Now);previewClip=0;
            // The star handles its own clicks first. An intentional body tap
            // can take over a celebration once the current hop has landed.
            if(Reward(gesture))CancelAward();
            pressBase=Math.Max(0,Math.Min(1,(1-touch.ScaleY)/PressDepth));
            pressedAt=Now;releasedAt=pressedAt+.095;nodRelease=-10;
            if(e.ClickCount==2){sway=Ready(Now);jump=pair=heart=peek=-10;return;}
            held=pressedAt;dragAt=-10;moved=false;dragging=true;grab=e.GetPosition(this);CaptureMouse();Draw(held);};
        MouseMove+=delegate(object o,MouseEventArgs e){
            var headPoint=e.GetPosition(scene);
            TrackHead(Now,headPoint.X-16,headPoint.Y-61-(lastBody-239),
                !dragging && e.LeftButton==MouseButtonState.Released &&
                e.RightButton==MouseButtonState.Released && main.IsMouseOver && !menu.IsOpen);
            if(!dragging || e.LeftButton!=MouseButtonState.Pressed)return;
            var p=e.GetPosition(this);
            if(!moved && Math.Abs(p.X-grab.X)+Math.Abs(p.Y-grab.Y)>2){
                moved=true;dragAt=Ready(Now)+(Sleeping(gesture)||gesture==7?Wake:0);
                jump=sway=peek=heart=pair=-10;
                releasedAt=Math.Min(releasedAt,Now);
            }
            Left+=p.X-grab.X;Top+=p.Y-grab.Y;
        };
        MouseLeftButtonUp+=delegate(object o,MouseButtonEventArgs e){
            if(!dragging)return;
            ReleaseNod(Now);dragging=false;ReleaseMouseCapture();
            if(!moved && Now-held<0.4)SingleTap();
        };
        LostMouseCapture+=delegate{if(dragging)ReleaseNod(Now);dragging=false;};
        SetStats(0,0,false);
        var check=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(850)};
        check.Tick+=delegate{Poll();};if(!sampling){check.Start();Poll();}
        if(!sampling){
            Loaded+=delegate{CompositionTarget.Rendering+=OnRender;};
            Closed+=delegate{CompositionTarget.Rendering-=OnRender;check.Stop();};
        }
        Draw(0);
    }
    void Poll(){
        if(busy)return;
        busy=true;
        ThreadPool.QueueUserWorkItem(delegate{
            string error="";
            try{meter.Poll();}catch(Exception ex){error=ex.Message;}
            if(Dispatcher.HasShutdownStarted)return;
            Dispatcher.BeginInvoke(new Action(delegate{
                busy=false;problem=error;
                if(problem==""){ApplySnapshot();}
                else {ClearTargets();status.Header="暂时无法读取任务状态";foreach(var t in percents)t.Text="待更新";foreach(var b in fills)b.Width=0;}
            }));
        });
    }
    void SetStats(int n,int u,bool done){
        tasks=n;if(done)Success(Now,Math.Max(1,meter.Completed));unread=u;
        status.Header=String.Format("正在运行 {0} 项　未读 {1} 项",n,u);
    }
    static double Ease(double t){t=Math.Max(0,Math.Min(t,1));return t*t*(3-2*t);}
    static double Wrap(double t,double period){return t-Math.Floor(t/period)*period;}
    const double Wake=.116,Doze=.158;
    double restAt,restStep=1,wakeStep=1,wakeAt=-10,dozeAt=-10,closed=1,wakeClosed=1,dreamJoin=-10;
    double gazeStart=-10,gazeAmount,releaseAmount,centerSince=-10;
    bool releaseGaze;
    double CenterPose(double now){
        // Wait for the eyes to reopen or the gaze to recenter exactly once.
        if(centerSince<0)centerSince=now+(Sleeping(gesture)||gesture==7?Wake:0);
        return Math.Min(.425,Math.Max(0,now-centerSince)/.91);
    }
    int GazePose(double amount,ref double step){
        int radius=(int)Math.Round(amount*14);
        if(radius==0){step=0;return 15;}
        if(radius>=14){step=look;return 7;}
        int ray=(int)Math.Round(look*32)%32;
        step=(ray*13+radius-.5)/416.0;return 16;
    }
    // Keep the event timeline (and hit targets) independent of the two short
    // eyelid transitions. Never crossfade two rendered faces.
    int DisplayPose(double now,int clip,ref double step){
        if(clip!=gesture){
            wakeAt=dreamJoin=-10;releaseGaze=false;
            if(clip==7){gazeStart=now+(Sleeping(gesture)?Wake:0);gazeAmount=0;}
            if(clip==1){
                bool asleep=Sleeping(gesture) || gesture<0;
                dozeAt=asleep?-10:now+(gesture==7?Wake:0);
                restAt=asleep?now:dozeAt+Doze;
            }
            if(Sleeping(clip) && clip!=1 && !Sleeping(gesture))
                dreamJoin=now+(gesture==7?Wake:0);
            if(gesture==7){
                releaseAmount=gazeAmount;releaseGaze=true;wakeAt=now;
            }else if(Sleeping(gesture) && !Sleeping(clip) && clip!=14){
                wakeAt=now;wakeStep=gesture==1?restStep:1;wakeClosed=gesture==1?closed:1;
            }
        }
        if(releaseGaze && now-wakeAt<Wake)
            return GazePose(releaseAmount*(1-Ease((now-wakeAt)/Wake)),ref step);
        if(dreamJoin>=0 && now-dreamJoin<Doze){step=Math.Max(0,(now-dreamJoin)/Doze);return 15;}
        if(clip==1){
            restStep=Math.Abs(1-Wrap(Math.Max(0,now-restAt)/1.26,2));
            closed=Math.Min(1,(now-dozeAt)/Doze);
            if(closed<1){step=closed;return 15;}
            step=restStep;
            return 1;
        }
        if(wakeAt>=0){
            double u=(now-wakeAt)/Wake;
            if(u<1){
                if(u<.43 && wakeStep<1){
                    step=wakeStep+(1-wakeStep)*Ease(u/.43);return 1;
                }
                step=wakeClosed*Math.Min(1,(1-u)/(wakeStep<1?.57:1));
                return 15;
            }
            if(clip!=0&&clip!=7&&clip!=2&&clip!=18&&clip!=24&&dreamJoin<0 && !(clip==6&&centerSince>=0)){
                double length=clip==3?.75:clip==4?.84:clip==5?.72:clip==6?1.20:
                    clip==8?HeartDuration:clip==13?2.5:Duration(clip);
                step=Math.Max(0,(step*length-Wake)/(length-Wake));
            }
        }
        if(clip==7){
            gazeAmount=Ease((now-gazeStart)/.122);
            return GazePose(gazeAmount,ref step);
        }
        return clip;
    }
    double lastStars=91,lastTag=111,demoBurstAt=-10;
    double settleLength,brakeLength,landingHeight,landingVelocity,landingX;
    double lastBody=239,bodyVelocity,actualHeight=239,shiftX;
    bool raisedFoot;
    static double Distance(double p){
        // If the current drawing is already frontal do not add an entire turn.
        double fraction=Wrap(p,1);
        return fraction<1.0/288?0:1-fraction;
    }
    static double Brake(double d,double rate){
        return d==0?0:.078+d*(.327-.022*Math.Min(2,rate));
    }
    static double PlanLength(double p,double rate){
        double d=Distance(p);
        bool raised=Math.Round(p+d)==1;
        return Math.Max(raised?.234:.137,Brake(d,rate)+(raised?.118:.012));
    }
    static double Smoother(double t){
        t=Math.Max(0,Math.Min(t,1));
        return t*t*t*(10+t*(-15+6*t));
    }
    // Integral of a velocity envelope. Match the incoming speed, coast, then
    // slow to zero. A monotone phase is essential when the user taps mid-turn.
    static double RampArea(double x,double span){
        if(x<0)return 0;
        if(x>=span)return x-.5*span;
        double u=x/span;
        return span*u*u*u*(1-.5*u);
    }
    static double Advance(double u,double length,double speed,double d){
        if(d<=0 || u>=1)return d;
        const double up=.28,down=.35;
        double start=Math.Min(length*speed,2*d);
        double cruise=(d-.5*up*start)/(1-.5*(up+down));
        return start*u+(cruise-start)*RampArea(u,up)-cruise*RampArea(u-1+down,down);
    }
    int SpinPose(double now,double delta,int n,ref int clip,ref double step){
        if(clip!=0 && turning){
            arrival=phase;
            double d=Distance(arrival);
            destination=Math.Round(arrival+d);
            raisedFoot=destination==1;
            brakeLength=Brake(d,turnRate);
            settleLength=PlanLength(arrival,turnRate);
            settleAt=now;
            landingHeight=lastBody;landingX=floating.X;
            // Preserve the incoming bob velocity, but a planted foot cannot
            // travel below ground and the upper margin is reserved for stars.
            landingVelocity=Math.Max(-Math.Min(240,Math.Max(0,landingHeight-173)*6/settleLength),
                Math.Min(bodyVelocity,Math.Min(240,(239-landingHeight)*6/settleLength)));
            turning=false;
        }
        actualHeight=239;shiftX=0;
        if(now<settleAt+settleLength){
            double age=Math.Max(0,now-settleAt);
            double u=age/settleLength;
            double s=Smoother(u);
            actualHeight=landingHeight+(239-landingHeight)*s+
                landingVelocity*age*(1-u)*(1-u)*(1-u)*(1+3*u);
            shiftX=landingX+((raisedFoot?0:-1.41)-landingX)*s;
            clip=0;
            if(age>=brakeLength){
                phase=Wrap(destination,2);
                if(raisedFoot){
                    step=(age-brakeLength)/(settleLength-brakeLength);
                    return 17;
                }
            }else phase=Wrap(arrival+Advance(age/brakeLength,brakeLength,turnRate,destination-arrival),2);
            step=phase*.5;return 0;
        }
        if(clip==0){
            if(!turning){
                spinStart=now+(Sleeping(gesture)||gesture==7?Wake:0);
                phase=0;turnRate=0;settleAt=-10;
            }else{
                double dt=Math.Min(delta,Math.Max(0,now-spinStart));
                turnRate+=(Meter.Speed(n)-turnRate)*(1-Math.Exp(-dt*14));
                phase=Wrap(phase+dt*turnRate,2);
            }
            turning=true;step=phase*.5;
            double launch=Smoother((now-spinStart)/.315);
            actualHeight=239+(motion.FloorAt(phase)-239)*launch;
            shiftX=-1.41*(1-launch);
        }
        return clip;
    }
    // Non-looping gestures meet on their original rest drawing. On a second
    // input traverse the nearest safe tail, never dissolve two sets of eyes.
    int lastArt=-1,exitArt;
    double lastPose,exitAt=-10,exitLength,exitFrom,exitTo;
    // The double hop has an alternate landing at the first footfall.
    const double Touchdown=94.0/197,ShortEnd=130.0/197;
    static double ReturnKey(int id,double value){
        if(id==13)return value<.151?0:1;
        if(id==5)return value<.30?0:1;
        if(id==8)return value<.395?0:1;
        if(id==3)return value<.163?0:1;
        if(id==4)return value<.13?0:1;
        if(id==20)return value<.138?0:1;
        if(id==21)return value<.112?0:value<.489?ShortEnd:1;
        return value<.5?0:1;
    }
    static double LandKey(int id,double end){
        return id==3?.717:id==20?.53:end==ShortEnd?Touchdown:.845;
    }
    static double LandingTime(int id,double p,double end){
        double air=Math.Max(0,LandKey(id,end)-p);
        double length=id==3?.75:Duration(id);
        // Keep the flight at natural speed. Only shorten the recovery
        // after both feet have touched the ground.
        return air*length+.034+(end-p-air)*length*.49;
    }
    double ExitDuration(double now){
        // Preserve the last drawn pose over a missed render callback. Do
        // not replay an old tail after suspension or a long desktop stall.
        if(now<prev-.0001 || now-prev>.22 || lastArt!=gesture)return 0;
        double p=lastPose;
        if(p<=.022||p>=.978)return 0;
        double dist=Math.Abs(ReturnKey(lastArt,p)-p);
        switch(lastArt){
            case 3:case 20:case 21:
                double end=ReturnKey(lastArt,p);
                return end==0?.04+.45*dist:LandingTime(lastArt,p,end);
            case 4:return .04+.42*dist;
            case 6:case 14:return .04+.215*dist;
            case 5:return .036+.275*dist;
            case 8:return .05+.57*dist;
            case 9:case 10:case 11:case 12:return .04+.39*dist;
            case 13:return .046+1.40*dist;
            case 18:return p<.25||p>.75?.04+.5*dist:.307;
            case 22:case 23:return .04+.32*dist;
            case 24:case 25:return .03+.23*dist;
            default:return 0;
        }
    }
    void Recover(double now,ref int clip,ref double step){
        if(exitLength>0 && now>=exitAt+exitLength){
            exitLength=0;exitAt=-10;
            return;
        }
        if(exitLength==0 && (clip!=gesture||clip!=18&&step+.09<lastPose)){
            double time=ExitDuration(now);
            if(time>0){
                exitArt=lastArt;exitFrom=lastPose;exitTo=ReturnKey(lastArt,lastPose);
                exitLeanSpeed=lastLeanSpeed;
                // lastPose already contains the wake-up timing correction.
                wakeAt=-10;releaseGaze=false;
                bool moving=exitArt==18||exitTo>0&&(exitArt==3||exitArt==20||exitArt==21);
                exitAt=now-(moving?Math.Min(.018,Math.Max(0,now-prev)):0);
                exitLength=time;
            }
        }
        if(now<exitAt+exitLength){
            double u=Math.Max(0,(now-exitAt)/exitLength);
            double f=exitTo==0?Ease(u):u+.55*u*u*(1-u);
            if(exitTo>0 && (exitArt==3||exitArt==20||exitArt==21)){
                double natural=exitArt==3?.75:Duration(exitArt);
                double air=Math.Max(0,LandKey(exitArt,exitTo)-exitFrom);
                double duration=exitLength-air*natural;
                double v=Math.Max(0,(now-exitAt-air*natural)/duration);
                double tail=exitTo-exitFrom-air;
                double speed=Math.Min(1,duration/(tail*natural));
                double settle=v+(speed-1)*v*(1-v)*(1-v)+.43*v*v*(1-v);
                f=(Math.Min(air,(now-exitAt)/natural)+tail*settle)/(exitTo-exitFrom);
            }
            clip=exitArt;step=exitArt==18?EndRub(exitFrom,u):exitFrom+(exitTo-exitFrom)*f;
        }
    }
    void Draw(double now){
        int n=tasks,u=unread;
        double elapsed=now-burst;
        if(now<manualUntil){
            double dt=now-manualUntil+10;
            n=dt<2?0:dt<4?1:dt<6?3:dt<8?6:0;
            u=dt<2?0:dt<4?1:dt<6?2:dt<8?4:3;
            if(dt<8){demoBurstAt=-10;elapsed=2;}
            else {if(demoBurstAt<0)demoBurstAt=Ready(now);elapsed=now-demoBurstAt;}
        }
        double delta=Math.Max(0,Math.Min(.10,now-prev));
        int clip=n>0?0:1;
        double step=1-Math.Abs(1-(now/1.26)%2);
        BackgroundPose(now,n,ref clip,ref step);
        bool center=false;
        if(follow && !focusMode && now>=manualUntil && n==0 && main.IsMouseOver){
            Point p=Mouse.GetPosition(main);
            double dx=p.X-96,dy=p.Y-140;
            if(dx*dx+dy*dy<(centerSince>=0?214:132)){clip=6;step=0;center=true;}
            else {
                double target=Wrap(Math.Atan2(dx,-dy)/(2*Math.PI),1);
                double d=Wrap(target-look+.5,1)-.5;
                double change=d*(1-Math.Exp(-delta*16));
                look=gesture==7?Wrap(look+Math.Max(-2.8*delta,Math.Min(2.8*delta,change)),1):target;
                clip=7;step=look;
            }
        }
        PetPose(now,delta,ref clip,ref step);
        AnimateNotice(now,n,ref clip,ref step);
        if(now-peek<1.20){clip=6;step=(now-peek)/1.20;}
        if(now-jump<.75){clip=3;step=(now-jump)/.75;}
        if(now-sway<.72){clip=5;step=(now-sway)/.72;}
        int win=now<manualUntil?4:award;
        double length=Duration(win);
        if(elapsed>=-MaxLead && elapsed<length){clip=win;step=elapsed/length;}
        if(now-heart<HeartDuration && (elapsed>=length || elapsed<-MaxLead || heart>=burst)){
            clip=8;step=(now-heart)/HeartDuration;
        }
        if(now-pair<2.5 && (elapsed>=length || elapsed<-MaxLead || pair>=burst)){clip=13;step=(now-pair)/2.5;}
        if(clip==0 && dragging && !moved && now-held<.4){clip=6;step=0;}
        bool scripted=now<manualUntil-8 && now>=manualUntil-9;
        if((dragging&&moved) || scripted){
            clip=2;step=Wrap(Math.Max(0,now-(scripted?manualUntil-9+Wake:dragAt))/.48,1);
        }else if(now-nodRelease<nodTime){
            double recover=(now-nodRelease)/nodTime;
            // Preserve incoming velocity, then settle without snapping to idle.
            clip=2;step=nodFrom+(1-nodFrom)*Ease(recover)+recover*(1-recover)*(1-recover)*nodTime/.48;
        }
        if(center && clip==6 && now-peek>=1.2)step=CenterPose(now);
        else centerSince=-10;
        if(!Sleeping(clip) && clip!=14)Active(now);
        if(clip!=24)readAt=-10;
        bool earned=clip==win && now>=manualUntil && elapsed>=-MaxLead && elapsed<length;
        Recover(now,ref clip,ref step);
        int spinArt=SpinPose(now,delta,n,ref clip,ref step);
        if(exitLength>0 || clip!=6)centerSince=-10;
        prev=now;
        RenderNotice(now,clip);
        int displayed=spinArt==17?17:DisplayPose(now,clip,ref step);
        if(!Reward(displayed) || now<manualUntil)visibleAward=null;
        else if(exitLength==0)visibleAward=earned?burstThread:null;
        lastLeanSpeed=displayed==18&&lastArt==18&&step>.25&&step<.75&&lastPose>.25&&lastPose<.75&&delta>0?
            Math.Max(-1.6,Math.Min(1.6,(step-lastPose)/delta)):0;
        lastArt=displayed;lastPose=Math.Max(0,Math.Min(1,step));
        if(displayed==18)displayed=RubArt(ref step);
        if(displayed==21 && exitLength>0 && exitArt==21 && exitTo==ShortEnd && step>=Touchdown){
            displayed=26;step=(step-Touchdown)/(ShortEnd-Touchdown);
        }
        if(motion.Show(displayed,Math.Max(0,step),highRate))swaps++;
        gesture=clip;
        if(delta>0)bodyVelocity+=((actualHeight-lastBody)/delta-bodyVelocity)*(1-Math.Exp(-delta*42));
        lastBody=actualHeight;
        floating.Y=displayed==0?actualHeight-motion.FloorAt(phase):displayed==17?actualHeight-239:0;
        floating.X=displayed==0?shiftX:0;
        PressFeedback(now);
        double head=61+motion.Top+floating.Y;
        double starBase=Math.Max(47,Math.Min(91,head-27));
        int count=Math.Min(u,12);
        // Make room at once for a rising head, settle back smoothly when a
        // spark or a floating Z disappears. Preserve the hovered star target.
        starBase=lastStars=Math.Min(starBase,lastStars+delta*130);
        if(tag.Visibility==Visibility.Visible){
            double y=count>0?starBase-21-(count>6?29:0):head-12;
            lastTag=Math.Max(1,Math.Min(Math.Min(111,lastTag+delta*130),y));
            Canvas.SetTop(tag,lastTag);
        }else lastTag=111;
        more.Visibility=u>12?Visibility.Visible:Visibility.Hidden;
        if(u>12)more.Text="+"+(u-12);
        for(int i=0;i<12;i++){
            TextBlock t=stars[i];t.Visibility=i<count?Visibility.Visible:Visibility.Hidden;
            if(i>=count)continue;
            int line=i/6,num=Math.Min(count-line*6,6),slot=i%6;
            double x=112+(slot-(num-1)*0.5)*Math.Min(52.0,178.0/Math.Max(1,num-1));
            if(line==1 && u>12)x=20+slot*28;
            double y=starBase+Math.Pow((x-112)/90,2)*Math.Min(24,Math.Max(0,head-starBase-27))-29*line+(focusMode?0:2*Math.Sin(now*3+i*2));
            double pop=!focusMode&&elapsed>=0&&elapsed<0.52?Math.Sin(elapsed*Math.PI/0.52):0;
            double z=focusMode?.92:0.9+0.11*Math.Sin(now*4+i*1.6)+pop*0.18;
            var sc=(ScaleTransform)t.RenderTransform;sc.ScaleX=sc.ScaleY=z;
            if(!t.IsMouseOver || now<manualUntil){Canvas.SetLeft(t,x-15);Canvas.SetTop(t,Math.Max(-3,y-17-pop*7));}
        }
    }
    public void Place(string[] args){
        // Preserve the user's screen position when installing a new version.
        // Input is the old window rectangle, in physical screen pixels.
        if(args.Length<6 || args[2]!="--place")return;
        double left,foot,width;
        if(!double.TryParse(args[3],out left)||!double.TryParse(args[4],out foot)||!double.TryParse(args[5],out width))return;
        var dpi=VisualTreeHelper.GetDpi(this);
        Width=Math.Max(128,Math.Min(224,width/dpi.DpiScaleX));Height=Width*416/224;
        Left=left/dpi.DpiScaleX;Top=foot/dpi.DpiScaleY-Height;
    }
    void Samples(string destination){
        Directory.CreateDirectory(destination);
        // The exported demonstration must not include any personal usage figures.
        meter.Quota=new Limits{Week=72};UpdateGauge();manualUntil=10;
        stage.Measure(new Size(224,416));stage.Arrange(new Rect(0,0,224,416));
        for(int i=0;i<1542;i++){
            if(i==600){tasks=0;unread=0;manualUntil=-1;heart=10;}
            if(i==708)sway=11.8;
            if(i==756)jump=12.6;
            if(i==804)peek=13.4;
            SampleExtras(i);
            Draw(i/60.0);
            stage.Measure(new Size(224,416));stage.Arrange(new Rect(0,0,224,416));stage.UpdateLayout();
            var bitmap=new RenderTargetBitmap(224,416,96,96,PixelFormats.Pbgra32);
            bitmap.Render(stage);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using(var f=File.Create(Path.Combine(destination,i.ToString("D3")+".png")))encoder.Save(f);
        }
    }
    [STAThread]public static int Main(string[] args){
        if(args.Length==1 && (args[0]=="--enable-link"||args[0]=="--disable-link")){
            try{LinkSettings.Change(args[0]=="--enable-link");return 0;}
            catch(Exception){return 2;}
        }
        if(args.Length>0 && args[0]=="--probe"){
            var meter=new Meter();try{meter.Poll();}catch(Exception ex){File.WriteAllText(args[1],ex.ToString());return 1;}var test=new Motion();test.Show(0,0,true);
            File.WriteAllText(args[1],String.Format("{0} {1} {2} {3} {4} {5}",meter.Tasks,meter.Unread,Motion.W,Motion.H,meter.Quota.Remaining(false),meter.Quota.Remaining(true)));return 0;
        }
        bool first;
        using(var mutex=new Mutex(true,args.Length>0 && args[0]=="--render" ? LinkNames.Pet+"_Preview" : LinkNames.Pet,out first)){
           if(!first)return 0;
           var app=new Application();var k=new Kalton(args.Length>0 && args[0]=="--render");
           if(args.Length>=2 && args[0]=="--measure"){
               k.Measure(args[1]);k.SourceInitialized+=delegate{k.Place(args);};
           }
           if(args.Length>0 && args[0]=="--render"){ k.Samples(args[1]);return 0; }
           using(var close=new EventWaitHandle(false,EventResetMode.AutoReset,LinkNames.ClosePet)){
               var wait=ThreadPool.RegisterWaitForSingleObject(close,delegate(object sender,bool timeout){
                   if(!k.Dispatcher.HasShutdownStarted)k.Dispatcher.BeginInvoke(new Action(k.Close));
               },null,Timeout.Infinite,true);
               try{app.Run(k);}finally{wait.Unregister(null);}
           }
           GC.KeepAlive(mutex);
        }
        return 0;
    }
}
