using System;
using System.IO;
using System.Collections.Generic;
using System.Text;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Diagnostics;
using System.Linq;

sealed class PetThread {
    public string Id,Title,Path;
    public bool Recent,Unread;
    public long Updated;
    public DateTime FailedAt,WaitingAt;
    public string FailureKey{get{return Id+"-"+FailedAt.Ticks;}}
    public string WaitingKey{get{return Id+"-"+WaitingAt.Ticks;}}
    public string Link(){
        Guid id;
        if(!Guid.TryParseExact(Id,"D",out id)||id==Guid.Empty)return null;
        return "codex://threads/"+id.ToString("D");
    }
}
sealed class CursorState {
    public Limits Last;
    public long Offset;
    public bool Active;
    public DateTime Seen,FailedAt,WaitingAt,FinishedAt;
    public int Done;
    string partial="",turn="";
    DateTime requested;
    Dictionary<string,DateTime> tools=new Dictionary<string,DateTime>();
    static readonly Regex marker=new Regex(@"^\{""timestamp"":""([^""]+)""[^\r\n]{0,100}?""type"":""event_msg"",""payload"":\{""type"":""([a-z_]+)""",RegexOptions.Compiled);
    static string Field(string s,string k){
        return Regex.Match(s,"\\\""+k+"\\\":\\\"([a-zA-Z0-9_-]+)\\\"").Groups[1].Value;
    }
    static bool NonNullError(string s) {
        if(!s.Contains("\"error\""))return false;
        // Only a top-level task error counts. Never inspect tool exit codes or
        // message text. Long messages are normally absent from error records.
        try{
            var obj=new JavaScriptSerializer{MaxJsonLength=524288}.Deserialize<Dictionary<string,object>>(s);
            var msg=(Dictionary<string,object>)obj["payload"];
            object error;
            return msg.TryGetValue("error",out error)&&error!=null;
        }catch(Exception){return Regex.IsMatch(s,@",""error"":\{");}
    }
    void Reset(){
        partial=turn="";Offset=Done=0;Last=null;Active=false;tools.Clear();
        requested=Seen=FinishedAt=FailedAt=WaitingAt=DateTime.MinValue;
    }
    void Header(string line){
        if(line.Length<40 || line[0]!='{')return;
        var m=marker.Match(line);if(!m.Success)return;
        string kind=m.Groups[2].Value;
        if(kind=="token_count"){
            var q=Limits.Read(line);if(q!=null)Last=q;return;
        }
        DateTime t;
        if(!DateTime.TryParse(m.Groups[1].Value,CultureInfo.InvariantCulture,DateTimeStyles.AdjustToUniversal|DateTimeStyles.AssumeUniversal,out t))return;
        if(kind=="item_completed"){
            int at=line.IndexOf("\"item\":{",StringComparison.Ordinal);
            if(at<0)return;
            string tool=Field(line.Substring(at,Math.Min(130,line.Length-at)),"type");
            if(tool=="CommandExecution"||tool=="McpToolCall"||tool=="FileChange"){
                tools[tool]=tools["Other"]=t;
                requested=DateTime.MinValue;
            }
            return;
        }
        switch(kind){
            case "task_started":
                Active=true;Seen=t;turn=Field(line,"turn_id");tools.Clear();
                requested=FailedAt=WaitingAt=DateTime.MinValue;break;
            case "exec_approval_request":case "apply_patch_approval_request":
            case "request_permissions":case "permission_request":case "approval_request":
                if(Active)requested=t;break;
            case "approval_resolved":case "approval_response":case "permission_response":
                requested=DateTime.MinValue;tools["Resolved"]=t;break;
            case "task_complete":case "task_failed":case "turn_failed":
            case "turn_aborted":case "task_aborted":case "turn_cancelled":case "shutdown_complete":
                string tid=Field(line,"turn_id");
                if(Active&&tid!=""&&turn!=""&&tid!=turn)break;
                Seen=t;Active=false;requested=WaitingAt=DateTime.MinValue;
                bool failed=kind=="task_failed"||kind=="turn_failed"||(kind=="task_complete"&&NonNullError(line));
                FailedAt=failed?t:DateTime.MinValue;
                if(!failed&&kind=="task_complete"){Done++;FinishedAt=t;}
                break;
        }
    }
    public void ReadNotice(string id,DateTime now){
        WaitingAt=Active&&requested>now.AddHours(-2)?requested:DateTime.MinValue;
        Guid guid;
        if(!Guid.TryParseExact(id,"D",out guid))return;
        string file=Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA"),"Kalton","Notices",guid.ToString("D")+".wait");
        if(!File.Exists(file))return;
        try{
            var value=File.ReadAllText(file);
            var s=value.Split('|');long ticks;
            if(s.Length!=3||!long.TryParse(s[1],out ticks)||ticks<1||ticks>DateTime.MaxValue.Ticks)return;
            var when=new DateTime(ticks,DateTimeKind.Utc);
            DateTime end,resolved;tools.TryGetValue(s[2],out end);tools.TryGetValue("Resolved",out resolved);
            if(Active&&string.Equals(turn,s[0],StringComparison.OrdinalIgnoreCase)&&
               when>=Seen.AddSeconds(-1)&&when<=now.AddSeconds(2)&&when>now.AddHours(-2)&&end<when&&resolved<when){
                WaitingAt=when;return;
            }
            // A request may arrive one poll before the corresponding turn.
            if(when<now.AddSeconds(-5)&&File.ReadAllText(file)==value)File.Delete(file);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    public void Update(string path){
        using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
            if(f.Length==Offset)return;
            if(f.Length<Offset)Reset();
            f.Position=Offset;
            byte[] buf=new byte[65536];int n;
            while((n=f.Read(buf,0,buf.Length))>0){
                int start=0;
                while(start<n){
                    int e=Array.IndexOf(buf,(byte)10,start,n-start),count=(e<0?n:e)-start;
                    int cap=400;
                    if(partial.Length<cap){
                        int take=Math.Min(cap-partial.Length,count);
                        partial+=Encoding.ASCII.GetString(buf,start,take);
                        start+=take;count-=take;
                    }
                    if(partial.Contains("\"type\":\"token_count\""))cap=4096;
                    if(partial.Contains("\"type\":\"task_complete\""))cap=524288;
                    if(count>0&&partial.Length<cap)partial+=Encoding.ASCII.GetString(buf,start,Math.Min(count,cap-partial.Length));
                    if(e<0)break;
                    Header(partial);partial="";start=e+1;
                }
                Offset=f.Position;
            }
        }
    }
}
