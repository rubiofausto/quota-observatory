using System;
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using JsonObject = System.Collections.Generic.Dictionary<string,object>;

static class AntigravityQuota
{
    static object Field(JsonObject obj,string key) {
        object value;
        return obj!=null && obj.TryGetValue(key,out value)?value:null;
    }

    static JsonObject Query(int port,string token,string method,string body) {
        var request=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:"+port+
            "/exa.language_server_pb.LanguageServerService/"+method);
        request.Proxy=null;
        request.AllowAutoRedirect=false;
        request.Method="POST";
        request.ContentType="application/json";
        request.Timeout=request.ReadWriteTimeout=8000;
        request.Headers["connect-protocol-version"]="1";
        request.Headers["x-codeium-csrf-token"]=token;
        byte[] payload=Encoding.UTF8.GetBytes(body);
        request.ContentLength=payload.Length;
        using(var stream=request.GetRequestStream())stream.Write(payload,0,payload.Length);
        using(var response=request.GetResponse())
        using(var reader=new StreamReader(response.GetResponseStream()))
            return new JavaScriptSerializer().Deserialize<JsonObject>(reader.ReadToEnd());
    }

    static JsonObject Limit(JsonObject bucket,int minutes) {
        object raw=Field(bucket,"remainingFraction");
        double left;
        if(raw==null || !Double.TryParse(Convert.ToString(raw,CultureInfo.InvariantCulture),NumberStyles.Float,
            CultureInfo.InvariantCulture,out left) || !(left>=0 && left<=1))return null;
        var result=new JsonObject{{"usedPercent",100*(1-left)},{"windowDurationMins",minutes}};
        DateTimeOffset reset;
        if(DateTimeOffset.TryParse(Field(bucket,"resetTime") as string,CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal,out reset))result["resetsAt"]=reset.ToUnixTimeSeconds();
        return result;
    }

    internal static JsonObject GeminiLimits(JsonObject summary,JsonObject status) {
        var groups=Field(Field(summary,"response") as JsonObject,"groups") as IList;
        if(groups==null)return null;
        var tier=Field(Field(status,"userStatus") as JsonObject,"userTier") as JsonObject;
        var match=Regex.Match(Convert.ToString(Field(tier,"id"))+" "+Convert.ToString(Field(tier,"name")),
            @"\b(free|starter|pro|plus|ultra)\b",RegexOptions.IgnoreCase);
        string plan=match.Success?match.Value.ToUpperInvariant():null;
        if(plan=="STARTER")plan="FREE";
        foreach(var group in groups.OfType<JsonObject>()) {
            var buckets=Field(group,"buckets") as IList;
            if(buckets==null)continue;
            JsonObject primary=null,weekly=null;
            bool hasShort=false;
            bool gemini=Regex.IsMatch(Convert.ToString(Field(group,"displayName")),@"^Gemini(?: models?|\s*模型)?$",RegexOptions.IgnoreCase);
            foreach(var bucket in buckets.OfType<JsonObject>()) {
                var id=Convert.ToString(Field(bucket,"bucketId"));
                if(!gemini && !id.StartsWith("gemini-",StringComparison.OrdinalIgnoreCase))continue;
                switch(Field(bucket,"window") as string) {
                    case "weekly": weekly=Limit(bucket,10080);break;
                    case "5h": hasShort=true;primary=Limit(bucket,300);break;
                }
            }
            if(primary==null && weekly==null)continue;
            return new JsonObject{{"type","antigravity"},{"state","ready"},{"at",DateTime.UtcNow.ToString("o")},
                {"planType",plan},{"primary",primary},{"secondary",weekly},{"weeklyOnly",weekly!=null && !hasShort}};
        }
        return null;
    }

    public static JsonObject Read() {
        var missing=new JsonObject{{"type","antigravity"},{"state","waiting"}};
        var dir=new DirectoryInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".gemini","antigravity","daemon"));
        if(!dir.Exists)return missing;
        FileInfo[] files;
        try {files=dir.GetFiles("hub_*.json");}
        catch(IOException){return missing;} catch(UnauthorizedAccessException){return missing;}
        foreach(var file in files.OrderByDescending(f=>f.LastWriteTimeUtc)) {
            try {
                var hub=new JavaScriptSerializer().Deserialize<JsonObject>(File.ReadAllText(file.FullName));
                int pid,port;
                if(!Int32.TryParse(Convert.ToString(Field(hub,"pid")),out pid) ||
                    !Int32.TryParse(Convert.ToString(Field(hub,"httpPort")),out port) || port<1 || port>65535 ||
                    file.Name!="hub_"+port+".json")continue;
                using(var process=Process.GetProcessById(pid)) {
                    if(!process.ProcessName.Equals("language_server",StringComparison.OrdinalIgnoreCase) ||
                        !process.MainModule.FileName.EndsWith(@"\antigravity\resources\bin\language_server.exe",StringComparison.OrdinalIgnoreCase))continue;
                    string token=Field(hub,"csrfToken") as string;
                    if(String.IsNullOrEmpty(token))continue;
                    var before=Query(port,token,"GetUserStatus","{}");
                    var account=Field(Field(before,"userStatus") as JsonObject,"email") as string;
                    if(String.IsNullOrWhiteSpace(account)) {
                        missing["state"]="signedOut";return missing;
                    }
                    JsonObject summary=null;
                    try {summary=Query(port,token,"RetrieveUserQuotaSummary","{\"forceRefresh\":true}");}
                    catch(WebException e) {if(e.Response!=null)e.Response.Dispose();}
                    var status=Query(port,token,"GetUserStatus","{}");
                    if(!String.Equals(account,Field(Field(status,"userStatus") as JsonObject,"email") as string,
                        StringComparison.OrdinalIgnoreCase)) {
                        missing["state"]="syncing";return missing;
                    }
                    var quota=GeminiLimits(summary,status)??missing;
                    if(quota==missing)quota["state"]="error";
                    quota["cacheScope"]=CodexQuota.AccountKey(account.Trim().ToLowerInvariant());
                    var user=Field(status,"userStatus") as JsonObject;
                    var displayName=(Field(user,"name") ?? Field(user,"displayName")) as string;
                    if(!String.IsNullOrWhiteSpace(displayName) && !displayName.Contains("@"))quota["accountName"]=displayName.Trim();
                    return quota;
                }
            } catch(WebException e) {
                var response=e.Response as HttpWebResponse;
                using(response)missing["state"]=response!=null && response.StatusCode==HttpStatusCode.Unauthorized?"signedOut":"error";
                return missing;
            } catch(ArgumentException) {} catch(InvalidOperationException) {} catch(IOException) {}
              catch(UnauthorizedAccessException) {} catch(System.ComponentModel.Win32Exception) {}
        }
        return missing;
    }
}
