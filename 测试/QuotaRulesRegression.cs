using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Map = System.Collections.Generic.Dictionary<string,object>;

static class QuotaRulesRegression
{
    static readonly DateTimeOffset Now=new DateTimeOffset(2026,1,2,12,0,0,TimeSpan.Zero);
    static void Check(bool result,string message) {
        if(!result)throw new Exception(message);
    }
    static Map Window(int used,int duration,long reset) {
        return new Map{{"usedPercent",used},{"windowDurationMins",duration},{"resetsAt",reset}};
    }
    static Map Quota(string name,int used,DateTimeOffset at) {
        return new Map{{"ok",true},{"at",at.ToString("o")},{"accountName",name},
            {"primary",Window(used,300,Now.AddHours(1).ToUnixTimeSeconds())}};
    }
    static Map State(string state) {return new Map{{"state",state}};}
    static bool Cached(Map result) {return result.ContainsKey("cached") && Equals(result["cached"],true);}
    static int Used(Map result) {return Convert.ToInt32(((Map)result["primary"])["usedPercent"]);}

    static void CheckPortable(Assembly app,string work) {
        const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic;
        var prefs=app.GetType("DesktopPreferences",true);
        var defaults=Activator.CreateInstance(prefs);
        foreach(var key in new[]{"network","lan","matches","mainlandWarning"})
            Check(Equals(prefs.GetProperty(key).GetValue(defaults),false),"Unexpected default: "+key);
        var update=app.GetType("PortableUpdate",true);
        var find=update.GetMethod("Find",flags);
        Func<string,object> lookup=json=>find.Invoke(null,new object[]{json});
        var package=Path.Combine(Path.GetDirectoryName(app.Location),"quota-observatory-win-x64.zip");
        if(!File.Exists(package))return;
        var data=File.ReadAllBytes(package);
        string digest;
        using(var sha=System.Security.Cryptography.SHA256.Create())
            digest="sha256:"+BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant();
        var release="[{\"tag_name\":\"v99.0.0\",\"prerelease\":true,\"draft\":false,\"assets\":[{"+
            "\"name\":\"quota-observatory-win-x64.zip\",\"digest\":\""+digest+"\",\"browser_download_url\":"+
            "\"https://github.com/rubiofausto/quota-observatory-windows/releases/download/v99.0.0/quota-observatory-win-x64.zip\"}]}]";
        Check(lookup(release)!=null && lookup(release.Replace("false","true"))==null &&
            lookup(release.Replace("v99.","v0."))==null,"Release channel selection");
        var apply=update.GetMethod("Apply",flags);
        var target=Path.Combine(work,"portable");
        Directory.CreateDirectory(target);
        var original=Path.Combine(target,"余量观测台.exe");
        var other=Path.Combine(target,"personal.txt");
        File.WriteAllText(original,"previous");
        File.WriteAllText(other,"original");
        Action<string,Action> install=(hash,restart)=>apply.Invoke(null,new object[]{data,hash,target,restart});
        try {install("sha256:bad",()=>{});Check(false,"Accepted altered package");}
        catch(TargetInvocationException ex) {Check(ex.InnerException is InvalidDataException,"Wrong digest failure");}
        try {install(digest,()=>{throw new IOException("simulate failure");});Check(false,"Expected rollback");}
        catch(TargetInvocationException ex) {Check(ex.InnerException.Message=="simulate failure","Unexpected install error "+ex.InnerException);}
        Check(File.ReadAllText(original)=="previous" && !File.Exists(Path.Combine(target,"界面","panel.js")),"Rollback failed");
        bool restarted=false;
        install(digest,()=>{restarted=true;});
        Check(restarted && File.ReadAllText(other)=="original" && File.Exists(Path.Combine(target,"界面","desktop-options.js")) &&
            new FileInfo(original).Length==new FileInfo(app.Location).Length,"Portable update failed");
        Console.WriteLine("PASS: private defaults, release selection, checksum, update and rollback.");
    }

    static void Main(string[] args) {
        var app=Assembly.LoadFrom(args[0]);
        var work=args[1];
        CheckPortable(app,work);
        var cacheType=app.GetType("QuotaCache",true);
        const BindingFlags member=BindingFlags.Instance|BindingFlags.NonPublic;
        var constructor=cacheType.GetConstructor(member,null,new[]{typeof(string)},null);
        var resolve=cacheType.GetMethod("Resolve",member);
        Func<string,object> cache=name=>constructor.Invoke(new object[]{Path.Combine(work,name)});
        Func<object,Map,string,Map> read=(store,data,owner)=>(Map)resolve.Invoke(store,new object[]{data,owner});
        var current=cache("accounts.json");
        Check(!Cached(read(current,Quota("Alpha",85,Now),"A")), "Fresh A must stay live");
        Check(!read(current,State("syncing"),"B").ContainsKey("primary"), "A appeared while switching to B");
        Check(!read(current,State("error"),"B").ContainsKey("primary"), "Unknown B received A's cache");
        Check(!read(current,State("error"),null).ContainsKey("primary"), "Unverified account received a cache");
        Check(!Cached(read(current,Quota("Beta",31,Now),"B")), "Fresh B must stay live");
        var reopened=cache("accounts.json");
        var alpha=read(reopened,State("error"),"A");
        var beta=read(reopened,State("error"),"B");
        Check(Cached(alpha) && Used(alpha)==85 && Equals(alpha["accountName"],"Alpha"), "A's quota/name did not survive restart");
        Check(Cached(beta) && Used(beta)==31 && Equals(beta["accountName"],"Beta"), "B's quota/name did not survive restart");
        Check(!read(reopened,State("signedOut"),"A").ContainsKey("primary"), "Logout leaked A's cache");
        Check(!read(reopened,State("error"),null).ContainsKey("primary"), "Failed account identification leaked a cache");
        var noWindows=new Map{{"ok",true},{"at",Now.AddMinutes(1).ToString("o")}};
        var recovered=read(reopened,noWindows,"A");
        Check(Cached(recovered) && !recovered.ContainsKey("ok") && Used(recovered)==85,"Empty success replaced A's cache");
        Check(Used(read(reopened,Quota("Alpha",101,Now.AddMinutes(2)),"A"))==85,"Invalid percentage replaced a cache");
        Check(Used(read(reopened,Quota("Alpha",70,Now.AddMinutes(-1)),"A"))==85,"Out-of-order read replaced a cache");
        Check(Used(read(reopened,Quota("Alpha",70,Now.AddMinutes(1)),"A"))==70,"New reading did not supersede an old cache");
        Check(!read(reopened,State("error"),"C").ContainsKey("primary"),"New account acquired another account's reading");

        var legacyRecord="{\"scope\":\"A\",\"at\":\"2026-01-02T12:00:00Z\",\"primary\":{\"usedPercent\":47}}";
        File.WriteAllText(Path.Combine(work,"legacy-account.json"),legacyRecord);
        Check(Used(read(cache("legacy-account.json"),State("error"),"A"))==47,"Legacy stable account's reading was lost");
        File.WriteAllText(Path.Combine(work,"legacy-file.json"),legacyRecord.Replace("\"A\"","\"123456:1234\""));
        Check(!read(cache("legacy-file.json"),State("error"),"A").ContainsKey("primary"),"A file stamp acquired account ownership");

        var codex=app.GetType("CodexQuota",true);
        var backups=cacheType.GetMethod("Backups",member);
        var updatePlan=cacheType.GetMethod("UpdateKnownPlan",member);
        var subscriptions=cache("subscriptions.json");
        string[] plans={"plus","free","pro","Go","unknown",null};
        for(int i=0;i<plans.Length;i++) {
            var quota=Quota("Account "+i,i,Now.AddMinutes(i));
            if(plans[i]!=null)quota["planType"]=plans[i];
            read(subscriptions,quota,i.ToString());
        }
        subscriptions=cache("subscriptions.json");
        Func<string,Map[]> list=owner=>(Map[])backups.Invoke(subscriptions,new object[]{"codex",owner});
        Check(String.Join(",",Array.ConvertAll(list("1"),entry=>(string)entry["key"]))=="3,2,0", "Free main did not retain all three paid backups");
        Check(String.Join(",",Array.ConvertAll(list("0"),entry=>(string)entry["key"]))=="3,2", "Backups included the current or an unconfirmed account");
        updatePlan.Invoke(subscriptions,new object[]{"3","free"});
        subscriptions=cache("subscriptions.json");
        Check(list("0").Length==1 && Cached(read(subscriptions,State("error"),"3")), "Downgrade must hide the backup and preserve its quota cache");

        var card=cacheType.GetMethod("Card",member);
        foreach(var agent in new[]{"codex","claude","antigravity","grok"}) {
            var store=cache("multi-"+agent+".json");
            Func<Map,string,Map> show=(data,owner)=>(Map)card.Invoke(store,new object[]{agent,data,owner});
            string paid=agent=="claude"?"Max":agent=="grok"?"Premium":agent=="antigravity"?"ULTRA":"plus";
            for(int i=0;i<7;i++) {
                var row=Quota(null,10+i,Now.AddMinutes(i));
                row["planType"]=i==6?"unknown":i==5?"free":paid;
                if(agent=="grok")row["verifiedOwner"]=true;
                if(agent=="claude")row["organization"]="workspace-"+i;
                show(row,"key"+i);
            }
            var main=show(State("error"),"key5");
            var rows=(Map[])main["backupAccounts"];
            Check(Cached(main) && Used(main)==15 && Equals(main["accountName"],"账号 6"),agent+" main owner/label");
            Check(String.Join(",",Array.ConvertAll(rows,r=>(string)r["key"]))=="key4,key3,key2",agent+" filter or sort");
            Check(!rows[0].ContainsKey("organization") && !rows[0].ContainsKey("verifiedOwner"),"Private fields in backup");
            foreach(string state in new[]{"signedOut","syncing","error"}) {
                var blank=show(State(state),state=="error"?null:"key0");
                Check(!blank.ContainsKey("accountKey") && !blank.ContainsKey("primary") && !blank.ContainsKey("backupAccounts"),agent+" stale card");
            }
            Check(!show(Quota("unbound",66,Now),null).ContainsKey("primary"),agent+" unconfirmed owner");
            if(agent=="claude") {
                var different=State("error");
                different["organization"]="other";
                Check(!show(different,"key0").ContainsKey("primary"),"Cross-workspace cache");
            }
            store=cache("multi-"+agent+".json");
            Check(Used(show(State("error"),"key1"))==11,agent+" switch back");
        }
        foreach(var agent in new[]{"codex","claude","antigravity","grok"}) {
            string file=agent+"-offline.json";
            var store=cache(file);
            Func<Map,string,Map> show=(data,owner)=>(Map)card.Invoke(store,new object[]{agent,data,owner});
            Check(!show(State("waiting"),null).ContainsKey("primary"),agent+" invented an offline reading");
            var single=Quota("Alpha",72,Now);
            single["secondary"]=Window(97,10080,Now.AddDays(2).ToUnixTimeSeconds());
            if(agent=="grok")single["verifiedOwner"]=true;
            Check(Equals(show(single,"A")["weeklyOnly"],false),agent+" hid its five-hour quota");
            store=cache(file);
            foreach(var state in new[]{"waiting","error"}) {
                var offline=show(State(state),null);
                Check(Cached(offline) && Used(offline)==72 && Equals(offline["at"],single["at"]) &&
                    Convert.ToInt64(((Map)offline["secondary"])["resetsAt"])==Now.AddDays(2).ToUnixTimeSeconds(),
                    agent+" lost quota or reset");
                Check(!offline.ContainsKey("accountKey") && !offline.ContainsKey("accountName") &&
                    !offline.ContainsKey("backupAccounts"),agent+" claimed an active account");
            }
            Check(!show(State("syncing"),null).ContainsKey("primary"),agent+" cached during a switch");
            Check(!show(State("signedOut"),null).ContainsKey("primary"),agent+" cached on logout");
            store=cache(file);
            Check(!show(State("waiting"),null).ContainsKey("primary"),agent+" restored a logged-out account");
            Check(Used(show(State("error"),"A"))==72,agent+" lost the confirmed account's history");
            single["at"]=Now.AddHours(1).ToString("o");
            single["primary"]=null;
            var fresh=show(single,"A");
            Check(!Cached(fresh) && Equals(fresh["weeklyOnly"],true),agent+" missed the weekly-only reading");
            store=cache(file);
            var week=show(State("waiting"),null);
            Check(Cached(week) && Equals(week["weeklyOnly"],true) && week["primary"]==null &&
                Convert.ToInt32(((Map)week["secondary"])["usedPercent"])==97,agent+" lost the cached week");
            Check(!show(State("error"),"B").ContainsKey("secondary") &&
                !show(State("waiting"),null).ContainsKey("secondary"),agent+" showed A after identifying B");
            show(Quota("Beta",12,Now.AddHours(2)),"B");
            Check(!show(State("waiting"),null).ContainsKey("primary"),agent+" guessed between accounts");
        }
        var unverified=cache("unverified-grok.json");
        read(unverified,Quota("Old",54,Now),"A");
        Check(!((Map)card.Invoke(unverified,new object[]{"grok",State("waiting"),null})).ContainsKey("primary"),
            "An unverified legacy Grok cache appeared offline");
        Console.WriteLine("PASS: four agents offline, weekly-only, reset, sign-out and recovery.");

        var belongs=app.GetType("GrokDesktopQuota",true).GetMethod("BelongsToAccount",BindingFlags.Static|BindingFlags.NonPublic);
        Func<int,string,string,bool> same=(delta,a,b)=>(bool)belongs.Invoke(null,new object[]{Now.AddSeconds(delta),Now,a,b});
        Check(same(1,null,null) && !same(-1,null,null) && !same(1,"one","two"),"Grok stale or wrong team");
        Console.WriteLine("PASS: four agent backup lists, ownership, organization and stale Grok records.");

        var authKey=codex.GetMethod("ReadAuthAccountKey",BindingFlags.Static|BindingFlags.NonPublic);
        var auth=Path.Combine(work,"sample-auth.json");
        Func<string> key=()=>(string)authKey.Invoke(null,new object[]{auth});
        File.WriteAllText(auth,"{\"tokens\":{\"account_id\":\"fixture-A\"}}");
        var first=key();
        File.WriteAllText(auth,"{\"tokens\":{\"account_id\":\"fixture-A\",\"access_token\":\"different fixture contents\"}}");
        Check(first!=null && key()==first,"Same account changes when its authentication file is refreshed");
        File.WriteAllText(auth,"{\"tokens\":{\"account_id\":\"fixture-B\"}}");
        Check(key()!=null && key()!=first,"Changing accounts did not change the owner");
        File.WriteAllText(auth,"{");
        Check(key()==null,"An incomplete authentication file produced an owner");

        var orb=app.GetType("FloatingQuotaWindow",true).GetMethod("ReadRemaining",BindingFlags.Static|BindingFlags.NonPublic);
        Func<Map,DateTimeOffset,double?> remaining=(quota,now)=>(double?)orb.Invoke(null,new object[]{quota,now});
        var cached=new Map{{"primary",Window(89,300,Now.ToUnixTimeSeconds())},{"cached",true}};
        Check(remaining(cached,Now.AddSeconds(-1))==11,"Floating dial lost the last good reading before reset");
        Check(remaining(cached,Now)==100,"Floating dial did not reach 100 at five-hour reset");
        var predicted=Window(41,300,0);
        predicted["resetsAt"]=null;
        predicted["estimatedResetsAt"]=Now.ToUnixTimeSeconds();
        cached["primary"]=predicted;
        Check(remaining(cached,Now.AddSeconds(-1))==59 && remaining(cached,Now)==100,"Missed estimated five-hour reset");
        predicted["resetsAt"]=Now.AddMinutes(5).ToUnixTimeSeconds();
        Check(remaining(cached,Now)==59,"An estimate overrode an exact five-hour reset");
        cached["primary"]=Window(89,60,Now.ToUnixTimeSeconds());
        Check(remaining(cached,Now)==null,"A non-five-hour window was treated as five-hour quota");
        var onlyWeek=new Map{{"weeklyOnly",true},{"secondary",Window(36,10080,Now.AddDays(1).ToUnixTimeSeconds())}};
        Check(remaining(onlyWeek,Now)==64,"Weekly-only floating dial shows a placeholder");
        var weekOrb=app.GetType("FloatingQuotaWindow",true).GetMethod("ReadWeekly",BindingFlags.Static|BindingFlags.NonPublic);
        Func<Map,DateTimeOffset,double?> weekly=(quota,now)=>(double?)weekOrb.Invoke(null,new object[]{quota,now});
        var both=new Map{{"primary",Window(2,300,Now.AddHours(1).ToUnixTimeSeconds())},
            {"secondary",Window(28,10080,Now.AddDays(2).ToUnixTimeSeconds())}};
        Check(remaining(both,Now)==98 && weekly(both,Now)==72,"Floating ring mixed five-hour and weekly quota");
        Check(weekly(new Map{{"primary",Window(2,300,0)}},Now)==null,"Floating ring invented a weekly quota");
        var expiredWeek=new Map{{"secondary",Window(28,10080,Now.ToUnixTimeSeconds())}};
        Check(weekly(expiredWeek,Now)==null,"Floating ring kept a weekly reading past its own reset");
        expiredWeek["cached"]=true;
        Check(weekly(expiredWeek,Now)==72,"Floating ring dropped the cached weekly reading");
        var describe=app.GetType("FloatingQuotaWindow",true).GetMethod("Describe",BindingFlags.Static|BindingFlags.NonPublic);
        var estimatedWeek=Window(28,10080,0);
        estimatedWeek["resetsAt"]=null;
        estimatedWeek["estimatedResetsAt"]=Now.AddDays(2).AddHours(5).ToUnixTimeSeconds();
        var hover=(string)describe.Invoke(null,new object[]{new Map{{"primary",Window(2,300,Now.AddHours(2).ToUnixTimeSeconds())},
            {"secondary",estimatedWeek}},Now});
        Check(hover=="5\t98%\t2 小时后\nw\t72%\t2 天 5 小时后","Floating hover card lost the estimated weekly reset: "+hover);
        Console.WriteLine("PASS: account changes, cache fallback, legacy migration, and floating dial expiry.");
    }
}
