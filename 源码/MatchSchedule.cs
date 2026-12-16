using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Authentication;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

sealed class ScheduledMatch {
    internal string Id, Competition, First, Second, FirstLogo, SecondLogo, Score, MatchClock;
    internal bool FirstMarked, SecondMarked, Live, Backup, Finished, Reversed;
    internal string SiteId;
    internal int Winner;
    internal object BbcGame;
    internal bool IsDota { get { return Id.StartsWith("dota:",StringComparison.Ordinal); } }
    internal bool DotaGame { get { return Live && IsDota && !Id.StartsWith("dota:ps-",StringComparison.Ordinal) && !Id.StartsWith("dota:hawk-",StringComparison.Ordinal); } }
    internal DateTimeOffset Starts,ScoreSeen;
    internal object Display() {
        return new {competition=Competition,first=First,second=Second,firstMarked=FirstMarked,secondMarked=SecondMarked,
            firstLogo=FirstLogo,secondLogo=SecondLogo,
            firstChina=IsDota && MatchCatalog.Dota["中国赛区"].Contains(First),
            secondChina=IsDota && MatchCatalog.Dota["中国赛区"].Contains(Second),
            startsAt=Starts.ToUnixTimeMilliseconds(),score=Score,matchClock=MatchClock,dota=IsDota,winner=Winner};
    }
}

sealed partial class MatchSchedule {
    static readonly Dictionary<string,string> CompetitionNames=new Dictionary<string,string> {
        {"ger.1","德甲"},{"ita.1","意甲"},{"fra.1","法甲"},{"fifa.world","世界杯"},
        {"eng.1","英超"},{"esp.1","西甲"},{"uefa.champions","欧冠"},{"esp.copa_del_rey","国王杯"},
        {"esp.super_cup","西班牙超级杯"},{"eng.league_cup","英联杯"},{"eng.fa","足总杯"}
    };
    static readonly HttpClient Client=new HttpClient(new HttpClientHandler {
        AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate,
        SslProtocols=SslProtocols.Tls12
    }) { Timeout=TimeSpan.FromSeconds(10) };
    static readonly Regex DotaCard=new Regex(@"<li\b(?=[^>]*\sclass=""mc (live|scheduled)(?: [^""]*)?"")(?=[^>]*\sdata-match=""([^""]+)"")[^>]*>[\s\S]*?</li>",RegexOptions.Compiled);
    static readonly Regex DotaName=new Regex(@"<span class=""nm(?: [^""]*)?""[^>]*>([^<]*)</span>",RegexOptions.Compiled);
    static readonly Regex DotaSide=new Regex(@"<span class=""tm [lr]"">([\s\S]*?)(?=<span class=""(?:wb(?: [^""]*)?|cta)"")",RegexOptions.Compiled);
    static readonly Regex DotaLogo=new Regex(@"<img\b[^>]*\bsrc=""(/logos/[a-z0-9._-]+)""",RegexOptions.Compiled|RegexOptions.IgnoreCase);
    static readonly Regex DotaTime=new Regex(@"<time\b[^>]*\bdatetime=""([^""]+)""",RegexOptions.Compiled);
    static readonly Regex DotaCompetition=new Regex(@"<span class=""tn"">([^<]*)</span>",RegexOptions.Compiled);
    static readonly Regex DotaScore=new Regex(@"data-score[^>]*>\s*(\d+)\s*:\s*(\d+)\s*</span>",RegexOptions.Compiled);
    static readonly Regex DotaGameTime=new Regex(@"data-gametime[^>]*>\s*(\d+:[0-5]\d)\s*</span>",RegexOptions.Compiled);
    static readonly TimeSpan ReminderGrace=TimeSpan.FromSeconds(75);
    static readonly TimeSpan DotaStartGrace=TimeSpan.FromMinutes(3);
    static readonly TimeSpan DotaPendingCatchupGrace=TimeSpan.FromMinutes(20);
    static readonly TimeSpan DotaDelayWindow=TimeSpan.FromHours(6);
    static readonly TimeSpan DotaClockSkew=TimeSpan.FromMinutes(2);

    sealed class Feed {
        internal ScheduledMatch[] Matches=new ScheduledMatch[0];
        internal DateTimeOffset Updated;
        internal bool Failed,Refreshing,Partial,UsingBackup;
        internal readonly Dictionary<string,ScheduledMatch> Scores=new Dictionary<string,ScheduledMatch>();
        internal void Accept(ScheduledMatch[] matches,DateTimeOffset now) {
            Matches=matches;
            Updated=now;
            Failed=Partial;
        }
        internal object Display(DateTimeOffset now) {
            return new {
                matches=Matches.Where(match=>!match.Live && match.Starts>=now).Select(match=>match.Display()).ToArray(),
                live=Matches.Where(match=>match.Live).Select(match=>match.Display()).ToArray(),
                state=Failed?(Updated==default(DateTimeOffset)?"error":"stale"):(Updated==default(DateTimeOffset)?"loading":"ok"),
                updated=Updated==default(DateTimeOffset)?null:Updated.ToOffset(TimeSpan.FromHours(8)).ToString("MM/dd HH:mm",CultureInfo.InvariantCulture)
            };
        }
    }

    readonly Feed football=new Feed(), dota=new Feed();
    readonly Dictionary<string,DateTimeOffset> sent=new Dictionary<string,DateTimeOffset>(StringComparer.Ordinal);
    readonly Dictionary<string,DateTimeOffset> pendingDotaStarts=new Dictionary<string,DateTimeOffset>(StringComparer.Ordinal);
    readonly Queue<Tuple<ScheduledMatch,bool>> confirmedDotaStarts=new Queue<Tuple<ScheduledMatch,bool>>();
    readonly string statePath;
    ScheduledMatch[] datedDotaMatches=new ScheduledMatch[0];

    internal MatchSchedule(string statePath=null) {
        this.statePath=statePath;
        followsPath=statePath==null?null:Path.Combine(Path.GetDirectoryName(statePath),"match-follows.json");
        follows=MatchFollows.Load(followsPath);
        SelectTeams();
        LoadState();
    }

    internal object Display(DateTimeOffset now) {
        return new {type="matchSchedule",noFollows=follows.stars.Length==0 && follows.leagues.Length==0,football=football.Display(now),dota=dota.Display(now),results=ResultsDisplay(now)};
    }

    internal async Task Refresh(Action publish,bool fastOnly=false) {
        var now=DateTimeOffset.UtcNow;
        var tasks=new List<Task>();
        if(!fastOnly || football.Scores.Count>0 || football.Matches.Any(match=>match.Live ||
            (match.Starts<=now.AddMinutes(1) && match.Starts>=now.AddMinutes(-15))))
            tasks.Add(Update(football,()=>ReadFootball(now,!fastOnly),publish));
        if(!fastOnly || dota.Scores.Count>0 || dota.Matches.Any(match=>!match.DotaGame &&
            (match.Live || (match.Starts<=now.AddMinutes(1) && match.Starts>=now-DotaDelayWindow))) ||
            pendingDotaStarts.Values.Any(starts=>starts>=now-DotaDelayWindow && starts<=now.AddMinutes(35)))
            tasks.Add(Update(dota,()=>ReadDota(now,!fastOnly),publish));
        if(!fastOnly)tasks.Add(RefreshResults(now,publish));
        await Task.WhenAll(tasks.ToArray());
        if(fastOnly || retired)return;
        bool pruned=false;
        foreach(var key in sent.Where(pair=>pair.Value<now.AddDays(-1)).Select(pair=>pair.Key).ToArray()) {
            sent.Remove(key);
            pruned=true;
        }
        if(pruned)SaveState();
    }

    async Task Update(Feed feed,Func<Task<ScheduledMatch[]>> fetch,Action publish) {
        if(feed.Refreshing)return;
        feed.Refreshing=true;
        try {
            var previous=feed.Matches;
            feed.Partial=feed.UsingBackup=false;
            var incoming=await fetch();
            if(retired)return;
            var now=DateTimeOffset.UtcNow;
            var all=Reconcile(feed,incoming,now);
            var matches=all.Where(m=>!m.Finished).ToArray();
            if(feed==dota)AcceptDotaSnapshot(matches,now);
            else feed.Accept(matches,now);
            await CheckScores(feed,previous,all,now);
        } catch(HttpRequestException) { feed.Failed=true; }
          catch(TaskCanceledException) { feed.Failed=true; }
          catch(InvalidOperationException) { feed.Failed=true; }
          catch(ArgumentException) { feed.Failed=true; }
        finally { feed.Refreshing=false; }
        publish();
    }

    internal void AcceptDotaSnapshot(ScheduledMatch[] matches,DateTimeOffset now) {
        bool recentlyChecked=dota.Updated!=default(DateTimeOffset) && now-dota.Updated<DotaStartGrace;
        bool stateChanged=false;
        foreach(var key in pendingDotaStarts.Where(pair=>pair.Value<now-DotaDelayWindow).Select(pair=>pair.Key).ToArray()) {
            pendingDotaStarts.Remove(key);
            stateChanged=true;
        }
        foreach(var match in matches) {
            if(!match.Live) {
                if(!Alerts(match,"start"))continue;
                DateTimeOffset existing;
                if(!pendingDotaStarts.TryGetValue(match.Id,out existing) || existing!=match.Starts) {
                    pendingDotaStarts[match.Id]=match.Starts;
                    stateChanged=true;
                }
                continue;
            }
            if(match.DotaGame || !Alerts(match,"start"))continue;
            bool wasPending=pendingDotaStarts.Remove(match.Id);
            if(wasPending)stateChanged=true;
            if(!Remember(match,true,now,false))continue;
            stateChanged=true;
            var sinceStart=now-match.Starts;
            bool pendingCatchup=wasPending && (recentlyChecked || (sinceStart>=-DotaClockSkew && sinceStart<DotaPendingCatchupGrace));
            bool freshStart=sinceStart>=TimeSpan.Zero && sinceStart<DotaStartGrace;
            if(pendingCatchup || freshStart)
                confirmedDotaStarts.Enqueue(Tuple.Create(match,true));
        }
        if(stateChanged)SaveState();
        dota.Accept(matches,now);
    }

    internal IEnumerable<Tuple<ScheduledMatch,bool>> Due(DateTimeOffset now) {
        while(confirmedDotaStarts.Count>0)yield return confirmedDotaStarts.Dequeue();
        foreach(var feed in new[]{football,dota}) {
            if(now-feed.Updated>TimeSpan.FromMinutes(30) || (feed==dota && feed.Failed))continue;
            foreach(var match in feed.Matches) {
                var early=match.Starts.AddMinutes(-30);
                if(Alerts(match,"early") && !match.Live && now>=early && now-early<ReminderGrace && Remember(match,false,early))
                    yield return Tuple.Create(match,false);
                if(feed==football && Alerts(match,"start") && now>=match.Starts && now-match.Starts<ReminderGrace && Remember(match,true,match.Starts))
                    yield return Tuple.Create(match,true);
            }
        }
    }

    bool Remember(ScheduledMatch match,bool started,DateTimeOffset due,bool persist=true) {
        string key=match.Id+(started?":start":":early:"+match.Starts.UtcDateTime.Ticks.ToString(CultureInfo.InvariantCulture));
        if(sent.ContainsKey(key))return false;
        sent.Add(key,due);
        if(persist)SaveState();
        return true;
    }

    void LoadState() {
        if(String.IsNullOrEmpty(statePath))return;
        try {
            if(!File.Exists(statePath))return;
            var root=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(statePath));
            var now=DateTimeOffset.UtcNow;
            LoadTimestamps(Value(root,"sent") as IDictionary<string,object>,sent,now.AddDays(-1));
            LoadTimestamps(Value(root,"pendingDota") as IDictionary<string,object>,pendingDotaStarts,now-DotaDelayWindow);
        } catch(IOException) {} catch(UnauthorizedAccessException) {} catch(ArgumentException) {} catch(InvalidOperationException) {}
    }

    static void LoadTimestamps(IDictionary<string,object> source,Dictionary<string,DateTimeOffset> target,DateTimeOffset cutoff) {
        if(source==null)return;
        foreach(var pair in source) {
            DateTimeOffset value;
            if(ParseTime(Convert.ToString(pair.Value,CultureInfo.InvariantCulture)??"",out value) && value>=cutoff)
                target[pair.Key]=value;
        }
    }

    void SaveState() {
        if(String.IsNullOrEmpty(statePath))return;
        try {
            var dir=Path.GetDirectoryName(statePath);
            if(!String.IsNullOrEmpty(dir))Directory.CreateDirectory(dir);
            var payload=new {
                sent=sent.ToDictionary(pair=>pair.Key,pair=>pair.Value.UtcDateTime.ToString("O",CultureInfo.InvariantCulture)),
                pendingDota=pendingDotaStarts.ToDictionary(pair=>pair.Key,pair=>pair.Value.UtcDateTime.ToString("O",CultureInfo.InvariantCulture))
            };
            var temp=statePath+".tmp";
            File.WriteAllText(temp,new JavaScriptSerializer().Serialize(payload));
            if(File.Exists(statePath))File.Replace(temp,statePath,null);
            else File.Move(temp,statePath);
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }

    async Task<ScheduledMatch[]> ReadOllo(DateTimeOffset now,bool includeDated) {
        if(DotaTeams.Count==0 && !follows.leagues.Any(MatchCatalog.Dota.ContainsKey))return new ScheduledMatch[0];
        // The current page includes live series from both sides of UTC midnight and has a shorter cache.
        const string endpoint="https://ollo.gg/en/matches";
        var current=Client.GetStringAsync(endpoint);
        if(includeDated) {
            var today=now.UtcDateTime.Date;
            var dated=Task.WhenAll(new[]{today.AddDays(1),today.AddDays(-1)}.Select(day=>
                ReadDotaSchedulePage(endpoint+"/"+day.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture))));
            await Task.WhenAll(current,dated);
            datedDotaMatches=(await dated).SelectMany(matches=>matches).ToArray();
        }
        return DotaWithinWindow(ParseDota(await current).Concat(datedDotaMatches.Where(match=>match.Starts>now)),now);
    }

    async Task<ScheduledMatch[]> ReadDotaSchedulePage(string url) {
        try { return ParseDota(await Client.GetStringAsync(url)).Where(match=>!match.Live).ToArray(); }
        catch(HttpRequestException) { return new ScheduledMatch[0]; }
        catch(TaskCanceledException) { return new ScheduledMatch[0]; }
        catch(InvalidOperationException) { return new ScheduledMatch[0]; }
    }

    internal static ScheduledMatch[] DotaWithinWindow(IEnumerable<ScheduledMatch> cards,DateTimeOffset now) {
        var matches=WithinWindow(cards,now,DotaDelayWindow).ToList();
        foreach(var game in matches.Where(match=>match.DotaGame).ToArray()) {
            var series=matches.LastOrDefault(match=>match.Live && !match.DotaGame &&
                ((match.First==game.First && match.Second==game.Second) || (match.First==game.Second && match.Second==game.First)));
            if(series!=null) {
                if(game.MatchClock!=null)series.MatchClock=game.MatchClock;
                matches.Remove(game);
            } else {
                game.Competition+=" · 单局击杀";
                if(game.MatchClock==null)game.MatchClock="单局进行中";
            }
        }
        return matches.ToArray();
    }

    static ScheduledMatch[] WithinWindow(IEnumerable<ScheduledMatch> matches,DateTimeOffset now,TimeSpan overdueWindow) {
        return matches.Where(match=>match.Live || match.Finished || (match.Starts>now-overdueWindow && match.Starts<=now.AddDays(7)))
            .GroupBy(match=>match.Id,StringComparer.Ordinal).Select(group=>group.FirstOrDefault(match=>match.Live)??group.First())
            .OrderBy(match=>match.Starts).ToArray();
    }

    internal IEnumerable<ScheduledMatch> ParseFootball(string raw,string board=null) {
        var root=new JavaScriptSerializer().DeserializeObject(raw);
        var events=Value(root,"events") as object[];
        if(events==null)throw new InvalidOperationException("ESPN schedule has no event list.");
        foreach(var game in events) {
            var competition=List(game,"competitions").FirstOrDefault();
            var competitionStatus=Value(competition,"status");
            var status=Value(competitionStatus,"type");
            bool live=Text(status,"state")=="in";
            if(!live && (Text(status,"name")!="STATUS_SCHEDULED" || !Equals(Value(competition,"timeValid"),true)))continue;
            DateTimeOffset starts;
            if(!ParseTime(Text(competition,"date"),out starts))continue;
            var sides=List(competition,"competitors");
            var homeSide=sides.FirstOrDefault(side=>Text(side,"homeAway")=="home");
            var awaySide=sides.FirstOrDefault(side=>Text(side,"homeAway")=="away");
            var home=Value(homeSide,"team");
            var away=Value(awaySide,"team");
            var homeId=Text(home,"id");
            var awayId=Text(away,"id");
            string first,second,name;
            bool firstMarked=FootballTeams.TryGetValue(homeId,out first);
            bool secondMarked=FootballTeams.TryGetValue(awayId,out second);
            if(board==null && !firstMarked && !secondMarked)continue;
            if(!firstMarked && !MatchCatalog.Names.TryGetValue(homeId,out first))first=Text(home,"displayName");
            if(!secondMarked && !MatchCatalog.Names.TryGetValue(awayId,out second))second=Text(away,"displayName");
            var league=Value(game,"league");
            if(board!=null)name=board;
            else if(!CompetitionNames.TryGetValue(Text(league,"slug"),out name))name=Text(league,"name");
            var id=Text(game,"id");
            if(id.Length==0 || first.Length==0 || second.Length==0)continue;
            yield return new ScheduledMatch {Id="football:"+id,Competition=name,Starts=starts,
                First=first,Second=second,FirstMarked=firstMarked,SecondMarked=secondMarked,
                FirstLogo=FootballLogo(home),SecondLogo=FootballLogo(away),Live=live,
                Score=live?FootballScore(homeSide,awaySide):null,
                MatchClock=live?FootballClock(competitionStatus,status):null};
        }
    }

    internal IEnumerable<ScheduledMatch> ParseDota(string html) {
        if(!html.Contains("Dota 2") || !html.Contains("/dota2/") ||
            (html.Contains("data-match=") && !DotaCard.IsMatch(html) && !html.Contains("mc finished")))
            throw new InvalidOperationException("OLLO match page is unavailable.");
        foreach(Match card in DotaCard.Matches(html)) {
            bool live=card.Groups[1].Value=="live";
            var teams=DotaName.Matches(card.Value);
            if(teams.Count!=2)continue;
            string first=WebUtility.HtmlDecode(teams[0].Groups[1].Value).Trim();
            string second=WebUtility.HtmlDecode(teams[1].Groups[1].Value).Trim();
            string knownFirst,knownSecond;
            bool firstMarked=DotaTeams.TryGetValue(first,out knownFirst);
            bool secondMarked=DotaTeams.TryGetValue(second,out knownSecond);
            var scheduled=DotaTime.Match(card.Value);
            DateTimeOffset starts;
            if(!scheduled.Success || !ParseTime(scheduled.Groups[1].Value,out starts))continue;
            var competition=WebUtility.HtmlDecode(DotaCompetition.Match(card.Value).Groups[1].Value);
            first=DotaNameFor(first);
            second=DotaNameFor(second);
            if(!firstMarked && !secondMarked && !WantsDota(competition,first,second))continue;
            var sides=DotaSide.Matches(card.Value);
            var score=live?DotaScore.Match(card.Value):Match.Empty;
            var clock=live?DotaGameTime.Match(card.Value):Match.Empty;
            yield return new ScheduledMatch {Id="dota:"+card.Groups[2].Value,Competition=competition,Starts=starts,
                First=firstMarked?knownFirst:first,Second=secondMarked?knownSecond:second,FirstMarked=firstMarked,SecondMarked=secondMarked,
                FirstLogo=DotaSideLogo(sides,0),SecondLogo=DotaSideLogo(sides,1),Live=live,
                Score=score.Success?score.Groups[1].Value+" - "+score.Groups[2].Value:null,
                MatchClock=clock.Success?"局内 "+clock.Groups[1].Value:null};
        }
    }

    static string FootballScore(object home,object away) {
        var first=GoalText(home);
        var second=GoalText(away);
        return first.Length>0 && second.Length>0?first+" - "+second:null;
    }

    static string GoalText(object side) {
        var score=Value(side,"score");
        if(score is IDictionary<string,object>)return Text(score,"displayValue");
        return Convert.ToString(score,CultureInfo.InvariantCulture)??"";
    }

    static string FootballClock(object competitionStatus,object status) {
        if(Text(status,"name")=="STATUS_HALFTIME")return "中场休息";
        var clock=Text(competitionStatus,"displayClock");
        return clock.Length>0?clock.Replace('\'','′'):null;
    }

    static string FootballLogo(object team) {
        var direct=Text(team,"logo");
        if(direct.StartsWith("https://a.espncdn.com/i/teamlogos/",StringComparison.Ordinal))return direct;
        return List(team,"logos").Select(logo=>Text(logo,"href"))
            .FirstOrDefault(url=>url.StartsWith("https://a.espncdn.com/i/teamlogos/",StringComparison.Ordinal));
    }

    static string DotaSideLogo(MatchCollection sides,int index) {
        if(sides.Count!=2)return null;
        var logo=DotaLogo.Match(sides[index].Groups[1].Value);
        return logo.Success?"https://ollo.gg"+logo.Groups[1].Value:null;
    }

    static bool ParseTime(string text,out DateTimeOffset result) {
        return DateTimeOffset.TryParse(text,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out result);
    }
    static object Value(object source,string key) {
        var dictionary=source as IDictionary<string,object>;
        object value;
        return dictionary!=null && dictionary.TryGetValue(key,out value)?value:null;
    }
    static string Text(object source,string key) {
        return Convert.ToString(Value(source,key),CultureInfo.InvariantCulture)??"";
    }
    static object[] List(object source,string key) {
        return Value(source,key) as object[]??new object[0];
    }
}
