using System;
using System.Collections;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

sealed class MatchAlertsRegression : HttpMessageHandler {
    string football="0",series="0",kills="2",summary="",final="";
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

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token) {
        string path=request.RequestUri.PathAndQuery;
        string result=path.Contains("/summary?event=42")?summary:
            path.Contains("/schedule?")?(football==null?"{\"events\":[]}":Fixture(football)):
            path.Contains("/dota2/matches/ps-7")?final:
            "Dota 2 /dota2/"+Card("ps-7",series)+Card("823",kills);
        return Task.FromResult(new HttpResponseMessage {Content=new StringContent(result)});
    }

    static int Main(string[] args) {
        try { new MatchAlertsRegression().Run(Assembly.LoadFrom(args[0])); return 0; }
        catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    void Run(Assembly app) {
        var type=app.GetType("MatchSchedule",true);
        type.GetField("Client",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,new HttpClient(this));
        var schedule=Activator.CreateInstance(type,Private,null,new object[]{null},null);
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
        Console.WriteLine("PASS: background goals, scorer, rapid goals, deduplication, missing data, corrections, Dota series, final and kill filtering.");
    }
}
