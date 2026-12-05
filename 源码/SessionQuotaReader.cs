using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

// Only the background reader advances these byte offsets. Keep unfinished lines for the next write.
sealed class SessionQuotaReader
{
    readonly Dictionary<string,long> offsets=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);
    readonly JavaScriptSerializer json=new JavaScriptSerializer();

    public SessionQuotaReader(string root) {
        foreach(var file in new DirectoryInfo(root).EnumerateFiles("*.jsonl",SearchOption.AllDirectories)) {
            try { offsets[file.FullName]=file.Length; } catch(FileNotFoundException) {}
        }
    }

    static object Field(Dictionary<string,object> row,string key) {
        object value;
        return row!=null && row.TryGetValue(key,out value) ? value : null;
    }
    Dictionary<string,object> Parse(string line) {
        if(String.IsNullOrEmpty(line))return null;
        try { return json.Deserialize<Dictionary<string,object>>(line); }
        catch(ArgumentException) {return null;}
        catch(InvalidOperationException) {return null;}
    }
    static Dictionary<string,object> Window(object value) {
        var row=value as Dictionary<string,object>;
        var percent=Field(row,"used_percent");
        if(!(percent is int || percent is long || percent is decimal || percent is double))return null;
        return new Dictionary<string,object>{{"usedPercent",percent},{"windowDurationMins",Field(row,"window_minutes")},{"resetsAt",Field(row,"resets_at")}};
    }
    Dictionary<string,object> Quota(string line,ref DateTime after) {
        if(line.IndexOf("\"token_count\"",StringComparison.Ordinal)<0)return null;
        var row=Parse(line);
        var payload=Field(row,"payload") as Dictionary<string,object>;
        if(Field(row,"type") as string!="event_msg" || Field(payload,"type") as string!="token_count")return null;
        var limits=Field(payload,"rate_limits") as Dictionary<string,object>;
        if(Field(limits,"limit_id") as string!="codex")return null;
        DateTime at;
        if(!DateTime.TryParse(Field(row,"timestamp") as string,CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal|DateTimeStyles.AssumeUniversal,out at) || at<=after)return null;
        var data=new Dictionary<string,object>();
        var primary=Window(Field(limits,"primary"));
        var secondary=Window(Field(limits,"secondary"));
        CodexQuota.SetWindows(data,primary,secondary,limits.ContainsKey("primary"));
        if(data.Count==0)return null;
        after=at; data["at"]=at.ToString("o");
        return data;
    }

    public Dictionary<string,object> ReadLatest(string[] paths,string accountKey,DateTime after) {
        Dictionary<string,object> latest=null;
        foreach(var path in paths) {
            try {
                using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
                    long start; offsets.TryGetValue(path,out start);
                    long end=file.Length;
                    if(end==start)continue;
                    if(end<start)start=0;
                    using(var reader=new StreamReader(file,Encoding.UTF8,true,4096,true)) {
                        var meta=Parse(reader.ReadLine());
                        var payload=Field(meta,"payload") as Dictionary<string,object>;
                        var owner=Field(payload,"creator_account_id") as string;
                        if(Field(meta,"type") as string!="session_meta" || !Object.Equals(Field(payload,"account_scoped"),true)
                            || String.IsNullOrEmpty(owner) || CodexQuota.AccountKey(owner)!=accountKey)continue;
                    }
                    file.Position=start;
                    var buffer=new byte[16384];
                    using(var line=new MemoryStream()) {
                        bool tooLong=false;
                        while(file.Position<end) {
                            long block=file.Position;
                            int count=file.Read(buffer,0,(int)Math.Min(buffer.Length,end-block));
                            if(count==0)break;
                            for(int pos=0;pos<count;) {
                                int lf=Array.IndexOf(buffer,(byte)10,pos,count-pos);
                                int stop=lf<0?count:lf;
                                // Large chat/tool payloads are irrelevant to the small quota event.
                                if(line.Length+stop-pos>json.MaxJsonLength)tooLong=true;
                                if(!tooLong)line.Write(buffer,pos,stop-pos);
                                if(lf<0)break;
                                if(!tooLong)latest=Quota(Encoding.UTF8.GetString(line.GetBuffer(),0,(int)line.Length),ref after)??latest;
                                offsets[path]=block+lf+1;
                                line.SetLength(0);tooLong=false;pos=lf+1;
                            }
                        }
                    }
                }
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
        return latest;
    }
}
