using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

sealed class MatchFollows {
    public string[] stars {get;set;}
    public string[] bells {get;set;}
    public string[] leagues {get;set;}
    public string[] types {get;set;}

    internal static MatchFollows Defaults(bool legacy) {
        var names=legacy?new[]{"巴塞罗那","皇家马德里","曼城","XG","Tidebound","Yakult Brothers","Team Resilience"}:new string[0];
        return new MatchFollows {stars=names,bells=names,leagues=new string[0],types=new[]{"early","start","goal","series"}};
    }

    static MatchFollows Parse(string json) {
        var f=new JavaScriptSerializer().Deserialize<MatchFollows>(json);
        if(f==null || f.stars==null || f.bells==null || f.leagues==null || f.types==null)
            throw new ArgumentException("Missing match choices");
        f.stars=f.stars.Intersect(MatchCatalog.Names.Values.Concat(MatchCatalog.DotaNames)).ToArray();
        f.bells=f.bells.Intersect(f.stars).ToArray();
        f.leagues=f.leagues.Intersect(MatchCatalog.Football.Keys.Concat(MatchCatalog.Dota.Keys)).ToArray();
        f.types=f.types.Intersect(new[]{"early","start","goal","series","final"}).ToArray();
        return f;
    }

    internal static MatchFollows Load(string path,bool legacy) {
        if(path!=null && File.Exists(path)) {
            try { return Parse(File.ReadAllText(path)); }
            catch(IOException) {} catch(UnauthorizedAccessException) {}
            catch(ArgumentException) {} catch(InvalidOperationException) {}
            return Defaults(false);
        }
        return Defaults(legacy);
    }

    internal static void Save(string path,string json) {
        var next=Parse(json);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var temp=path+".tmp";
        File.WriteAllText(temp,new JavaScriptSerializer().Serialize(next));
        if(File.Exists(path))File.Replace(temp,path,null);
        else File.Move(temp,path);
    }
}

sealed partial class MatchSchedule {
    readonly Dictionary<string,string> FootballTeams=new Dictionary<string,string>();
    readonly Dictionary<string,string> DotaTeams=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    readonly MatchFollows follows;
    readonly string followsPath;
    bool retired;

    internal object FollowData() {
        return new {type="matchFollows",choices=follows,football=MatchCatalog.Football,dota=MatchCatalog.Dota,
            names=MatchCatalog.English,ids=MatchCatalog.Names.ToDictionary(p=>p.Value,p=>p.Key)};
    }
    internal MatchSchedule SaveFollows(string json) {
        MatchFollows.Save(followsPath,json);
        var replacement=new MatchSchedule(statePath);
        retired=true;
        return replacement;
    }
    void SelectTeams() {
        foreach(var pair in MatchCatalog.Names)
            if(follows.stars.Contains(pair.Value))FootballTeams.Add(pair.Key,pair.Value);
        foreach(var name in MatchCatalog.DotaNames)
            if(follows.stars.Contains(name))DotaTeams[name]=name;
        foreach(var pair in MatchCatalog.Aliases)
            if(DotaTeams.ContainsKey(pair.Value))DotaTeams[pair.Key]=pair.Value;
    }

    bool WantsDota(string competition,string first,string second) {
        foreach(var name in follows.leagues) {
            string[] teams;
            if(!MatchCatalog.Dota.TryGetValue(name,out teams))continue;
            if(name.EndsWith("赛区",StringComparison.Ordinal)) {
                if(teams.Contains(first,StringComparer.OrdinalIgnoreCase) || teams.Contains(second,StringComparer.OrdinalIgnoreCase))return true;
            } else if(competition.IndexOf(MatchCatalog.English[name],StringComparison.OrdinalIgnoreCase)>=0)return true;
        }
        return false;
    }

    static string DotaNameFor(string name) {
        string canonical;
        if(MatchCatalog.Aliases.TryGetValue(name,out canonical))return canonical;
        return MatchCatalog.DotaNames.FirstOrDefault(n=>String.Equals(n,name,StringComparison.OrdinalIgnoreCase))??name;
    }

    bool Alerts(ScheduledMatch match,string type) {
        return follows.types.Contains(type) && (follows.bells.Contains(match.First) || follows.bells.Contains(match.Second));
    }
}
