(function() {
    'use strict';
    var bridge=window.chrome && window.chrome.webview;
    var latest,page;
    var sportFilter='all';
    var followedOnly=false;
    var heroItems=[];
    function matchName(value) {
        var names=window.quotaOptions && window.quotaOptions.matchNames;
        if(!english || !value)return value;
        return names && Object.prototype.hasOwnProperty.call(names,value)?names[value]:
            value.replace(' · 单局击杀',' · Kills').replace(/^局内 /,'In game ');
    }
    function pad(value){return (value<10?'0':'')+value;}

    function formatBeijing(startsAt) {
        var weekdays=english?['Sun','Mon','Tue','Wed','Thu','Fri','Sat']:['周日','周一','周二','周三','周四','周五','周六'];
        var beijing=new Date(startsAt+8*3600000);
        return {
            dayKey:beijing.getUTCFullYear()+'-'+pad(beijing.getUTCMonth()+1)+'-'+pad(beijing.getUTCDate()),
            day:pad(beijing.getUTCMonth()+1)+'/'+pad(beijing.getUTCDate())+' '+weekdays[beijing.getUTCDay()],
            clock:pad(beijing.getUTCHours())+':'+pad(beijing.getUTCMinutes()),
            iso:new Date(startsAt).toISOString()
        };
    }

    function passFilter(match,dota) {
        if(sportFilter==='football' && dota)return false;
        if(sportFilter==='dota' && !dota)return false;
        if(followedOnly && !match.firstMarked && !match.secondMarked)return false;
        return true;
    }

    function initials(name) {
        var plain=String(name||'');
        if(plain.normalize)plain=plain.normalize('NFD').replace(/[\u0300-\u036f]/g,'');
        var words=plain.replace(/[^A-Za-z0-9\u00c0-\u024f\s]/g,' ').split(/\s+/).filter(function(w){return w;});
        if(words.length>1)return (words[0].charAt(0)+words[1].charAt(0)).toUpperCase();
        if(words.length===1)return words[0].slice(0,2).toUpperCase();
        return String(name||'').charAt(0);
    }

    // CN replaces the star for followed Chinese Dota teams, as before.
    function teamMark(marked,china) {
        if(!marked)return null;
        var mark=document.createElement('span'), label=document.createElement('span');
        mark.className='match-mark';
        if(china) {
            label.className='match-badge match-cn';
            label.textContent='CN';
            label.setAttribute('aria-label',tr('中国赛区','China region'));
            label.title=tr('中国战队','Chinese team');
        } else {
            label.className='match-star';
            label.textContent='★';
            label.setAttribute('aria-label',tr('关注球队','Followed team'));
            label.title=tr('已关注球队','Followed team');
        }
        mark.appendChild(label);
        return mark;
    }

    function teamParts(match,second) {
        var name=matchName(second?match.second:match.first);
        var logo=second?match.secondLogo:match.firstLogo;
        var crest=document.createElement('span'), nameplate=document.createElement('span'), text=document.createElement('strong');
        crest.className='match-team-crest';
        crest.setAttribute('aria-hidden','true');
        function fallback(){crest.textContent=initials(name);crest.className='match-team-crest is-fallback';}
        if(logo) {
            var image=document.createElement('img');
            image.alt='';
            image.onerror=function(){image.onerror=null;crest.textContent='';fallback();};
            crest.appendChild(image);
            image.src=logo;
        } else fallback();
        nameplate.className='match-team-name'+(name.length>11?' is-long':'');
        text.textContent=name;
        text.title=name;
        nameplate.appendChild(text);
        var mark=teamMark(second?match.secondMarked:match.firstMarked,second?match.secondChina:match.firstChina);
        if(mark)nameplate.appendChild(mark);
        return {crest:crest,name:nameplate};
    }

    function heroTeam(match,second) {
        var box=document.createElement('div'), parts=teamParts(match,second);
        box.className='match-hero-team';
        box.appendChild(parts.crest);
        box.appendChild(parts.name);
        return box;
    }

    function tileTeam(match,second) {
        var box=document.createElement('div'), parts=teamParts(match,second);
        box.className='match-tile-team '+(second?'is-b':'is-a');
        box.appendChild(parts.crest);
        box.appendChild(parts.name);
        return box;
    }

    function hero(match,dota,mid,live) {
        var row=document.createElement('li');
        row.className='match-hero'+(live?' is-live':'');
        row.setAttribute('data-sport',dota?'dota':'football');
        row.appendChild(heroTeam(match,false));
        row.appendChild(mid);
        row.appendChild(heroTeam(match,true));
        return row;
    }

    function countdownHtml(ms) {
        var seconds=Math.max(0,Math.ceil(ms/1000));
        var days=Math.floor(seconds/86400), hours=Math.floor(seconds/3600)%24;
        var minutes=Math.floor(seconds/60)%60;
        if(days)return days+'<i>'+tr('天','d')+'</i>'+pad(hours)+'<i>'+tr('时','h')+'</i>'+pad(minutes)+'<i>'+tr('分','m')+'</i>';
        return pad(hours)+':'+pad(minutes)+':'+pad(seconds%60);
    }

    function liveCard(match,dota,feedState,now) {
        var clock=matchName(match.matchClock);
        if(dota && !clock && match.startsAt<=now) {
            var minutes=Math.max(1,Math.floor((now-match.startsAt)/60000));
            clock=tr('已进行 ','Elapsed: ')+minutes+tr(' 分钟','m');
        }
        var progress=feedState==='stale'?tr('数据暂未更新','Last result'):(clock||tr('进行中','Live'));
        var mid=document.createElement('div');
        mid.className='match-hero-mid';
        mid.innerHTML='<strong class="match-score"></strong><span class="match-hero-meta"><span class="match-live-dot" aria-hidden="true"></span><span></span></span>';
        mid.querySelector('.match-score').textContent=match.score||'VS';
        mid.querySelector('.match-hero-meta span:last-child').textContent=progress+' · '+matchName(match.competition);
        return hero(match,dota,mid,true);
    }

    function nextCard(match,dota,feedState,now) {
        var t=formatBeijing(match.startsAt);
        var remaining=match.startsAt-now;
        var mid=document.createElement('div');
        mid.className='match-hero-mid';
        mid.innerHTML='<strong role="timer" class="match-countdown"></strong><time class="match-hero-meta"></time>';
        var cd=mid.querySelector('.match-countdown');
        cd.innerHTML=countdownHtml(remaining);
        var ko=mid.querySelector('time');
        ko.dateTime=t.iso;
        ko.textContent=(feedState==='stale'?tr('赛程暂未更新','Schedule out of date')+' · ':'')+matchName(match.competition)+' · '+t.day+' '+t.clock;
        var row=hero(match,dota,mid,false);
        if(remaining<=2*3600*1000)row.classList.add('is-imminent');
        return {el:row, cd:cd, startsAt:match.startsAt};
    }

    function tile(match,dota) {
        var row=document.createElement('li');
        row.className='match-tile';
        row.setAttribute('data-sport',dota?'dota':'football');
        row.innerHTML='<div class="match-tile-top"><span class="match-league-pill"></span></div>';
        var pill=row.querySelector('.match-league-pill');
        pill.textContent=matchName(match.competition);
        pill.title=pill.textContent;
        row.appendChild(tileTeam(match,false));
        row.appendChild(tileTeam(match,true));
        return row;
    }

    function scheduleTile(match,dota) {
        var t=formatBeijing(match.startsAt);
        var row=tile(match,dota);
        var date=document.createElement('time'), kick=document.createElement('time');
        date.className='match-tile-date';
        date.dateTime=t.iso;
        date.textContent=t.day;
        kick.className='match-tile-kick';
        kick.dateTime=t.iso;
        kick.textContent=t.clock;
        row.querySelector('.match-tile-top').appendChild(date);
        row.appendChild(kick);
        return row;
    }

    // winner: 1 = first side, 2 = second side, 0 = draw. Only one followed side gets a verdict.
    function resultTile(match,dota) {
        var row=tile(match,dota);
        var goals=String(match.score||'').split(/\s*-\s*/);
        var sides=[row.querySelector('.is-a'),row.querySelector('.is-b')];
        sides.forEach(function(side,i){
            var score=document.createElement('span');
            score.className='match-tile-score '+(i?'is-b':'is-a');
            score.textContent=goals.length===2?goals[i]:'';
            row.appendChild(score);
            if(match.winner && match.winner!==i+1) {
                side.classList.add('is-loser');
                score.classList.add('is-loser');
            }
        });
        var own=match.firstMarked && !match.secondMarked?1:(match.secondMarked && !match.firstMarked?2:0);
        if(own) {
            var outcome=document.createElement('span');
            var kind=!match.winner?'draw':(match.winner===own?'win':'loss');
            outcome.className='match-outcome is-'+kind;
            outcome.textContent=kind==='win'?tr('胜','W'):(kind==='loss'?tr('负','L'):tr('平','D'));
            row.querySelector('.match-tile-top').appendChild(outcome);
        }
        return row;
    }

    function updateControls() {
        if(!page)return;
        var buttons=page.querySelectorAll('.match-filter-btn');
        for(var i=0;i<buttons.length;i++) {
            var active=buttons[i].getAttribute('data-filter')===sportFilter;
            buttons[i].setAttribute('aria-pressed',active?'true':'false');
        }
        var followBtn=page.querySelector('.match-follow-btn');
        if(followBtn)followBtn.setAttribute('aria-pressed',followedOnly?'true':'false');
    }

    function feedStatusNote(latestData) {
        var notes=[];
        if(sportFilter!=='dota') {
            if(latestData.football.state==='loading')notes.push(tr('足球赛程读取中…','Loading football…'));
            else if(latestData.football.state==='error')notes.push(tr('足球赛程暂时无法读取','Football unavailable'));
            else if(latestData.football.state==='stale')notes.push(tr('足球上次更新 ','Football updated ')+latestData.football.updated);
        }
        if(sportFilter!=='football') {
            if(latestData.dota.state==='loading')notes.push(tr('Dota 2 赛程读取中…','Loading Dota 2…'));
            else if(latestData.dota.state==='error')notes.push(tr('Dota 2 赛程暂时无法读取','Dota 2 unavailable'));
            else if(latestData.dota.state==='stale')notes.push(tr('Dota 2 上次更新 ','Dota 2 updated ')+latestData.dota.updated);
        }
        return notes.join(' · ');
    }

    function render() {
        if(!page || !latest)return;
        var now=Date.now();
        function upcoming(feed,dota) {
            return feed.matches
                .filter(function(m){return m.startsAt>now && passFilter(m,dota);})
                .sort(function(a,b){return a.startsAt-b.startsAt;})
                .map(function(m){return {match:m, dota:dota, state:feed.state};});
        }
        var football=upcoming(latest.football,false);
        var dota=upcoming(latest.dota,true);

        // 1. LIVE section
        var liveSection=page.querySelector('.match-live');
        var liveList=liveSection.querySelector('ul');
        var liveCount=liveSection.querySelector('.match-live-count');
        liveList.textContent='';
        [latest.football,latest.dota].forEach(function(feed,idx){
            var isDota=idx===1;
            feed.live.forEach(function(m){
                if(!passFilter(m,isDota))return;
                liveList.appendChild(liveCard(m,isDota,feed.state,now));
            });
        });
        liveCount.textContent=liveList.childElementCount;
        liveSection.hidden=!liveList.childElementCount;

        // 2. NEXT UP section (up to 1 football + 1 dota in 'all' mode, sorted by start time)
        var nextSection=page.querySelector('.match-next-section');
        var nextList=nextSection.querySelector('ul');
        nextList.textContent='';
        heroItems=[];
        var picked=[];
        if(football[0])picked.push(football[0]);
        if(dota[0])picked.push(dota[0]);
        picked.sort(function(a,b){return a.match.startsAt-b.match.startsAt;});
        var pickedSet=[];
        picked.forEach(function(item){
            pickedSet.push(item.match);
            var cardObj=nextCard(item.match,item.dota,item.state,now);
            heroItems.push(cardObj);
            nextList.appendChild(cardObj.el);
        });
        nextSection.hidden=!picked.length;

        // 3. Followed results from the last 24 hours, newest first
        var resultSection=page.querySelector('.match-result-section');
        var resultList=resultSection.querySelector('ul');
        resultList.textContent='';
        (latest.results||[])
            .filter(function(m){return now-m.startsAt<24*3600000 && passFilter(m,m.dota);})
            .sort(function(a,b){return b.startsAt-a.startsAt;})
            .forEach(function(m){resultList.appendChild(resultTile(m,m.dota));});
        resultSection.hidden=!resultList.childElementCount;

        // 4. Upcoming tiles
        var upcomingSection=page.querySelector('.match-upcoming-section');
        var timeline=upcomingSection.querySelector('.match-grid');
        var statusEl=upcomingSection.querySelector('.match-status');
        timeline.textContent='';
        var rest=football.concat(dota)
            .filter(function(item){return pickedSet.indexOf(item.match)<0;})
            .sort(function(a,b){return a.match.startsAt-b.match.startsAt;});
        rest.forEach(function(item){timeline.appendChild(scheduleTile(item.match,item.dota));});

        var note=feedStatusNote(latest);
        if(latest.noFollows && bridge && window.attachMatchFollows)note=tr('点「管理关注」选择球队、战队或赛事','Choose your teams and competitions in Manage follows.');
        if(!liveList.childElementCount && !picked.length && !rest.length) {
            statusEl.textContent=note||(followedOnly?tr('当前暂无已关注队伍的待开赛场次','No upcoming matches for followed teams'):tr('暂无待开赛场次','No upcoming matches'));
        } else {
            statusEl.textContent=note;
        }
        statusEl.hidden=!statusEl.textContent;
        upcomingSection.hidden=!rest.length && statusEl.hidden;

        updateControls();
    }

    function tick() {
        if(!page || page.hidden || !heroItems.length)return;
        var now=Date.now(), needRender=false;
        for(var i=0;i<heroItems.length;i++) {
            var remaining=heroItems[i].startsAt-now;
            if(remaining<=0) { needRender=true; break; }
            heroItems[i].cd.innerHTML=countdownHtml(remaining);
            if(remaining<=2*3600*1000)heroItems[i].el.classList.add('is-imminent');
            else heroItems[i].el.classList.remove('is-imminent');
        }
        if(needRender)render();
    }

    window.showMatchSchedule=function(data) {
        if(!data || data.type!=='matchSchedule')return;
        latest=data;
        render();
    };
    if(bridge)bridge.addEventListener('message',function(event) {
        window.showMatchSchedule(event.data);
    });

    window.createMatchPage=function() {
        var tab=document.createElement('button');
        tab.type='button';
        tab.id='matchScheduleTab';
        tab.setAttribute('role','tab');
        tab.setAttribute('aria-selected','false');
        tab.setAttribute('aria-controls','matchSchedulePage');
        tab.tabIndex=-1;
        tab.textContent='比赛预告';
        page=document.createElement('section');
        page.id='matchSchedulePage';
        page.setAttribute('role','tabpanel');
        page.setAttribute('aria-labelledby',tab.id);
        page.hidden=true;
        page.innerHTML=
            '<div class="match-shell">'+
                '<div class="match-toolbar">'+
                    '<div class="match-filters" role="group" aria-label="赛事筛选">'+
                        '<button type="button" class="match-filter-btn" data-filter="all" aria-pressed="true">全部</button>'+
                        '<button type="button" class="match-filter-btn" data-filter="football" aria-pressed="false">⚽ 足球</button>'+
                        '<button type="button" class="match-filter-btn" data-filter="dota" aria-pressed="false">⚔ Dota 2</button>'+
                    '</div>'+
                    '<div class="match-toolbar-right">'+
                        '<button type="button" class="match-follow-btn" aria-pressed="false" title="仅看关注"><span class="match-star" aria-hidden="true">★</span><span>关注</span></button>'+
                    '</div>'+
                '</div>'+
                '<section class="match-live" hidden>'+
                    '<div class="match-section-head"><h3><span class="match-head-dot is-live" aria-hidden="true"></span>正在进行<span class="match-live-count">0</span></h3></div>'+
                    '<ul aria-label="正在进行的比赛"></ul>'+
                '</section>'+
                '<section class="match-result-section" aria-label="战果" hidden>'+
                    '<div class="match-section-head"><h3><span class="match-head-dot is-past" aria-hidden="true"></span>战果</h3><span class="match-head-hint">24 小时内</span></div>'+
                    '<ul class="match-grid"></ul>'+
                '</section>'+
                '<section class="match-next-section" aria-label="下一场" hidden>'+
                    '<div class="match-section-head"><h3><span class="match-head-dot is-next" aria-hidden="true"></span>下一场</h3></div>'+
                    '<ul></ul>'+
                '</section>'+
                '<section class="match-upcoming-section" aria-label="赛程">'+
                    '<div class="match-section-head"><h3><span class="match-head-dot is-next" aria-hidden="true"></span>赛程</h3><span class="match-head-hint">北京时间</span></div>'+
                    '<p class="match-status" role="status">正在读取赛程…</p>'+
                    '<ul class="match-grid"></ul>'+
                    '<small class="match-source">ESPN · OLLO</small>'+
                '</section>'+
            '</div>';

        if(bridge && window.attachMatchFollows)window.attachMatchFollows(page);
        var filterButtons=page.querySelectorAll('.match-filter-btn');
        for(var i=0;i<filterButtons.length;i++) {
            filterButtons[i].addEventListener('click',function(){
                sportFilter=this.getAttribute('data-filter')||'all';
                render();
            });
        }
        var followBtn=page.querySelector('.match-follow-btn');
        if(followBtn) {
            followBtn.addEventListener('click',function(){
                followedOnly=!followedOnly;
                render();
            });
        }
        if(bridge) {
            var theme=function() {
                var current=document.documentElement.getAttribute('data-theme');
                bridge.postMessage(current==='light'||current==='brutal'?'matchThemeLight':'matchThemeClassic');
            };
            theme();
            new MutationObserver(theme).observe(document.documentElement,{attributes:true,attributeFilter:['data-theme']});
        }
        document.addEventListener('quota-language',render);
        window.setInterval(tick,1000);
        render();
        return {tab:tab,page:page};
    };
})();
