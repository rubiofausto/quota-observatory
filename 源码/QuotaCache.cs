using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

sealed class QuotaCache
{
    static readonly string[] ReadingFields={"at","primary","secondary","weeklyOnly","accountName","planType"};
    readonly string path;
    readonly JavaScriptSerializer json=new JavaScriptSerializer();
    readonly Dictionary<string,Dictionary<string,object>> accounts=new Dictionary<string,Dictionary<string,object>>(StringComparer.Ordinal);

    internal QuotaCache(string path) {
        this.path=path;
        try {
            if(!File.Exists(path))return;
            var root=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(path));
            if(root==null)return;
            var legacy=Field(root,"scope") as string;
            if(!String.IsNullOrEmpty(legacy)) {
                // Older Codex records used a file timestamp and length. Their account was never recorded.
                if(!legacy.Contains(":") && HasReading(root))accounts.Add(legacy,root);
                return;
            }
            foreach(var pair in root) {
                var entry=pair.Value as Dictionary<string,object>;
                if(HasReading(entry))accounts.Add(pair.Key,entry);
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {} catch(ArgumentException) {} catch(InvalidOperationException) {}
    }

    static object Field(Dictionary<string,object> data,string key) {
        object value;
        return data!=null && data.TryGetValue(key,out value)?value:null;
    }

    static DateTimeOffset Observed(Dictionary<string,object> data) {
        DateTimeOffset at;
        return DateTimeOffset.TryParse(Field(data,"at") as string,out at)?at:DateTimeOffset.MinValue;
    }

    static bool HasWindow(object value) {
        var used=Field(value as Dictionary<string,object>,"usedPercent");
        if(!(used is int || used is long || used is double || used is decimal || used is float))return false;
        var percent=Convert.ToDouble(used);
        return percent>=0 && percent<=100;
    }

    internal Dictionary<string,object> LastReading(string scope) {
        Dictionary<string,object> saved;
        return !String.IsNullOrEmpty(scope) && accounts.TryGetValue(scope,out saved)?saved:null;
    }

    static long? Estimate(Dictionary<string,object> data,string window) {
        var value=Field(Field(data,window) as Dictionary<string,object>,"estimatedResetsAt");
        return value is long || value is int ? Convert.ToInt64(value) : (long?)null;
    }

    internal void UpdateKnownPlan(string scope,string plan) {
        Dictionary<string,object> saved;
        if(!String.IsNullOrEmpty(scope) && !String.IsNullOrEmpty(plan) &&
            accounts.TryGetValue(scope,out saved) && !Equals(Field(saved,"planType"),plan)) {
            saved["planType"]=plan;
            Save();
        }
    }

    internal static bool HasReading(Dictionary<string,object> data) {
        return Observed(data)!=DateTimeOffset.MinValue && (HasWindow(Field(data,"primary")) || HasWindow(Field(data,"secondary")));
    }

    internal Dictionary<string,object> Resolve(Dictionary<string,object> data,string scope) {
        var state=Field(data,"state") as string;
        if(state=="syncing" || state=="signedOut")return data;

        bool live=state=="ready" || Equals(Field(data,"ok"),true);
        bool hasReading=HasReading(data);
        Dictionary<string,object> saved=null;
        if(!String.IsNullOrEmpty(scope)) {
            accounts.TryGetValue(scope,out saved);
            var organization=Field(data,"organization") as string;
            var savedOrganization=Field(saved,"organization") as string;
            bool verified=Equals(Field(data,"verifiedOwner"),true);
            if(saved!=null && ((organization!=null && organization!=savedOrganization) ||
                (verified && !Equals(Field(saved,"verifiedOwner"),true))))saved=null;
            bool supplements=saved!=null && Observed(data)==Observed(saved) &&
                ((organization!=null && (Estimate(data,"primary")!=Estimate(saved,"primary") ||
                    Estimate(data,"secondary")!=Estimate(saved,"secondary"))) ||
                    (Field(data,"planType")!=null && !Equals(Field(data,"planType"),Field(saved,"planType"))));
            if(hasReading && (saved==null || Observed(data)>Observed(saved) || supplements)) {
                saved=new Dictionary<string,object>();
                foreach(var key in ReadingFields)saved[key]=Field(data,key);
                if(data.ContainsKey("organization"))saved["organization"]=data["organization"];
                if(data.ContainsKey("verifiedOwner"))saved["verifiedOwner"]=data["verifiedOwner"];
                accounts[scope]=saved;
                Save();
            }
        }
        if(live && hasReading && (saved==null || Observed(data)>=Observed(saved)))return data;
        if(saved==null && !live && !hasReading)return data;

        var display=new Dictionary<string,object>(data);
        display.Remove("ok");
        if(live)display["state"]=hasReading?"snapshot":"error";
        if(saved!=null) {
            display["cached"]=true;
            foreach(var key in ReadingFields) {
                var value=Field(saved,key);
                if(value!=null || (key!="accountName" && key!="planType"))display[key]=value;
            }
        } else {
            // A reading that could not be associated with an account is never shown as a cache.
            foreach(var key in new[]{"at","primary","secondary","weeklyOnly","cached"})display.Remove(key);
        }
        return display;
    }

    static readonly HashSet<string> CodexPlans = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "go", "plus", "pro", "prolite", "promax", "team", "business", "self_serve_business_prolite",
        "self_serve_business_usage_based", "enterprise", "enterprise_cbp_automation", "enterprise_cbp_usage_based",
        "ent26", "hc_consumption", "law", "finserv", "edu", "edu_plus", "edu_pro", "sci", "sci_plus"
    };

    static bool Paid(string agent,string plan) {
        if(String.IsNullOrWhiteSpace(plan))return false;
        plan=plan.Trim().ToLowerInvariant();
        switch(agent) {
            case "codex": return CodexPlans.Contains(plan);
            case "claude": return plan=="pro" || plan=="max" || plan=="ultra" || plan=="team" || plan=="enterprise";
            case "antigravity": return plan=="plus" || plan=="pro" || plan=="ultra";
            case "grok": return plan=="premium" || plan=="premium+" || plan=="supergrok" || plan=="supergrok heavy";
            default: return false;
        }
    }

    string DisplayName(string key,Dictionary<string,object> data) {
        var name=Field(data,"accountName") as string;
        if(!String.IsNullOrWhiteSpace(name) && !name.Contains("@"))return name;
        int index=accounts.Keys.ToList().IndexOf(key);
        return index<0?null:"账号 "+(index+1);
    }

    static bool WeeklyOnly(Dictionary<string,object> data) {
        var week=Field(data,"secondary") as Dictionary<string,object>;
        return !HasWindow(Field(data,"primary")) && HasWindow(week) && Equals(Field(week,"windowDurationMins"),10080);
    }

    internal Dictionary<string,object>[] Backups(string agent,string owner) {
        if(String.IsNullOrEmpty(owner))return new Dictionary<string,object>[0];
        return accounts.Where(pair=>pair.Key!=owner && Paid(agent,Field(pair.Value,"planType") as string)
                && (agent!="grok" || Equals(Field(pair.Value,"verifiedOwner"),true)))
            .OrderByDescending(pair=>Observed(pair.Value)).Take(3)
            .Select(pair=>new Dictionary<string,object> {
                {"key",pair.Key},{"accountName",DisplayName(pair.Key,pair.Value)},{"at",Field(pair.Value,"at")},
                {"primary",Field(pair.Value,"primary")},{"secondary",Field(pair.Value,"secondary")},
                {"weeklyOnly",WeeklyOnly(pair.Value)}
            }).ToArray();
    }

    internal Dictionary<string,object> Card(string agent,Dictionary<string,object> data,string scope) {
        var state=Field(data,"state") as string;
        if(accounts.Count==1) {
            // An unavailable client can show its sole reading, without claiming a signed-in identity.
            var only=accounts.First();
            var saved=only.Value;
            if(state=="signedOut" || (!String.IsNullOrEmpty(scope) && scope!=only.Key)) {
                if(!saved.ContainsKey("hideOffline")) {
                    saved["hideOffline"]=true;
                    Save();
                }
            } else if(String.IsNullOrEmpty(scope) && (state=="waiting" || state=="error") &&
                !saved.ContainsKey("hideOffline") && (agent!="grok" || Equals(Field(saved,"verifiedOwner"),true))) {
                return new Dictionary<string,object> {
                    {"type",agent},{"state",state},{"cached",true},{"at",Field(saved,"at")},
                    {"primary",Field(saved,"primary")},{"secondary",Field(saved,"secondary")},
                    {"weeklyOnly",WeeklyOnly(saved)}
                };
            }
        }
        if(String.IsNullOrEmpty(scope) || state=="syncing" || state=="signedOut") {
            if(state!="syncing" && state!="signedOut" && state!="error")state="waiting";
            return new Dictionary<string,object>{{"type",agent},{"state",state}};
        }
        var entry=new Dictionary<string,object>(Resolve(data,scope));
        entry.Remove("organization");
        entry.Remove("cacheScope");
        entry.Remove("verifiedOwner");
        entry["weeklyOnly"]=WeeklyOnly(entry);
        entry["type"]=agent;
        entry["accountKey"]=scope;
        entry["accountName"]=DisplayName(scope,entry);
        entry["backupAccounts"]=Backups(agent,scope);
        return entry;
    }

    void Save() {
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var temp=path+".tmp";
            File.WriteAllText(temp,json.Serialize(accounts));
            if(File.Exists(path))File.Replace(temp,path,null);
            else File.Move(temp,path);
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
}
