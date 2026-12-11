using System;
using System.Collections.Generic;
using System.IO;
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

    internal IEnumerable<KeyValuePair<string,Dictionary<string,object>>> Readings { get { return accounts; } }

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
            bool supplements=saved!=null && organization!=null && Observed(data)==Observed(saved) &&
                (savedOrganization==null || (organization==savedOrganization &&
                    (Estimate(data,"primary")!=Estimate(saved,"primary") || Estimate(data,"secondary")!=Estimate(saved,"secondary"))));
            if(hasReading && (saved==null || Observed(data)>Observed(saved) || supplements)) {
                saved=new Dictionary<string,object>();
                foreach(var key in ReadingFields)saved[key]=Field(data,key);
                if(data.ContainsKey("organization"))saved["organization"]=data["organization"];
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
    internal string LatestScope() {
        string best=null;
        var bestAt=DateTimeOffset.MinValue;
        foreach(var pair in accounts) {
            var at=Observed(pair.Value);
            if(at>bestAt) { bestAt=at; best=pair.Key; }
        }
        return best;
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
