using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

static class ClaudePlanTests
{
    const string Account="11111111-1111-1111-1111-111111111111";
    const string OtherAccount="22222222-2222-2222-2222-222222222222";
    const string Org="33333333-3333-3333-3333-333333333333";
    const string OtherOrg="44444444-4444-4444-4444-444444444444";
    static readonly DateTime Started=DateTime.UtcNow.AddMinutes(-2);
    static readonly DateTime Older=Started.AddHours(-2), Recent=Started.AddMinutes(1);

    static int Main() {
        var root=Path.Combine(Path.GetTempPath(),"quota-claude-test-"+Guid.NewGuid().ToString("N"));
        var cache=Path.Combine(root,"Cache","Cache_Data");
        Directory.CreateDirectory(cache);
        try {
            var plan=Path.Combine(root,"claude-plan.json");
            Profile(root,Account);
            Usage(cache,Org,Recent,Older,"claude_pro");
            var reader=new ClaudeDesktopQuota(plan);
            Check(Read(reader,root,0),"Pro","Recover same workspace's cached Pro");
            Usage(cache,Org,Recent,null,null);
            Check(Read(reader,root,0),"Pro","Keep Pro on usage refresh");
            reader=new ClaudeDesktopQuota(plan);
            Check(Read(reader,root,0),"Pro","Keep Pro after restart");
            Usage(cache,Org,Recent,Recent,"claude_max");
            Check(Read(reader,root,0),"Max","Apply new Max plan");
            Usage(cache,Org,Recent,Recent.AddSeconds(-10),"claude_pro");
            Check(Read(reader,root,0),"Max","Discard older Pro plan");
            Usage(cache,Org,Recent,Recent.AddSeconds(10),"claude_free");
            Check(Read(reader,root,0),"Free","Apply an explicit downgrade");
            Usage(cache,OtherOrg,Recent,null,null);
            Check(Read(reader,root,0),null,"Never show a different workspace's plan");
            Profile(root,null);
            Check(Read(reader,root,1),null,"Hide plan on logout");
            Profile(root,OtherAccount);
            Usage(cache,Org,Recent,Older,"claude_pro");
            Check(Read(reader,root,2),null,"Never copy the old plan to a different account");
            Check(Read(new ClaudeDesktopQuota(plan),root,0),null,"Keep the account switch after restart");
            Directory.Delete(cache,true);
            Directory.CreateDirectory(Path.Combine(cache,"index-dir"));
            var simpleReader=new ClaudeDesktopQuota(Path.Combine(root,"simple-plan.json"));
            SimpleUsage(cache,Recent);
            var simple=Read(simpleReader,root,0);
            var primary=simple.ContainsKey("primary")?simple["primary"] as Dictionary<string,object>:null;
            if(!Equals(simple["state"],"ready") || primary==null || !Equals(primary["usedPercent"],37.0))
                throw new Exception("Read 37% from the new cache, got "+simple["state"]);
            SimpleUsage(cache,Older);
            if(!Equals(Read(simpleReader,root,0)["state"],"openUsage"))
                throw new Exception("Ignore new-format usage from before sign-in");
            SimpleUsage(cache,Recent,true);
            if(!Equals(Read(simpleReader,root,0)["state"],"openUsage"))
                throw new Exception("Ignore an incomplete new-format entry");
            SqlCacheHistory(root,cache);
            Forecasts(root);
            FiveHourRecoveryForecasts(root);
            BackfillForecasts(root);
            CalibratedWeeklyReset(root);
            CodeActivityForecasts(root);
            Console.WriteLine("Claude checks passed");
            return 0;
        } catch(Exception error) {
            Console.Error.WriteLine(error.Message);
            return 1;
        } finally {Directory.Delete(root,true);}
    }

    static Dictionary<string,object> Read(ClaudeDesktopQuota reader,string folder,int revision) {
        return reader.Read(revision,folder,Started);
    }
    static void Check(Dictionary<string,object> data,string expected,string label) {
        object plan;
        data.TryGetValue("planType",out plan);
        if(!Object.Equals(plan,expected))
            throw new Exception(label+" expected "+(expected??"(none)")+", got "+(plan??"(none)")+" ("+data["state"]+")");
    }
    static void Profile(string root,string account) {
        var file=Path.Combine(root,"config.json");
        File.WriteAllText(file,account==null?"{\"windowSizeWasSignedIn\":false}":"{\"lastKnownAccountUuid\":\""+account+"\"}");
        File.SetLastWriteTimeUtc(file,Started);
    }
    static void Usage(string cache,string org,DateTime at,DateTime? tierAt,string tier) {
        var data=new byte[8192+512];
        Put(data,0,0xC104CAC3); Put(data,12,256);
        const string usage="{\"five_hour\":{\"utilization\":0},\"seven_day\":{\"utilization\":0}}";
        Entry(cache,data,0,org,"",at,usage);
        if(tierAt.HasValue)
            Entry(cache,data,1,org,"?cedar_ember=1&skip_spend=1",tierAt.Value,
                "{\"five_hour\":{\"utilization\":0},\"cedar_ember\":{\"event_props\":{\"tier\":\""+tier+"\"}}}");
        File.WriteAllBytes(Path.Combine(cache,"data_1"),data);
    }
    static void Entry(string cache,byte[] data,int index,string org,string query,DateTime at,string body) {
        int offset=8192+256*index;
        var key=Encoding.ASCII.GetBytes("1/0/https://claude.ai/api/organizations/"+org+"/usage"+query);
        uint header=(uint)(1+2*index), payload=header+1;
        Put(data,offset+32,(uint)key.Length);
        Put(data,offset+40,External(cache,header,"HTTP/1.1 200 OK\0date:"+at.ToString("R")+"\0"));
        Put(data,offset+44,External(cache,payload,body));
        Put(data,offset+56,0x80000000|header);
        Put(data,offset+60,0x80000000|payload);
        Buffer.BlockCopy(key,0,data,offset+96,key.Length);
    }
    static uint External(string cache,uint file,string text) {
        var bytes=Encoding.ASCII.GetBytes(text);
        File.WriteAllBytes(Path.Combine(cache,"f_"+file.ToString("x6")),bytes);
        return (uint)bytes.Length;
    }
    static void SimpleUsage(string cache,DateTime at,bool incomplete=false) {
        var key=Encoding.ASCII.GetBytes("1/0/https://claude.ai/api/organizations/"+Org+"/usage?via=plan");
        var body=Encoding.ASCII.GetBytes("{\"five_hour\":{\"utilization\":37,\"resets_at\":\""+at.AddHours(3).ToString("o")+"\"}}");
        var headers=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\0date:"+at.ToString("R")+"\0");
        using(var writer=new BinaryWriter(File.Create(Path.Combine(cache,"1234567890abcdef_0")))) {
            writer.Write(0xfcfb6d1ba7725c30UL);
            writer.Write(5);
            writer.Write(key.Length);
            writer.Write(0L);
            writer.Write(key);
            writer.Write(body);
            SimpleFooter(writer,0);
            writer.Write(headers);
            if(!incomplete)SimpleFooter(writer,headers.Length);
        }
    }
    static void SimpleFooter(BinaryWriter writer,int length) {
        writer.Write(0xf4fa6f45970d41d8UL);
        writer.Write(0L);
        writer.Write(length);
        writer.Write(0);
    }
    static void SqlCacheHistory(string root,string cache) {
        // A SQL cache is present, but the collector must read Claude's history instead.
        File.WriteAllText(Path.Combine(cache,"sqldb0"),String.Empty);
        Profile(root,Account);
        var reader=new ClaudeDesktopQuota(Path.Combine(root,"history-plan.json"));
        var path=Path.Combine(root,ClaudeDesktopQuota.HistoryName);
        var previous=Sample(Older,OtherOrg,"{\"fh\":99,\"sd\":99}");
        History(path,Sample(Recent,Org,"{\"fh\":6,\"sd\":28}"),previous);
        CheckUsage(Read(reader,root,0),6.0,28.0);
        History(path,previous,Sample(Recent.AddSeconds(1),Org,"{\"fh\":0,\"sd\":29}"));
        CheckUsage(Read(reader,root,0),0.0,29.0);
        History(path,Sample(Recent.AddSeconds(2),Org,"{\"sd\":30}"),previous);
        CheckUsage(Read(reader,root,0),null,30.0);
        History(path,Sample(Recent.AddSeconds(2),Org,"{\"fh\":101,\"sd\":null}"),previous);
        if(!Equals(Read(reader,root,0)["state"],"error"))
            throw new Exception("Never fill bad or empty readings from an older workspace");
        File.WriteAllText(path,"{");
        if(!Equals(Read(reader,root,0)["state"],"error"))
            throw new Exception("Ignore a partially written history file");
        History(path,Sample(Older,Org,"{\"fh\":2,\"sd\":9}"));
        if(!Equals(Read(reader,root,0)["state"],"openUsage"))
            throw new Exception("Ignore usage from before this Desktop session");
        History(path,Sample(Recent,Org,"{\"fh\":6,\"sd\":28}"));
        Profile(root,OtherAccount);
        File.SetLastWriteTimeUtc(Path.Combine(root,"config.json"),Recent.AddSeconds(1));
        if(!Equals(Read(reader,root,1)["state"],"openUsage"))
            throw new Exception("Ignore the previous account's usage after a switch");
        History(path,Sample(Recent.AddSeconds(2),OtherOrg,"{\"fh\":10,\"sd\":33}"));
        CheckUsage(Read(reader,root,1),10.0,33.0);
        if(!Equals(reader.Read(1,root,null)["state"],"waiting"))
            throw new Exception("Use the account cache when Claude Desktop is closed");
        File.WriteAllText(Path.Combine(root,"config.json"),"{");
        if(!Equals(Read(reader,root,2)["state"],"waiting"))
            throw new Exception("An incomplete profile is not an explicit logout");
        Profile(root,null);
        if(!Equals(Read(reader,root,2)["state"],"signedOut"))
            throw new Exception("Clear history readings when signed out");
    }
    static string Sample(DateTime at,string org,string usage) {
        return "{\"t\":"+new DateTimeOffset(at).ToUnixTimeMilliseconds()+",\"org\":\""+org+"\",\"u\":"+usage+"}";
    }
    static void History(string path,params string[] samples) {
        File.WriteAllText(path,"{\"version\":2,\"samples\":["+String.Join(",",samples)+"]}");
    }
    static void CheckUsage(Dictionary<string,object> data,double? expectedFive,double? expectedWeek) {
        var primary=data.ContainsKey("primary")?data["primary"] as Dictionary<string,object>:null;
        var secondary=data.ContainsKey("secondary")?data["secondary"] as Dictionary<string,object>:null;
        if(!Equals(data["state"],"ready") ||
           !Equals(primary==null?null:primary["usedPercent"],expectedFive) ||
           !Equals(secondary==null?null:secondary["usedPercent"],expectedWeek) ||
           (primary!=null && primary["resetsAt"]!=null) || (secondary!=null && secondary["resetsAt"]!=null))
            throw new Exception("Publish actual history percentages with unknown reset times ("+data["state"]+")");
    }
    static void Forecasts(string root) {
        var path=Path.Combine(root,"forecast-cache.json");
        var cache=new QuotaCache(path);
        var start=new DateTimeOffset(Recent);
        var full=ForecastReading(start,0,12,Org);
        full.Remove("organization");
        cache.Resolve(full,Account);
        full=SaveForecast(cache,Account,start,0,12,Org);
        CheckForecast(full,"primary",null,"A full window alone has no estimate");
        var started=SaveForecast(cache,Account,start.AddMinutes(10),2,14,Org);
        var five=start.AddMinutes(310).ToUnixTimeSeconds();
        CheckForecast(started,"primary",five,"First drop from full starts the five-hour estimate");
        CheckForecast(started,"secondary",null,"First use does not start the weekly window");
        var recovered=SaveForecast(cache,Account,start.AddMinutes(25),3,0,Org);
        var week=start.AddMinutes(25).AddDays(7).ToUnixTimeSeconds();
        CheckForecast(recovered,"primary",five,"Further use does not restart the estimate");
        CheckForecast(recovered,"secondary",week,"First observed weekly recovery sets next week");
        cache=new QuotaCache(path);
        var afterRestart=SaveForecast(cache,Account,start.AddMinutes(25),3,0,Org);
        CheckForecast(afterRestart,"primary",five,"Keep an estimate when rereading the same sample");
        CheckForecast(afterRestart,"secondary",week,"Keep a weekly estimate across process restarts");
        var afterExpiry=SaveForecast(cache,Account,start.AddMinutes(311),4,1,Org);
        CheckForecast(afterExpiry,"primary",null,"Clear an expired five-hour estimate");
        CheckUsage(afterExpiry,4.0,1.0);
        var nextWeek=SaveForecast(cache,Account,start.AddMinutes(26).AddDays(7),4,2,Org);
        CheckForecast(nextWeek,"secondary",week+7*24*3600,"Continue the weekly schedule after a new sample");
        var otherAccount=SaveForecast(cache,OtherAccount,start.AddMinutes(27).AddDays(7),5,0,Org);
        CheckForecast(otherAccount,"secondary",null,"The same organization cannot transfer an estimate to another account");
        var otherOrg=SaveForecast(cache,Account,start.AddMinutes(27).AddDays(7),5,0,OtherOrg);
        CheckForecast(otherOrg,"secondary",null,"Another organization cannot supply the transition");
        var signedOut=cache.Resolve(ClaudeDesktopQuota.State("signedOut"),Account);
        if(signedOut.ContainsKey("primary") || signedOut.ContainsKey("secondary"))
            throw new Exception("Clear estimates together with readings on sign-out");
    }
    static Dictionary<string,object> ForecastReading(DateTimeOffset at,double five,double week,string organization) {
        return new Dictionary<string,object>{{"type","claude"},{"state","ready"},
            {"at",at.UtcDateTime.ToString("o")},{"organization",organization},
            {"primary",new Dictionary<string,object>{{"usedPercent",five},{"resetsAt",null}}},
            {"secondary",new Dictionary<string,object>{{"usedPercent",week},{"resetsAt",null}}}};
    }
    static Dictionary<string,object> SaveForecast(QuotaCache cache,string scope,DateTimeOffset at,double five,double week,string org) {
        var data=ForecastReading(at,five,week,org);
        ClaudeDesktopQuota.EstimateResets(data,cache.LastReading(scope));
        return cache.Resolve(data,scope);
    }
    static void CheckForecast(Dictionary<string,object> data,string window,long? expected,string label) {
        var reading=(Dictionary<string,object>)data[window];
        var value=reading["estimatedResetsAt"];
        long? actual=value==null?(long?)null:Convert.ToInt64(value);
        if(actual!=expected || reading["resetsAt"]!=null)throw new Exception(label);
    }
    static void FiveHourRecoveryForecasts(string root) {
        var start=new DateTimeOffset(Recent);
        var recoveredAt=start.AddMinutes(15);
        var expected=recoveredAt.AddHours(5).ToUnixTimeSeconds();
        var prior=ForecastReading(start,95,25,Org);
        var small=ForecastReading(recoveredAt,93,26,Org);
        ClaudeDesktopQuota.EstimateResets(small,prior);
        CheckForecast(small,"primary",null,"A small increase does not start a five-hour estimate");
        var late=ForecastReading(start.AddMinutes(31),20,26,Org);
        ClaudeDesktopQuota.EstimateResets(late,prior);
        CheckForecast(late,"primary",null,"Do not guess across a long gap in observations");
        var other=ForecastReading(recoveredAt,20,26,OtherOrg);
        ClaudeDesktopQuota.EstimateResets(other,prior);
        CheckForecast(other,"primary",null,"Do not estimate from a different workspace's recovery");

        var cachePath=Path.Combine(root,"recovery-cache.json");
        var cache=new QuotaCache(cachePath);
        cache.Resolve(prior,Account);
        CheckForecast(SaveForecast(cache,OtherAccount,recoveredAt,20,26,Org),"primary",null,
            "Do not estimate from a different account's recovery");
        var recovered=SaveForecast(cache,Account,recoveredAt,20,26,Org);
        CheckForecast(recovered,"primary",expected,"A change from 5% to 80% starts a five-hour estimate");
        var next=SaveForecast(new QuotaCache(cachePath),Account,recoveredAt.AddMinutes(5),18,26,Org);
        CheckForecast(next,"primary",expected,"Small fluctuations keep the original observation time after restart");

        var official=ForecastReading(recoveredAt.AddMinutes(6),19,26,Org);
        var primary=(Dictionary<string,object>)official["primary"];
        long exact=expected-174;
        primary["resetsAt"]=exact;
        ClaudeDesktopQuota.EstimateResets(official,next);
        if(!Equals(primary["resetsAt"],exact) || primary.ContainsKey("estimatedResetsAt"))
            throw new Exception("An official reset time takes precedence over a forecast");

        Profile(root,Account);
        var plan=Path.Combine(root,"recovery-plan.json");
        File.WriteAllText(plan,PersonalPlan(Account,Org,"Pro",Recent.AddDays(-1)));
        History(Path.Combine(root,ClaudeDesktopQuota.HistoryName),
            Sample(Recent.AddMinutes(-20),Org,"{\"fh\":95,\"sd\":25}"),
            Sample(Recent.AddMinutes(-5),Org,"{\"fh\":1,\"sd\":26}"),
            Sample(Recent,Org,"{\"fh\":5,\"sd\":26}"));
        var backfilled=Read(new ClaudeDesktopQuota(plan),root,0);
        CheckUsage(backfilled,5.0,26.0);
        CheckForecast(backfilled,"primary",start.AddMinutes(295).ToUnixTimeSeconds(),
            "Backfill 5% to 99% using its first observation, even after subsequent use");
    }
    static void BackfillForecasts(string root) {
        Profile(root,Account);
        var plan=Path.Combine(root,"backfill-plan.json");
        var path=Path.Combine(root,ClaudeDesktopQuota.HistoryName);
        var recovery=Started.AddDays(-2);
        History(path,Sample(Recent,Org,"{\"fh\":4,\"sd\":2}"),
            Sample(recovery,Org,"{\"fh\":47,\"sd\":0}"),
            Sample(recovery.AddMinutes(-15),Org,"{\"fh\":30,\"sd\":23}"),
            Sample(Started.AddSeconds(5),Org,"{\"fh\":0,\"sd\":1}"));
        foreach(var owner in new[]{OtherAccount,Account}) {
            File.WriteAllText(plan,PersonalPlan(owner,Org,"Pro",recovery.AddDays(-1)));
            var reader=new ClaudeDesktopQuota(plan);
            var data=Read(reader,root,0);
            CheckUsage(data,4.0,2.0);
            CheckForecast(data,"primary",new DateTimeOffset(Recent).AddHours(5).ToUnixTimeSeconds(),
                "Backfill the five-hour drop from the signed-in session");
            CheckForecast(data,"secondary",owner==Account?new DateTimeOffset(recovery).AddDays(7).ToUnixTimeSeconds():(long?)null,
                "Only an older history bound to this personal account may calibrate the weekly estimate");
        }
        File.WriteAllText(plan,PersonalPlan(Account,Org,"Team",recovery.AddDays(-1)));
        CheckForecast(Read(new ClaudeDesktopQuota(plan),root,0),"secondary",null,
            "Do not infer older usage ownership from a shared organization");
        File.WriteAllText(plan,PersonalPlan(Account,Org,"Pro",recovery.AddDays(-1)));
        var withForecast=Read(new ClaudeDesktopQuota(plan),root,0);
        withForecast["state"]="snapshot";
        var quotaCachePath=Path.Combine(root,"backfill-cache.json");
        var quotaCache=new QuotaCache(quotaCachePath);
        quotaCache.Resolve(ForecastReading(new DateTimeOffset(Recent).AddTicks(-(Recent.Ticks%TimeSpan.TicksPerMillisecond)),
            4,2,Org),Account);
        var updated=quotaCache.Resolve(withForecast,Account);
        var expectedWeek=new DateTimeOffset(recovery).AddDays(7).ToUnixTimeSeconds();
        CheckForecast(updated,"secondary",expectedWeek,"Backfill an already displayed snapshot without a new usage write");
        CheckForecast(new QuotaCache(quotaCachePath).LastReading(Account),"secondary",expectedWeek,
            "Keep the backfilled estimate across restarts");
    }
    static string PersonalPlan(string account,string org,string tier,DateTime at) {
        return "{\"account\":\""+account+"\",\"organization\":\""+org+"\",\"planType\":\""+tier+"\",\"at\":\""+at.ToString("o")+"\"}";
    }
    static void CalibratedWeeklyReset(string root) {
        Profile(root,Account);
        var plan=Path.Combine(root,"calibration-plan.json");
        var setting=Path.Combine(root,ClaudeDesktopQuota.WeeklyResetName);
        var history=Path.Combine(root,ClaudeDesktopQuota.HistoryName);
        History(history,Sample(Recent.AddSeconds(-1),Org,"{\"fh\":4,\"sd\":70}"),
            Sample(Recent,Org,"{\"fh\":5,\"sd\":0}"));
        var zone=TimeZoneInfo.FindSystemTimeZoneById("Pacific Standard Time");
        var at=TimeZoneInfo.ConvertTime(new DateTimeOffset(Recent),zone);
        var next=at.Date.AddDays(((int)DayOfWeek.Wednesday+7-(int)at.DayOfWeek)%7).AddHours(10);
        if(next<=at.DateTime)next=next.AddDays(7);
        var expected=new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(next,zone)).ToUnixTimeSeconds();
        foreach(var scope in new[]{new[]{Account,Org},new[]{OtherAccount,Org},new[]{Account,OtherOrg}}) {
            File.WriteAllText(setting,"{\"account\":\""+scope[0]+"\",\"organization\":\""+scope[1]+
                "\",\"weekday\":3,\"time\":\"10:00\",\"timeZone\":\"Pacific Standard Time\"}");
            var data=Read(new ClaudeDesktopQuota(plan),root,0);
            CheckUsage(data,5.0,0.0);
            CheckForecast(data,"primary",null,"Weekly calibration does not affect the five-hour window");
            CheckForecast(data,"secondary",scope[0]==Account && scope[1]==Org?expected:
                new DateTimeOffset(Recent).AddDays(7).ToUnixTimeSeconds(),
                "Only a matching account and organization may use the fixed weekly reset");
        }
    }
    static void CodeActivityForecasts(string root) {
        Profile(root,Account);
        var plan=Path.Combine(root,"activity-plan.json");
        File.WriteAllText(plan,PersonalPlan(Account,Org,"Pro",Recent.AddDays(-1)));
        var empty=new DateTimeOffset(Recent.AddMinutes(-15)).ToUnixTimeMilliseconds();
        var used=new DateTimeOffset(Recent).ToUnixTimeMilliseconds();
        var request=new DateTimeOffset(Recent.AddMinutes(-11)).ToUnixTimeMilliseconds();
        History(Path.Combine(root,ClaudeDesktopQuota.HistoryName),
            Sample(Recent.AddMinutes(-15),Org,"{\"fh\":0,\"sd\":20}"),
            Sample(Recent,Org,"{\"fh\":14,\"sd\":22}"));
        foreach(var test in new[]{
            new object[]{request,request/1000+5*3600,"Start the window at the first Claude Code request"},
            new object[]{0L,used/1000+5*3600,"Without Claude Code activity keep the sample time"},
            new object[]{empty,used/1000+5*3600,"Ignore a request outside the two samples"}}) {
            var reader=new ClaudeDesktopQuota(plan);
            string asked=null;
            reader.CodeActivity=(account,after,until)=>{
                asked=account;
                return after==empty && until==used?(long)test[0]:-1;
            };
            var data=Read(reader,root,0);
            CheckUsage(data,14.0,22.0);
            CheckForecast(data,"primary",(long)test[1],(string)test[2]);
            if(asked!=Account)throw new Exception("Ask Claude Code activity for the signed-in account only");
        }
    }
    static void Put(byte[] data,int offset,uint value) {Buffer.BlockCopy(BitConverter.GetBytes(value),0,data,offset,4);}
}
