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
    const int BlockHeaderSize=8192, EntrySize=256, MaxUsageSize=64*1024;
    const uint BlockMagic=0xC104CAC3;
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
    JsonObject savedPlan;
    bool planNeedsSave;

    public ClaudeDesktopQuota():this(Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData),"QuotaObservatory","claude-plan.json")) {}
    internal ClaudeDesktopQuota(string planPath) {
        this.planPath=planPath;
        savedPlan=ReadSavedPlan();
    }

    public static string Folder() {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Claude-Data","claude_pzs8sxrjxfjjc");
    }
    public static string CacheFolder() {return Path.Combine(Folder(),"Cache","Cache_Data");}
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
        if(!used.HasValue || used<0 || used>100)return null;
        var reset=Date(Field(item,"resets_at"));
        if(used>0 && !reset.HasValue)return null;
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
    JsonObject ReadSavedPlan() {
        try {
            using(var stream=Open(planPath))using(var reader=new StreamReader(stream)) {
                if(stream.Length>4096)return null;
                var plan=Json.DeserializeObject(reader.ReadToEnd()) as JsonObject;
                var name=Field(plan,"planType") as string;
                if(name=="Free" || name=="Pro" || name=="Max" || name=="Ultra" || name=="Team" || name=="Enterprise")
                    if(Field(plan,"account") is string && Field(plan,"organization") is string && Date(Field(plan,"at")).HasValue)return plan;
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {} catch(ArgumentException) {} catch(InvalidOperationException) {}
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
    internal static JsonObject Snapshot(JsonObject usage,JsonObject resets,DateTimeOffset at,DateTimeOffset resetAt,DateTimeOffset now) {
        var primary=Window(Field(usage,"five_hour"),300);
        var secondary=Window(Field(usage,"seven_day"),10080);
        if(primary==null && secondary==null)return State("error");
        var data=State(now-at<=TimeSpan.FromMinutes(5)?"ready":"snapshot");
        data["at"]=at.UtcDateTime.ToString("o");
        data["primary"]=primary;
        data["secondary"]=secondary;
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
    static IEnumerable<Response> ReadResponses(string root,DateTime since,List<CacheEntry> entries) {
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
                    try {payload=ReadResponse(root,bytes,entry,match.Groups[1].Value,since);}
                    catch(IOException) {} catch(InvalidDataException) {} catch(ArgumentException) {} catch(InvalidOperationException) {}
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
        if(!headers.Contains("HTTP/1.1 200") && !headers.Contains("HTTP/1.0 200"))return null;
        var at=Date(marker.Date);
        if(!at.HasValue || at.Value.UtcDateTime<since || at.Value>DateTimeOffset.UtcNow.AddMinutes(1))return null;
        var body=ReadBlock(root,BitConverter.ToUInt32(entry,offset+60),BitConverter.ToInt32(entry,offset+44));
        if(body==null)return null;
        string encoding=EncodingHeader.Match(headers).Groups[1].Value.ToLowerInvariant();
        if(encoding=="zstd" || encoding=="gzip")body=Expand(body,encoding);
        else if(encoding!="" && encoding!="identity")return null;
        if(body==null)return null;
        var json=Json.DeserializeObject(Encoding.UTF8.GetString(body)) as JsonObject;
        return json==null?null:new Response{Organization=org,At=at.Value,Data=json};
    }
    public bool CacheChanged() {
        // Chromium updates these blocks through memory mapping, which may leave file metadata unchanged.
        var entries=observed;
        if(entries.Length==0)return true;
        var root=CacheFolder();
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
            return SignedOut.IsMatch(contents)?null:AccountId.Match(contents).Groups[1].Value;
        }
    }
    public string Account() {
        try {return ReadAccount(Path.Combine(Folder(),"config.json"));}
        catch(IOException) {return null;} catch(UnauthorizedAccessException) {return null;}
    }
    public JsonObject Read(int revision) {return Read(revision,Folder(),DesktopStartedAt());}
    internal JsonObject Read(int revision,string folder,DateTime? started) {
        try {
            var config=Path.Combine(folder,"config.json");
            string current=ReadAccount(config);
            if(String.IsNullOrEmpty(current)) {
                account=null;
                return State("signedOut");
            }
            if(current!=account || revision!=accountRevision) {
                account=current;
                accountRevision=revision;
                accountAt=File.GetLastWriteTimeUtc(config);
            }
            if(!started.HasValue)return State("waiting");
            var since=started.Value>accountAt?started.Value:accountAt;
            var entries=new List<CacheEntry>();
            Response usage=null, resets=null, planResponse=null;
            bool ambiguous=false;
            foreach(var result in ReadResponses(Path.Combine(folder,"Cache","Cache_Data"),since,entries)) {
                var details=Field(result.Data,"cedar_ember") as JsonObject;
                // With multiple possible organizations, wait for an unambiguous current response.
                if(usage!=null && result.Organization!=usage.Organization)ambiguous=true;
                if(usage==null || result.At>=usage.At)usage=result;
                if(details!=null && (resets==null || result.At>=resets.At))resets=result;
                if(PlanType(details)!=null && (planResponse==null || result.At>=planResponse.At))planResponse=result;
            }
            observed=entries.ToArray();
            if(ReadAccount(config)!=current)return State("syncing");
            if(usage==null || ambiguous)return State("openUsage");
            var grants=resets==null?null:Field(resets.Data,"cedar_ember") as JsonObject;
            var snapshot=Snapshot(usage.Data,grants,usage.At,resets==null?DateTimeOffset.MinValue:resets.At,DateTimeOffset.UtcNow);
            if(Equals(snapshot["state"],"error"))return snapshot;
            var plan=RememberPlan(current,usage.Organization,planResponse);
            if(plan!=null)snapshot["planType"]=plan;
            return snapshot;
        } catch(FileNotFoundException) {return State("waiting");} catch(DirectoryNotFoundException) {return State("waiting");}
          catch(IOException) {return State("error");} catch(UnauthorizedAccessException) {return State("error");}
          catch(DllNotFoundException) {return State("error");} catch(EntryPointNotFoundException) {return State("error");}
    }

    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr LoadLibraryEx(string path,IntPtr reserved,uint flags);
    [DllImport("kernel32.dll",ExactSpelling=true)]
    static extern IntPtr GetProcAddress(IntPtr module,string name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate UIntPtr ZstdDecompress(byte[] output,UIntPtr capacity,byte[] input,UIntPtr length);
    static ZstdDecompress LoadZstd() {
        var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"libzstd.dll");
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
