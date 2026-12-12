using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

sealed partial class MatchSchedule {
    internal sealed class ScoreChange {
        internal string Title,Body;
    }
    internal readonly Queue<ScoreChange> ScoreChanges=new Queue<ScoreChange>();
    static readonly Regex ScorePattern=new Regex(@"^([0-9]{1,3}) - ([0-9]{1,3})$");
    static readonly Regex SeriesFinal=new Regex(@"<h1 id=""mt"">.*?<span class=""vs"">([0-9]+):([0-9]+)</span>",RegexOptions.Singleline);

    // A live match first seen on startup is a baseline. A fixture we saw before kickoff starts at 0:0.
    async Task CheckScores(Feed feed,ScheduledMatch[] previous,DateTimeOffset now) {
        foreach(var old in feed.Scores.Values.ToArray()) {
            if(now-old.ScoreSeen>TimeSpan.FromMinutes(5)) {
                feed.Scores.Remove(old.Id);
                continue;
            }
            if(!feed.Matches.Any(m=>m.Id==old.Id))
                await ReadScoreChange(feed,old,null);
        }
        foreach(var match in feed.Matches) {
            if(!match.Live || match.DotaGame)continue;
            ScheduledMatch old;
            if(!feed.Scores.TryGetValue(match.Id,out old))
                old=previous.FirstOrDefault(m=>m.Id==match.Id && !m.Live);
            if(!ScorePattern.IsMatch(match.Score??"")) {
                if(old!=null && !old.Live) {
                    old.ScoreSeen=now;
                    feed.Scores[match.Id]=old;
                }
                continue;
            }
            match.ScoreSeen=now;
            feed.Scores[match.Id]=match;
            if(old!=null && (old.Score??"0 - 0")!=match.Score)
                await ReadScoreChange(feed,old,match.Score);
        }
    }

    // The last goal/map can drop the match from the live list before the next poll.
    async Task ReadScoreChange(Feed feed,ScheduledMatch old,string score) {
        string raw=null;
        if(!old.IsDota || score==null) {
            string url=old.IsDota?"https://ollo.gg/en/dota2/matches/"+old.Id.Substring("dota:".Length):
                "https://site.api.espn.com/apis/site/v2/sports/soccer/all/summary?event="+old.Id.Substring("football:".Length);
            try { raw=await Client.GetStringAsync(url); }
            catch(HttpRequestException) {}
            catch(TaskCanceledException) {}
        }
        if(QueueScore(old,score,raw) && score==null)feed.Scores.Remove(old.Id);
    }

    static List<ScoreChange> FootballGoals(ScheduledMatch old,string raw,ref string score) {
        if(String.IsNullOrEmpty(raw))return null;
        object summary;
        try { summary=new JavaScriptSerializer().DeserializeObject(raw); }
        catch(ArgumentException) { return null; }
        catch(InvalidOperationException) { return null; }
        var header=Value(summary,"header");
        if("football:"+Text(header,"id")!=old.Id)return null;
        var game=List(header,"competitions").FirstOrDefault();
        var sides=List(game,"competitors");
        var home=sides.FirstOrDefault(s=>Text(s,"homeAway")=="home");
        var away=sides.FirstOrDefault(s=>Text(s,"homeAway")=="away");
        var reported=FootballScore(home,away);
        var status=Value(Value(game,"status"),"type");
        if(score==null && Equals(Value(status,"completed"),true))score=reported;
        if(score==null || score!=reported)return null;

        // Replay rapid goals only if the event log connects both observed scores.
        var changes=new List<ScoreChange>();
        int first=0,second=0;
        string current="0 - 0";
        bool found=current==(old.Score??"0 - 0");
        foreach(var goal in List(summary,"keyEvents")) {
            if(!Equals(Value(goal,"scoringPlay"),true) || Equals(Value(goal,"shootout"),true))continue;
            string team=Text(Value(goal,"team"),"id");
            if(team.Length==0)return null;
            if(team==Text(home,"id"))first++;
            else if(team==Text(away,"id"))second++;
            else return null;
            current=first+" - "+second;
            if(!found) {
                found=current==old.Score;
                continue;
            }
            var scorer=Text(Value(List(goal,"participants").FirstOrDefault(),"athlete"),"displayName");
            bool ownGoal=Text(Value(goal,"type"),"type")=="own-goal";
            string body=String.IsNullOrWhiteSpace(scorer)?Program.Tr("进球","Goal"):
                scorer+Program.Tr(ownGoal?" 乌龙球":" 进球",ownGoal?" (OG)":"");
            changes.Add(new ScoreChange {Title=MatchNotice.Teams(old,first+":"+second),Body=body});
        }
        return current==score && changes.Count>0?changes:null;
    }

    bool QueueScore(ScheduledMatch old,string score,string raw) {
        string body;
        if(old.IsDota) {
            if(!old.Id.StartsWith("dota:ps-",StringComparison.Ordinal))return false;
            if(score==null) {
                var final=SeriesFinal.Match(raw??"");
                if(!final.Success || !raw.Contains("b-fin"))return false;
                score=final.Groups[1].Value+" - "+final.Groups[2].Value;
            }
            body=Program.Tr("Dota 2 大比分","Dota 2 series");
        } else {
            var goals=FootballGoals(old,raw,ref score);
            if(goals!=null) {
                foreach(var goal in goals)ScoreChanges.Enqueue(goal);
                return true;
            }
            body=Program.Tr("进球","Goal");
        }
        var a=ScorePattern.Match(old.Score??"0 - 0");
        var b=ScorePattern.Match(score??"");
        if(!a.Success || !b.Success)return false;
        if(a.Value==b.Value)return true;
        if(Int32.Parse(b.Groups[1].Value)<Int32.Parse(a.Groups[1].Value) ||
            Int32.Parse(b.Groups[2].Value)<Int32.Parse(a.Groups[2].Value))
            body=Program.Tr("比分更正","Score corrected");
        ScoreChanges.Enqueue(new ScoreChange {Title=MatchNotice.Teams(old,score.Replace(" - ",":")),Body=body});
        return true;
    }
}
