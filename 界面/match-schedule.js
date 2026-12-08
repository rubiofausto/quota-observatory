(function() {
    'use strict';
    var bridge=window.chrome && window.chrome.webview;
    var latest,page;
    var sportFilter='all';
    var followedOnly=false;
    var heroItems=[];
    var weekdays=['周日','周一','周二','周三','周四','周五','周六'];
    function pad(value){return (value<10?'0':'')+value;}

    function formatBeijing(startsAt) {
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

    function team(container,name,marked,dota,logo,isRight) {
        var nameplate=document.createElement('span'), text=document.createElement('strong');
        var crest=document.createElement('span');
        nameplate.className='match-team-name';
        text.textContent=name;
        if(marked) {
            var label=document.createElement('span');
            if(dota) {
                label.className='match-badge match-cn';
                label.textContent='CN';
                label.setAttribute('aria-label','中国赛区');
                label.title='中国战队';
            } else {
                label.className='match-star';
                label.textContent='★';
                label.setAttribute('aria-label','关注球队');
                label.title='已关注球队';
            }
            if(isRight) {
                nameplate.appendChild(text);
                nameplate.appendChild(label);
            } else {
                nameplate.appendChild(label);
                nameplate.appendChild(text);
            }
        } else {
            nameplate.appendChild(text);
        }
        crest.className='match-team-crest';
        crest.setAttribute('aria-hidden','true');
        function fallback(){crest.textContent=name.slice(0,2);}
        if(logo) {
            var image=document.createElement('img');
            image.alt='';
            image.onerror=function(){image.onerror=null;fallback();};
            crest.appendChild(image);
            image.src=logo;
        } else fallback();
        container.textContent='';
        container.appendChild(nameplate);
        container.appendChild(crest);
    }

    function matchTeams(board,match,dota) {
        team(board.querySelector('.match-left'),match.first,match.firstMarked,dota,match.firstLogo,false);
        team(board.querySelector('.match-right'),match.second,match.secondMarked,dota,match.secondLogo,true);
    }

    function countdownText(ms) {
        var seconds=Math.max(0,Math.ceil(ms/1000));
        var days=Math.floor(seconds/86400), hours=Math.floor(seconds/3600)%24;
        var minutes=Math.floor(seconds/60)%60;
        if(days)return days+'天 '+pad(hours)+'时 '+pad(minutes)+'分';
        return pad(hours)+':'+pad(minutes)+':'+pad(seconds%60);
    }

    function heroNote(match,dota,feedState) {
        var parts=[];
        if(dota) {
            if(match.firstMarked && match.secondMarked)parts.push('中国德比对决');
            else if(match.firstMarked || match.secondMarked)parts.push('中国战队出战');
            else parts.push('Dota 2 焦点赛');
        } else {
            if(match.firstMarked && match.secondMarked)parts.push('双关注豪门对决');
            else if(match.firstMarked || match.secondMarked)parts.push('关注球队出战');
            else parts.push('焦点对决');
        }
        parts.push(feedState==='stale'?'赛程暂未更新':'即将开赛');
        return parts.join(' · ');
    }

    function liveCard(match,dota,feedState,now) {
        var row=document.createElement('li');
        row.className='match-card match-card-live';
        row.setAttribute('data-sport',dota?'dota':'football');
        var icon=dota?'⚔ ':'⚽ ';
        var t=formatBeijing(match.startsAt);
        var clock=match.matchClock;
        if(dota && !clock && match.startsAt<=now) {
            var minutes=Math.max(1,Math.floor((now-match.startsAt)/60000));
            clock='已进行 '+minutes+' 分钟';
        }
        var progress=feedState==='stale'?'数据暂未更新':(clock||'进行中');
        var foot=(dota?'CN Dota 2 实况':'足球实况')+' · 开赛时间 '+t.clock;
        row.innerHTML=
            '<div class="match-card-meta">'+
                '<span class="match-meta-left">'+
                    '<span class="match-live-dot" aria-hidden="true"><i></i></span>'+
                    '<span class="match-live-word">进行中</span>'+
                    '<span class="match-meta-sep">·</span>'+
                    '<span class="match-league"></span>'+
                '</span>'+
                '<span class="match-progress"></span>'+
            '</div>'+
            '<div class="match-matchup">'+
                '<div class="match-side match-left"></div>'+
                '<div class="match-center match-center-live">'+
                    '<strong class="match-score"></strong>'+
                    '<span class="match-score-sub"></span>'+
                '</div>'+
                '<div class="match-side match-right"></div>'+
            '</div>'+
            '<div class="match-card-foot"></div>';
        row.querySelector('.match-league').textContent=icon+match.competition;
        row.querySelector('.match-progress').textContent=progress;
        row.querySelector('.match-score').textContent=match.score||'VS';
        row.querySelector('.match-score-sub').textContent=dota?'LIVE':'进行中';
        row.querySelector('.match-card-foot').textContent=foot;
        matchTeams(row,match,dota);
        return row;
    }

    function nextCard(match,dota,feedState,now) {
        var row=document.createElement('li');
        row.className='match-card match-card-next';
        row.setAttribute('data-sport',dota?'dota':'football');
        var icon=dota?'⚔ ':'⚽ ';
        var t=formatBeijing(match.startsAt);
        var remaining=match.startsAt-now;
        if(remaining<=2*3600*1000)row.classList.add('is-imminent');
        row.innerHTML=
            '<div class="match-card-meta">'+
                '<span class="match-meta-left">'+
                    '<span class="match-next-pill">即将开赛</span>'+
                    '<span class="match-league"></span>'+
                '</span>'+
                '<time class="match-next-kickoff"></time>'+
            '</div>'+
            '<div class="match-matchup">'+
                '<div class="match-side match-left"></div>'+
                '<div class="match-center match-center-next">'+
                    '<span class="match-countdown-label">距开赛</span>'+
                    '<strong role="timer" class="match-countdown"></strong>'+
                '</div>'+
                '<div class="match-side match-right"></div>'+
            '</div>'+
            '<div class="match-card-foot"></div>';
        row.querySelector('.match-league').textContent=icon+match.competition;
        var ko=row.querySelector('.match-next-kickoff');
        ko.dateTime=t.iso;
        ko.textContent=t.day+' · '+t.clock;
        var cd=row.querySelector('.match-countdown');
        cd.textContent=countdownText(remaining);
        row.querySelector('.match-card-foot').textContent=heroNote(match,dota,feedState);
        matchTeams(row,match,dota);
        return {el:row, cd:cd, startsAt:match.startsAt};
    }

    function scheduleRow(match,dota) {
        var row=document.createElement('li');
        row.className='match-row';
        row.setAttribute('data-sport',dota?'dota':'football');
        var t=formatBeijing(match.startsAt);
        row.innerHTML=
            '<div class="match-row-tag"><span class="match-league-pill"></span></div>'+
            '<div class="match-side match-left"></div>'+
            '<div class="match-center match-center-row"><time class="match-time"><strong></strong></time></div>'+
            '<div class="match-side match-right"></div>'+
            '<div class="match-row-sport"></div>';
        var pill=row.querySelector('.match-league-pill');
        pill.textContent=match.competition;
        pill.title=match.competition;
        var timeEl=row.querySelector('time');
        timeEl.dateTime=t.iso;
        timeEl.querySelector('strong').textContent=t.clock;
        row.querySelector('.match-row-sport').textContent=dota?'Dota 2':'足球';
        matchTeams(row,match,dota);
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
            if(latestData.football.state==='loading')notes.push('足球赛程读取中…');
            else if(latestData.football.state==='error')notes.push('足球赛程暂时无法读取');
            else if(latestData.football.state==='stale')notes.push('足球上次更新 '+latestData.football.updated);
        }
        if(sportFilter!=='football') {
            if(latestData.dota.state==='loading')notes.push('Dota 2 赛程读取中…');
            else if(latestData.dota.state==='error')notes.push('Dota 2 赛程暂时无法读取');
            else if(latestData.dota.state==='stale')notes.push('Dota 2 上次更新 '+latestData.dota.updated);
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

        // 3. UPCOMING timeline grouped by date
        var upcomingSection=page.querySelector('.match-upcoming-section');
        var timeline=upcomingSection.querySelector('.match-timeline');
        var statusEl=upcomingSection.querySelector('.match-status');
        timeline.textContent='';
        var rest=football.concat(dota)
            .filter(function(item){return pickedSet.indexOf(item.match)<0;})
            .sort(function(a,b){return a.match.startsAt-b.match.startsAt;});

        var groups=[], groupMap={};
        rest.forEach(function(item){
            var t=formatBeijing(item.match.startsAt);
            if(!groupMap[t.dayKey]) {
                groupMap[t.dayKey]={label:t.day, items:[]};
                groups.push(groupMap[t.dayKey]);
            }
            groupMap[t.dayKey].items.push(item);
        });

        groups.forEach(function(g){
            var box=document.createElement('div');
            box.className='match-day-group';
            var head=document.createElement('div');
            head.className='match-day-head';
            head.innerHTML='<span class="match-day-pill"></span><span class="match-day-line" aria-hidden="true"></span>';
            head.querySelector('.match-day-pill').textContent=g.label;
            var ul=document.createElement('ul');
            ul.setAttribute('aria-label',g.label+' 赛程');
            g.items.forEach(function(item){
                ul.appendChild(scheduleRow(item.match,item.dota));
            });
            box.appendChild(head);
            box.appendChild(ul);
            timeline.appendChild(box);
        });

        var note=feedStatusNote(latest);
        if(!liveList.childElementCount && !picked.length && !rest.length) {
            statusEl.textContent=note||(followedOnly?'当前暂无已关注队伍的待开赛场次':'暂无待开赛场次');
        } else {
            statusEl.textContent=note;
        }
        statusEl.hidden=!statusEl.textContent;
        upcomingSection.hidden=!groups.length && statusEl.hidden;

        updateControls();
    }

    function tick() {
        if(!page || page.hidden || !heroItems.length)return;
        var now=Date.now(), needRender=false;
        for(var i=0;i<heroItems.length;i++) {
            var remaining=heroItems[i].startsAt-now;
            if(remaining<=0) { needRender=true; break; }
            heroItems[i].cd.textContent=countdownText(remaining);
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
                        '<button type="button" class="match-filter-btn" data-filter="all" aria-pressed="true">全部赛事</button>'+
                        '<button type="button" class="match-filter-btn" data-filter="football" aria-pressed="false">⚽ 足球</button>'+
                        '<button type="button" class="match-filter-btn" data-filter="dota" aria-pressed="false">⚔ Dota 2</button>'+
                    '</div>'+
                    '<div class="match-toolbar-right">'+
                        '<button type="button" class="match-follow-btn" aria-pressed="false"><span class="match-star" aria-hidden="true">★</span><span>仅看关注</span></button>'+
                        '<span class="match-tz">北京时间</span>'+
                    '</div>'+
                '</div>'+
                '<section class="match-live" hidden>'+
                    '<div class="match-section-head"><h3><span class="match-head-dot is-live" aria-hidden="true"></span>正在进行<span class="match-live-count">0</span></h3><span class="match-head-hint">实时比分自动刷新</span></div>'+
                    '<ul aria-label="正在进行的比赛"></ul>'+
                '</section>'+
                '<section class="match-next-section" aria-label="即将开赛焦点预告" hidden>'+
                    '<div class="match-section-head"><h3><span class="match-head-dot is-next" aria-hidden="true"></span>即将开赛 · 焦点预告</h3><span class="match-head-hint">下一场焦点战</span></div>'+
                    '<ul></ul>'+
                '</section>'+
                '<section class="match-upcoming-section" aria-label="后续赛程">'+
                    '<div class="match-section-head"><h3>后续赛程</h3><span class="match-head-hint">★ 关注球队 · CN 中国战队</span></div>'+
                    '<p class="match-status" role="status">正在读取赛程…</p>'+
                    '<div class="match-timeline"></div>'+
                    '<small class="match-source">数据来源：ESPN · OLLO</small>'+
                '</section>'+
            '</div>';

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
        window.setInterval(tick,1000);
        render();
        return {tab:tab,page:page};
    };
})();
