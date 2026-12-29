using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

sealed partial class Kalton {
    readonly Canvas stage=new Canvas{Width=224,Height=416};
    readonly Border tag=new Border{CornerRadius=new CornerRadius(16),Height=34,Width=158,Visibility=Visibility.Hidden,Background=Ink("#F7272933")};
    readonly TextBlock noticeText=new TextBlock{FontFamily=new FontFamily("Microsoft YaHei UI"),FontSize=16,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
    readonly MenuItem attention=new MenuItem{Header="需要处理"},inbox=new MenuItem{Header="未读会话"};
    readonly HashSet<string> dismissed=new HashSet<string>();
    readonly int[] levels={0,0};
    readonly long[] resetWindows={0,0};
    List<PetThread> targets=new List<PetThread>(),waiting=new List<PetThread>(),failures=new List<PetThread>();
    PetThread lastFinished,burstThread,visibleAward;
    double pair=-10,noticeStart=-30,quotaUntil=-10,dreamAt=-10,nextDream=36,previewStart=-10;
    int noticeAnim,previewClip,tagKind=-1;
    string previousNotice="",quotaText="",label="",warning="";
    double warningUntil=-1;
    bool sampleYellow;
    // Tests inject a local recorder. The production route only accepts a validated GUID.
    public Action<string> Navigate=delegate(string link){using(var proc=Process.Start(new ProcessStartInfo(link){UseShellExecute=true})){}};
    void ShowThread(PetThread item){
        if(item==null)return;
        string link=item.Link();
        try{
            if(link==null)throw new InvalidOperationException();
            Navigate(link);
            if(item.FailedAt!=DateTime.MinValue)dismissed.Add(item.FailureKey);
        }catch(Exception){warningUntil=Now+5;warning="无法打开会话";}
    }
    void InitStage(){
        stage.Children.Add(scene);Canvas.SetTop(scene,40);
        stage.Children.Add(tag);Canvas.SetLeft(tag,33);
        tag.Child=noticeText;
        tag.MouseLeftButtonDown+=delegate(object o,MouseButtonEventArgs e){
            e.Handled=true;var p=tag.Tag as PetThread;
            if(p!=null)ShowThread(p);
        };
    }
    void MakeHot(TextBlock t,Action click){
        t.Cursor=Cursors.Hand;
        t.MouseLeftButtonDown+=delegate(object o,MouseButtonEventArgs e){
            e.Handled=true;
            if(Now>=manualUntil)click();
        };
    }
    void BindTargets(){
        foreach(var star in stars){
            TextBlock t=star;
            t.Width=30;t.Height=36;t.TextAlignment=TextAlignment.Center;t.Background=Brushes.Transparent;
            ToolTipService.SetInitialShowDelay(t,200);
            MakeHot(t,delegate{ShowThread(t.Tag as PetThread);});
        }
        MakeHot(more,delegate{
            var menu=new ContextMenu{PlacementTarget=more};
            foreach(var p in targets.Skip(12))AddEntry(menu.Items,p,"");
            if(menu.Items.Count>0)menu.IsOpen=true;
        });
        more.ToolTip="查看其余未读会话";
        main.MouseLeftButtonDown+=delegate(object o,MouseButtonEventArgs e){
            HandleAward(e,e.GetPosition(main));
        };
    }
    void HandleAward(MouseButtonEventArgs e,Point p){
        if(!Reward(gesture) || Now<manualUntil || visibleAward==null || !motion.HitStar(p.X,p.Y))return;
        e.Handled=true;
        ShowThread(visibleAward);
    }
    void CancelAward(){
        burst=-10;burstThread=visibleAward=null;
    }
    void AddEntry(ItemCollection menu,PetThread t,string prefix){
        string title=t.Title??"未命名会话";
        var item=Item(prefix+(title.Length>33?title.Substring(0,32)+"…":title),delegate{ShowThread(t);});
        item.ToolTip=title;menu.Add(item);
    }
    void MenuLists(){
        attention.Items.Clear();inbox.Items.Clear();
        foreach(var t in waiting)AddEntry(attention.Items,t,"？ 等待授权  ");
        foreach(var t in failures.Where(x=>!dismissed.Contains(x.FailureKey)))AddEntry(attention.Items,t,"！ 任务失败  ");
        if(failures.Any(x=>!dismissed.Contains(x.FailureKey))){
            attention.Items.Add(new Separator());
            attention.Items.Add(Item("收起失败提醒",delegate{foreach(var t in failures)dismissed.Add(t.FailureKey);}));
        }
        foreach(var t in targets)AddEntry(inbox.Items,t,"");
        inbox.IsEnabled=inbox.Items.Count>0;attention.IsEnabled=attention.Items.Count>0;
    }
    void SetupAlerts(ContextMenu menu){
        menu.Items.Add(attention);menu.Items.Add(inbox);
        menu.Opened+=delegate{MenuLists();};
        var previews=new MenuItem{Header="预览提醒与睡梦"};
        string[] items={"等待授权","任务失败","额度预警","睡梦泡泡"};
        for(int i=0;i<4;i++){
            int clip=9+i;
            previews.Items.Add(Item(items[i],delegate{Preview(clip,Now);}));
        }
        menu.Items.Add(previews);
    }
    void BeginPreview(){
        CancelAward();StopRub();manualUntil=-1;previewClip=0;
        pair=jump=heart=peek=sway=-10;
    }
    void Preview(int clip,double now){
        BeginPreview();Active(now);
        previewClip=clip;previewStart=Ready(now);
        if(Sleeping(clip) && !Sleeping(gesture))previewStart+=Doze+(gesture==7?Wake:0);
        if((clip==18||clip==24) && (Sleeping(gesture)||gesture==7))previewStart+=Wake;
    }
    void ClearTargets(){
        targets=new List<PetThread>();waiting=new List<PetThread>();failures=new List<PetThread>();
        foreach(var t in stars){t.Tag=null;t.ToolTip=null;}
        tasks=unread=0;lastFinished=null;CancelAward();
    }
    void ApplySnapshot(){
        var map=meter.Stars.ToDictionary(t=>t.Id,StringComparer.Ordinal);
        var next=new List<PetThread>();
        // Keep existing stars in place when unrelated threads are updated.
        foreach(var t in targets)if(map.ContainsKey(t.Id))next.Add(map[t.Id]);
        var occupied=new HashSet<string>(next.Select(i=>i.Id));
        next.AddRange(meter.Stars.Where(t=>!occupied.Contains(t.Id)));
        targets=next;waiting=meter.Waiting;failures=meter.Failures;
        for(int i=0;i<stars.Count;i++){
            var t=i<targets.Count?targets[i]:null;
            stars[i].Tag=t;
            string tip=t==null?null:"打开会话 · "+t.Title;
            if((string)stars[i].ToolTip!=tip)stars[i].ToolTip=tip;
        }
        if(meter.Completed>0)lastFinished=meter.CompletedThread;
        SetStats(meter.Tasks,meter.Unread,meter.Completed>0);
        UpdateGauge();
        if(waiting.Count>0)status.Header+="　待授权 "+waiting.Count;
    }
    static int Severity(double v){return v<0?0:v<=10?2:v<=20?1:0;}
    void CheckLevel(int index,int level,long reset){
        if(reset>0&&resetWindows[index]!=reset){
            resetWindows[index]=reset;levels[index]=0;
        }
        if(level==0){
            if(reset==0)levels[index]=0;
            return;
        }
        if(level>levels[index]){
            levels[index]=level;
            quotaUntil=Now+7;
            quotaText=(index==0?"5小时":"周")+"额度 ≤ "+(level==2?"10%":"20%");
        }
    }
    static double Duration(int clip){
        switch(clip){
            case 4:return .84;
            case 12:return 2.1;
            case 18:return 2.22;
            case 20:return 1.1;
            case 21:return 1.36;
            case 22:return 2.25;
            case 23:return 3.4;
            case 24:return 2.75;
            case 25:return 1;
            default:return 1.5;
        }
    }
    bool PreviewActive(double now){return previewClip!=0&&now-previewStart<Duration(previewClip);}
    PetThread focus;
    int activeKind;
    bool previewBadge;
    void AnimateNotice(double now,int n,ref int clip,ref double step){
        focus=null;activeKind=0;previewBadge=false;
        string key="";
        if(waiting.Count>0){focus=waiting[0];key=focus.WaitingKey;activeKind=9;}
        else if(failures.Count>0){
            foreach(var f in failures)if(!dismissed.Contains(f.FailureKey)){
                focus=f;key=f.FailureKey;activeKind=10;break;
            }
        }
        if(activeKind==0 && now<quotaUntil){
            activeKind=11;key=quotaText;
        }
        // Preview animation and live notification routing are independent.
        if(now<manualUntil)return;
        if(PreviewActive(now)){
            clip=previewClip;
            if(activeKind==0){previewBadge=true;activeKind=clip>=18?0:clip;}
            step=clip==18?DemoRub(now-previewStart):(now-previewStart)/Duration(clip);return;
        }
        if(key!=previousNotice || noticeAnim!=activeKind){
            previousNotice=key;noticeAnim=activeKind;noticeStart=Ready(now);
        }
        if(activeKind!=0){
            // Keep the indicator visible while other sessions continue turning.
            // Briefly look for the user again if the only remaining job is waiting.
            double elapsed=now-noticeStart;
            if(focusMode){dreamAt=-10;nextDream=now+36;return;}
            if(n==0 && activeKind==9){
                if(elapsed>=6)elapsed%=6;
                if(elapsed>=Duration(9)){clip=14;step=(elapsed-Duration(9))/(6-Duration(9));}
            }
            if(elapsed<Duration(activeKind)){clip=activeKind;step=elapsed/Duration(clip);}
            dreamAt=-10;nextDream=now+36;
        }else if(clip==1&&!focusMode&&now-awakeAt<89){
            if(now>=nextDream && restStep>.97){dreamAt=now;nextDream=now+38+chance.Next(19);}
            if(now-dreamAt<2.1){clip=12;step=(now-dreamAt)/2.1;}
        }else {dreamAt=-10;nextDream=now+36;}
    }
    void RenderNotice(double now,int clip){
        bool demo=previewBadge;
        int kind=now<warningUntil?14:activeKind;
        if(kind==0 || kind==12){tag.Visibility=Visibility.Hidden;return;}
        string quotaLabel=demo?(sampleYellow?"周额度 ≤ 20%":"周额度 ≤ 10%"):quotaText;
        bool critical=kind==10||kind==14||kind==11&&quotaLabel.Contains("10%");
        motion.CriticalQuota=kind==11&&critical;
        string text=kind==9?"?   等待授权":kind==10?"!   任务失败":kind==14?warning:quotaLabel;
        if(!demo && kind==9 && waiting.Count>1)text+=" ×"+waiting.Count;
        if(kind!=tagKind || label!=text){
            noticeText.Text=label=text;tagKind=kind;
            noticeText.Foreground=Ink(critical?"#FF8686":"#FFDE82");
        }
        var target=demo||kind==14?null:focus;
        if(tag.Tag!=target){
            tag.Tag=target;tag.ToolTip=target==null?null:"打开会话 · "+target.Title;
            tag.Cursor=target==null?Cursors.Arrow:Cursors.Hand;
        }
        tag.Visibility=Visibility.Visible;
    }
    void SampleExtras(int i){
        if(i==876)pair=14.6;
        if(i==1026)Preview(9,i/60.0);
        if(i==1116)Preview(10,i/60.0);
        if(i==1206){sampleYellow=true;meter.Quota.Week=19;UpdateGauge();Preview(11,i/60.0);}
        if(i==1296){sampleYellow=false;meter.Quota.Week=8;UpdateGauge();Preview(11,i/60.0);}
        if(i==1386){meter.Quota.Week=72;UpdateGauge();Preview(12,i/60.0);quotaUntil=-10;}
    }
}
