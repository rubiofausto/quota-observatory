using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

// Finished matches of followed teams from the last 24 hours. Kept apart from the live schedule
// so a missing result never touches reminders or live scores.
sealed partial class MatchSchedule {
    static readonly TimeSpan ResultWindow=TimeSpan.FromHours(24);
    static readonly TimeSpan ResultInterval=TimeSpan.FromMinutes(10);
    static readonly Regex DotaFinishedCard=new Regex(@"<li\b(?=[^>]*\sclass=""mc finished w-(home|away)(?: [^""]*)?"")(?=[^>]*\sdata-match=""([^""]+)"")[^>]*>[\s\S]*?</li>",RegexOptions.Compiled);
    static readonly Regex DotaBestOf=new Regex(@"\s*·\s*BO(\d)\s*$",RegexOptions.Compiled);

    ScheduledMatch[] results=new ScheduledMatch[0];
    DateTimeOffset resultsRead;
    bool resultsReading;

    object[] ResultsDisplay(DateTimeOffset now) {
        return results.Where(match=>match.Starts>now-ResultWindow && match.Starts<=now).Select(match=>match.Display()).ToArray();
    }

    async Task RefreshResults(DateTimeOffset now,Action publish) {
        if(resultsReading || now-resultsRead<ResultInterval)return;
        resultsReading=true;
        try {
            var footballRead=TryMatches(()=>ReadFootballResults(now));
            var dotaRead=TryMatches(()=>ReadDotaResults(now));
            await Task.WhenAll(footballRead,dotaRead);
            if(retired)return;
            // A failed source keeps its earlier results instead of clearing them.
            var footballResults=await footballRead??results.Where(match=>!match.IsDota).ToArray();
            var dotaResults=await dotaRead??results.Where(match=>match.IsDota).ToArray();
            results=footballResults.Concat(dotaResults).Where(match=>match.Starts>now-ResultWindow)
                .OrderByDescending(match=>match.Starts).ToArray();
            resultsRead=now;
        } finally { resultsReading=false; }
        publish();
    }

    async Task<ScheduledMatch[]> ReadFootballResults(DateTimeOffset now) {
        var teams=FootballTeams.Keys.ToArray();
        if(teams.Length==0)return new ScheduledMatch[0];
        var pages=await Task.WhenAll(teams.Select(id=>Client.GetStringAsync(
            "https://site.api.espn.com/apis/site/v2/sports/soccer/all/teams/"+id+"/schedule")));
        return pages.SelectMany(page=>ParseFootballResults(page,now))
            .GroupBy(match=>match.Id,StringComparer.Ordinal).Select(group=>group.First()).ToArray();
    }

    internal IEnumerable<ScheduledMatch> ParseFootballResults(string raw,DateTimeOffset now) {
        var root=new System.Web.Script.Serialization.JavaScriptSerializer {MaxJsonLength=8000000}.DeserializeObject(raw);
        var events=Value(root,"events") as object[];
        if(events==null)throw new InvalidOperationException("ESPN results have no event list.");
        foreach(var game in events) {
            var competition=List(game,"competitions").FirstOrDefault();
            var status=Value(Value(competition,"status"),"type");
            if(!Equals(Value(status,"completed"),true))continue;
            DateTimeOffset starts;
            if(!ParseTime(Text(competition,"date"),out starts) || starts<=now-ResultWindow || starts>now)continue;
            var sides=List(competition,"competitors");
            var homeSide=sides.FirstOrDefault(side=>Text(side,"homeAway")=="home");
            var awaySide=sides.FirstOrDefault(side=>Text(side,"homeAway")=="away");
            var home=Value(homeSide,"team");
            var away=Value(awaySide,"team");
            string first,second,name;
            bool firstMarked=FootballTeams.TryGetValue(Text(home,"id"),out first);
            bool secondMarked=FootballTeams.TryGetValue(Text(away,"id"),out second);
            if(!firstMarked && !secondMarked)continue;
            if(!firstMarked && !MatchCatalog.Names.TryGetValue(Text(home,"id"),out first))first=Text(home,"displayName");
            if(!secondMarked && !MatchCatalog.Names.TryGetValue(Text(away,"id"),out second))second=Text(away,"displayName");
            var league=Value(game,"league");
            if(!CompetitionNames.TryGetValue(Text(league,"slug"),out name))name=Text(league,"name");
            var score=FootballScore(homeSide,awaySide);
            var id=Text(game,"id");
            if(id.Length==0 || first.Length==0 || second.Length==0 || score==null)continue;
            yield return new ScheduledMatch {Id="football:"+id,Competition=name,Starts=starts,Finished=true,
                First=first,Second=second,FirstMarked=firstMarked,SecondMarked=secondMarked,
                FirstLogo=FootballLogo(home),SecondLogo=FootballLogo(away),Score=score,
                Winner=Equals(Value(homeSide,"winner"),true)?1:(Equals(Value(awaySide,"winner"),true)?2:0)};
        }
    }

    async Task<ScheduledMatch[]> ReadDotaResults(DateTimeOffset now) {
        if(DotaTeams.Count==0)return new ScheduledMatch[0];
        var days=new[]{now.UtcDateTime.Date,now.UtcDateTime.Date.AddDays(-1)};
        var pages=await Task.WhenAll(days.Select(day=>Client.GetStringAsync(
            "https://ollo.gg/en/matches/"+day.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture))));
        return DotaSeriesResults(pages.SelectMany(ParseDotaGames),now);
    }

    // OLLO lists finished Dota games one by one. Each card carries its own game winner.
    internal IEnumerable<ScheduledMatch> ParseDotaGames(string html) {
        if(!html.Contains("Dota 2") || !html.Contains("/dota2/"))throw new InvalidOperationException("OLLO match page is unavailable.");
        foreach(Match card in DotaFinishedCard.Matches(html)) {
            var teams=DotaName.Matches(card.Value);
            var scheduled=DotaTime.Match(card.Value);
            DateTimeOffset starts;
            if(teams.Count!=2 || !scheduled.Success || !ParseTime(scheduled.Groups[1].Value,out starts))continue;
            string first=WebUtility.HtmlDecode(teams[0].Groups[1].Value).Trim();
            string second=WebUtility.HtmlDecode(teams[1].Groups[1].Value).Trim();
            string knownFirst,knownSecond;
            bool firstMarked=DotaTeams.TryGetValue(first,out knownFirst);
            bool secondMarked=DotaTeams.TryGetValue(second,out knownSecond);
            if(!firstMarked && !secondMarked)continue;
            var sides=DotaSide.Matches(card.Value);
            yield return new ScheduledMatch {Id="dota:"+card.Groups[2].Value,Starts=starts,Finished=true,
                Competition=WebUtility.HtmlDecode(DotaCompetition.Match(card.Value).Groups[1].Value).Trim(),
                First=firstMarked?knownFirst:DotaNameFor(first),Second=secondMarked?knownSecond:DotaNameFor(second),
                FirstMarked=firstMarked,SecondMarked=secondMarked,
                FirstLogo=DotaSideLogo(sides,0),SecondLogo=DotaSideLogo(sides,1),
                Winner=card.Groups[1].Value=="home"?1:2};
        }
    }

    // Games of one pairing in one event within a few hours form a series. Only finished series are shown.
    internal static ScheduledMatch[] DotaSeriesResults(IEnumerable<ScheduledMatch> games,DateTimeOffset now) {
        var series=new List<ScheduledMatch>();
        var lastGame=new Dictionary<ScheduledMatch,DateTimeOffset>();
        var names=StringComparer.OrdinalIgnoreCase;
        foreach(var game in games.GroupBy(g=>g.Id,StringComparer.Ordinal).Select(g=>g.First()).OrderBy(g=>g.Starts)) {
            var owner=series.LastOrDefault(s=>s.Competition==game.Competition && game.Starts-lastGame[s]<TimeSpan.FromHours(3) &&
                ((names.Equals(s.First,game.First) && names.Equals(s.Second,game.Second)) ||
                 (names.Equals(s.First,game.Second) && names.Equals(s.Second,game.First))));
            if(owner==null) {
                owner=new ScheduledMatch {Id=game.Id,Competition=game.Competition,Starts=game.Starts,Finished=true,
                    First=game.First,Second=game.Second,FirstMarked=game.FirstMarked,SecondMarked=game.SecondMarked,
                    FirstLogo=game.FirstLogo,SecondLogo=game.SecondLogo,Score="0 - 0"};
                series.Add(owner);
            }
            lastGame[owner]=game.Starts;
            var winner=game.Winner==1?game.First:game.Second;
            var score=ScorePattern.Match(owner.Score);
            int a=Int32.Parse(score.Groups[1].Value),b=Int32.Parse(score.Groups[2].Value);
            if(names.Equals(winner,owner.First))a++; else b++;
            owner.Score=a+" - "+b;
        }
        var finished=new List<ScheduledMatch>();
        foreach(var match in series) {
            var bestOf=DotaBestOf.Match(match.Competition);
            var score=ScorePattern.Match(match.Score);
            int a=Int32.Parse(score.Groups[1].Value),b=Int32.Parse(score.Groups[2].Value);
            int length=bestOf.Success?Int32.Parse(bestOf.Groups[1].Value):1;
            bool done=length==2?a+b==2:Math.Max(a,b)>length/2;
            if(!done || match.Starts<=now-ResultWindow)continue;
            match.Winner=a==b?0:(a>b?1:2);
            if(bestOf.Success)match.Competition=match.Competition.Substring(0,bestOf.Index);
            finished.Add(match);
        }
        return finished.ToArray();
    }
}
