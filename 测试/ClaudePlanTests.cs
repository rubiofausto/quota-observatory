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
            Console.WriteLine("Claude checks passed (13 scenarios)");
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
    static void Put(byte[] data,int offset,uint value) {Buffer.BlockCopy(BitConverter.GetBytes(value),0,data,offset,4);}
}
