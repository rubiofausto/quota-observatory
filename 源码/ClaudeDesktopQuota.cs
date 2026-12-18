using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using JsonObject = System.Collections.Generic.Dictionary<string,object>;

sealed class ClaudeDesktopQuota
{
    const int BlockHeaderSize=8192, EntrySize=256, MaxUsageSize=64*1024, MaxHistorySize=1024*1024;
    const int FiveHourRecoveryPoints=30, FiveHourRecoveryGapMinutes=30;
    internal const string HistoryName="plan-usage-history.json";
    internal const string WeeklyResetName="claude-weekly-reset.json";
    const uint BlockMagic=0xC104CAC3;
    const int SimpleRecordSize=24, MaxSimpleKeySize=512;
    const ulong SimpleHeaderMagic=0xfcfb6d1ba7725c30, SimpleFooterMagic=0xf4fa6f45970d41d8;
    const string UsageKey="1/0/https://claude.ai/api/organizations/";
    static readonly Regex UsagePath=new Regex(@"^([0-9a-f-]{36})/usage(?:\?(?:via=plan|cedar_ember=1&skip_spend=1|skip_spend=1|at_wall=1&skip_spend=1))?$");
    static readonly Regex AccountId=new Regex("\"lastKnownAccountUuid\"\\s*:\\s*\"([0-9a-f-]{36})\"");
    static readonly Regex SignedOut=new Regex("\"windowSizeWasSignedIn\"\\s*:\\s*false\\b");
    static readonly Regex ResetDateHeader=new Regex(@"(?:^|\x00)date:([^\x00\r\n]+)",RegexOptions.IgnoreCase);
    static readonly Regex EncodingHeader=new Regex(@"(?:^|\x00)content-encoding:([a-z0-9-]+)",RegexOptions.IgnoreCase);
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer();
    static readonly Lazy<ZstdDecompress> Zstd=new Lazy<ZstdDecompress>(LoadZstd);
    string account;
    DateTime accountAt;
    int accountRevision=-1;
    volatile CacheEntry[] observed=new CacheEntry[0];
    readonly string planPath;
    readonly JsonObject weeklyReset;
    // (account, after ms, until ms) -> first Claude Code request in that range, or 0.
    internal Func<string,long,long,long> CodeActivity=FirstCodeRequest;
    JsonObject savedPlan;
    bool recoverPlan, planNeedsSave;

    public ClaudeDesktopQuota():this(Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData),"QuotaPanel","claude-plan.json")) {}
    internal ClaudeDesktopQuota(string planPath) {
        this.planPath=planPath;
        savedPlan=ReadSavedPlan();
        weeklyReset=ReadLocalJson(Path.Combine(Path.GetDirectoryName(planPath),WeeklyResetName));
        recoverPlan=savedPlan==null;
    }

    public static string Folder() {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Claude-Data","claude_pzs8sxrjxfjjc");
    }
    public static string CacheFolder() {return Path.Combine(Folder(),"Cache","Cache_Data");}
    static bool IsSqlCache(string root) {return File.Exists(Path.Combine(root,"sqldb0"));}
    static bool IsSimpleCache(string root) {return Directory.Exists(Path.Combine(root,"index-dir"));}
    public static string CacheFilter(string root) {return IsSqlCache(root)?"index":IsSimpleCache(root)?"*_0":"data_*";}
    public static JsonObject State(string state) {return new JsonObject{{"type","claude"},{"state",state}};}
    static object Field(JsonObject obj,string key) {
        object value;
        return obj!=null && obj.TryGetValue(key,out value)?value:null;
    }
    static DateTimeOffset? Date(object value) {
        DateTimeOffset at;
        return DateTimeOffset.TryParse(value as string,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out at)?at:(DateTimeOffset?)null;
    }
    static double? Number(object value) {
        return value is int || value is long || value is decimal || value is double?Convert.ToDouble(value,CultureInfo.InvariantCulture):(double?)null;
    }
    static JsonObject Window(object window,int minutes) {
        var item=window as JsonObject;
        var used=Number(Field(item,"utilization"));
        var reset=Date(Field(item,"resets_at"));
        if(used>0 && !reset.HasValue)return null;
        return Window(used,minutes,reset);
    }
    static JsonObject Window(double? used,int minutes,DateTimeOffset? reset) {
        if(!(used>=0 && used<=100))return null;
        return new JsonObject{{"usedPercent",used.Value},{"windowDurationMins",minutes},{"resetsAt",reset.HasValue?(object)reset.Value.ToUnixTimeSeconds():null}};
    }
    static string PlanType(JsonObject resets) {
        switch(Field(Field(resets,"event_props") as JsonObject,"tier") as string) {
            case "claude_free": case "free": return "Free";
            case "claude_pro": return "Pro";
            case "claude_max": return "Max";
            case "claude_ultra": return "Ultra";
            case "team": return "Team";
            case "enterprise": return "Enterprise";
            default: return null;
        }
    }
    static JsonObject ReadLocalJson(string path) {
        try {
            using(var stream=Open(path))using(var reader=new StreamReader(stream)) {
                if(stream.Length>4096)return null;
                return Json.DeserializeObject(reader.ReadToEnd()) as JsonObject;
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {} catch(ArgumentException) {} catch(InvalidOperationException) {}
        return null;
    }
    JsonObject ReadSavedPlan() {
        var plan=ReadLocalJson(planPath);
        var name=Field(plan,"planType") as string;
        if(name=="Free" || name=="Pro" || name=="Max" || name=="Ultra" || name=="Team" || name=="Enterprise")
            if(Field(plan,"account") is string && Field(plan,"organization") is string && Date(Field(plan,"at")).HasValue)return plan;
        return null;
    }
    string RememberPlan(string current, string organization, Response response) {
        bool sameScope=Equals(Field(savedPlan,"account"),current) && Equals(Field(savedPlan,"organization"),organization);
        if(response!=null && (!sameScope || response.At>Date(Field(savedPlan,"at")))) {
            savedPlan=new JsonObject{{"account",current},{"organization",organization},
                {"planType",PlanType(Field(response.Data,"cedar_ember") as JsonObject)},{"at",response.At.UtcDateTime.ToString("o")}};
            sameScope=true;
            planNeedsSave=true;
        }
        if(!sameScope)return null;
        if(planNeedsSave) {
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(planPath));
                var temporary=planPath+".tmp";
                File.WriteAllText(temporary,Json.Serialize(savedPlan));
                if(File.Exists(planPath))File.Replace(temporary,planPath,null);
                else File.Move(temporary,planPath);
                planNeedsSave=false;
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
        return Field(savedPlan,"planType") as string;
    }
    static JsonObject Reading(JsonObject primary,JsonObject secondary,DateTimeOffset at,DateTimeOffset now) {
        if(primary==null && secondary==null)return State("error");
        var data=State(now-at<=TimeSpan.FromMinutes(5)?"ready":"snapshot");
        data["at"]=at.UtcDateTime.ToString("o");
        data["primary"]=primary;
        data["secondary"]=secondary;
        return data;
    }
    internal static JsonObject Snapshot(JsonObject usage,JsonObject resets,DateTimeOffset at,DateTimeOffset resetAt,DateTimeOffset now) {
        var data=Reading(Window(Field(usage,"five_hour"),300),Window(Field(usage,"seven_day"),10080),at,now);
        if(Equals(data["state"],"error"))return data;
        if(now-resetAt<=TimeSpan.FromMinutes(10) && Field(resets,"eligible") is bool && Field(resets,"grants") is IList) {
            var expiries=new List<long>();
            var ids=new HashSet<string>();
            foreach(var item in (IList)Field(resets,"grants")) {
                if(Equals(Field(resets,"eligible"),false))break;
                var grant=item as JsonObject;
                var id=Field(grant,"id") as string;
                var start=Date(Field(grant,"starts_at"));
                var end=Date(Field(grant,"ends_at"));
                var count=Number(Field(grant,"resets_left"));
                var total=Number(Field(grant,"resets_total"));
                if(String.IsNullOrEmpty(id) || !ids.Add(id) || Equals(Field(grant,"paused"),true) ||
                    start>now || !end.HasValue || end<=now || !count.HasValue || !total.HasValue ||
                    count<1 || count>100 || count!=Math.Floor(count.Value) || total<1 || total!=Math.Floor(total.Value))continue;
                for(int i=0;i<Math.Min(count.Value,total.Value);i++)expiries.Add(end.Value.ToUnixTimeSeconds());
            }
            data["resetCardCount"]=expiries.Count;
            data["resetCardExpiries"]=expiries;
        }
        return data;
    }

    static DateTime? DesktopStartedAt() {
        foreach(var process in Process.GetProcessesByName("Claude"))using(process) {
            try {
                if(process.MainWindowHandle!=IntPtr.Zero && process.MainModule.FileName.EndsWith(@"\app\Claude.exe",StringComparison.OrdinalIgnoreCase))
                    return process.StartTime.ToUniversalTime();
            } catch(InvalidOperationException) {} catch(System.ComponentModel.Win32Exception) {}
        }
        return null;
    }
    static FileStream Open(string path) {
        return new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
    }
    static byte[] ReadBytes(FileStream stream,int length) {
        var bytes=new byte[length];
        int offset=0, read;
        while(offset<length && (read=stream.Read(bytes,offset,length-offset))!=0)offset+=read;
        return offset==length?bytes:null;
    }
    static byte[] ReadBlock(string root,uint address,int length) {
        if(length<=0 || length>MaxUsageSize || (address&0x80000000)==0)return null;
        int type=(int)(address>>28)&7;
        if(type==0) {
            using(var stream=Open(Path.Combine(root,"f_"+(address&0x0fffffff).ToString("x6"))))
                return ReadBytes(stream,length);
        }
        if(type<2 || type>4)return null;
        int blockSize=EntrySize << (2*(type-2));
        if(length>blockSize*(1+((address>>24)&3)))return null;
        string path=Path.Combine(root,"data_"+((address>>16)&255));
        using(var stream=Open(path)) {
            stream.Position=BlockHeaderSize+(address&65535)*blockSize;
            return ReadBytes(stream,length);
        }
    }
    sealed class Response {
        public string Organization;
        public DateTimeOffset At;
        public JsonObject Data;
    }
    sealed class CacheEntry {
        public string File;
        public int Offset;
        public string Key,Date;
    }
    static IEnumerable<Response> ReadResponses(string root,DateTime since,bool recoverPlan,List<CacheEntry> entries) {
        return IsSimpleCache(root)?ReadSimpleResponses(root,since,recoverPlan):ReadBlockResponses(root,since,recoverPlan,entries);
    }
    static DateTime EarliestUsage(string key,DateTime since,bool recoverPlan) {
        return recoverPlan && key.EndsWith("?cedar_ember=1&skip_spend=1",StringComparison.Ordinal)?DateTime.MinValue:since;
    }
    static IEnumerable<Response> ReadBlockResponses(string root,DateTime since,bool recoverPlan,List<CacheEntry> entries) {
        // Chromium's 256-byte block files contain HTTP cache entries and pointers to headers/body.
        var seen=new HashSet<int>();
        int file=1;
        while(file>0 && file<=255 && seen.Add(file)) {
            string path=Path.Combine(root,"data_"+file);
            using(var stream=Open(path)) {
                if(stream.Length>BlockHeaderSize+65536*EntrySize)yield break;
                var bytes=ReadBytes(stream,(int)stream.Length);
                if(bytes==null || bytes.Length<BlockHeaderSize || BitConverter.ToUInt32(bytes,0)!=BlockMagic ||
                    BitConverter.ToInt32(bytes,12)!=EntrySize)yield break;
                file=BitConverter.ToInt16(bytes,10);
                for(int offset=BlockHeaderSize;offset+EntrySize<=bytes.Length;offset+=EntrySize) {
                    int length=BitConverter.ToInt32(bytes,offset+32);
                    if(length<UsageKey.Length+42 || length>=EntrySize-96 || BitConverter.ToInt32(bytes,offset+20)!=0 ||
                        bytes[offset+96]!='1')continue;
                    var key=Encoding.ASCII.GetString(bytes,offset+96,length);
                    if(!key.StartsWith(UsageKey,StringComparison.Ordinal))continue;
                    var match=UsagePath.Match(key.Substring(UsageKey.Length));
                    if(!match.Success)continue;
                    var entry=new CacheEntry{File=path,Offset=offset,Key=key};
                    entries.Add(entry);
                    Response payload=null;
                    try {
                        payload=ReadResponse(root,bytes,entry,match.Groups[1].Value,EarliestUsage(key,since,recoverPlan));
                    }
                    catch(IOException) {} catch(ArgumentException) {} catch(InvalidOperationException) {}
                    if(payload!=null)yield return payload;
                }
            }
        }
    }
    static string ReadHeaders(string root,byte[] entry,int offset) {
        var meta=ReadBlock(root,BitConverter.ToUInt32(entry,offset+56),BitConverter.ToInt32(entry,offset+40));
        return meta==null?"":Encoding.ASCII.GetString(meta);
    }
    static Response ReadResponse(string root,byte[] entry,CacheEntry marker,string org,DateTime since) {
        int offset=marker.Offset;
        var headers=ReadHeaders(root,entry,offset);
        marker.Date=ResetDateHeader.Match(headers).Groups[1].Value;
        return ParseResponse(headers,marker.Date,org,since,
            ()=>ReadBlock(root,BitConverter.ToUInt32(entry,offset+60),BitConverter.ToInt32(entry,offset+44)));
    }
    static Response ParseResponse(string headers,string date,string org,DateTime since,Func<byte[]> readBody) {
        if(!headers.Contains("HTTP/1.1 200") && !headers.Contains("HTTP/1.0 200"))return null;
        var at=Date(date);
        if(!at.HasValue || at.Value.UtcDateTime<since || at.Value>DateTimeOffset.UtcNow.AddMinutes(1))return null;
        var body=readBody();
        if(body==null)return null;
        string encoding=EncodingHeader.Match(headers).Groups[1].Value.ToLowerInvariant();
        if(encoding=="zstd" || encoding=="gzip")body=Expand(body,encoding);
        else if(encoding!="" && encoding!="identity")return null;
        if(body==null)return null;
        var json=Json.DeserializeObject(Encoding.UTF8.GetString(body)) as JsonObject;
        return json==null?null:new Response{Organization=org,At=at.Value,Data=json};
    }
    static IEnumerable<Response> ReadSimpleResponses(string root,DateTime since,bool recoverPlan) {
        foreach(var file in new DirectoryInfo(root).EnumerateFiles("*_0")) {
            if(file.Name.Length!=18 || file.Length>2*MaxUsageSize+MaxSimpleKeySize+3*SimpleRecordSize+32)continue;
            Response response=null;
            try {
                using(var stream=Open(file.FullName))response=ReadSimpleResponse(stream,since,recoverPlan);
            } catch(IOException) {} catch(ArgumentException) {} catch(InvalidOperationException) {}
            if(response!=null)yield return response;
        }
    }
    static Response ReadSimpleResponse(FileStream stream,DateTime since,bool recoverPlan) {
        // Chromium stores the body before the headers and describes the headers in the final footer.
        var length=stream.Length;
        var header=ReadBytes(stream,SimpleRecordSize);
        if(header==null || BitConverter.ToUInt64(header,0)!=SimpleHeaderMagic || BitConverter.ToUInt32(header,8)!=5)return null;
        int keySize=BitConverter.ToInt32(header,12);
        if(keySize<UsageKey.Length+42 || keySize>MaxSimpleKeySize || length<3*SimpleRecordSize+keySize)return null;
        var keyBytes=ReadBytes(stream,keySize);
        if(keyBytes==null)return null;
        var key=Encoding.ASCII.GetString(keyBytes);
        if(!key.StartsWith(UsageKey,StringComparison.Ordinal))return null;
        var match=UsagePath.Match(key.Substring(UsageKey.Length));
        if(!match.Success)return null;

        long bodyStart=stream.Position;
        stream.Position=length-SimpleRecordSize;
        var headerFooter=ReadBytes(stream,SimpleRecordSize);
        if(headerFooter==null || BitConverter.ToUInt64(headerFooter,0)!=SimpleFooterMagic)return null;
        int headersSize=BitConverter.ToInt32(headerFooter,16);
        bool hasKeyDigest=(headerFooter[8]&2)!=0;
        long headersStart=length-SimpleRecordSize-(hasKeyDigest?32:0)-headersSize;
        long bodySize=headersStart-SimpleRecordSize-bodyStart;
        if(headersSize<=0 || headersSize>MaxUsageSize || bodySize<=0 || bodySize>MaxUsageSize)return null;
        stream.Position=headersStart;
        var headersBytes=ReadBytes(stream,headersSize);
        if(!MatchesSimpleChecksum(headersBytes,headerFooter))return null;
        var headers=Encoding.ASCII.GetString(headersBytes);
        return ParseResponse(headers,ResetDateHeader.Match(headers).Groups[1].Value,match.Groups[1].Value,
            EarliestUsage(key,since,recoverPlan),()=>{
                stream.Position=headersStart-SimpleRecordSize;
                var bodyFooter=ReadBytes(stream,SimpleRecordSize);
                if(bodyFooter==null || BitConverter.ToUInt64(bodyFooter,0)!=SimpleFooterMagic)return null;
                stream.Position=bodyStart;
                var body=ReadBytes(stream,(int)bodySize);
                return stream.Length==length && MatchesSimpleChecksum(body,bodyFooter)?body:null;
            });
    }
    static bool MatchesSimpleChecksum(byte[] data,byte[] footer) {
        if(data==null)return false;
        if((footer[8]&1)==0)return true;
        uint crc=UInt32.MaxValue;
        foreach(var value in data) {
            crc^=value;
            for(int bit=0;bit<8;bit++)crc=(crc&1)==0?crc>>1:(crc>>1)^0xedb88320U;
        }
        return ~crc==BitConverter.ToUInt32(footer,12);
    }
    public bool CacheChanged() {
        // Chromium updates these blocks through memory mapping, which may leave file metadata unchanged.
        // The simple cache and the plan history file are watched by the panel.
        var root=CacheFolder();
        if(IsSqlCache(root) || IsSimpleCache(root))return false;
        var entries=observed;
        if(entries.Length==0)return true;
        try {
            foreach(var entry in entries)using(var stream=Open(entry.File)) {
                stream.Position=entry.Offset;
                var bytes=ReadBytes(stream,EntrySize);
                if(bytes==null || BitConverter.ToInt32(bytes,20)!=0 ||
                    Encoding.ASCII.GetString(bytes,96,entry.Key.Length)!=entry.Key)return true;
                var date=ResetDateHeader.Match(ReadHeaders(root,bytes,0)).Groups[1].Value;
                if(date!=entry.Date)return true;
            }
        } catch(IOException) {return true;} catch(UnauthorizedAccessException) {return false;}
        return false;
    }
    static string ReadAccount(string config) {
        using(var stream=Open(config))using(var reader=new StreamReader(stream)) {
            if(stream.Length>MaxUsageSize)return null;
            var contents=reader.ReadToEnd();
            if(SignedOut.IsMatch(contents))return String.Empty;
            var match=AccountId.Match(contents);
            return match.Success?match.Groups[1].Value:null;
        }
    }
    public string Account() {
        try {return ReadAccount(Path.Combine(Folder(),"config.json"));}
        catch(IOException) {return null;} catch(UnauthorizedAccessException) {return null;}
    }
    JsonObject ReadHistory(string folder,string config,string current,DateTime since) {
        // Chromium opens its SQLite HTTP cache exclusively on Windows. Claude's own
        // plan history records measured percentages and observation times without credentials.
        JsonObject history;
        using(var stream=Open(Path.Combine(folder,HistoryName))) {
            long size=stream.Length;
            if(size<=0 || size>MaxHistorySize)return State("error");
            var bytes=ReadBytes(stream,(int)size);
            if(bytes==null || stream.Length!=size)return State("error");
            history=Json.DeserializeObject(Encoding.UTF8.GetString(bytes)) as JsonObject;
        }
        var version=Field(history,"version");
        var samples=Field(history,"samples") as IList;
        if((!Equals(version,1) && !Equals(version,2)) || samples==null)return State("error");
        JsonObject latest=null;
        long latestTime=0;
        foreach(object sample in samples) {
            var item=sample as JsonObject;
            var time=Field(item,"t");
            if(!(time is int || time is long))continue;
            var milliseconds=Convert.ToInt64(time,CultureInfo.InvariantCulture);
            if(milliseconds>=latestTime) {
                latestTime=milliseconds;
                latest=item;
            }
        }
        if(ReadAccount(config)!=current)return State("syncing");
        var now=DateTimeOffset.UtcNow;
        var earliest=new DateTimeOffset(since);
        if(earliest<now.AddHours(-2))earliest=now.AddHours(-2);
        if(latestTime<earliest.ToUnixTimeMilliseconds() || latestTime>now.AddMinutes(1).ToUnixTimeMilliseconds())
            return State("openUsage");
        string organization=Field(latest,"org") as string;
        Guid organizationId;
        if(!Guid.TryParseExact(organization,"D",out organizationId))return State("error");
        var used=Field(latest,"u") as JsonObject;
        var at=DateTimeOffset.FromUnixTimeMilliseconds(latestTime);
        var data=Reading(Window(Number(Field(used,"fh")),300,null),Window(Number(Field(used,"sd")),10080,null),at,now);
        if(!Equals(data["state"],"error")) {
            data["organization"]=organizationId.ToString("D");
            string plan=RememberPlan(current,organization,null);
            if(plan!=null)data["planType"]=plan;
            var historySince=new DateTimeOffset(since);
            var planAt=Date(Field(savedPlan,"at"));
            // The same organization can be shared on Team or Enterprise. Only a
            // previously confirmed personal plan can bind older history to this account.
            if((plan=="Free" || plan=="Pro" || plan=="Max" || plan=="Ultra") &&
                planAt.HasValue && planAt.Value<historySince)historySince=planAt.Value;
            EstimateHistory(data,samples,organizationId.ToString("D"),historySince.ToUnixTimeMilliseconds(),latestTime,
                (after,until)=>CodeActivity==null?0:CodeActivity(current,after,until));
            ApplyWeeklyReset(data,current,organizationId.ToString("D"),at);
        }
        return data;
    }
    void ApplyWeeklyReset(JsonObject data,string current,string organization,DateTimeOffset at) {
        var window=Field(data,"secondary") as JsonObject;
        if(window==null || !Equals(Field(weeklyReset,"account"),current) ||
            !Equals(Field(weeklyReset,"organization"),organization))return;
        var weekday=Field(weeklyReset,"weekday");
        var zoneName=Field(weeklyReset,"timeZone") as string;
        TimeSpan time;
        if(!(weekday is int) || (int)weekday<0 || (int)weekday>6 || String.IsNullOrEmpty(zoneName) ||
            !TimeSpan.TryParseExact(Field(weeklyReset,"time") as string,@"hh\:mm",CultureInfo.InvariantCulture,out time))return;
        try {
            var zone=TimeZoneInfo.FindSystemTimeZoneById(zoneName);
            var local=TimeZoneInfo.ConvertTime(at,zone);
            var next=local.Date.AddDays(((int)weekday+7-(int)local.DayOfWeek)%7).Add(time);
            if(next<=local.DateTime)next=next.AddDays(7);
            window["estimatedResetsAt"]=new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(next,zone)).ToUnixTimeSeconds();
        } catch(TimeZoneNotFoundException) {} catch(InvalidTimeZoneException) {} catch(ArgumentException) {}
    }
    static void EstimateHistory(JsonObject data,IList samples,string organization,long since,long latest,Func<long,long,long> activity) {
        var ordered=new SortedDictionary<long,JsonObject>();
        foreach(object sample in samples) {
            var item=sample as JsonObject;
            var time=Field(item,"t");
            if(!(time is int || time is long) ||
                !String.Equals(Field(item,"org") as string,organization,StringComparison.OrdinalIgnoreCase))continue;
            long timestamp=Convert.ToInt64(time,CultureInfo.InvariantCulture);
            if(timestamp>=since && timestamp<=latest)ordered[timestamp]=Field(item,"u") as JsonObject;
        }
        long before=0, fiveEstimate=0, weekEstimate=0;
        double? pastFive=null, pastWeek=null;
        foreach(var reading in ordered) {
            var five=Number(Field(reading.Value,"fh"));
            var week=Number(Field(reading.Value,"sd"));
            long nextFive=EstimateReset(five,pastFive,reading.Key,before,false,fiveEstimate);
            // History is sampled about every 15 minutes. When a window starts from 0%, the first
            // Claude Code request between the two samples is a closer start time.
            if(pastFive==0 && nextFive==reading.Key/1000+5*3600 && nextFive!=fiveEstimate && reading.Key>latest-5*3600*1000L) {
                long first=activity(before,reading.Key);
                if(first>before && first<=reading.Key)nextFive=first/1000+5*3600;
            }
            fiveEstimate=nextFive;
            weekEstimate=EstimateReset(week,pastWeek,reading.Key,before,true,weekEstimate);
            before=reading.Key;
            pastFive=five;
            pastWeek=week;
        }
        var primary=Field(data,"primary") as JsonObject;
        var secondary=Field(data,"secondary") as JsonObject;
        if(primary!=null)primary["estimatedResetsAt"]=fiveEstimate>0?(object)fiveEstimate:null;
        if(secondary!=null)secondary["estimatedResetsAt"]=weekEstimate>0?(object)weekEstimate:null;
    }
    internal static void EstimateResets(JsonObject data,JsonObject previous) {
        var organization=Field(data,"organization") as string;
        if(organization==null)return;
        var at=Date(Field(data,"at"));
        var before=Date(Field(previous,"at"));
        bool sameOrganization=Equals(organization,Field(previous,"organization"));
        foreach(var name in new[]{"primary","secondary"}) {
            var window=Field(data,name) as JsonObject;
            if(window==null || Field(window,"resetsAt")!=null || Field(window,"estimatedResetsAt")!=null)continue;
            window["estimatedResetsAt"]=null;
            if(!sameOrganization || !at.HasValue || !before.HasValue || at<before)continue;
            var priorWindow=Field(previous,name) as JsonObject;
            long estimate=EstimateReset(Number(Field(window,"usedPercent")),Number(Field(priorWindow,"usedPercent")),
                at.Value.ToUnixTimeMilliseconds(),before.Value.ToUnixTimeMilliseconds(),name=="secondary",
                (long)(Number(Field(priorWindow,"estimatedResetsAt"))??0));
            if(estimate>0)window["estimatedResetsAt"]=estimate;
        }
    }
    static long EstimateReset(double? used,double? previousUsed,long at,long before,bool weekly,long estimate) {
        if(!(used>=0 && used<=100) || !(previousUsed>=0 && previousUsed<=100))return 0;
        long period=weekly?7*24*3600:5*3600;
        long timestamp=at/1000;
        long gap=at-before;
        if(!weekly && used==0)return 0;
        if(gap>0) {
            if(!weekly && previousUsed-used>=FiveHourRecoveryPoints)
                return gap<=FiveHourRecoveryGapMinutes*60*1000?timestamp+period:0;
            bool transition=weekly?previousUsed>0 && used==0:previousUsed==0;
            if(transition && gap<period*1000)estimate=timestamp+period;
        }
        if(weekly && estimate>0 && estimate<=timestamp)estimate+=period*(1+(timestamp-estimate)/period);
        return estimate>timestamp?estimate:0;
    }
    public JsonObject Read(int revision) {
        var data=Read(revision,Folder(),DesktopStartedAt());
        var name=account==null?null:CodeAccountName(account);
        if(name!=null)data["accountName"]=name;
        return data;
    }
    // Claude desktop keeps only the account id. Claude Code's login on this PC stores the
    // profile name; use it only when it belongs to the same account.
    static string CodeAccountName(string accountId) {
        var oauth=CodeAccount(accountId);
        foreach(var key in new[]{"displayName","fullName"}) {
            var name=Field(oauth,key) as string;
            if(!String.IsNullOrWhiteSpace(name) && !name.Contains("@"))return name.Trim();
        }
        return null;
    }
    static JsonObject CodeAccount(string accountId) {
        try {
            var path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".claude.json");
            var info=new FileInfo(path);
            if(!info.Exists || info.Length>20*1024*1024)return null;
            var oauth=Field(new JavaScriptSerializer{MaxJsonLength=Int32.MaxValue}.Deserialize<JsonObject>(File.ReadAllText(path)),
                "oauthAccount") as JsonObject;
            if(String.Equals(Field(oauth,"accountUuid") as string,accountId,StringComparison.OrdinalIgnoreCase))return oauth;
        } catch(IOException) {} catch(UnauthorizedAccessException) {} catch(ArgumentException) {} catch(InvalidOperationException) {}
        return null;
    }
    static readonly Regex CodeTimestamp=new Regex("\"timestamp\"\\s*:\\s*\"([^\"]+)\"");
    static readonly Dictionary<string,long> codeRequests=new Dictionary<string,long>();
    // Claude Code shares the five-hour window and logs each model reply locally. Only its
    // timestamps are read, and only when Claude Code is signed in to the same account.
    static long FirstCodeRequest(string accountId,long after,long until) {
        var key=accountId+"|"+after+"|"+until;
        lock(codeRequests) {
            long cached;
            if(codeRequests.TryGetValue(key,out cached))return cached;
        }
        long first=0;
        if(CodeAccount(accountId)!=null) {
            try {
                var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".claude","projects");
                var since=DateTimeOffset.FromUnixTimeMilliseconds(after).UtcDateTime;
                foreach(var file in new DirectoryInfo(root).EnumerateFiles("*.jsonl",SearchOption.AllDirectories)) {
                    if(file.LastWriteTimeUtc<since)continue;
                    using(var stream=Open(file.FullName))using(var reader=new StreamReader(stream)) {
                        string line;
                        while((line=reader.ReadLine())!=null) {
                            if(line.IndexOf("\"type\":\"assistant\"",StringComparison.Ordinal)<0 ||
                                line.IndexOf("\"model\":\"<synthetic>\"",StringComparison.Ordinal)>=0)continue;
                            var at=Date(CodeTimestamp.Match(line).Groups[1].Value);
                            if(!at.HasValue)continue;
                            long time=at.Value.ToUnixTimeMilliseconds();
                            if(time>after && time<=until && (first==0 || time<first))first=time;
                        }
                    }
                }
            } catch(IOException) {return 0;} catch(UnauthorizedAccessException) {return 0;} catch(System.Security.SecurityException) {return 0;}
        }
        // A reply is logged when it finishes, so a recent empty result may still change.
        if(first>0 || until<DateTimeOffset.UtcNow.AddMinutes(-10).ToUnixTimeMilliseconds())lock(codeRequests) {
            if(codeRequests.Count>50)codeRequests.Clear();
            codeRequests[key]=first;
        }
        return first;
    }
    internal JsonObject Read(int revision,string folder,DateTime? started) {
        try {
            var config=Path.Combine(folder,"config.json");
            string current=ReadAccount(config);
            if(String.IsNullOrEmpty(current)) {
                account=null;
                recoverPlan=false;
                return State(current==String.Empty?"signedOut":"waiting");
            }
            if(revision!=0 || (account!=null && current!=account))recoverPlan=false;
            if(current!=account || revision!=accountRevision) {
                account=current;
                accountRevision=revision;
                accountAt=File.GetLastWriteTimeUtc(config);
            }
            var cacheRoot=Path.Combine(folder,"Cache","Cache_Data");
            if(IsSqlCache(cacheRoot)) {
                if(!started.HasValue)return State("waiting");
                return ReadHistory(folder,config,current,started.Value>accountAt?started.Value:accountAt);
            }
            var since=started>accountAt.AddSeconds(-1)?started.Value:accountAt.AddSeconds(-1);
            var entries=new List<CacheEntry>();
            var savedOrganization=!started.HasValue && Equals(Field(savedPlan,"account"),current)?
                Field(savedPlan,"organization") as string:null;
            Response usage=null, resets=null, previousUsage=null;
            var plans=new Dictionary<string,Response>();
            bool ambiguous=false;
            foreach(var result in ReadResponses(cacheRoot,
                savedOrganization==null?since:DateTime.MinValue,recoverPlan,entries)) {
                var details=Field(result.Data,"cedar_ember") as JsonObject;
                Response previousPlan;
                if(PlanType(details)!=null && (!plans.TryGetValue(result.Organization,out previousPlan) || result.At>=previousPlan.At))
                    plans[result.Organization]=result;
                if(result.At.UtcDateTime<since) {
                    if(result.Organization==savedOrganization && (previousUsage==null || result.At>previousUsage.At))previousUsage=result;
                    continue;
                }
                // With multiple possible organizations, wait for an unambiguous current response.
                if(usage!=null && result.Organization!=usage.Organization)ambiguous=true;
                if(usage==null || result.At>=usage.At)usage=result;
                if(details!=null && (resets==null || result.At>=resets.At))resets=result;
            }
            observed=entries.ToArray();
            if(ReadAccount(config)!=current)return State("syncing");
            if(usage==null)usage=previousUsage;
            if(ambiguous)return State("syncing");
            if(usage==null)return State(started.HasValue?"openUsage":"waiting");
            var grants=!started.HasValue || resets==null?null:Field(resets.Data,"cedar_ember") as JsonObject;
            var snapshot=Snapshot(usage.Data,grants,usage.At,resets==null?DateTimeOffset.MinValue:resets.At,DateTimeOffset.UtcNow);
            if(Equals(snapshot["state"],"error"))return snapshot;
            snapshot["organization"]=usage.Organization;
            if(!started.HasValue) {snapshot["state"]="waiting";return snapshot;}
            recoverPlan=false;
            Response planResponse;
            plans.TryGetValue(usage.Organization,out planResponse);
            var plan=RememberPlan(current,usage.Organization,planResponse);
            if(plan!=null)snapshot["planType"]=plan;
            return snapshot;
        } catch(FileNotFoundException) {return State("waiting");} catch(DirectoryNotFoundException) {return State("waiting");}
          catch(IOException) {return State("error");} catch(UnauthorizedAccessException) {return State("error");}
          catch(ArgumentException) {return State("error");} catch(InvalidOperationException) {return State("error");}
          catch(DllNotFoundException) {return State("error");} catch(EntryPointNotFoundException) {return State("error");}
    }

    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr LoadLibraryEx(string path,IntPtr reserved,uint flags);
    [DllImport("kernel32.dll",ExactSpelling=true)]
    static extern IntPtr GetProcAddress(IntPtr module,string name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate UIntPtr ZstdDecompress(byte[] output,UIntPtr capacity,byte[] input,UIntPtr length);
    static ZstdDecompress LoadZstd() {
        // Git for Windows already supplies the decoder on this computer.
        var git=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var path=Path.Combine(git,"Git","mingw64","bin","libzstd.dll");
        const uint searchDllDirectoryAndSystem=0x900;
        var module=LoadLibraryEx(path,IntPtr.Zero,searchDllDirectoryAndSystem);
        if(module==IntPtr.Zero)return null;
        var address=GetProcAddress(module,"ZSTD_decompress");
        return address==IntPtr.Zero?null:(ZstdDecompress)Marshal.GetDelegateForFunctionPointer(address,typeof(ZstdDecompress));
    }

    static byte[] Expand(byte[] input,string encoding) {
        var output=new byte[MaxUsageSize+1];
        ulong length=0;
        if(encoding=="zstd") {
            var decode=Zstd.Value;
            if(decode==null)return null;
            length=decode(output,(UIntPtr)output.Length,input,(UIntPtr)input.Length).ToUInt64();
        } else {
            using(var compressed=new MemoryStream(input))
            using(var stream=new GZipStream(compressed,CompressionMode.Decompress)) {
                int read;
                while(length<(ulong)output.Length && (read=stream.Read(output,(int)length,output.Length-(int)length))>0)
                    length+=(ulong)read;
            }
        }
        if(length==0 || length>MaxUsageSize)return null;
        Array.Resize(ref output,(int)length);
        return output;
    }
}
