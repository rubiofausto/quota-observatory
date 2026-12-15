using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

sealed class MatchAlertsRegression : HttpMessageHandler {
    string football="0",series="0",kills="2",summary="",final="";
    bool primaryDown,backupDown,reverse,barcaDown;
    int backupReads;
    static readonly BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer();

    static string Fixture(string score) {
        var competition=new {
            date=DateTime.UtcNow.AddSeconds(10).ToString("o"),timeValid=true,
            status=new {type=new {state=score=="pre"?"pre":"in",name="STATUS_SCHEDULED"}},
            competitors=new object[]{
                new {homeAway="home",team=new {id="83"},score=new {displayValue=score}},
                new {homeAway="away",team=new {id="86"},score="0"}
            }
        };
        return Json.Serialize(new {events=new[]{new {id="42",competitions=new[]{competition}}}});
    }

    static string Goals(params string[] players) {
        var game=new {competitors=new[]{
            new {id="83",homeAway="home",score=players.Length.ToString()},
            new {id="86",homeAway="away",score="0"}
        }};
        var goals=players.Select(name=>new {scoringPlay=true,team=new {id="83"},
            participants=new[]{new {athlete=new {displayName=name}}}}).ToArray();
        return Json.Serialize(new {header=new {id="42",competitions=new[]{game}},keyEvents=goals});
    }

    static string Card(string id,string score) {
        if(score==null)return "";
        return "<li class=\"mc live\" data-match=\""+id+"\"><time datetime=\"2026-01-01T00:00Z\"></time>"+
            "<span class=\"nm\">Xtreme Gaming</span><span data-score>"+score+" : 0</span><span class=\"nm\">Team B</span></li>";
    }

    string Bbc() {
        var home=new {fullName="Barcelona",urn="team:barcelona",score=football,
            actions=new[]{new {playerName="Pedri",actionType="goal",actions=new[]{new {type="Goal",timeLabel=new {value="8'"}}}}}};
        var away=new {fullName="Real Madrid",urn="team:real-madrid",score="0"};
        var game=new {id="b-99",startDateTime=DateTime.UtcNow.AddSeconds(10).ToString("o"),home,away,
            status=football=="pre"?"PreEvent":"MidEvent"};
        var groups=new[]{new {secondaryGroups=new[]{new {events=new[]{game}}}}};
        var page=new {data=new {sport=new {data=new {eventGroups=groups}}}};
        return "<script>window.__INITIAL_DATA__="+Json.Serialize(Json.Serialize(page))+";</script>";
    }

    string Hawk() {
        var xg=new {name="Xtreme Gaming"};
        var opponent=new {name="Team B"};
        var game=new {id=301,startAt="2026-01-01T00:30:00.000000Z",team1=reverse?opponent:xg,
            team2=reverse?xg:opponent,team1Score=reverse?"0":series,team2Score=reverse?series:"0"};
        var page=new {props=new {seriesList=new[]{game},upcomingSeriesList=new object[0]}};
        return "<div data-page=\""+System.Net.WebUtility.HtmlEncode(Json.Serialize(page))+"\"></div>";
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token) {
        string path=request.RequestUri.PathAndQuery;
        string host=request.RequestUri.Host;
        bool backup=host=="www.bbc.com" || host=="hawk.live";
        if(backup)backupReads++;
        if((backup?backupDown:primaryDown) || (barcaDown && path.Contains("/teams/83/")))
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable));
        string result=host=="www.bbc.com"?Bbc():host=="hawk.live"?Hawk():
            path.Contains("/summary?event=42")?summary:
            (path.Contains("/schedule?") || path.Contains("/scoreboard?"))?(football==null?"{\"events\":[]}":Fixture(football)):
            path.Contains("/dota2/matches/ps-7")?final:
            "Dota 2 /dota2/"+Card("ps-7",series)+Card("823",kills);
        return Task.FromResult(new HttpResponseMessage {Content=new StringContent(result)});
    }

    static int Main(string[] args) {
        try { new MatchAlertsRegression().Run(Assembly.LoadFrom(args[0]),args[1]); return 0; }
        catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    void Run(Assembly app,string temp) {
        var type=app.GetType("MatchSchedule",true);
        type.GetField("Client",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,new HttpClient(this));
        // Each test schedule starts from its own folder with explicit follows; there are no preset teams.
        Func<object> fresh=()=>{
            var dir=Path.Combine(temp,Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var teams=new[]{"巴塞罗那","皇家马德里","XG"};
            File.WriteAllText(Path.Combine(dir,"match-follows.json"),Json.Serialize(new {stars=teams,bells=teams,leagues=new string[0],types=new[]{"early","start","goal","series"}}));
            return Activator.CreateInstance(type,Private,null,new object[]{Path.Combine(dir,"match-reminders.json")},null);
        };
        var schedule=fresh();
        var alerts=type.GetField("ScoreChanges",Private).GetValue(schedule);
        var refresh=type.GetMethod("Refresh",Private);
        Action<bool,string> check=(fast,expected)=>{
            ((Task)refresh.Invoke(schedule,new object[]{(Action)delegate{},fast})).GetAwaiter().GetResult();
            string actual="";
            foreach(object alert in (IEnumerable)alerts) {
                actual+=alert.GetType().GetField("Title",Private).GetValue(alert)+" / "+alert.GetType().GetField("Body",Private).GetValue(alert);
            }
            if(actual!=expected)throw new Exception("Expected ["+expected+"] but got ["+actual+"]");
            alerts.GetType().GetMethod("Clear").Invoke(alerts,null);
        };
        football="pre"; series="1";
        check(false,"");
        summary=Goals("Gavi");
        football="1"; kills="6";
        check(true,"巴萨 1:0 皇马 / Gavi 进球");
        check(false,"");
        football=""; kills="12";
        check(true,"");
        football="1";
        check(true,"");
        football="2";
        check(true,"巴萨 2:0 皇马 / 进球");
        football="1";
        check(true,"巴萨 1:0 皇马 / 比分更正");
        summary=Goals("Gavi","Pedri","Gavi");
        football="3";
        check(true,"巴萨 2:0 皇马 / Pedri 进球巴萨 3:0 皇马 / Gavi 进球");
        check(false,"");
        series="2";
        check(true,"XG 2:0 Team B / Dota 2 大比分");
        series=null; final="<span class=\"badge b-fin\">Finished</span><h1 id=\"mt\"><span class=\"vs\">3:0</span></h1>";
        check(true,"XG 3:0 Team B / Dota 2 大比分");
        check(true,"");
        // Reset only the test process. Begin with both sources healthy, then switch in both directions.
        schedule=fresh();
        alerts=type.GetField("ScoreChanges",Private).GetValue(schedule);
        backupReads=0; football=series="0";
        check(false,"");
        if(backupReads!=0)throw new Exception("Healthy feeds should not need a backup");
        primaryDown=true; football="1"; reverse=true;
        check(true,"巴萨 1:0 皇马 / Pedri 进球");
        series="1";
        check(true,"XG 1:0 Team B / Dota 2 大比分");
        check(false,"");
        if(backupReads==0)throw new Exception("Backup not queried");
        backupDown=true;
        check(false,"");
        var display=type.GetMethod("Display",Private);
        Func<string,string> state=group=>{
            var data=display.Invoke(schedule,new object[]{DateTimeOffset.UtcNow});
            return Json.Serialize(data.GetType().GetProperty(group).GetValue(data));
        };
        foreach(var group in new[]{"football","dota"}) {
            string view=state(group);
            if(!view.Contains("\"state\":\"stale\"") || !view.Contains("1 - 0"))
                throw new Exception("Lost cached score: "+view);
        }
        primaryDown=backupDown=false;
        football=series="0";
        check(true,"");
        football=series="1";
        check(true,"");
        football="2"; summary=Goals("Pedri","Gavi");
        check(true,"巴萨 2:0 皇马 / Gavi 进球");
        series="2";
        check(true,"XG 2:0 Team B / Dota 2 大比分");
        barcaDown=true;
        check(true,"");
        if(state("football").Split(new[]{"2 - 0"},StringSplitOptions.None).Length!=2)
            throw new Exception("Mixed providers duplicated a fixture");
        schedule=fresh();
        alerts=type.GetField("ScoreChanges",Private).GetValue(schedule);
        primaryDown=true; barcaDown=false; series="1"; football="0";
        check(false,"");
        primaryDown=false;
        check(true,"");
        series=null;
        check(true,"Team B 0:3 XG / Dota 2 大比分");
        string path=Path.Combine(temp,"match-reminders.json");
        Func<object> reload=()=>Activator.CreateInstance(type,Private,null,new object[]{path},null);
        schedule=reload();
        Func<string> preferences=()=>Json.Serialize(type.GetMethod("FollowData",Private).Invoke(schedule,null));
        var save=type.GetMethod("SaveFollows",Private);
        Action<string[],string[],string[],string[]> choose=(stars,bells,leagues,types)=>{
            var payload=Json.Serialize(new {stars,bells,leagues,types});
            schedule=save.Invoke(schedule,new object[]{payload});
            alerts=type.GetField("ScoreChanges",Private).GetValue(schedule);
        };
        string[] none=new string[0];
        if(!preferences().Contains("\"stars\":[]"))throw new Exception("New user inherited personal teams");
        File.WriteAllText(path,"{}");
        schedule=reload();
        if(!preferences().Contains("\"stars\":[]"))throw new Exception("Old state file seeded preset teams");
        choose(none,none,new[]{"西甲","中国赛区"},new[]{"start","goal","series"});
        football="0";series="0";
        check(false,"");
        if(!state("football").Contains("巴塞罗那") || !state("dota").Contains("XG") || state("football").Contains("\"firstMarked\":true"))
            throw new Exception("Follow entire competition");
        football="1";series="1";
        check(true,"");
        var due=type.GetMethod("Due",Private);
        Func<int> reminders=()=>((IEnumerable)due.Invoke(schedule,new object[]{DateTimeOffset.UtcNow.AddSeconds(20)})).Cast<object>().Count();
        if(reminders()!=0)throw new Exception("Quiet competitions sent alerts");
        choose(new[]{"巴塞罗那","皇家马德里","XG"},new[]{"巴塞罗那","XG"},new[]{"西甲"},new[]{"start","goal","final"});
        schedule=reload();
        alerts=type.GetField("ScoreChanges",Private).GetValue(schedule);
        football="0"; series="0";
        check(false,"");
        if(reminders()!=1 || reminders()!=0)throw new Exception("Kickoff toggle or duplicate");
        football="1";series="1";summary=Goals("Gavi");
        check(true,"巴萨 1:0 皇马 / Gavi 进球");
        series=null;
        check(true,"XG 3:0 Team B / 比赛结束");
        check(true,"");
        choose(none,none,none,none);
        schedule=reload();
        check(false,"");
        if(!preferences().Contains("\"stars\":[]") || state("football").Contains("巴塞罗那") || state("dota").Contains("XG"))
            throw new Exception("Empty choice was not preserved");
        Console.WriteLine("PASS: first run, no preset teams, competitions, regions, saved alerts, final only and clear all.");
        Console.WriteLine("PASS: BBC/Hawk failover, reversed series, offline cache, lagging recovery and mixed sources.");
        Console.WriteLine("PASS: background goals, scorer, rapid goals, deduplication, missing data, corrections, Dota series, final and kill filtering.");
    }
}
