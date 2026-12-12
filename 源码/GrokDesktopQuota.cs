using System;
using System.Globalization;
using System.IO;
using System.Web.Script.Serialization;
using JsonObject = System.Collections.Generic.Dictionary<string,object>;

static class GrokDesktopQuota
{
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer();

    public static string AppDataFolder() {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Grok Bot");
    }

    public static string PersistenceFolder() {
        return Path.Combine(AppDataFolder(),"sand-client-persistence");
    }

    static object Field(JsonObject obj,string key) {
        object value;
        return obj!=null && obj.TryGetValue(key,out value)?value:null;
    }

    public static JsonObject State(string state) {
        return new JsonObject{{"type","grok"},{"state",state}};
    }

    static string AccountId(out DateTimeOffset changed) {
        changed=DateTimeOffset.MinValue;
        string id=null;
        var folder=PersistenceFolder();
        if(!Directory.Exists(folder))return null;
        foreach(var path in Directory.GetFiles(folder,"*.blob")) {
            try {
                var root=Json.DeserializeObject(File.ReadAllText(path)) as JsonObject;
                var value=Field(root,"value");
                var text=value as string;
                if(text==null || !text.StartsWith("grok|",StringComparison.Ordinal) || text.Length<=5)continue;
                if(id!=null && id!=text)return String.Empty;
                id=text;
                var stamp=new DateTimeOffset(File.GetLastWriteTimeUtc(path));
                if(stamp>changed)changed=stamp;
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
              catch(ArgumentException) {} catch(InvalidOperationException) {}
        }
        return id;
    }

    internal static bool BelongsToAccount(DateTimeOffset at,DateTimeOffset changed,object selectedTeam,object readingTeam) {
        return at>=changed && Equals(selectedTeam,readingTeam);
    }

    static JsonObject ReadUsageCache(DateTimeOffset changed) {
        var folder=PersistenceFolder();
        if(!Directory.Exists(folder))return null;
        JsonObject best=null;
        DateTimeOffset bestAt=DateTimeOffset.MinValue;
        foreach(var path in Directory.GetFiles(folder,"*.blob")) {
            try {
                var root=Json.DeserializeObject(File.ReadAllText(path)) as JsonObject;
                var value=Field(root,"value") as JsonObject;
                if(value==null)continue;
                if(!String.Equals(Field(value,"kind") as string,"present",StringComparison.Ordinal))continue;
                var reading=Field(value,"reading") as JsonObject;
                var usage=Field(reading,"usage") as JsonObject;
                if(usage==null || Field(usage,"percentUsed")==null)continue;
                long readAtMs;
                DateTimeOffset at=DateTimeOffset.MinValue;
                if(Int64.TryParse(Convert.ToString(Field(reading,"readAtMs"),CultureInfo.InvariantCulture),NumberStyles.Integer,
                    CultureInfo.InvariantCulture,out readAtMs) && readAtMs>0)
                    at=DateTimeOffset.FromUnixTimeMilliseconds(readAtMs);
                else at=File.GetLastWriteTimeUtc(path);
                if(!BelongsToAccount(at,changed,Field(value,"selectedTeamId"),Field(usage,"readForTeamId")))continue;
                if(best!=null && at==bestAt)return null;
                if(best!=null && at<bestAt)continue;
                best=usage;
                bestAt=at;
                best["__readAt"]=at.UtcDateTime.ToString("o");
                object expires=Field(value,"expiresAtMs");
                if(expires!=null)best["__expiresAtMs"]=expires;
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
              catch(ArgumentException) {} catch(InvalidOperationException) {}
              catch(FormatException) {} catch(OverflowException) {}
        }
        return best;
    }

    static bool? SignedIn() {
        try {
            var path=Path.Combine(AppDataFolder(),"desktop-status.json");
            if(!File.Exists(path))return null;
            var status=Json.DeserializeObject(File.ReadAllText(path)) as JsonObject;
            object signed;
            if(status!=null && status.TryGetValue("signedIn",out signed)) {
                if(signed is bool)return (bool)signed;
                bool parsed;
                if(Boolean.TryParse(Convert.ToString(signed),out parsed))return parsed;
            }
            return null;
        } catch(IOException) {return null;} catch(UnauthorizedAccessException) {return null;}
          catch(ArgumentException) {return null;} catch(InvalidOperationException) {return null;}
    }

    static JsonObject WeeklyWindow(JsonObject usage) {
        object raw=Field(usage,"percentUsed");
        double used;
        if(raw==null || !Double.TryParse(Convert.ToString(raw,CultureInfo.InvariantCulture),NumberStyles.Float,
            CultureInfo.InvariantCulture,out used) || Double.IsNaN(used) || Double.IsInfinity(used))return null;
        used=Math.Max(0,Math.Min(100,used));
        var window=new JsonObject{{"usedPercent",used},{"windowDurationMins",10080}};
        long resetMs;
        if(Int64.TryParse(Convert.ToString(Field(usage,"nextResetMs"),CultureInfo.InvariantCulture),NumberStyles.Integer,
            CultureInfo.InvariantCulture,out resetMs) && resetMs>0)
            window["resetsAt"]=resetMs/1000.0;
        return window;
    }

    static string PlanType(JsonObject usage) {
        if(Equals(Field(usage,"isSandTrial"),true))return "Trial";
        var name=Field(usage,"unifiedPlanName") as string;
        if(String.IsNullOrWhiteSpace(name))name=Field(usage,"grokPlanLabel") as string;
        if(String.IsNullOrWhiteSpace(name))return null;
        if(name.Equals("Grok Bot Plan",StringComparison.OrdinalIgnoreCase))return "Grok";
        return name.Trim();
    }

    public static JsonObject Read() {
        var missing=State("waiting");
        try {
            if(!Directory.Exists(AppDataFolder()))return missing;
            var signedIn=SignedIn();
            if(!signedIn.HasValue)return missing;
            if(!signedIn.Value)return State("signedOut");
            DateTimeOffset changed,after;
            var account=AccountId(out changed);
            if(account==null)return missing;
            if(account.Length==0)return State("syncing");
            var usage=ReadUsageCache(changed);
            signedIn=SignedIn();
            if(signedIn==false)return State("signedOut");
            if(account!=AccountId(out after) || changed!=after)return State("syncing");
            var scope=CodexQuota.AccountKey(account.Trim().ToLowerInvariant());
            missing["cacheScope"]=scope;
            missing["verifiedOwner"]=true;
            if(!signedIn.HasValue || usage==null)return missing;
            var weekly=WeeklyWindow(usage);
            if(weekly==null){missing["state"]="error";return missing;}
            var at=Field(usage,"__readAt") as string ?? DateTime.UtcNow.ToString("o");
            usage.Remove("__readAt");
            usage.Remove("__expiresAtMs");
            var data=new JsonObject{
                {"type","grok"},{"state","ready"},{"at",at},
                {"primary",null},{"secondary",weekly},{"weeklyOnly",true}
            };
            var plan=PlanType(usage);
            if(plan!=null)data["planType"]=plan;
            data["cacheScope"]=scope;
            data["verifiedOwner"]=true;
            return data;
        } catch(IOException) {return State("error");}
          catch(UnauthorizedAccessException) {return State("error");}
          catch(ArgumentException) {return State("error");}
          catch(InvalidOperationException) {return State("error");}
    }
}
