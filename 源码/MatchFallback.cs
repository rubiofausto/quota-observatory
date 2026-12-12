using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

sealed partial class MatchSchedule {
    static readonly Dictionary<string,string> BbcBoards=new Dictionary<string,string> {
        {"西甲","spanish-la-liga"},{"英超","premier-league"},{"欧冠","champions-league"},{"德甲","german-bundesliga"},
        {"法甲","french-ligue-one"},{"意甲","italian-serie-a"},{"世界杯","world-cup"}
    };
    static readonly Dictionary<string,string> BbcLeagues=new Dictionary<string,string> {
        {"German Bundesliga","德甲"},{"Italian Serie A","意甲"},{"French Ligue 1","法甲"},{"FIFA World Cup","世界杯"},
        {"Premier League","英超"},{"Spanish La Liga","西甲"},{"UEFA Champions League","欧冠"},
        {"Copa del Rey","国王杯"},{"Spanish Super Cup","西班牙超级杯"},{"League Cup","英联杯"},{"FA Cup","足总杯"}
    };

    // null means a request or parser failed. An empty fixture list can be valid.
    static async Task<ScheduledMatch[]> TryMatches(Func<Task<ScheduledMatch[]>> read) {
        try { return await read(); }
        catch(HttpRequestException) {}
        catch(TaskCanceledException) {}
        catch(InvalidOperationException) {}
        catch(ArgumentException) {}
        return null;
    }

    async Task<ScheduledMatch[]> ReadBbc(string team,DateTimeOffset now,bool includeFixtures) {
        string board=BbcBoards.ContainsKey(team)?team:null;
        string path=board==null?"teams/"+MatchCatalog.Slugs[team]:BbcBoards[board];
        string url="https://www.bbc.com/sport/football/"+path+"/scores-fixtures";
        var pages=new List<Task<ScheduledMatch[]>> {TryMatches(async ()=>ParseBbc(await Client.GetStringAsync(url),board))};
        // On match days the team landing page often contains just today's match.
        if(includeFixtures) {
            foreach(string month in new[]{now,now.AddDays(7)}.Select(d=>d.ToString("yyyy-MM",CultureInfo.InvariantCulture)).Distinct()) {
                string fixtures=url+"/"+month+"?filter=fixtures";
                pages.Add(TryMatches(async ()=>ParseBbc(await Client.GetStringAsync(fixtures),board)));
            }
        }
        var results=await Task.WhenAll(pages.ToArray());
        if(results[0]==null)return null;
        return results.Where(page=>page!=null).SelectMany(page=>page).ToArray();
    }

    ScheduledMatch[] ParseBbc(string html,string board) {
        var embedded=Regex.Match(html,@"window\.__INITIAL_DATA__\s*=\s*(""[^<]+"")\s*;?\s*</script>");
        if(!embedded.Success)throw new InvalidOperationException("Missing BBC fixture data.");
        var json=new JavaScriptSerializer {MaxJsonLength=4000000};
        var data=Value(json.DeserializeObject(json.Deserialize<string>(embedded.Groups[1].Value)),"data") as IDictionary<string,object>;
        if(data==null)throw new InvalidOperationException("Invalid BBC data.");
        var page=data.Values.Select(v=>Value(v,"data")).FirstOrDefault(v=>Value(v,"eventGroups") is object[]);
        if(page==null)throw new InvalidOperationException("Missing BBC event groups.");
        var matches=new List<ScheduledMatch>();
        foreach(var game in List(page,"eventGroups").SelectMany(g=>List(g,"secondaryGroups")).SelectMany(g=>List(g,"events"))) {
            var home=Value(game,"home");
            var away=Value(game,"away");
            var first=Text(home,"fullName");
            var second=Text(away,"fullName");
            bool firstMarked=BbcName(home,ref first);
            bool secondMarked=BbcName(away,ref second);
            if(board==null && !firstMarked && !secondMarked)continue;
            DateTimeOffset starts;
            string id=Text(game,"id"),status=Text(game,"status");
            if(id=="" || first=="" || second=="" || !ParseTime(Text(game,"startDateTime"),out starts))continue;
            if(status!="PreEvent" && status!="MidEvent" && status!="PostEvent")continue;
            if(status=="PreEvent" && Equals(Value(Value(game,"time"),"timeCertainty"),false))continue;
            string league=Text(Value(game,"tournament"),"name"),competition;
            if(!BbcLeagues.TryGetValue(league,out competition))competition=league;
            string clock=Text(Value(game,"periodLabel"),"value");
            matches.Add(new ScheduledMatch {Id="football:bbc-"+id,Backup=true,BbcGame=game,Starts=starts,
                First=first,Second=second,FirstMarked=firstMarked,SecondMarked=secondMarked,Competition=board??competition,
                Live=status=="MidEvent",Finished=status=="PostEvent",Score=status=="PreEvent"?null:FootballScore(home,away),
                MatchClock=clock=="HT"?"中场休息":clock.Replace('\'','′')});
        }
        return matches.ToArray();
    }

    bool BbcName(object side,ref string name) {
        var slug=Text(side,"urn").Split(':').Last();
        foreach(var team in MatchCatalog.Slugs) {
            if(slug!=team.Value)continue;
            name=MatchCatalog.Names[team.Key];
            return FootballTeams.ContainsKey(team.Key);
        }
        return false;
    }

    static int GoalMinute(object goal) {
        var time=Regex.Match(Text(Value(goal,"timeLabel"),"value"),@"^([0-9]{1,3})(?:\+([0-9]{1,2}))?");
        if(!time.Success)return -1;
        return 100*Int32.Parse(time.Groups[1].Value)+Int32.Parse("0"+time.Groups[2].Value);
    }

    static string BbcGoal(object game,string prior,string score) {
        if(game==null || score!=FootballScore(Value(game,"home"),Value(game,"away")))return null;
        var a=ScorePattern.Match(prior??"0 - 0");
        var b=ScorePattern.Match(score??"");
        if(!a.Success || !b.Success)return null;
        int home=Int32.Parse(b.Groups[1].Value)-Int32.Parse(a.Groups[1].Value);
        int away=Int32.Parse(b.Groups[2].Value)-Int32.Parse(a.Groups[2].Value);
        if(home+away!=1 || home<0 || away<0)return null;
        var side=Value(game,home==1?"home":"away");
        var goals=List(side,"actions").Where(p=>Text(p,"actionType")=="goal")
            .SelectMany(p=>List(p,"actions").Select(g=>new {Name=Text(p,"playerName"),Own=Text(g,"type")=="Own Goal",
                Minute=GoalMinute(g)})).ToArray();
        if(goals.Length!=Int32.Parse(b.Groups[home==1?1:2].Value))return null;
        if(goals.Any(g=>g.Minute<0))return null;
        var last=goals.OrderByDescending(g=>g.Minute).First();
        if(last.Name=="" || goals.Count(g=>g.Minute==last.Minute)>1)return null;
        return last.Name+Program.Tr(last.Own?" 乌龙球":" 进球",last.Own?" (OG)":"");
    }

    async Task<ScheduledMatch[]> ReadHawk() {
        return ParseHawk(await Client.GetStringAsync("https://hawk.live/"));
    }

    ScheduledMatch[] ParseHawk(string html) {
        var embedded=Regex.Match(html,@"data-page=""([^""]+)""");
        if(!embedded.Success)throw new InvalidOperationException("Missing Hawk Live data.");
        var root=new JavaScriptSerializer().DeserializeObject(WebUtility.HtmlDecode(embedded.Groups[1].Value));
        var props=Value(root,"props");
        if(!(Value(props,"seriesList") is object[]) || !(Value(props,"upcomingSeriesList") is object[]))
            throw new InvalidOperationException("Invalid Hawk Live series.");
        var matches=new List<ScheduledMatch>();
        foreach(var list in new[]{"seriesList","upcomingSeriesList","latestSeriesResults"}) {
            foreach(var game in List(props,list)) {
                string first=Text(Value(game,"team1"),"name"),second=Text(Value(game,"team2"),"name");
                string knownFirst,knownSecond;
                bool firstMarked=DotaTeams.TryGetValue(first,out knownFirst);
                bool secondMarked=DotaTeams.TryGetValue(second,out knownSecond);
                var competition=Text(Value(game,"championship"),"name");
                first=DotaNameFor(first);
                second=DotaNameFor(second);
                if(!firstMarked && !secondMarked && !WantsDota(competition,first,second))continue;
                DateTimeOffset starts;
                if(Text(game,"id")=="" || first=="" || second=="" || !ParseTime(Text(game,"startAt"),out starts))continue;
                var score=Text(game,"team1Score")+" - "+Text(game,"team2Score");
                matches.Add(new ScheduledMatch {Id="dota:hawk-"+Text(game,"id"),Backup=true,Starts=starts,
                    Competition=competition,First=firstMarked?knownFirst:first,
                    Second=secondMarked?knownSecond:second,FirstMarked=firstMarked,SecondMarked=secondMarked,
                    Live=list=="seriesList",Finished=list=="latestSeriesResults",Score=ScorePattern.IsMatch(score)?score:null});
            }
        }
        return matches.ToArray();
    }

    async Task<ScheduledMatch[]> ReadLeague(string league,DateTimeOffset now) {
        string url="https://site.api.espn.com/apis/site/v2/sports/soccer/"+MatchCatalog.Leagues[league]+"/scoreboard?dates=";
        var months=new[]{now.AddHours(-4),now,now.AddDays(7)}.Select(t=>t.ToString("yyyyMM",CultureInfo.InvariantCulture)).Distinct();
        var pages=await Task.WhenAll(months.Select(month=>Client.GetStringAsync(url+month+"&limit=150")));
        // A full month can contain dozens of games. Keep parsing off the dashboard thread.
        return await Task.Run(()=>pages.SelectMany(page=>ParseFootball(page,league)).ToArray());
    }

    async Task<ScheduledMatch[]> ReadFootball(DateTimeOffset now,bool full) {
        var teams=FootballTeams.Keys.Concat(follows.leagues.Where(BbcBoards.ContainsKey)).ToArray();
        if(teams.Length==0)return new ScheduledMatch[0];
        var pages=await Task.WhenAll(teams.Select(async id=>{
            if(BbcBoards.ContainsKey(id)) {
                var board=await TryMatches(()=>ReadLeague(id,now));
                if(board!=null)return board;
                football.UsingBackup=true;
                return await ReadBbc(id,now,true);
            }
            var primary=await TryMatches(async ()=>ParseFootball(await Client.GetStringAsync(
                "https://site.api.espn.com/apis/site/v2/sports/soccer/all/teams/"+id+"/schedule?fixture=true")).ToArray());
            if(primary!=null && !primary.Any(m=>m.Live && !ScorePattern.IsMatch(m.Score??""))) {
                // A syntactically valid response can still have lost an active match.
                var team=FootballTeams[id];
                var missing=football.Matches.FirstOrDefault(m=>m.Live && (m.First==team || m.Second==team)
                    && !primary.Any(p=>SameFixture(p,m)));
                if(missing==null)return primary;
                var today=await ReadBbc(id,now,false);
                var live=today==null?null:today.FirstOrDefault(m=>m.Live && SameFixture(m,missing));
                return live==null?primary:primary.Concat(new[]{live}).ToArray();
            }
            var backup=await ReadBbc(id,now,full);
            if(backup==null)return null;
            football.UsingBackup=true;
            return backup;
        }));
        if(pages.All(page=>page==null))throw new InvalidOperationException("Football sources unavailable.");
        var matches=new List<ScheduledMatch>();
        for(int i=0;i<teams.Length;i++) {
            if(pages[i]!=null)matches.AddRange(pages[i]);
            else {
                football.Partial=true;
                string team;
                if(FootballTeams.TryGetValue(teams[i],out team))
                    matches.AddRange(football.Matches.Where(m=>m.First==team || m.Second==team));
                else matches.AddRange(football.Matches.Where(m=>m.Competition==teams[i]));
            }
        }
        return WithinWindow(matches.OrderBy(m=>m.Backup),now,ReminderGrace);
    }

    async Task<ScheduledMatch[]> ReadDota(DateTimeOffset now,bool full) {
        var primary=await TryMatches(()=>ReadOllo(now,full));
        if(primary!=null && !primary.Any(m=>m.Live && !m.DotaGame && !ScorePattern.IsMatch(m.Score??""))) {
            var missing=dota.Matches.Where(m=>m.Live && !m.DotaGame && !primary.Any(p=>SameFixture(p,m))).ToArray();
            if(missing.Length==0)return primary;
            var latest=await TryMatches(ReadHawk);
            if(latest==null)return primary;
            return primary.Concat(latest.Where(m=>m.Live && ScorePattern.IsMatch(m.Score??"")
                && missing.Any(old=>SameFixture(m,old)))).ToArray();
        }
        var backup=await TryMatches(ReadHawk);
        if(backup==null)throw new InvalidOperationException("Dota sources unavailable.");
        dota.UsingBackup=true;
        return WithinWindow(backup,now,DotaDelayWindow);
    }

    static bool SameFixture(ScheduledMatch a,ScheduledMatch b) {
        if(a.IsDota!=b.IsDota || a.DotaGame || b.DotaGame)return false;
        if((a.SiteId??a.Id)==(b.SiteId??b.Id))return true;
        if(a.Backup==b.Backup)return false;
        if(a.IsDota) {
            if(Math.Abs((a.Starts-b.Starts).TotalHours)>4)return false;
            var names=StringComparer.OrdinalIgnoreCase;
            return (names.Equals(a.First,b.First) && names.Equals(a.Second,b.Second)) ||
                (names.Equals(a.First,b.Second) && names.Equals(a.Second,b.First));
        }
        // Football opponents can have different spellings. Match on a followed side and kickoff.
        return Math.Abs((a.Starts-b.Starts).TotalMinutes)<=10 &&
            ((a.FirstMarked && a.First==b.First) || (a.SecondMarked && a.Second==b.Second) ||
             (a.First==b.First && a.Second==b.Second));
    }

    static void Align(ScheduledMatch match,ScheduledMatch old) {
        if(match==old)return;
        if(match.SiteId==null)match.SiteId=match.Id;
        match.Id=old.Id;
        if(match.IsDota && String.Equals(match.First,old.Second,StringComparison.OrdinalIgnoreCase)) {
            match.Reversed=!match.Reversed;
            match.First=old.First;
            match.Second=old.Second;
            match.FirstMarked=old.FirstMarked;
            match.SecondMarked=old.SecondMarked;
            var logo=match.FirstLogo;
            match.FirstLogo=match.SecondLogo;
            match.SecondLogo=logo;
            var score=ScorePattern.Match(match.Score??"");
            if(score.Success)match.Score=score.Groups[2].Value+" - "+score.Groups[1].Value;
        }
        match.FirstLogo=match.FirstLogo??old.FirstLogo;
        match.SecondLogo=match.SecondLogo??old.SecondLogo;
    }

    // Keep one reminder and score history even when the providers use different IDs.
    static ScheduledMatch[] Reconcile(Feed feed,ScheduledMatch[] incoming,DateTimeOffset now) {
        var result=new List<ScheduledMatch>();
        foreach(var match in incoming) {
            if(match.DotaGame) { result.Add(match); continue; }
            if(result.Any(m=>SameFixture(m,match)))continue;
            var old=feed.Matches.Concat(feed.Scores.Values).FirstOrDefault(m=>SameFixture(match,m));
            if(old!=null) {
                Align(match,old);
                if(old.Backup!=match.Backup && old.Live && !match.Finished &&
                    (!match.Live || ScoreDecreased(old.Score,match.Score))) {
                    feed.Partial=true;
                    result.Add(old);
                    continue;
                }
            }
            result.Add(match);
        }
        // Backup pages may show only today's fixtures. Keep known future games.
        if(feed.UsingBackup || feed.Partial) {
            foreach(var old in feed.Matches.Where(m=>!m.Live && m.Starts>now)) {
                if(!result.Any(m=>SameFixture(m,old)))result.Add(old);
            }
        }
        return result.OrderBy(m=>m.Starts).ToArray();
    }

    static bool ScoreDecreased(string before,string after) {
        var a=ScorePattern.Match(before??"");
        var b=ScorePattern.Match(after??"");
        return a.Success && b.Success && (Int32.Parse(b.Groups[1].Value)<Int32.Parse(a.Groups[1].Value) ||
            Int32.Parse(b.Groups[2].Value)<Int32.Parse(a.Groups[2].Value));
    }
}
