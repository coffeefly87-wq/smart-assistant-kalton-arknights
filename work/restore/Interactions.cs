using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Reflection;
using System.IO;
using System.Collections.Generic;
class Interactions {
    static Kalton k;
    const BindingFlags hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    static object Call(string name,params object[] args){return typeof(Kalton).GetMethod(name,hidden).Invoke(k,args);}
    static T Get<T>(string name){return (T)typeof(Kalton).GetField(name,hidden).GetValue(k);}
    static void Set(string name, object val){typeof(Kalton).GetField(name,hidden).SetValue(k,val);}
    static double Time(){return (double)typeof(Kalton).GetProperty("Now",hidden).GetValue(k,null);}
    static int Draw(double t){Call("Draw",t);return Get<int>("gesture");}
    static void Check(bool val,string title){if(!val){Console.Error.WriteLine("FAIL "+title);Environment.Exit(1);}Console.WriteLine("PASS "+title);}
    [STAThread] public static void Main(){try{Run();}catch(Exception ex){Console.Error.WriteLine(ex);Environment.Exit(1);}}
    static void Run(){
        var app=new Application();
        k=new Kalton(true);
        int wins=0,pairs=0;
        for(int i=0;i<20000;i++){
            Call("SingleTap");
            if(Get<double>("heart")>=0)wins++;if(Get<double>("pair")>=0)pairs++;
        }
        Check(wins>=4600 && wins<=5400,"heart chance "+wins+"/20000");
        Check(pairs>=4600 && pairs<=5400,"duet chance "+pairs+"/20000");
        var btn=new MouseButtonEventArgs(Mouse.PrimaryDevice,1,MouseButton.Left){RoutedEvent=UIElement.MouseLeftButtonDownEvent};
        typeof(MouseButtonEventArgs).GetProperty("ClickCount").GetSetMethod(true).Invoke(btn,new object[]{2});
        k.RaiseEvent(btn);
        Check(Draw(Time())==5,"double-click sways and cancels single tap");
        Set("moved",true);Set("dragging",true);
        Check(Draw(Time())==2,"drag overrides sway");
        var up=new MouseButtonEventArgs(Mouse.PrimaryDevice,2,MouseButton.Left){RoutedEvent=UIElement.MouseLeftButtonUpEvent};
        k.RaiseEvent(up);
        Check(!Get<bool>("dragging") && Draw(Time())==5,"drag release does not roll for heart");
        var menu=k.ContextMenu.Items;
        foreach(object item in menu){
            var mi=item as MenuItem;
            if(mi!=null && Convert.ToString(mi.Header).Contains("爱心"))mi.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        }
        Check(Draw(Time()+.3)==8,"heart shortcut");
        Check(Draw(Time()+1.64)==1,"heart returns to sleep");
        Call("SetStats",3,14,false);
        Check(Draw(Time()+1.8)==0,"work starts spinning");
        var stars=Get<List<TextBlock>>("stars");
        Check(stars.TrueForAll(a=>a.Visibility==Visibility.Visible)&&Get<TextBlock>("more").Text=="+2","14 unread");
        double d=Time()+2;
        Set("burst",d+.19);
        Set("tasks",0);
        Check(Draw(d)==0 && Draw(d+.205)==4 && Draw(d+1.2)==1,"land, pop star, sleep");
        var meter=Get<Meter>("meter");
        var rows=Get<StackPanel[]>("lines");
        meter.Quota=new Limits{Week=50};Call("UpdateGauge");
        Check(rows[0].Visibility==Visibility.Collapsed && rows[1].Visibility==Visibility.Visible,"weekly-only layout");
        meter.Quota=new Limits{Week=50,Five=45};Call("UpdateGauge");
        Check(rows[0].Visibility==Visibility.Visible && rows[1].Visibility==Visibility.Visible,"two-bar layout");
        Check(Meter.Speed(1)<Meter.Speed(2)&&Meter.Speed(2)<Meter.Speed(6),"increasing speed");
        // Routed star events use a local recorder. No real unread thread is opened.
        var first=new PetThread{Id=Guid.NewGuid().ToString("D"),Title="A"};
        var second=new PetThread{Id=Guid.NewGuid().ToString("D"),Title="B"};
        meter.Stars=new List<PetThread>{first,second};meter.Unread=2;
        meter.Waiting.Clear();meter.Failures.Clear();
        Call("ApplySnapshot");
        meter.Stars.Reverse();Call("ApplySnapshot");
        var routes=new List<string>();k.Navigate=delegate(string u){routes.Add(u);};
        var click=new MouseButtonEventArgs(Mouse.PrimaryDevice,12,MouseButton.Left){RoutedEvent=UIElement.MouseLeftButtonDownEvent};
        stars[0].RaiseEvent(click);
        Check(routes.Count==1&&routes[0]=="codex://threads/"+first.Id&&!Get<bool>("dragging"),"stable star and correct link after order change");
        meter.Stars.Remove(first);meter.Unread=1;Call("ApplySnapshot");
        stars[0].RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,13,MouseButton.Left){RoutedEvent=UIElement.MouseLeftButtonDownEvent});
        Check(routes.Count==2&&routes[1]=="codex://threads/"+second.Id&&stars[1].Tag==null,"receipt removes one target");
        Check(new PetThread{Id="file:///test"}.Link()==null,"invalid route rejected");
        Set("heart",-10.0);Set("burst",-10.0);Set("turning",false);Set("settleAt",-10.0);
        first.WaitingAt=DateTime.UtcNow;
        meter.Waiting.Add(first);
        Call("ApplySnapshot");
        Check(Draw(Time())==9,"waiting motion");
        var badge=Get<Border>("tag");
        badge.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,15,MouseButton.Left){RoutedEvent=UIElement.MouseLeftButtonDownEvent});
        Check(routes.Count==3&&routes[2]==first.Link(),"waiting badge route");
        double waitStart=Get<double>("noticeStart");
        Check(Draw(waitStart+1.502)==14&&Draw(waitStart+5.99)==14&&Draw(waitStart+6.001)==9,
            "quiet waiting, six-second loop");
        Set("tasks",2);
        Check(Draw(waitStart+7.7)==0 && badge.Visibility==Visibility.Visible,
            "parallel jobs keep spinning with approval visible");
        Set("turning",false);Set("settleAt",-10.0);Set("tasks",0);
        meter.Waiting.Clear();second.FailedAt=DateTime.UtcNow;
        meter.Failures.Add(second);Call("ApplySnapshot");
        Check(Draw(Time())==10,"failure motion");
        meter.Failures.Clear();
        meter.Quota=new Limits{Week=20,Reset7=Limits.Unix+86400};Call("ApplySnapshot");
        Check(Draw(Time())==11 && Get<int[]>("levels")[1]==1,"yellow at 20%");
        double expiry=Get<double>("quotaUntil");Call("ApplySnapshot");
        Check(expiry==Get<double>("quotaUntil"),"no repeated warning");
        meter.Quota.Week=10;Call("ApplySnapshot");Check(Get<int[]>("levels")[1]==2,"red at 10%");
        meter.Quota.Week=0;meter.Quota.Reset7=Limits.Unix-1;Call("ApplySnapshot");
        Check(Get<TextBlock[]>("percents")[1].Text=="待更新","expired quota");
        string temp=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"Kalton-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        string orig=Environment.GetEnvironmentVariable("LOCALAPPDATA");
        try{
            Environment.SetEnvironmentVariable("LOCALAPPDATA",temp);
            string path=System.IO.Path.Combine(temp,"events.jsonl");
            string tid=Guid.NewGuid().ToString("D");
            var state=new CursorState();
            Action<string> send=delegate(string json){
                File.AppendAllText(path,"{\"timestamp\":\""+DateTime.UtcNow.ToString("o")+"\",\"type\":\"event_msg\",\"payload\":"+json+"}\n");
                state.Update(path);state.ReadNotice(first.Id,DateTime.UtcNow);
            };
            send("{\"type\":\"task_started\",\"turn_id\":\""+tid+"\"}");
            string notices=System.IO.Path.Combine(temp,"Kalton","Notices");Directory.CreateDirectory(notices);
            string waiting=System.IO.Path.Combine(notices,first.Id+".wait");
            File.WriteAllText(waiting,tid+"|"+DateTime.UtcNow.Ticks+"|CommandExecution");
            state.ReadNotice(first.Id,DateTime.UtcNow);
            Check(state.Active&&state.WaitingAt!=DateTime.MinValue,"approval signal recognized");
            System.Threading.Thread.Sleep(5);
            send("{\"type\":\"item_completed\",\"item\":{\"type\":\"CommandExecution\",\"status\":\"failed\"}}");
            Check(state.Active&&state.WaitingAt==DateTime.MinValue&&state.FailedAt==DateTime.MinValue,"tool result clears wait and does not fail turn");
            send("{\"type\":\"task_complete\",\"last_agent_message\":null,\"error\":{\"message\":\"synthetic\"}}");
            Check(state.FailedAt!=DateTime.MinValue&&!state.Active&&state.Done==0,"failed completion does not award star");
            send("{\"type\":\"task_started\"}");send("{\"type\":\"turn_aborted\",\"reason\":\"interrupted\"}");
            Check(state.FailedAt==DateTime.MinValue&&!state.Active&&state.Done==0,"cancellation stays quiet");
            send("{\"type\":\"task_started\"}");send("{\"type\":\"task_complete\",\"error\":null}");
            Check(state.FailedAt==DateTime.MinValue&&state.Done==1,"successful completion");
        }finally{
            Environment.SetEnvironmentVariable("LOCALAPPDATA",orig);
        }

        var motion=Get<Motion>("motion");
        for(int pass=0;pass<2;pass++)
           for(int g=0;g<27;g++)for(int i=0;i<720;i++)
             motion.Show(g,i/720.0,pass==0);
        Check(motion.Image.Width==192&&motion.Image.Height==244,"27 motion tracks in both frame modes");
        Set("gesture",13);Set("look",.19);
        Check((int)Call("DisplayPose",25.0,7,.19)==15,"duet ends on the neutral pose");
        Set("gesture",7);
        Check((int)Call("DisplayPose",25.06,7,.19)==16&&(int)Call("DisplayPose",25.15,7,.19)==7,
            "ease into pointer tracking");
        Check((int)Call("DisplayPose",25.2,8,.0)==7,"ease out of tracking for heart");
        Set("gesture",8);
        Check((int)Call("DisplayPose",25.26,8,.06)==16&&(int)Call("DisplayPose",25.36,8,.1)==8,
            "recenter before clicking");
        Check((int)Call("DisplayPose",27.0,1,.0)==15,"closing eyelids");
        Set("gesture",1);
        Check((int)Call("DisplayPose",27.17,1,.0)==1,"return to breathing");
        Set("pressedAt",30.0);Set("releasedAt",30.075);
        var touch=Get<ScaleTransform>("touch");
        Call("PressFeedback",30.06);
        Check(touch.ScaleY<.99 && touch.ScaleY>=.985 && touch.ScaleX==touch.ScaleY && touch.CenterY==motion.Foot,
            "press at planted feet preserves aspect ratio and stays below 1.5 percent");
        Call("PressFeedback",30.25);
        Check(touch.ScaleY==1 && touch.ScaleX==1,"press releases fully");
        Set("moved",true);Set("dragAt",31.0);Set("gesture",2);
        Set("tasks",0);Set("settleAt",-10.0);Set("turning",false);
        Call("ReleaseNod",31.16);
        Check(Draw(31.2)==2 && Draw(31.355)==2 && Draw(31.51)==1,
            "release mid-nod completes the recovery");
        Set("tasks",4);Set("moved",false);
        for(int i=0;i<=135;i++)Draw(33+i/144.0);
        Set("phase",.716);Set("held",33.95);Set("dragging",true);
        Draw(33.95);
        double target=(double)Call("Ready",34.02);
        Set("dragging",false);Set("heart",target);
        bool recovered=false,raised=false,turned=true;double last=.716;
        for(int i=0;i<90;i++){
            Draw(34.02+i/144.0);
            double phase=Get<double>("phase");
            if(phase+1e-6<last)turned=false;
            last=phase;
            raised|=Get<int>("lastArt")==17;
            recovered|=Get<int>("lastArt")==8;
        }
        Check(turned&&raised&&recovered,"spin continues forward through raised-toe landing into heart");
        Set("heart",-10.0);
        double next=(double)Call("Ready",34.65);
        Set("sway",next);
        Check(Draw(34.65)==8 && next>34.65,"second tap uses the outgoing motion");
        for(int j=1;j<82;j++)Draw(34.65+j/144.0);
        Check(Get<int>("gesture")==5,"second gesture plays after recovery");
        k=new Kalton(true);
        for(int i=0;i<25;i++)Call("TrackHead",1+i*.012,65+i*2.0,110.0,true);
        Check(Draw(1.31)==1,"single pass over head ignored");
        Call("TrackHead",1.34,88.0,110.0,true);
        Check(Draw(1.34)==18,"second stroke triggers nuzzle");
        for(int i=0;i<120;i++){
            double at=1.35+i/144.0;
            if(i%3==0)Call("TrackHead",at,i<65?60.0:132.0,110.0,true);
            Draw(at);
            if(i==61)Check(Get<double>("lastPose")<.46,"leans left");
        }
        Check(Get<double>("lastPose")>.57,"leans right");
        for(int i=0;i<=151;i++)Draw(2.19+i/144.0);
        Check(Get<int>("gesture")==1,"petting settles completely");
        foreach(bool pressed in new[]{false,true}){
            for(int i=0;i<45;i++)Call("TrackHead",4+i*.01,96+34*Math.Sin(i*.7),pressed?100.0:176.0,!pressed);
            Check(Draw(4.5)==1,"no petting on drag or outside forehead");
        }
        k=new Kalton(true);
        Call("Success",1.0,1);Check(Draw(1.15)==4,"first task gets a star");
        Call("Success",12.0,1);Check(Draw(12.1)==20,"second success gets a wink");
        Call("Success",25.0,1);Check(Draw(25.1)==21,"third success gets the double hop");
        Call("Success",148.0,1);Check(Draw(148.1)==4,"mood cools down");
        Call("Success",150.0,2);Check(Draw(150.1)==21,"batch of successful tasks");
        k=new Kalton(true);
        Set("nextDream",1000.0);
        Draw(90.72);Check(Draw(90.73)==22,"yawn at shallow sleep after 90 seconds");
        Draw(93.1);Draw(181.3);
        for(int i=0;i<500;i++)Draw(181.31+i/144.0);
        Check(Get<int>("gesture")==23,"deep sleep after three minutes");
        Set("tasks",3);
        for(int i=0;i<120;i++)Draw(185+i/144.0);
        Check(Get<bool>("turning"),"a task wakes the pet");
        MenuItem quiet=null,previews=null;
        foreach(object item in k.ContextMenu.Items){
            MenuItem it=item as MenuItem;
            if(it==null)continue;
            if((string)it.Header=="专注模式")quiet=it;
            if((string)it.Header=="预览抚摸与心情")previews=it;
        }
        Check(quiet!=null&&!quiet.IsChecked&&previews!=null&&previews.Items.Count==8,"focus default off, seven previews");
        quiet.IsChecked=true;quiet.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        for(int i=0;i<120;i++)Draw(185.84+i/144.0);
        Check(Get<int>("gesture")==24&&!Get<bool>("turning"),"spin settles into focus");
        Get<List<PetThread>>("waiting").Add(first);
        Check(Draw(186.69)==24&&Get<Border>("tag").Tag==first,"focus keeps approval link");
        Get<List<PetThread>>("waiting").Clear();
        Get<List<PetThread>>("failures").Add(second);
        Check(Draw(186.71)==24&&Get<Border>("tag").Tag==second,"focus keeps failure link");
        Get<List<PetThread>>("failures").Clear();Set("quotaUntil",192.0);Set("quotaText","20%");
        Check(Draw(186.72)==24 && Get<int>("activeKind")==11,"focus keeps quota alert");
        Call("Success",187.0,3);
        Check(Draw(187.4)==25,"quiet reward in focus");
        quiet.IsChecked=false;quiet.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Check(Draw(190.0)==0,"normal spin restored");
        k=new Kalton(true);
        Get<List<PetThread>>("waiting").Add(first);
        Call("Preview",18,1.0);
        Check(Draw(1.3)==18 && Get<Border>("tag").Tag==first && Get<Border>("tag").Visibility==Visibility.Visible,
            "a real approval badge stays actionable during a gesture preview");
        Get<List<PetThread>>("waiting").Clear();
        Get<List<PetThread>>("failures").Add(second);
        Call("Preview",9,2.0);Draw(2.3);
        Check(Get<Border>("tag").Tag==second && Get<int>("tagKind")==10,
            "real failure takes precedence over a simulated approval");
        Get<List<PetThread>>("failures").Clear();Draw(2.5);
        Check(Get<Border>("tag").Tag==null && Get<int>("tagKind")==9,"a preview never inherits a real link");
        k=new Kalton(true);
        motion=Get<Motion>("motion");
        foreach(int id in new[]{4,20,21,25}){
            motion.Show(id,0,true);
            Check(!motion.HitStar(97,77),"no invisible completion target for "+id);
            motion.Show(id,.5,true);
            Check(motion.HitStar(99,id==21?42:id==20?48:id==25?61:55) && !motion.HitStar(121,81),
                "gold click hits the star but not an ear for "+id);
        }
        Set("lastFinished",first);Call("Success",1.0,1);
        for(int i=0;i<=54;i++)Draw(1+i/144.0);
        Check(Get<PetThread>("visibleAward")==first,"link belongs to the visible completion");
        Set("lastFinished",second);Call("Success",1.38,1);Draw(1.38);
        Check(Get<PetThread>("visibleAward")==first,"a new result cannot redirect an outgoing star");
        for(int i=1;i<=95;i++)Draw(1.38+i/144.0);
        Check(Get<PetThread>("visibleAward")==second,"the incoming star has its own thread");
        foreach(int gap in new[]{168,191}){
            k=new Kalton(true);
            Set("gesture",14);Set("lastArt",14);Set("lastPose",1.0);
            Set("rubAt",1.0);Set("rubThrough",1.78);Set("rubTarget",.86);
            for(int i=0;i<=gap;i++){
                double now=1+i/144.0;
                if(i>=gap-14 && (i-gap)%2==0)
                    Call("TrackHead",now,i==gap-14?60.0:i==gap-8?103.0:i<gap?108.0:72.0,105.0,true);
                Draw(now);
            }
            Check(Get<double>("lastPose")>.15 && Get<int>("gesture")==18,
                "petting continues without a neutral-frame reset at "+gap);
            for(int i=gap+1;i<gap+192;i++){
                Call("TrackHead",1+i/144.0,72.0,105.0,true);
                Draw(1+i/144.0);
            }
            Check(Get<int>("gesture")==1,"stationary cursor does not perpetuate petting");
        }
        foreach(int id in new[]{3,20,21}){
            k=new Kalton(true);
            Set("gesture",14);Set("lastArt",14);Set("lastPose",1.0);
            if(id==3)Set("jump",1.0);else Call("Preview",id,1.0);
            int stop=id==3?22:50;
            for(int i=0;i<stop;i++)Draw(1+i/144.0);
            double lastT=Get<double>("lastPose"),at=1+stop/144.0;
            Set("jump",-10.0);Set("previewClip",0);Set("sway",Call("Ready",at));
            bool forward=true;
            for(int j=0;j<110;j++){
                if(Draw(at+j/144.0)!=id)break;
                double t=Get<double>("lastPose");forward &= t>=lastT;lastT=t;
            }
            Check(forward && Get<int>("gesture")==5 && (id!=21 || lastT>.64 && lastT<.67),
                "a new tap lands the current hop without rewinding or taking off again "+id);
        }
        k=new Kalton(true);
        Set("gesture",21);Set("lastArt",21);Set("lastPose",.26);
        Set("award",21);Set("burst",Time()-.35);Set("prev",Time());
        var takeOver=new MouseButtonEventArgs(Mouse.PrimaryDevice,31,MouseButton.Left){RoutedEvent=UIElement.MouseLeftButtonDownEvent};
        typeof(MouseButtonEventArgs).GetProperty("ClickCount").GetSetMethod(true).Invoke(takeOver,new object[]{2});
        k.RaiseEvent(takeOver);
        double tapTime=Time();
        for(int i=0;i<85;i++)Draw(tapTime+i/144.0);
        Check(Get<int>("gesture")==5,"a real double tap during a reward is not swallowed");
        motion=Get<Motion>("motion");
        bool noHold=true;
        for(int i=1;i<108;i++){
            double seconds=1.0+i/144.0;
            noHold &= motion.Show(3,(seconds-1.0)/.75,true);
        }
        Check(noHold,"no duplicate frame at the 144 Hz time boundaries of the hop");
        ReviewCases(first,second);
        GC.KeepAlive(app);
    }
    static void ReviewCases(PetThread first,PetThread second){
        foreach(int origin in new[]{1,7}){
            k=new Kalton(true);
            Set("gesture",origin);Set("gazeAmount",1.0);
            double previous=0;
            bool smooth=true;
            for(int i=0;i<105;i++){
                double t=1+i/144.0;
                object[] args={t,6,Call("CenterPose",t)};
                int shown=(int)Call("DisplayPose",args);
                Set("gesture",6);
                if(shown!=6)continue;
                double current=(double)args[2];
                smooth &= current>=previous && current-previous<=1.0/(.91*144)+1e-6;
                previous=current;
            }
            Check(smooth && Math.Abs(previous-.425)<1e-6,"center tilt continuous and reaches .425 from "+origin);
        }
        k=new Kalton(true);
        Set("peek",1.0);Draw(1);Draw(1.4);
        Check(Math.Abs(Get<double>("lastPose")-(.4-.116)/(1.2-.116))<1e-6,"explicit tilt keeps its own wake timing");
        foreach(int mode in new[]{0,1,2}){
            k=new Kalton(true);
            Set("tasks",mode==0?3:0);Set("focusMode",mode==1);
            if(mode==2){Set("rubThrough",1.1);Set("rubAt",.8);Set("heart",1.0);}
            for(int i=0;i<72;i++){
                double at=1+i/144.0;
                Call("TrackHead",at,96+34*Math.Sin(.31*i),101.0,true);
                Draw(at);
            }
            Check(Get<double>("rubThrough")<0 && Get<int>("gesture")==new[]{0,1,8}[mode],
                "strokes cannot replace spin, focus or an active heart "+mode);
        }
        k=new Kalton(true);
        Set("tasks",2);Set("focusMode",true);Call("Preview",18,1.0);
        Check(Draw(1.4)==18,"manual nuzzle preview stays available in focus");
        bool keys=true;
        using(var reader=new BinaryReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("stars.dat"))){
            reader.ReadInt32();
            for(int id=0;id<27;id++){
                int count=reader.ReadInt32(),last=-1;
                for(int i=0;i<count;i++){
                    int j=Motion.PoseIndex(id,count,i/(double)count,false);
                    keys&=j>=last && j<=i;
                    if(i==0||i==count-1||id==18||id==19||id==26||id==21&&i==94)keys&=j==i;
                    last=j;
                }
                reader.ReadBytes(count*4);
            }
        }
        Check(keys,"low rate preserves endpoints, nuzzle, touchdown and short recovery without rewinding");
        var m=Get<Motion>("motion");
        var image=(System.Windows.Media.Imaging.BitmapSource)m.Image;
        byte[] a=new byte[192*244*4],b=new byte[a.Length];
        foreach(bool fast in new[]{true,false}){
            m.Show(21,94.0/197,fast);image.CopyPixels(a,768,0);
            m.Show(26,0,fast);image.CopyPixels(b,768,0);
            Check(System.Collections.StructuralComparisons.StructuralEqualityComparer.Equals(a,b),
                "landing pixels identical, high rate="+fast);
            m.Show(19,1,fast);image.CopyPixels(a,768,0);
            m.Show(18,.5,fast);image.CopyPixels(b,768,0);
            Check(System.Collections.StructuralComparisons.StructuralEqualityComparer.Equals(a,b),"nuzzle pixels identical, high rate="+fast);
        }
        k=new Kalton(true);Set("gesture",3);Set("lastArt",3);Set("lastPose",.36);Set("prev",1.0);
        Check((double)Call("ExitDuration",1.123)>0 && (double)Call("ExitDuration",2.0)==0,"123ms stall lands, long pause drops stale poses");
        foreach(bool fast in new[]{true,false}){
            k=new Kalton(true);
            Set("highRate",fast);
            var routes=new List<string>();k.Navigate=delegate(string link){routes.Add(link);};
            Set("lastFinished",first);Call("Success",1.0,1);
            Set("lastFinished",second);
            for(int i=0;i<=60;i++)Draw(1+i/144.0);
            Check(Get<PetThread>("visibleAward")==first,"later poll cannot relabel a burst, high rate="+fast);
            Call("Success",1.52,1);Draw(1.52);
            var click=new MouseButtonEventArgs(Mouse.PrimaryDevice,55,MouseButton.Left){RoutedEvent=UIElement.MouseLeftButtonDownEvent};
            Call("HandleAward",click,new Point(99,55));
            k.RaiseEvent(click);
            Check(click.Handled && !Get<bool>("dragging") && routes.Count==1 && routes[0]==first.Link(),
                "old star after slow frame handles click before drag, high rate="+fast);
            for(int i=1;i<=114;i++)Draw(1.52+i/144.0);
            var next=new MouseButtonEventArgs(Mouse.PrimaryDevice,56,MouseButton.Left){RoutedEvent=UIElement.MouseLeftButtonDownEvent};
            Call("HandleAward",next,new Point(99,48));
            Check(next.Handled && routes.Count==2 && routes[1]==second.Link(),"next burst goes to next thread, high rate="+fast);
            var view=(Viewbox)k.Content;
            var main=Get<Image>("main");
            bool transforms=true;
            foreach(double width in new[]{128.0,168.0,224.0}){
                var size=new Size(width,width*416/224);
                view.Measure(size);view.Arrange(new Rect(size));view.UpdateLayout();
                var map=main.TransformToAncestor(view);
                foreach(double scale in new[]{1.0,1.25,1.5,1.75,2.0}){
                    Point point=map.Transform(new Point(99,48));
                    Point hit=map.Inverse.Transform(new Point(Math.Round(point.X*scale)/scale,Math.Round(point.Y*scale)/scale));
                    transforms &= Get<Motion>("motion").HitStar(hit.X,hit.Y);
                }
            }
            Check(transforms,"three WPF sizes x five simulated DPI scales, high rate="+fast);
            Call("Preview",21,2.32);
            Check(Get<PetThread>("visibleAward")==null && Get<PetThread>("burstThread")==null,"preview unbinds outgoing reward immediately");
            Draw(2.32);Draw(3.02);
            var dummy=new MouseButtonEventArgs(Mouse.PrimaryDevice,57,MouseButton.Left){RoutedEvent=UIElement.MouseLeftButtonDownEvent};
            Call("HandleAward",dummy,new Point(99,42));
            Check(!dummy.Handled && routes.Count==2,"preview reward never navigates");
        }
        k=new Kalton(true);
        double before=0;
        foreach(int n in new[]{1,2,3,6,12}){
            Set("tasks",n);
            for(int i=0;i<160;i++)Draw(1+n*1.25+i/144.0);
            double rate=Get<double>("turnRate");
            Check(rate>before && Math.Abs(rate-Meter.Speed(n))<.001,"spin rate tracks tasks="+n);
            before=rate;
        }
    }
}
