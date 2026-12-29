using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

sealed partial class Kalton {
    readonly MenuItem moodLine=new MenuItem{IsEnabled=false,Header="心情 · 平静"};
    bool focusMode;
    double awakeAt,yawnAt=-10,sleepAt=-10,readAt=-10;
    readonly double[] successes={-1000,-1000,-1000};
    int award=4;
    static bool Sleeping(int id){return id==1||id==12||id==22||id==23;}
    static bool Reward(int id){return id==4||id==20||id==21||id==25;}
    int Recent(double now){
        int n=0;
        foreach(double at in successes)if(now-at<=120)n++;
        return n;
    }
    void Success(double now,int count){
        for(int j=0;j<Math.Min(3,count);j++){
            successes[2]=successes[1];successes[1]=successes[0];successes[0]=now;
        }
        int n=Recent(now);
        award=focusMode?25:n>=3?21:n==2?20:4;
        StopRub();
        burstThread=lastFinished;
        burst=Ready(now);
        Active(now);
    }
    void Active(double now){awakeAt=now;yawnAt=sleepAt=-10;}
    string Mood(double now){
        if(gesture==18)return "享受抚摸";
        if(focusMode && tasks>0)return "专注";
        if(gesture==23)return "熟睡";
        if(gesture==22||now-awakeAt>=90)return "困倦";
        int number=Recent(now);
        return number>=3?"兴奋":number>=2?"开心":tasks>0?"忙碌":"平静";
    }
    static string FocusFile {
        get{return Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA")??
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Kalton","focus.txt");}
    }
    void SetupCompanion(ContextMenu menu,bool sampling){
        if(!sampling){
            try{focusMode=File.Exists(FocusFile)&&File.ReadAllText(FocusFile).Trim()=="1";}
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
        var quiet=new MenuItem{Header="专注模式",IsCheckable=true,IsChecked=focusMode,
            ToolTip="工作时安静读字，暂停鼠标唤醒与轻抚。仍可点击、拖动和预览，提醒照常显示。"};
        quiet.Click+=delegate{
            focusMode=quiet.IsChecked;StopRub();Active(Now);
            if(sampling)return;
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(FocusFile));
                File.WriteAllText(FocusFile,focusMode?"1":"0");
            }catch(IOException){PreferenceWarning();}catch(UnauthorizedAccessException){PreferenceWarning();}
        };
        menu.Opened+=delegate{moodLine.Header="心情 · "+Mood(Now);};
        menu.Items.Add(moodLine);menu.Items.Add(quiet);
        var submenu=new MenuItem{Header="预览抚摸与心情"};
        submenu.Items.Add(new MenuItem{Header="空闲且未专注时，在两耳之间来回轻扫",IsEnabled=false});
        string[] names={"蹭蹭","开心 · 眨眼","兴奋 · 连跳","困倦 · 哈欠","熟睡 · 月牙","专注 · 读字","专注 · 完成"};
        int[] clips={18,20,21,22,23,24,25};
        for(int i=0;i<clips.Length;i++){
            int id=clips[i];
            submenu.Items.Add(Item(names[i],delegate{Preview(id,Now);}));
        }
        menu.Items.Add(submenu);
    }
    void PreferenceWarning(){warning="本次有效，保存失败";warningUntil=Now+4;}
    void BackgroundPose(double now,int n,ref int clip,ref double step){
        if(now<manualUntil)return;
        if(n>0){
            Active(now);
            if(focusMode){
                if(readAt<0)readAt=Ready(now)+(Sleeping(gesture)||gesture==7?Wake:0);
                clip=24;
                step=Wrap(Math.Max(0,now-readAt)/Duration(24),1);
            }else readAt=-10;
            return;
        }
        readAt=-10;
        if(focusMode || waiting.Count>0 || PreviewActive(now))return;
        double idle=now-awakeAt;
        bool ready=gesture==1&&restStep>.963&&closed>=1;
        if(idle>=180 && sleepAt<0 && ready)sleepAt=now;
        if(sleepAt>=0){
            clip=23;step=Wrap((now-sleepAt)/Duration(23),1);return;
        }
        if(idle>=90 && yawnAt<0 && ready)yawnAt=now;
        if(yawnAt>=0 && now-yawnAt<Duration(22)){
            clip=22;step=(now-yawnAt)/Duration(22);
        }
    }

    // Track one deliberate reversal in fixed scene coordinates. Do not
    // accumulate pointer distance from jitter or from the bob of the head.
    double strokeAt=-10,strokeStart,anchor,extreme,sign,strokeX;
    double rubAt=-10,rubThrough=-10,rubTarget,rubX,rubV,handX,handV;
    double lastLeanSpeed,exitLeanSpeed;
    const double InTime=.245;
    void StopRub(){strokeAt=rubAt=rubThrough=-10;sign=rubTarget=rubX=rubV=handX=handV=0;}
    bool RubBlocked(double now){
        return tasks>0 || focusMode || dragging || now<manualUntil || PreviewActive(now)
            || now-burst<Duration(award) || now-heart<HeartDuration || now-pair<2.5
            || now-peek<1.2 || now-jump<.75 || now-sway<.72 || now-nodRelease<nodTime;
    }
    void TrackHead(double now,double x,double y,bool clear){
        // A continuation gets the same exclusions as a fresh stroke.
        if(RubBlocked(now)){StopRub();return;}
        if(!clear || x<37||x>155||y<65||y>138){
            strokeAt=-10;return;
        }
        // Render-time hit testing can send MouseMove even at a still cursor.
        if(now-strokeAt<.48 && Math.Abs(x-strokeX)<.45)return;
        strokeX=x;
        if(now-strokeAt>.48||now-strokeStart>1.4){
            strokeStart=now;anchor=extreme=x;sign=0;
        }
        strokeAt=now;
        if(sign==0 && Math.Abs(x-anchor)>=19){sign=Math.Sign(x-anchor);extreme=x;}
        if(sign*(x-extreme)>0)extreme=x;
        bool stroke=sign*(extreme-x)>=15 && now-strokeStart>=.085;
        if(stroke){sign=-sign;anchor=extreme;extreme=x;strokeStart=now;}
        if(now>rubThrough+.19){
            if(!stroke)return;
            if(rubAt>=0 && gesture==18 && lastArt==18 && exitLength==0 && now-rubThrough<.50+InTime){
                // Continue from the actual pose on screen. While the lids
                // reopen, the entry and release share the same pose bank.
                if(lastPose>=.75){
                    rubAt=now-4*(1-lastPose)*InTime;
                    rubThrough=rubAt+.54;rubX=rubV=handX=handV=0;
                }else{
                    rubX=handX=(lastPose-.5)*4;
                    rubV=handV=lastLeanSpeed*4;
                    rubThrough=now+.26;
                }
            }else{
                rubAt=Ready(now)+(Sleeping(gesture)||gesture==7?Wake:0);
                rubThrough=rubAt+.54;rubX=rubV=handX=handV=0;
            }
        }
        Active(now);
        rubThrough=Math.Max(rubThrough,now);
        rubTarget=Math.Max(-1,Math.Min(1,(x-96)/39));
    }
    static double DemoRub(double t){
        if(t<InTime)return .25*Math.Max(0,t/InTime);
        double end=Duration(18)-InTime;
        if(t>end)return .75+.25*(t-end)/InTime;
        double u=(t-InTime)/(end-InTime);
        return .5+.215*Math.Sin(4*Math.PI*u)*Ease(u/.157)*Ease((1-u)/.157);
    }
    void PetPose(double now,double delta,ref int clip,ref double step){
        if(RubBlocked(now)){StopRub();return;}
        double age=now-rubAt,release=now-rubThrough;
        if(rubAt<0 || release>=.50+InTime)return;
        clip=18;

        if(release>=.50){step=.75+.25*(release-.50)/InTime;return;}
        // A small predictive lead near reversal, followed by an underdamped
        // follower. Let go of the target before the eyes start to open.
        double target=(rubTarget*.89+.073*Math.Sin(11*age))*(1-Ease((release-.028)/.206));
        int steps=Math.Max(1,(int)Math.Ceiling(delta*180));
        double dt=delta/steps;
        for(int i=0;i<steps;i++){
            handV+=((target-handX)*986-56*handV)*dt;
            handX+=handV*dt;
            rubV+=((handX+.012*handV-rubX)*337-25*rubV)*dt;
            rubV=Math.Max(-5.54,Math.Min(5.54,rubV));
            rubX+=rubV*dt;
        }
        if(age<InTime){step=.25*Math.Max(0,age/InTime);return;}
        step=.5+.25*Math.Max(-.997,Math.Min(.997,rubX))*Ease((age-InTime)/.153)*(1-Ease((release-.36)/.14));
    }
    static int RubArt(ref double step){
        if(step<=.25){step*=4;return 19;}
        if(step>=.75){step=(1-step)*4;return 19;}
        step=(step-.25)*2;return 18;
    }
    double EndRub(double from,double u){
        if(from<=.25)return from*(1-Ease(u));
        if(from>=.75)return from+(1-from)*Ease(u);
        if(u>=.53)return .75+.25*(u-.53)/.47;
        double v=u/.53;
        double carry=exitLeanSpeed*exitLength*.53*v*(1-v)*(1-v);
        return Math.Max(.251,Math.Min(.749,from+(.5-from)*Ease(v)+carry));
    }
}
