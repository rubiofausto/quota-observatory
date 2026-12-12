using System;
using System.Collections.Generic;
using System.Linq;

// ESPN team IDs and the corresponding BBC page slugs. Shared clubs have a single identity.
static class MatchCatalog {
    internal static readonly Dictionary<string,string> Names=new Dictionary<string,string>();
    internal static readonly Dictionary<string,string> English=new Dictionary<string,string>();
    internal static readonly Dictionary<string,string> Slugs=new Dictionary<string,string>();
    internal static readonly Dictionary<string,string> Leagues=new Dictionary<string,string> {
        {"西甲","esp.1"},
        {"英超","eng.1"},
        {"欧冠","uefa.champions"},
        {"德甲","ger.1"},
        {"意甲","ita.1"},
        {"法甲","fra.1"},
        {"世界杯","fifa.world"}
    };
    internal static readonly Dictionary<string,string[]> Football=new Dictionary<string,string[]>();
    internal static readonly Dictionary<string,string[]> Dota=new Dictionary<string,string[]> {
        {"中国赛区",new[]{"XG","Tidebound","Yakult Brothers","Team Resilience","LGD Gaming","Vici Gaming","Team Zero","Azure Ray","Team Aster"}},
        {"西欧赛区",new[]{"Team Liquid","Tundra Esports","OG","Gaimin Gladiators","Team Secret","MOUZ"}},
        {"东欧赛区",new[]{"Team Spirit","Team Yandex","BetBoom Team","PARIVISION","Aurora Gaming","1w Team","Team LYNX","Natus Vincere"}},
        {"中东赛区",new[]{"Team Falcons","Team Nigma"}},
        {"东南亚赛区",new[]{"Talon Esports","Execration","BOOM Esports","Team Nemesis","REKONIX"}},
        {"美洲赛区",new[]{"HEROIC","paiN Gaming","Evil Geniuses","Shopify Rebellion","beastcoast","South America Rejects"}},
        {"国际邀请赛",new[]{"XG","Team Liquid","Team Spirit","Tundra Esports","Team Falcons","BetBoom Team","PARIVISION"}},
        {"梦幻联赛",new[]{"XG","Team Liquid","Team Yandex","Team Spirit","LGD Gaming","1w Team","DO KONCA","Natus Vincere"}}
    };
    internal static readonly Dictionary<string,string> Aliases=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
        {"Xtreme Gaming","XG"},{"Team Tidebound","Tidebound"},{"Yakutou Brothers","Yakult Brothers"},
        {"Tundra","Tundra Esports"},{"Nigma Galaxy","Team Nigma"},{"1win","1w Team"},{"1win Team","1w Team"},
        {"NaVi","Natus Vincere"}
    };
    internal static readonly string[] DotaNames=Dota.Values.SelectMany(names=>names).Distinct().ToArray();

    static MatchCatalog() {
        Team("83","巴塞罗那","Barcelona","barcelona");
        Team("85","塞尔塔","Celta Vigo","celta-vigo");
        Team("86","皇家马德里","Real Madrid","real-madrid");
        Team("87","桑坦德竞技","Racing Santander","racing-santander");
        Team("88","西班牙人","Espanyol","espanyol");
        Team("89","皇家社会","Real Sociedad","real-sociedad");
        Team("90","拉科鲁尼亚","Deportivo","deportivo");
        Team("93","毕尔巴鄂竞技","Athletic Club","athletic-bilbao");
        Team("94","瓦伦西亚","Valencia","valencia");
        Team("96","阿拉维斯","Alavés","alaves");
        Team("97","奥萨苏纳","Osasuna","osasuna");
        Team("99","马拉加","Málaga","malaga");
        Team("101","巴列卡诺","Rayo Vallecano","rayo-vallecano");
        Team("102","比利亚雷亚尔","Villarreal","villarreal");
        Team("103","AC米兰","AC Milan","milan");
        Team("104","罗马","AS Roma","roma");
        Team("105","亚特兰大","Atalanta","atalanta");
        Team("107","博洛尼亚","Bologna","bologna");
        Team("109","佛罗伦萨","Fiorentina","fiorentina");
        Team("110","国际米兰","Internazionale","inter-milan");
        Team("111","尤文图斯","Juventus","juventus");
        Team("112","拉齐奥","Lazio","lazio");
        Team("113","莱切","Lecce","lecce");
        Team("114","那不勒斯","Napoli","napoli");
        Team("115","帕尔马","Parma","parma");
        Team("118","乌迪内斯","Udinese","udinese");
        Team("122","科隆","FC Cologne","fc-cologne");
        Team("124","多特蒙德","Borussia Dortmund","borussia-dortmund");
        Team("125","法兰克福","Eintracht Frankfurt","eintracht-frankfurt");
        Team("126","弗赖堡","SC Freiburg","sc-freiburg");
        Team("127","汉堡","Hamburg SV","hamburg-sv");
        Team("131","勒沃库森","Bayer Leverkusen","bayer-leverkusen");
        Team("132","拜仁慕尼黑","Bayern Munich","bayern-munich");
        Team("133","沙尔克04","Schalke 04","fc-schalke");
        Team("134","斯图加特","VfB Stuttgart","vfb-stuttgart");
        Team("137","云达不莱梅","Werder Bremen","werder-bremen");
        Team("142","费耶诺德","Feyenoord Rotterdam","feyenoord-rotterdam");
        Team("148","埃因霍温","PSV Eindhoven","psv-eindhoven");
        Team("160","巴黎圣日耳曼","Paris Saint-Germain","paris-st-germain");
        Team("164","西班牙","Spain","spain");
        Team("166","里尔","Lille","lille");
        Team("167","里昂","Lyon","lyon");
        Team("169","雷恩","Stade Rennais","rennes");
        Team("170","特鲁瓦","Troyes","troyes");
        Team("172","欧塞尔","AJ Auxerre","aj-auxerre");
        Team("174","摩纳哥","AS Monaco","monaco");
        Team("175","朗斯","Lens","lens");
        Team("176","马赛","Marseille","marseille");
        Team("179","图卢兹","Toulouse","toulouse");
        Team("180","斯特拉斯堡","Strasbourg","strasbourg");
        Team("202","阿根廷","Argentina","argentina");
        Team("203","墨西哥","Mexico","mexico");
        Team("205","巴西","Brazil","brazil");
        Team("206","加拿大","Canada","canada");
        Team("208","哥伦比亚","Colombia","colombia");
        Team("209","厄瓜多尔","Ecuador","ecuador");
        Team("210","巴拉圭","Paraguay","paraguay");
        Team("212","乌拉圭","Uruguay","uruguay");
        Team("239","都灵","Torino","torino");
        Team("243","塞维利亚","Sevilla","sevilla");
        Team("244","皇家贝蒂斯","Real Betis","real-betis");
        Team("268","门兴格拉德巴赫","Borussia Mönchengladbach","borussia-moenchengladbach");
        Team("273","洛里昂","Lorient","lorient");
        Team("306","赫尔城","Hull City","hull-city");
        Team("331","布莱顿","Brighton & Hove Albion","brighton-and-hove-albion");
        Team("337","布伦特福德","Brentford","brentford");
        Team("349","伯恩茅斯","AFC Bournemouth","afc-bournemouth");
        Team("357","利兹联","Leeds United","leeds-united");
        Team("359","阿森纳","Arsenal","arsenal");
        Team("360","曼联","Manchester United","manchester-united");
        Team("361","纽卡斯尔联","Newcastle United","newcastle-united");
        Team("362","阿斯顿维拉","Aston Villa","aston-villa");
        Team("363","切尔西","Chelsea","chelsea");
        Team("364","利物浦","Liverpool","liverpool");
        Team("366","桑德兰","Sunderland","sunderland");
        Team("367","热刺","Tottenham Hotspur","tottenham-hotspur");
        Team("368","埃弗顿","Everton","everton");
        Team("370","富勒姆","Fulham","fulham");
        Team("373","伊普斯维奇","Ipswich Town","ipswich-town");
        Team("382","曼城","Manchester City","manchester-city");
        Team("384","水晶宫","Crystal Palace","crystal-palace");
        Team("388","考文垂","Coventry City","coventry-city");
        Team("393","诺丁汉森林","Nottingham Forest","nottingham-forest");
        Team("432","加拉塔萨雷","Galatasaray","galatasaray");
        Team("436","费内巴切","Fenerbahce","fenerbahce");
        Team("437","波尔图","FC Porto","fc-porto");
        Team("448","英格兰","England","england");
        Team("449","荷兰","Netherlands","netherlands");
        Team("450","捷克","Czechia","czech-republic");
        Team("451","韩国","South Korea","south-korea");
        Team("452","波黑","Bosnia-Herzegovina","bosnia-herzegovina");
        Team("459","比利时","Belgium","belgium");
        Team("464","挪威","Norway","norway");
        Team("465","土耳其","Türkiye","turkey");
        Team("466","瑞典","Sweden","sweden");
        Team("467","南非","South Africa","south-africa");
        Team("469","伊朗","Iran","iran");
        Team("474","奥地利","Austria","austria");
        Team("475","瑞士","Switzerland","switzerland");
        Team("477","克罗地亚","Croatia","croatia");
        Team("478","法国","France","france");
        Team("481","德国","Germany","germany");
        Team("482","葡萄牙","Portugal","portugal");
        Team("493","顿涅茨克矿工","Shakhtar Donetsk","shakhtar-donetsk");
        Team("494","布拉格斯拉维亚","Slavia Prague","slavia-prague");
        Team("510","维京","Viking FK","viking-fk");
        Team("521","布拉迪斯拉发","Slovan Bratislava","slovan-bratislava");
        Team("570","布鲁日","Club Brugge","club-brugge");
        Team("580","苏格兰","Scotland","scotland");
        Team("598","柏林联合","1. FC Union Berlin","1-fc-union-berlin");
        Team("624","阿尔及利亚","Algeria","algeria");
        Team("627","日本","Japan","japan");
        Team("628","澳大利亚","Australia","australia");
        Team("654","塞内加尔","Senegal","senegal");
        Team("655","沙特阿拉伯","Saudi Arabia","saudi-arabia");
        Team("659","突尼斯","Tunisia","tunisia");
        Team("660","美国","United States","usa");
        Team("887","雅典AEK","AEK Athens","aek-athens");
        Team("1068","马德里竞技","Atlético Madrid","atletico-madrid");
        Team("1538","莱万特","Levante","levante");
        Team("2250","葡萄牙体育","Sporting CP","sporting-cp");
        Team("2502","尼斯","Nice","nice");
        Team("2570","乌兹别克斯坦","Uzbekistan","uzbekistan");
        Team("2572","科莫","Como","como");
        Team("2597","佛得角","Cape Verde","cape-verde");
        Team("2620","埃及","Egypt","egypt");
        Team("2654","海地","Haiti","haiti");
        Team("2659","巴拿马","Panama","panama");
        Team("2666","新西兰","New Zealand","new-zealand");
        Team("2697","勒芒","Le Mans","le-mans");
        Team("2850","刚果（金）","Congo DR","dr-congo");
        Team("2869","摩洛哥","Morocco","morocco");
        Team("2917","约旦","Jordan","jordan");
        Team("2922","赫塔费","Getafe","getafe");
        Team("2925","卡利亚里","Cagliari","cagliari");
        Team("2950","美因茨","Mainz","mainz");
        Team("2980","博德闪耀","Bodo/Glimt","bodo-glimt");
        Team("3236","勒阿弗尔","Le Havre AC","le-havre-ac");
        Team("3263","热那亚","Genoa","genoa");
        Team("3307","帕德博恩","SC Paderborn 07","sc-paderborn-07");
        Team("3751","埃尔切","Elche","elche");
        Team("3841","奥格斯堡","FC Augsburg","fc-augsburg");
        Team("3997","萨索洛","Sassuolo","sassuolo");
        Team("4007","蒙扎","Monza","monza");
        Team("4057","弗罗西诺内","Frosinone","frosinone");
        Team("4375","伊拉克","Iraq","iraq");
        Team("4398","卡塔尔","Qatar","qatar");
        Team("4411","林茨","LASK Linz","lask-linz");
        Team("4469","加纳","Ghana","ghana");
        Team("4789","科特迪瓦","Ivory Coast","ivory-coast");
        Team("6851","巴黎FC","Paris FC","paris-fc");
        Team("6997","布雷斯特","Brest","brest");
        Team("7868","昂热","Angers","angers");
        Team("7911","霍芬海姆","TSG Hoffenheim","hoffenheim");
        Team("10388","埃尔弗斯贝格","SV Elversberg","sv-elversberg");
        Team("11420","莱比锡","RB Leipzig","leipzig");
        Team("11678","库拉索","Curaçao","curacao");
        Team("17530","威尼斯","Venezia","venezia");
        Team("21922","萨巴赫","Sabah FK","sabah-fk");
        League("西甲","La Liga","83 86 1068 89 243 102 96 93 85 90 3751 88 2922 1538 99 97 87 101 244 94");
        League("英超","Premier League","382 360 364 359 363 367 349 362 337 331 388 384 368 370 306 373 357 361 393 366");
        League("欧冠","Champions League","83 86 382 132 160 110 887 104 359 362 1068 2980 124 570 2572 437 436 142 432 4411 175 166 364 360 114 148 11420 244 21922 493 494 521 2250 134 510 102");
        League("德甲","Bundesliga","132 124 131 11420 598 268 125 3841 122 127 2950 126 3307 10388 133 7911 134 137");
        League("意甲","Serie A","110 103 111 114 104 105 107 2925 2572 109 4057 3263 112 113 4007 115 3997 239 118 17530");
        League("法甲","Ligue 1","160 176 174 167 172 7868 6997 3236 2697 175 166 273 2502 6851 169 180 179 170");
        League("世界杯","World Cup","202 205 164 448 478 481 624 628 474 459 452 206 2597 208 2850 477 11678 450 209 2620 4469 2654 469 4375 4789 627 2917 203 2869 449 2666 464 2659 210 482 4398 655 580 654 467 451 466 475 659 465 660 212 2570");
        English["中国赛区"]="China";
        English["西欧赛区"]="Western Europe";
        English["东欧赛区"]="Eastern Europe";
        English["中东赛区"]="Middle East";
        English["东南亚赛区"]="Southeast Asia";
        English["美洲赛区"]="Americas";
        English["国际邀请赛"]="The International";
        English["梦幻联赛"]="DreamLeague";
    }

    static void Team(string id,string name,string english,string slug) {
        Names.Add(id,name);
        English.Add(name,english);
        Slugs.Add(id,slug);
    }
    static void League(string name,string english,string ids) {
        English.Add(name,english);
        Football.Add(name,ids.Split(' ').Select(id=>Names[id]).ToArray());
    }
}
