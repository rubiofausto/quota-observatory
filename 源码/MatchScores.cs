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
    async Task CheckScores(Feed feed,ScheduledMatch[] previous,ScheduledMatch[] all,DateTimeOffset now) {
        foreach(var old in feed.Scores.Values.ToArray()) {
            if(now-old.ScoreSeen>TimeSpan.FromMinutes(5)) {
                feed.Scores.Remove(old.Id);
                continue;
            }
            if(!feed.Matches.Any(m=>m.Id==old.Id))
                await ReadScoreChange(old,all.FirstOrDefault(m=>m.Id==old.Id && m.Finished));
        }
        foreach(var match in feed.Matches) {
            if(!match.Live || match.DotaGame || (!Alerts(match,match.IsDota?"series":"goal") && !Alerts(match,"final")))continue;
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
            if(old!=null && Alerts(match,match.IsDota?"series":"goal") && (old.Score??"0 - 0")!=match.Score)
                await ReadScoreChange(old,match);
        }
    }

    // The last goal/map can drop the match from the live list before the next poll.
    async Task ReadScoreChange(ScheduledMatch old,ScheduledMatch current) {
        string raw=null;
        var source=current??old;
        var id=source.SiteId??source.Id;
        string score=current!=null?current.Score:null;
        if(!source.Backup && (!old.IsDota || current==null)) {
            string url=old.IsDota?"https://ollo.gg/en/dota2/matches/"+id.Substring("dota:".Length):
                "https://site.api.espn.com/apis/site/v2/sports/soccer/all/summary?event="+id.Substring("football:".Length);
            try { raw=await Client.GetStringAsync(url); }
            catch(HttpRequestException) {}
            catch(TaskCanceledException) {}
        }
        if(!old.IsDota && !source.Backup) {
            var goals=FootballGoals(old,id,raw,ref score);
            if(goals!=null) {
                if(Alerts(old,"goal"))foreach(var goal in goals)ScoreChanges.Enqueue(goal);
                if(current==null)Finish(old,score);
                return;
            }
        }
        bool needFinal=current==null && (old.IsDota?(raw==null || !raw.Contains("b-fin") || !SeriesFinal.IsMatch(raw)):score==null);
        bool needScorer=current!=null && !old.IsDota && !current.Backup && !ScoreDecreased(old.Score,score);
        if(needFinal || needScorer) {
            ScheduledMatch[] backup;
            if(old.IsDota)backup=await TryMatches(ReadHawk);
            else {
                var team=FootballTeams.First(t=>t.Value==(old.FirstMarked?old.First:old.Second));
                backup=await ReadBbc(team.Key,old.Starts,false);
            }
            var alternative=backup==null?null:backup.FirstOrDefault(m=>SameFixture(m,source) &&
                (current==null?m.Finished:m.Score==score));
            if(alternative!=null) {
                Align(alternative,old);
                current=alternative;
                score=current.Score;
            }
        }
        if(QueueScore(old,ref score,raw,current==null?null:current.BbcGame) && (current==null || current.Finished))
            Finish(old,score);
    }

    void Finish(ScheduledMatch old,string score) {
        (old.IsDota?dota:football).Scores.Remove(old.Id);
        if(Alerts(old,"final"))ScoreChanges.Enqueue(new ScoreChange {
            Title=MatchNotice.Teams(old,score.Replace(" - ",":")),Body=Program.Tr("比赛结束","Full time")
        });
    }

    static List<ScoreChange> FootballGoals(ScheduledMatch old,string id,string raw,ref string score) {
        if(String.IsNullOrEmpty(raw))return null;
        object summary;
        try { summary=new JavaScriptSerializer().DeserializeObject(raw); }
        catch(ArgumentException) { return null; }
        catch(InvalidOperationException) { return null; }
        var header=Value(summary,"header");
        if("football:"+Text(header,"id")!=id)return null;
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

    bool QueueScore(ScheduledMatch old,ref string score,string raw,object bbcGame) {
        string body;
        if(old.IsDota) {
            if(old.DotaGame)return false;
            if(score==null) {
                var final=SeriesFinal.Match(raw??"");
                if(!final.Success || !raw.Contains("b-fin"))return false;
                score=final.Groups[old.Reversed?2:1].Value+" - "+final.Groups[old.Reversed?1:2].Value;
            }
            body=Program.Tr("Dota 2 大比分","Dota 2 series");
        } else {
            body=BbcGoal(bbcGame,old.Score,score)??Program.Tr("进球","Goal");
        }
        var a=ScorePattern.Match(old.Score??"0 - 0");
        var b=ScorePattern.Match(score??"");
        if(!a.Success || !b.Success)return false;
        if(a.Value==b.Value || !Alerts(old,old.IsDota?"series":"goal"))return true;
        if(ScoreDecreased(a.Value,b.Value))
            body=Program.Tr("比分更正","Score corrected");
        ScoreChanges.Enqueue(new ScoreChange {Title=MatchNotice.Teams(old,score.Replace(" - ",":")),Body=body});
        return true;
    }
}
