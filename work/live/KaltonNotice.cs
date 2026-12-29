using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Web.Script.Serialization;

// Silent notification only. Return no decision to Codex, even if the pet is
// absent or the notification directory is unavailable. Never log the payload.
internal static class KaltonNotice {
    static int Main() {
        try {
            using(var reader=new StreamReader(Console.OpenStandardInput(),Encoding.UTF8)) {
                var json=new JavaScriptSerializer{MaxJsonLength=4194304};
                var data=json.Deserialize<Dictionary<string,object>>(reader.ReadToEnd());
                if((string)data["hook_event_name"]!="PermissionRequest")return 0;
                Guid session,turn;
                if(!Guid.TryParseExact((string)data["session_id"],"D",out session))return 0;
                if(!Guid.TryParseExact((string)data["turn_id"],"D",out turn))return 0;
                string name=Convert.ToString(data["tool_name"]);
                string type=name=="Bash"?"CommandExecution":name=="apply_patch"?"FileChange":
                    name.StartsWith("mcp__",StringComparison.Ordinal)?"McpToolCall":"Other";
                string dir=Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA"),"Kalton","Notices");
                Directory.CreateDirectory(dir);
                string target=Path.Combine(dir,session.ToString("D")+".wait");
                string temp=target+"."+Guid.NewGuid().ToString("N");
                try{
                    File.WriteAllText(temp,turn.ToString("D")+"|"+DateTime.UtcNow.Ticks+"|"+type);
                    if(File.Exists(target))File.Replace(temp,target,null);else File.Move(temp,target);
                }finally{if(File.Exists(temp))File.Delete(temp);}
            }
        }catch(Exception){}
        return 0;
    }
}
