function el(id){return document.getElementById(id);}
var webview=window.chrome && window.chrome.webview;
var lanPanel=document.body.classList.contains('lan-panel');
var networkDisabled=window.quotaOptions && !window.quotaOptions.network;
var mainlandWarning=window.quotaOptions && window.quotaOptions.mainlandWarning;
if(networkDisabled){
    document.body.classList.add('network-disabled');
    el('geo').textContent=lanPanel?'电脑端未开启联网检测':'联网检测已关闭，可在调色盘菜单中开启';
}
if (!lanPanel || document.body.classList.contains('tablet-tabs')) el('networkScores').hidden=false;
function localTime(date){return ('0'+date.getHours()).slice(-2)+':'+('0'+date.getMinutes()).slice(-2);}
function resetTime(win, now, estimated){
    var reset=win && (win.resetsAt || estimated);
    if(!reset)return '—';
    var d=new Date(reset*1000);
    return (d.toDateString()===new Date(now).toDateString()?tr('今天','Today'):(d.getMonth()+1)+'/'+d.getDate())+' '+localTime(d);
}
var latest, latestClaude, latestAntigravity, latestGrok;
function cardPart(prefix, name) {
    return el(prefix ? prefix+name.charAt(0).toUpperCase()+name.slice(1) : name);
}
function cardCountdown(prefix, data, now, gauge) {
    var later=cardPart(prefix,'later'), soon=cardPart(prefix,'soon');
    var cached=data && data.cached;
    var primary=data && data.primary, secondary=data && data.secondary;
    if (gauge) renderQuotaReadings(data,prefix,gauge,gauge.quotaGauge.color,now);
    var longLabel=QuotaDisplay.longCountdown(secondary,cached,now);
    var shortLabel=QuotaDisplay.shortCountdown(primary,cached,now);
    var shortEstimate=QuotaDisplay.estimatedReset(primary,now);
    var longEstimate=QuotaDisplay.estimatedReset(secondary,now);
    var soonTitle=(cached || shortEstimate?tr('预计重置时间：','Estimated reset: '):tr('重置时间：','Reset: '))+resetTime(primary,now,shortEstimate);
    var laterTitle=(cached || longEstimate?tr('长周期预计重置时间：','Estimated weekly reset: '):tr('长周期重置时间：','Weekly reset: '))+resetTime(secondary,now,longEstimate);
    var label=cardPart(prefix,'shortLabel');
    if(data && data.weeklyOnly){
        shortLabel=longLabel;
        soonTitle=laterTitle;
    }
    var caption=data && data.weeklyOnly?tr('周额度重置','Weekly reset'):tr('重置','Resets in');
    if (label.textContent !== caption) label.textContent=caption;
    QuotaDisplay.setCountdown(later,longLabel,secondary,now);
    if (later.title !== laterTitle) later.title=laterTitle;
    QuotaDisplay.setCountdown(soon,shortLabel,data && data.weeklyOnly?secondary:primary,now);
    if (soon.title !== soonTitle) soon.title=soonTitle;
}
function updateCountdown(now) {
    cardCountdown('',latest,now,latest && gauges[0]);
    if (latestAntigravity) cardCountdown('antigravity',latestAntigravity,now,gauges[2]);
    if (latestGrok) cardCountdown('grok',latestGrok,now,gauges[3]);
    if(accountViews)updateAccountSnapshot(now);
}
function clock(){updateCountdown(Date.now());if(latestClaude)updateClaude();var d=new Date();el('clock').textContent=localTime(d);el('date').textContent=english?d.toLocaleDateString('en-US',{month:'short',day:'numeric'}):(d.getMonth()+1)+' 月 '+d.getDate()+' 日';}
function scale(){document.documentElement.style.setProperty('--scale',Math.min(innerWidth/1024,innerHeight/768));}
if (!lanPanel) {scale();addEventListener('resize',scale);}
clock();setInterval(clock,1000);
function draw(canvas,color,value){
canvas.quotaGauge={color:color,value:value};
var theme=document.documentElement.getAttribute('data-theme');
var light=theme==='light', brutal=theme==='brutal';
var card=canvas.parentNode;
while(card && card.classList && !card.classList.contains('card'))card=card.parentNode;
var isClaude=card && card.classList.contains('claude');
var isAnti=card && card.classList.contains('antigravity');
var isGrok=card && card.classList.contains('grok');
if(brutal) {
    color=isClaude?'#ff4757':isAnti?'#0284c7':isGrok?'#059669':'#111111';
} else if(light) {
    color=isClaude?'#9f4a2a':isAnti?'#815509':isGrok?'#48606d':'#096f8a';
}
var track=brutal?(isClaude?'#f2c8c8':isAnti?'#c8e4f5':isGrok?'#c6eed8':'#e2dcc4'):(light?'#b9cad0':'#293434');
var tick=brutal?(isClaude?'#885555':isAnti?'#52778c':isGrok?'#487860':'#777777'):(light?'#8199a3':'#64706a');
var lw=brutal?9:7;
var k=2,w=175,h=163;canvas.width=w*k;canvas.height=h*k;var g=canvas.getContext('2d');g.scale(k,k);var x=87.5,y=88,start=.76*Math.PI,sweep=1.48*Math.PI;
function arc(radius,begin,end,stroke,width){g.beginPath();g.arc(x,y,radius,begin,end);g.strokeStyle=stroke;g.lineWidth=width;g.stroke()}
arc(63,start,start+sweep,track,lw);if(value>0)arc(63,start,start+sweep*value/100,color,lw);
for(var i=0;i<=48;i++){var a=start+sweep*i/48,r=i%4===0?72:75;g.beginPath();g.moveTo(x+Math.cos(a)*r,y+Math.sin(a)*r);g.lineTo(x+Math.cos(a)*79,y+Math.sin(a)*79);g.strokeStyle=i%4===0?color:tick;g.lineWidth=i%4===0?(brutal?1.8:1.5):1;g.stroke()}
if(value!==null){var a=start+sweep*value/100;g.beginPath();g.arc(x+Math.cos(a)*63,y+Math.sin(a)*63,brutal?4.5:3.5,0,2*Math.PI);g.fillStyle=brutal?'#ffe14d':'#f4ffff';g.fill();if(brutal){g.strokeStyle='#111111';g.lineWidth=1.8;g.stroke();}}}
var gauges=document.querySelectorAll('.dial canvas');draw(gauges[0],'#7eeaff',null);draw(gauges[1],'#ffbc94',null);
draw(gauges[2],'#fbbc05',null);draw(gauges[3],'#e4edf2',null);
function setupThemePicker() {
    var root=document.documentElement, toggle=el('themeToggle'), menu=el('themeMenu');
    var options=Array.prototype.slice.call(menu.querySelectorAll('[data-theme-option]'));
    function markCurrent() {
        var name=root.getAttribute('data-theme');
        options.forEach(function(option) {
            option.setAttribute('aria-pressed',String(option.getAttribute('data-theme-option')===name));
        });
    }
    function showMenu(open, returnFocus) {
        menu.hidden=!open;
        toggle.setAttribute('aria-expanded',String(open));
        if(open)menu.querySelector('[aria-pressed="true"]').focus();
        else if(returnFocus)toggle.focus();
    }
    markCurrent();
    toggle.addEventListener('click',function(){showMenu(menu.hidden,true);});
    options.forEach(function(option){
        option.addEventListener('click',function(){
            var next=option.getAttribute('data-theme-option');
            if(next!==root.getAttribute('data-theme')) {
                root.setAttribute('data-theme',next);
                try {localStorage.setItem('quota.theme',next);} catch(e) {}
                markCurrent();
                for(var i=0;i<gauges.length;i++) {
                    var reading=gauges[i].quotaGauge;
                    draw(gauges[i],reading.color,reading.value);
                }
                redrawMeteorForecasts();
                refreshNetworkScoreStyles();
            }
            showMenu(false,true);
        });
    });
    function closeOnOutsideInteraction(e) {
        if(!menu.hidden && !toggle.contains(e.target) && !menu.contains(e.target))showMenu(false,false);
    }
    document.addEventListener('click',closeOnOutsideInteraction);
    if(lanPanel)document.addEventListener('touchend',closeOnOutsideInteraction);
    document.addEventListener('keydown',function(e){
        if(menu.hidden)return;
        if(e.key==='Escape' || e.keyCode===27) {
            e.preventDefault();
            showMenu(false,true);
            return;
        }
        var index=options.indexOf(document.activeElement);
        if(index<0)return;
        var direction=e.key==='ArrowDown' || e.keyCode===40?1:e.key==='ArrowUp' || e.keyCode===38?-1:0;
        if(direction) {
            e.preventDefault();
            options[(index+direction+options.length)%options.length].focus();
        }
    });
}
setupThemePicker();
var pageIndex=0, wheelLocked=false, pageAnimating=false, queuedPage=null;
var cardPages=document.querySelectorAll('.cards');
var defaultAgents=['codex','claude','antigravity','grok'];
var agentCards=defaultAgents.map(function(agent){return document.querySelector('.card.'+agent);});
defaultAgents.slice(1).forEach(function(prefix,index){
    var card=agentCards[index+1];
    var alias=document.createElement('small');
    alias.id=prefix+'AccountAlias';
    alias.className='account-alias';
    card.querySelector('h3').appendChild(alias);
    var row=QuotaDisplay.cloneRow(el('otherAccount'),prefix);
    card.insertBefore(row,card.querySelector('.card-foot'));
});
var agentOrder=defaultAgents.slice();
var homeLeftAgent=agentOrder[0];
var agentOrderKey='quota.agentOrder';
function placeAgentCards(displayOrder) {
    if (!Array.isArray(displayOrder) || displayOrder.length!==defaultAgents.length ||
        !displayOrder.every(function(agent,index){
            return defaultAgents.indexOf(agent)>=0 && displayOrder.indexOf(agent)===index;
        })) return;
    displayOrder.forEach(function(agent,index){
        var page=cardPages[Math.floor(index/2)];
        var card=agentCards[defaultAgents.indexOf(agent)];
        var slot=page.children[index%2] || null;
        if (card!==slot) page.insertBefore(card,slot);
    });
}
function arrangeAgentCards() {
    if (pageAnimating) return;
    var displayOrder=agentOrder[1]===homeLeftAgent
        ? [homeLeftAgent,agentOrder[0]].concat(agentOrder.slice(2)) : agentOrder;
    placeAgentCards(displayOrder);
    if (webview) webview.postMessage('agentOrder:'+displayOrder.join(','));
}
function rememberAgent(agent) {
    var previousIndex=agentOrder.indexOf(agent);
    if (previousIndex<=0) return;
    agentOrder.splice(previousIndex,1);
    agentOrder.unshift(agent);
    if (previousIndex>1) homeLeftAgent=agent;
    try {localStorage.setItem(agentOrderKey,JSON.stringify({recent:agentOrder,left:homeLeftAgent}));} catch(e) {}
    if (previousIndex>1) arrangeAgentCards();
}
if (!lanPanel) try {
    var savedAgentOrder=JSON.parse(localStorage.getItem(agentOrderKey));
    var savedRecent=Array.isArray(savedAgentOrder) ? savedAgentOrder : savedAgentOrder && savedAgentOrder.recent;
    if (Array.isArray(savedRecent)) {
        agentOrder=savedRecent.concat(defaultAgents).filter(function(agent,index,order){
            return defaultAgents.indexOf(agent)>=0 && order.indexOf(agent)===index;
        });
        homeLeftAgent=savedAgentOrder.left===agentOrder[1] ? agentOrder[1] : agentOrder[0];
    }
} catch(e) {}
function switchPage(next) {
    if (next!==0 && next!==1) return;
    if (pageAnimating) {queuedPage=next;return;}
    if (next===pageIndex) return;
    var previous=cardPages[pageIndex], incoming=cardPages[next], direction=next>pageIndex?1:-1;
    pageAnimating=true;
    incoming.style.cssText='position:absolute;left:'+previous.offsetLeft+'px;top:'+previous.offsetTop+'px;width:'+previous.offsetWidth+'px;height:'+previous.offsetHeight+'px;margin:0;transform:translateX('+(direction*100)+'%);';
    incoming.hidden=false;
    incoming.offsetWidth;
    previous.style.transition=incoming.style.transition='transform 320ms ease-out';
    previous.style.transform='translateX('+(-direction*100)+'%)';
    incoming.style.transform='translateX(0)';
    pageIndex=next;
    setTimeout(function(){
        previous.hidden=true;
        previous.style.transition=''; previous.style.transform='';
        incoming.style.cssText=''; pageAnimating=false;
        arrangeAgentCards();
        if(queuedPage!==null){var queued=queuedPage;queuedPage=null;switchPage(queued);}
    },340);
}
if (!lanPanel) window.addEventListener('wheel',function(e){
    if (!e.deltaY || !el('themeMenu').hidden) return;
    var matchPage=el('matchSchedulePage');
    if (matchPage && !matchPage.hidden) return;
    e.preventDefault();
    if (wheelLocked) return;
    switchPage(pageIndex===0?1:0);
    wheelLocked=true; setTimeout(function(){wheelLocked=false},600);
},{passive:false});
function finiteNumber(n){return typeof n === 'number' && isFinite(n);}
function period(w,fallback){var m=w && w.windowDurationMins;if(!m)return fallback;if(m===10080)return tr('每周','Weekly');return m%60===0?(m/60)+tr(' 小时','h'):m+tr(' 分钟','m')}
var accountViews={}, aliases={}, legacyAccounts=[];
if (!lanPanel) try {
    var config=window.quotaOptions && window.quotaOptions.aliases;
    var saved=JSON.parse(localStorage.getItem('quota.accounts.v1'));
    if(Array.isArray(saved))legacyAccounts=saved.filter(function(a){return a && a.key;});
    if(config){
        aliases=config.names || {};
        Object.keys(config.legacy || {}).forEach(function(binding){
            var key=localStorage.getItem(binding);
            if(key)aliases[key]=config.legacy[binding];
        });
    }
} catch(e) {}
function accountName(account) {
    var legacy=legacyAccounts.find(function(a){return a.key===account.key;});
    return aliases[account.key] || account.accountName || (legacy && legacy.name) || '账号';
}
function accountLabel(name,key) {
    return english && !aliases[key] && /^账号( \d+)?$/.test(name)?name.replace('账号','Account'):name;
}
function showAccounts(data,prefix) {
    prefix=prefix || '';
    var owner=data.accountKey || '', view=accountViews[prefix];
    if(!view || view.owner!==owner){
        if(view)finishSnapshotFlip(view);
        view=accountViews[prefix]={owner:owner,started:Date.now(),shown:'',message:''};
    }
    view.others=owner ? data.backupAccounts || [] : [];
    view.snapshot=lanPanel?data.snapshot:null;
    var name=lanPanel?data.displayName || '':owner?accountName({key:owner,accountName:data.accountName}):'';
    view.displayName=name;
    name=accountLabel(name,owner);
    var alias=cardPart(prefix,'accountAlias');
    alias.textContent=name;
    alias.title=name;
}
function updateAccountSnapshot(now) {
    Object.keys(accountViews).forEach(function(prefix){
        var view=accountViews[prefix], snapshot=view.snapshot, key=snapshot?snapshot.name:'';
        if(!lanPanel){
            if(view.others.length){
                var slot=Math.floor(Math.max(0,now-view.started)/10000)%view.others.length;
                var other=view.others[slot];
                key=other.key;
                snapshot={name:accountName(other),at:other.at,primary:other.primary,secondary:other.secondary,weeklyOnly:other.weeklyOnly};
            }
            if(view.owner && webview){
                var message='phoneAlias:'+view.owner+':'+JSON.stringify({agent:prefix || 'codex',displayName:view.displayName,snapshot:snapshot});
                if(message!==view.message){
                    webview.postMessage(message);
                    view.message=message;
                }
            }
        }
        if(snapshot && !lanPanel)snapshot.name=accountLabel(snapshot.name,key);
        if(!snapshot)finishSnapshotFlip(view);
        else if(view.shown && view.shown!==key)flipSnapshotPage(prefix,view);
        view.shown=key;
        showSnapshot(snapshot,now,prefix);
        if(snapshot)updateSnapshot(snapshot,now,prefix);
    });
}
function finishSnapshotFlip(view) {
    if(!view.turning)return;
    var stage=view.turning.parentNode;
    stage.removeChild(view.turning);
    stage.classList.remove('is-turning');
    view.turning=null;
}
function flipSnapshotPage(prefix,view) {
    finishSnapshotFlip(view);
    var stage=cardPart(prefix,'snapshotWindow'), page=cardPart(prefix,'snapshotPage');
    if(document.hidden || !stage.getClientRects().length || matchMedia('(prefers-reduced-motion: reduce)').matches)return;
    var copy=page.cloneNode(true);
    copy.removeAttribute('id');
    Array.prototype.forEach.call(copy.querySelectorAll('[id]'),function(node){node.removeAttribute('id');});
    copy.setAttribute('aria-hidden','true');
    copy.classList.add('snapshot-page-copy');
    copy.addEventListener('animationend',function(){
        if(view.turning===copy)finishSnapshotFlip(view);
    });
    view.turning=copy;
    stage.classList.add('is-turning');
    stage.appendChild(copy);
}
function weeklyResetTooltip(win, now) {
    var reset = win && win.resetsAt;
    if (!finiteNumber(reset) || reset <= 0) return tr('周额度重置时间未知','Weekly reset time unknown');
    var seconds = reset - now / 1000;
    if (seconds <= 0) return tr('周额度重置待更新','Weekly reset pending');
    var hours = Math.floor(seconds / 3600);
    var countdown = hours ? Math.floor(hours / 24) + tr('天','d ') + (hours % 24) + tr('小时','h') : tr('不到 1 小时','<1h');
    return tr('还有 ' + countdown + ' 周额度重置','Weekly reset in '+countdown);
}
function showSnapshot(other, now, prefix) {
    var panel = cardPart(prefix,'otherAccount');
    panel.hidden = !other;
    if (panel.parentNode) panel.parentNode.classList.toggle('has-snapshot',!!other);
    if (!other) {
        QuotaDisplay.setCountdown(cardPart(prefix,'snapshotReset'),'',null,now);
        return;
    }
    var name = other.name || tr('副账号','Backup'), label = cardPart(prefix,'snapshotName');
    if(lanPanel)name=accountLabel(name,'');
    if (label.textContent !== name) label.textContent = name;
    var stamp=QuotaDisplay.recordTime(other.at,now);
    if(label.title!==stamp)label.title=stamp;
    if(label.setAttribute)label.setAttribute('data-seen',stamp);
    var tip = weeklyResetTooltip(other.secondary, now);
    if(QuotaDisplay.estimatedReset(other.secondary,now)!==null)tip=tr('周额度预计 ','Estimated weekly reset in ')+QuotaDisplay.longCountdown(other.secondary,false,now)+tr('后重置','');
    if (panel.title !== tip) panel.title = tip;
}
function updateSnapshot(snapshot, now, prefix) {
    var reset = snapshot.primary && (snapshot.primary.resetsAt || QuotaDisplay.estimatedReset(snapshot.primary,now));
    var ids = ['snapshotShort', 'snapshotLong'];
    for (var i = 0; i < ids.length; i++) {
        var id = ids[i], win = i === 0 ? snapshot.primary : snapshot.secondary;
        var value = i===0 ? QuotaDisplay.shortRemaining(win,false,now) : QuotaDisplay.remaining(win,false,now);
        var label = value === null ? '—' : Math.round(value)+'%';
        var battery = cardPart(prefix,id);
        if (battery.parentElement) battery.parentElement.hidden = i===0 && !!snapshot.weeklyOnly;
        var description = period(win, i === 0 ? tr('短期','Short term') : tr('长期','Long term'))+tr('剩余 ',' left: ')+label;
        if (battery.getAttribute('aria-label') !== description) battery.setAttribute('aria-label',description);
        var fill = battery.firstElementChild;
        if (fill.textContent !== label) {
            fill.textContent = label;
            var percent = (value === null ? 0 : value)+'%';
            fill.dataset.label = label;
            fill.style.webkitMaskSize = percent+' 100%';
            fill.style.maskSize = percent+' 100%';
        }
    }
    var resetReached = finiteNumber(reset) && reset > 0 && reset * 1000 <= now;
    var label = QuotaDisplay.backupReset(snapshot,now,false);
    var countdown = cardPart(prefix,'snapshotReset');
    countdown.parentElement.classList.toggle('done', resetReached);
    QuotaDisplay.setCountdown(countdown,label,snapshot.weeklyOnly?snapshot.secondary:snapshot.primary,now);
}
function showResetCards(value, holder, expiries) {
    holder = holder || el('resetCards');
    var known = typeof value === 'number' && isFinite(value) && Math.floor(value) === value && value >= 0;
    var title = known ? tr('可用重置卡：','Reset cards: ')+value+tr(' 张','') : tr('重置卡数量未返回','Reset card count unavailable');
    if (expiries && expiries.length) title += tr('\n到期 ','\nExpires: ')+expiries.map(function(at){return new Date(at*1000).toLocaleString(tr('zh-CN','en-US'));}).join(tr('、',', '));
    if (holder.title === title) return;
    holder.title = title;
    holder.setAttribute('aria-label',holder.title);
    holder.textContent = '';
    if (known) for (var i=0; i<value; i++) holder.appendChild(document.createElement('i'));
}
function renderQuotaDial(prefix,gauge,color,short) {
    cardPart(prefix,'left').textContent=short===null?'—':short;
    cardPart(prefix,'unit').textContent=short===null?'':'%';
    draw(gauge,color,short);
}
function renderQuotaReadings(data,prefix,gauge,color,now) {
    var values=QuotaDisplay.readings(data,now), short=values.dial, weekly=values.week;
    if (gauge.quotaGauge.value !== short)renderQuotaDial(prefix,gauge,color,short);
    var label=weekly===null?'—':weekly+'%';
    var battery=cardPart(prefix,'weekly');
    if(battery.textContent===label)return;
    battery.textContent=label;
    var fill=cardPart(prefix,'batteryFill');
    fill.style.height=(weekly || 0)+'%';
    if (weekly===null) fill.removeAttribute('data-quota-band');
    else fill.setAttribute('data-quota-band',weekly>=50?'green':weekly>=25?'yellow':'red');
}
function renderQuotaCard(data, prefix, gauge, color) {
    showAccounts(data,prefix);
    if(gauge.closest) {
        gauge.closest('.card').classList.toggle('weekly-only',!!data.weeklyOnly);
        gauge.closest('.dial').title=period(data.weeklyOnly?data.secondary:data.primary,tr('当前周期','Current period'))+tr('剩余',' left');
    }
    var now=Date.now();
    renderQuotaReadings(data,prefix,gauge,color,now);
    var status=cardPart(prefix,'status');
    status.textContent=QuotaDisplay.status(data);
    status.title=data.at?(data.cached?tr('上次记录','Last seen'):tr('读取于','Read at'))+' '+new Date(data.at).toLocaleString(tr('zh-CN','en-US')):status.textContent;
    if(english && data.planType && (data.ok || data.state==='ready' || data.state==='snapshot') && !data.cached && data.at)
        status.title=data.planType.toUpperCase()+' · '+(data.state==='snapshot'?'Pending':'Connected')+' · '+status.title;
    cardCountdown(prefix,data,now);
    updateAccountSnapshot(now);
}
function render(data) {
    latest=data;
    showResetCards(data.resetCardCount);
    el('longMetric').title=period(data.secondary,tr('长周期','Long term'))+tr('剩余',' left');
    renderQuotaCard(data,'',gauges[0],'#7eeaff');
    updateCountdown(Date.now());
}
function renderClaude(data) {
    if (data.state==='ready' && Date.now()-new Date(data.at).getTime()>300000) {
        data.state='snapshot';
        data.cached=true;
    }
    latestClaude = data;
    renderQuotaCard(data,'claude',gauges[1],'#ffbc94');
    updateClaude();
}
function updateClaude() {
    var data=latestClaude, now=Date.now();
    if (data.state==='ready' && now-new Date(data.at).getTime()>300000) {
        renderClaude(data);
        return;
    }
    cardCountdown('claude',data,now,gauges[1]);
    var expiries=data.resetCardExpiries && data.resetCardExpiries.filter(function(at){return at*1000>now;});
    showResetCards(expiries?expiries.length:data.resetCardCount,el('claudeResetCards'),expiries);
}
function renderGrok(data) {
    latestGrok=data;
    renderQuotaCard(data,'grok',gauges[3],'#e4edf2');
}
function renderAntigravity(data) {
    latestAntigravity=data;
    renderQuotaCard(data,'antigravity',gauges[2],'#fbbc05');
}
function checkState(state) {
    if(!english)return state;
    return {'可能泄露':'Possible leak','未检测到泄露':'No leak detected','检测中':'Checking','未检测到':'None','未确认':'Unknown',
        '检测失败':'Failed','未知':'Unknown','不支持':'Unsupported','未开启':'Off','已禁用':'Disabled'}[state] || state;
}
function showCheck(id, check, hasExit, pending) {
    var badge = el(id + 'State');
    var name = id === 'dns' ? 'DNS' : 'WebRTC';
    check = check || {};
    var label = pending ? tr('检测中','…') : tr('未取得结果','N/A');
    var tone = '';
    var dnsInChina = mainlandWarning && id === 'dns' && (/^cn$/i.test(check.regionCode) || check.note === '中国DNS');
    if (id === 'dns' && (dnsInChina || check.state === '可能泄露')) {
        label = tr('⚠ DNS 不安全','⚠ DNS risk');
        tone = 'danger';
    } else if (check.state === '可能泄露') {
        label = '⚠ ' + name + tr(' 可能泄露',' risk');
        tone = 'warning';
    } else if (check.state === '未检测到泄露' && hasExit && (id !== 'dns' || check.ip && check.regionCode)) {
        label = '✓ ' + name + tr(' 安全',' safe');
        tone = 'clear';
    } else if (check.state) {
        label = check.state === '未检测到泄露' ? tr('出口未确认','N/A') : checkState(check.state);
    }
    var brief=english && !tone?({Unknown:'?',Checking:'…',Failed:'Error',Disabled:'Off',Unsupported:'N/A'}[label] || label):label;
    badge.textContent = tone ? label : name + ' ' + brief;
    badge.title = dnsInChina ? tr('检测到中国大陆 DNS ','Mainland China DNS detected: ') + (check.ip || '') :
        (id === 'dns' ? 'DNS' : 'WebRTC UDP') + ' ' + (tone ? checkState(check.state) : label);
    badge.dataset.tone = tone;
}
function purityBands() {
    return [[15,'#166534',tr('极度纯净','Very clean')],[25,'#22c55e',tr('纯净','Clean')],[40,'#84cc16',tr('中性','Neutral')],
    [50,'#eab308',tr('轻度风险','Low risk')],[70,'#f97316',tr('中度风险','Moderate risk')],[100,'#dc2626',tr('极度风险','Extreme risk')]];
}
function environmentBands() {
    return [[30,'#52a447',tr('低风险','Low risk')],[60,'#dfa143',tr('中等风险','Medium risk')],[100,'#d94343',tr('高风险','High risk')]];
}
function mixHex(a, weight, b) {
    var r1=parseInt(a.slice(1,3),16), g1=parseInt(a.slice(3,5),16), b1=parseInt(a.slice(5,7),16);
    var r2=parseInt(b.slice(1,3),16), g2=parseInt(b.slice(3,5),16), b2=parseInt(b.slice(5,7),16);
    var r=Math.round(r1*weight+r2*(1-weight));
    var g=Math.round(g1*weight+g2*(1-weight));
    var bl=Math.round(b1*weight+b2*(1-weight));
    return 'rgb('+r+','+g+','+bl+')';
}
function applyNetworkScoreStyle(badge) {
    if (!badge) return;
    var info = badge.quotaScore;
    if (!info) {
        badge.style.background = '';
        badge.style.borderColor = '';
        badge.style.color = '';
        return;
    }
    var theme = document.documentElement.getAttribute('data-theme');
    var pct = info.score + '%';
    if (theme === 'brutal') {
        badge.style.color = '#111111';
        badge.style.borderColor = '#111111';
        badge.style.background = 'linear-gradient(90deg, #ffe14d 0%, #ffe14d ' + pct + ', #f5f2e6 ' + pct + ')';
    } else if (theme === 'light') {
        var chL = mixHex(info.color, 0.29, '#ffffff');
        var trL = mixHex(info.color, 0.07, '#ffffff');
        badge.style.color = mixHex(info.color, 0.29, '#13251e');
        badge.style.borderColor = mixHex(info.color, 0.42, '#ffffff');
        badge.style.background = 'linear-gradient(90deg, ' + chL + ' 0%, ' + chL + ' ' + pct + ', ' + trL + ' ' + pct + ')';
    } else {
        var chD = mixHex(info.color, 0.42, '#17201e');
        var trD = mixHex(info.color, 0.07, '#17201e');
        badge.style.color = '#ffffff';
        badge.style.borderColor = mixHex(info.color, 0.63, '#435049');
        badge.style.background = 'linear-gradient(90deg, ' + chD + ' 0%, ' + chD + ' ' + pct + ', ' + trD + ' ' + pct + ')';
    }
}
function refreshNetworkScoreStyles() {
    applyNetworkScoreStyle(el('purityScore'));
    applyNetworkScoreStyle(el('environmentScore'));
}
function showNetworkScore(id, score, unit, bands, unavailable) {
    var badge = el(id);
    var band;
    if(finiteNumber(score) && Math.floor(score)===score && score>=0) {
        for(var i=0;i<bands.length;i++) {
            if(score<=bands[i][0]) { band=bands[i]; break; }
        }
    }
    var display = band ? score + unit : '—';
    badge.querySelector('b').textContent = display;
    if(band)badge.setAttribute('data-scored','');
    else badge.removeAttribute('data-scored');
    badge.quotaScore = band ? { score: score, color: band[1] } : null;
    applyNetworkScoreStyle(badge);
    badge.title = badge.dataset.label + ' · ' + (band ? display + ' · ' + band[2] : unavailable);
    badge.setAttribute('aria-label',badge.title);
}
var latestNetwork, latestScores, latestForecast;
function renderNetworkScores(message) {
    latestScores=message;
    if (el('networkScores').hidden) return;
    var unavailable = message.state === 'checking' ? tr('检测中','…') : message.state === 'offline' ? tr('电脑离线','PC offline') : tr('暂未取得评分','Score unavailable');
    var purityUnavailable = {noExit:tr('出口 IP 未确认','Exit IP unverified'),differentExit:tr('IPPure 与左侧出口 IP 不同','IPPure detected a different IP')}[message.purityState] || unavailable;
    showNetworkScore('purityScore',message.purity,'%',purityBands(),purityUnavailable);
    showNetworkScore('environmentScore',message.environment,'/100',environmentBands(),unavailable);
}
var observedExit = '';
var networkRevision = 0;
var fullCheckRunning = false;
var readingExit = false;
function showConnection(state) {
    if (networkDisabled) return;
    if (!navigator.onLine) state = 'offline';
    var icon = el('networkIcon');
    icon.dataset.state = state;
    icon.title = {checking:tr('正在确认网络连接','Checking connection'), online:tr('网络已连接','Connected'), uncertain:tr('暂时无法确认外网连接','Cannot verify internet access'), offline:tr('网络已断开','Offline')}[state];
    icon.setAttribute('aria-label',icon.title);
}
function renderNetwork(message) {
    if (networkDisabled) return;
    var r = message.result || {};
    var pending = message.state === 'checking';
    fullCheckRunning = pending;
    if (pending || message.state === 'offline') renderNetworkScores(message);
    networkRevision++;
    if (r.ip) observedExit = r.ip.toLowerCase();
    if (!pending) showConnection(message.state === 'offline' ? 'offline' : r.ip ? 'online' : 'uncertain');
    latestNetwork=message;
    paintNetwork(r,pending,message.state);
}
function paintNetwork(r,pending,state) {
    var country = r.country || '';
    if (english && /^[a-z]{2}$/i.test(r.regionCode || '')) {
        country=r.regionCode.toUpperCase();
    } else if (english && /^(US|美国|United States( of America)?)$/i.test(country)) {
        country='US';
    } else if (typeof Intl !== 'undefined' && Intl.DisplayNames && /^[a-z]{2}$/i.test(r.regionCode || '')) {
        country = new Intl.DisplayNames('zh-CN',{type:'region'}).of(r.regionCode.toUpperCase());
    }
    var mainland = mainlandWarning && r.ip && /^(CN|China|Mainland China|中国|中国大陆)$/i.test(r.regionCode || country);
    var origin = el('country').parentElement;
    if (pending && origin.classList.contains('mainland')) {
        el('geo').textContent = tr('上次检测为中国大陆出口，正在复查…','Rechecking mainland China exit…');
    } else {
        origin.classList.toggle('mainland', !!mainland);
        el('country').textContent = mainland ? tr('⚠ 中国大陆出口','⚠ CN') : country;
        el('address').textContent = r.ip || '—';
        el('address').classList.toggle('ipv6', (r.ip || '').indexOf(':') !== -1);
        el('geo').textContent = r.geo || (pending ? tr('等待 Net.Coffee','Waiting for Net.Coffee') : state === 'offline' ? tr('电脑离线','PC offline') : tr('位置未返回','Location unavailable'));
    }
    if (!lanPanel) el('geo').title = el('geo').textContent;
    showCheck('dns',r.dns,!!r.ip,pending);
    showCheck('udp',r.udp,!!r.ip,pending);
}
var meteorPalettes={
    light:{
        codex:{tail:[8,138,170],glow:[32,198,228],core:[242,254,255]},
        claude:{tail:[192,86,48],glow:[240,136,96],core:[255,246,240]},
        antigravity:{tail:[196,122,6],glow:[245,178,36],core:[255,252,235]},
        grok:{tail:[74,104,120],glow:[122,160,180],core:[244,250,253]}
    },
    classic:{
        codex:{tail:[24,182,216],glow:[126,234,255],core:[255,255,255]},
        claude:{tail:[226,124,80],glow:[255,188,148],core:[255,248,242]},
        antigravity:{tail:[226,158,10],glow:[255,214,76],core:[255,253,238]},
        grok:{tail:[144,170,184],glow:[228,237,242],core:[255,255,255]}
    },
    brutal:{
        codex:{tail:[17,17,17],glow:[255,210,36],core:[255,248,200]},
        claude:{tail:[17,17,17],glow:[255,107,107],core:[255,240,240]},
        antigravity:{tail:[17,17,17],glow:[255,210,36],core:[255,248,200]},
        grok:{tail:[17,17,17],glow:[120,136,144],core:[245,248,250]}
    }
};
function meteorPhrase(value) {
    if (value===null) return '';
    if (value===0) return tr('歇一歇','Resting');
    return value<=30?tr('稳稳骑','Easy'):value<70?tr('匀速蹬','Steady'):tr('站起来蹬','Sprint');
}
function meteorCadence(value) {
    if (!value) return 0;
    return value<70 ? .28+2.15*Math.pow(value/100,1.55) : 2.05+(value-70)*.045;
}
// Keep the static rail intact. Animate only the small rider canvas on visible cards.
var riderMotion=window.matchMedia('(prefers-reduced-motion: reduce)');
var riderObserver=window.IntersectionObserver && new IntersectionObserver(function(entries){
    entries.forEach(function(entry){
        var rider=entry.target;
        rider.visible=entry.isIntersecting;
        if (rider.visible) startRider(rider);
    });
});
function startRider(rider) {
    if (rider.running || !rider.visible || !rider.rate || riderMotion.matches) return;
    rider.running=true;
    var last=0;
    function frame(now) {
        if (!rider.visible || !rider.rate || riderMotion.matches) {
            rider.running=false;
            return;
        }
        if (now-last>=32) {
            if (riderObserver || rider.offsetWidth) {
                rider.angle=(rider.angle+Math.min(60,now-last)*.002*Math.PI*rider.rate)%(4*Math.PI);
                paintRider(rider);
            }
            last=now;
        }
        requestAnimationFrame(frame);
    }
    requestAnimationFrame(frame);
}
function positionRider(badge,value,width,tip,pal,theme) {
    var rider=badge.querySelector('.meteor-rider'), words=badge.querySelector('.meteor-words');
    if (rider.angle===undefined) {
        rider.angle=.45;
        rider.visible=!riderObserver;
        if (riderObserver) riderObserver.observe(rider);
    }
    rider.rate=meteorCadence(value);
    rider.hidden=value===null;
    words.textContent=meteorPhrase(value);
    if (value===null) return;
    var x=Math.max(0,Math.min(width-45,tip-39));
    rider.style.left=(x-65)+'px';
    // The sprint trail occupies the 65 pixels behind the rear wheel.
    words.style.left=(value>=70 ? x-65 : x+54)+'px';
    words.style.transform=value>=70?'translateX(-100%)':'';
    rider.value=value;
    rider.ink=getComputedStyle(badge).color;
    rider.suit=theme==='classic'?'rgb('+pal.core+')':rider.ink;
    rider.shine='rgb('+pal.glow+')';
    rider.core='rgb('+pal.core+')';
    paintRider(rider);
    startRider(rider);
}
var smokeShape=[[-.62,.08,.73],[0,-.42,.91],[.82,.03,.63],[.14,.23,.68]];
function paintRider(rider) {
    var g=rider.getContext('2d'), a=rider.angle, f=rider.value/100, speed=Math.pow(f,1.55);
    var tau=Math.PI*2, sin=Math.sin, cos=Math.cos;
    var agent=rider.ink, suit=rider.suit, shine=rider.shine, core=rider.core;
    g.setTransform(2,0,0,2,130,104);
    g.clearRect(-65,-52,110,52);
    g.lineCap='round';g.lineJoin='round';
    function path(color,width,pts,alpha){
        g.globalAlpha=alpha===undefined?1:alpha;g.strokeStyle=color;g.lineWidth=width;g.beginPath();
        g.moveTo(pts[0],pts[1]);
        for(var i=2;i<pts.length;i+=2)g.lineTo(pts[i],pts[i+1]);
        g.stroke();g.globalAlpha=1;
    }
    function dot(color,x,y,r){
        g.fillStyle=color;g.beginPath();g.arc(x,y,r,0,tau);g.fill();
    }
    var sprint=f>=.7?1:0, effort=Math.max(0,(f-.7)/.3);
    var pump=cos(2*a)*(.2+.28*f+sprint*(.77+.52*effort))*(f?1:0);
    var sway=sin(a)*sprint*(.9+.7*effort);
    var hx=17+5.6*sprint+sway, hy=-20.7-4.45*sprint-pump*.65;
    var sx=23+3.2*f+5.6*sprint+sway, sy=-29+2.5*f-5.4*sprint-pump;
    if(sprint){
        g.save();
        for(var j=0;j<5;j++){
            var u=(a/(tau*2)+j/5)%1, curl=sin(j*3.8+u*5.2);
            var px=4-u*(36+13*effort),py=-2-u*u*(14+9*effort)+u*curl*4;
            var r=(2+u*8)*(.74+.36*effort);
            g.globalAlpha=(1-u)*(.57+.31*effort);
            g.fillStyle=shine;g.beginPath();
            for(var k=0;k<smokeShape.length;k++){
                var ox=smokeShape[k][0], oy=smokeShape[k][1], s=smokeShape[k][2];
                g.moveTo(px+(ox+s)*r,py+oy*r);
                g.arc(px+ox*r,py+oy*r,s*r,0,tau);
            }
            g.fill();
            g.globalAlpha*=.88;
            g.beginPath();
            g.arc(px,py-.41*r,.76*r,3.16,5.48);
            g.strokeStyle=core;g.lineWidth=1.3;g.stroke();
            g.beginPath();g.arc(px-.62*r,py+.08*r,.72*r,1.85,4.05);
            g.strokeStyle=agent;g.lineWidth=1;g.stroke();
        }
        for(var j=0;j<5;j++){
            var u=(a/tau+j*.2)%1;
            var px=6-u*(22+4*j),py=-1-(5+j*1.5)*sin(u*2.8);
            path(j%2?shine:agent,1.3,[px,py,px+2+3*u,py+1],1-u);
        }
        g.restore();
    }
    if(f>.38){
        for(var j=0;j<3;j++){
            var phase=(a/tau+j*.36)%1, back=7-phase*26, y=-9-6*j-5*sprint;
            path(j===1?agent:shine,1.35,[back-7-8*speed,y,back,y],sin(phase*Math.PI)*(.14+.52*sprint));
        }
    }
    for(var cx=9;cx<=35;cx+=26){
        g.beginPath();g.arc(cx,-8,7.65,0,tau);g.lineWidth=1.8;g.strokeStyle=suit;g.stroke();
        for(var j=0;j<3;j++){
            var angle=a*1.5+j*tau/3;
            path(agent,.8,[cx,-8,cx+cos(angle)*6.8,-8+sin(angle)*6.8],.29);
        }
        g.beginPath();g.arc(cx,-8,5.9,a*1.5,a*1.5+1.3);g.lineWidth=1;g.strokeStyle=shine;g.stroke();
        dot(agent,cx,-8,1.4);
    }
    // Bend each knee toward the front wheel while the pedals stay opposite.
    function leg(angle,far){
        var fx=21+cos(angle)*4.35,fy=-8+sin(angle)*4.35;
        var dx=fx-hx,dy=fy-hy,d=Math.sqrt(dx*dx+dy*dy);
        var offset=Math.sqrt(Math.max(0,Math.pow(9.65+1.35*sprint,2)-d*d/4))/d;
        var kx=(hx+fx)/2+dy*offset,ky=(hy+fy)/2-dx*offset;
        path(far?agent:suit,far?2.15:2.75,[hx,hy,kx,ky,fx,fy],far ? .65 : 1);
        path(far?agent:suit,2,[fx-1.1,fy,fx+2.3,fy+.25]);
    }
    leg(a+Math.PI,true);
    path(shine,1.9,[9,-8,17.6,-17.5,30.6,-18.4,21,-8,9,-8]);
    path(agent,1.8,[16.7,-20,21,-8,30.6,-18.4]);
    path(agent,1.9,[35,-8,30,-20.2,34.5,-20.2,35.3,-18.3]);
    path(suit,1.9,[13.8,-20,19,-20]);
    dot(agent,21,-8,2.1);dot(core,21,-8,1);
    path(agent,1.3,[21-4.35*cos(a),-8-4.35*sin(a),21+4.35*cos(a),-8+4.35*sin(a)]);
    path(suit,2.35,[sx,sy,sx+2.5-3.3*sprint,sy+5.2+.65*sprint,34,-20.4]);
    path(agent,5.4,[hx,hy,sx,sy]);
    path(shine,1.8,[hx-1,hy-1.9,sx-1,sy-1.4]);
    path(suit,2.5,[sx,sy,sx+2.1,sy-2.1]);
    var headX=sx+2.9, headY=sy-4.9;
    dot(suit,headX,headY,3.55);
    g.beginPath();g.arc(headX-.25,headY,4,Math.PI-.25,2*Math.PI-.16);
    g.lineTo(headX+4.9,headY-.55);g.fillStyle=shine;g.fill();
    path(core,1.1,[headX+.8,headY-.1,headX+3.6,headY-.35]);
    leg(a,false);
}
function drawMeteorRail(canvas, value, agent) {
    if (!canvas) return;
    canvas.meteorState={value:value,agent:agent};
    var theme=document.documentElement.getAttribute('data-theme');
    // Hidden pages have no layout yet. Both pages use the same two-column grid.
    var w=canvas.clientWidth || (theme==='brutal'?(lanPanel?370:368):372), h=32, k=2;
    canvas.width=w*k; canvas.height=h*k;
    var g=canvas.getContext('2d');
    g.scale(k,k);
    g.clearRect(0,0,w,h);
    var set=meteorPalettes[theme==='light'?'light':theme==='brutal'?'brutal':'classic'];
    var pal=set[agent] || set.codex;
    var railEnd=w-8;
    var xHead=Math.max(18, railEnd*(Math.min(100,value)/100));
    var yc=h/2, noseLen=7.5;
    positionRider(canvas.parentNode,value,w,xHead+noseLen,pal,theme);
    if (value===null || value<=0) return;
    function rgba(c,a){return 'rgba('+c[0]+','+c[1]+','+c[2]+','+a+')';}
    function buildPath(x0, xh, maxHalf, nose, tailPow) {
        g.beginPath();
        g.moveTo(x0, yc);
        var segs=28, i, u, x, hw;
        for (i=1;i<=segs;i++) {
            u=i/segs; x=x0+(xh-x0)*u; hw=0.25+maxHalf*Math.pow(u,tailPow);
            g.lineTo(x, yc-hw);
        }
        g.quadraticCurveTo(xh+nose*0.65, yc-maxHalf*0.62, xh+nose, yc);
        g.quadraticCurveTo(xh+nose*0.65, yc+maxHalf*0.62, xh, yc+maxHalf);
        for (i=segs-1;i>=1;i--) {
            u=i/segs; x=x0+(xh-x0)*u; hw=0.25+maxHalf*Math.pow(u,tailPow);
            g.lineTo(x, yc+hw);
        }
        g.closePath();
    }
    g.save();
    // 1. Soft atmospheric optical bloom
    g.shadowColor=rgba(pal.glow, theme==='light'?0.55:0.75);
    g.shadowBlur=theme==='light'?6:9;
    var gradOuter=g.createLinearGradient(0,yc,xHead+noseLen,yc);
    gradOuter.addColorStop(0,rgba(pal.tail,0));
    gradOuter.addColorStop(0.45,rgba(pal.tail,0.22));
    gradOuter.addColorStop(0.85,rgba(pal.glow,0.58));
    gradOuter.addColorStop(1,rgba(pal.glow,0.28));
    buildPath(0, xHead, 4.4, noseLen+1.5, 1.75);
    g.fillStyle=gradOuter;
    g.fill();

    // 2. Main silky aerodynamic comet streak
    g.shadowBlur=theme==='light'?2.5:4;
    var gradBody=g.createLinearGradient(0,yc,xHead+noseLen,yc);
    gradBody.addColorStop(0,rgba(pal.tail,0));
    gradBody.addColorStop(0.35,rgba(pal.tail,0.38));
    gradBody.addColorStop(0.78,rgba(pal.tail,0.92));
    gradBody.addColorStop(0.95,rgba(pal.glow,0.98));
    gradBody.addColorStop(1,rgba(pal.glow,0.55));
    buildPath(0, xHead, 2.8, noseLen, 1.85);
    g.fillStyle=gradBody;
    g.fill();

    // 3. Luminous liquid-light silk core inside leading half
    g.shadowBlur=1.5;
    var coreStart=Math.max(0, xHead*0.32);
    var gradCore=g.createLinearGradient(coreStart,yc,xHead+noseLen*0.7,yc);
    gradCore.addColorStop(0,rgba(pal.core,0));
    gradCore.addColorStop(0.55,rgba(pal.core,0.72));
    gradCore.addColorStop(0.92,rgba(pal.core,0.98));
    gradCore.addColorStop(1,rgba(pal.core,0.45));
    buildPath(coreStart, xHead, 1.45, noseLen*0.72, 1.65);
    g.fillStyle=gradCore;
    g.fill();
    g.restore();
}
function redrawMeteorForecasts() {
    var rails=document.querySelectorAll('.meteor-canvas');
    for (var i=0;i<rails.length;i++) {
        if (rails[i].meteorState) drawMeteorRail(rails[i],rails[i].meteorState.value,rails[i].meteorState.agent);
    }
}
if (riderMotion.addListener) riderMotion.addListener(redrawMeteorForecasts);
function renderResetForecast(data) {
    latestForecast=data;
    var codexBadge=el('codexResetProbability');
    if (!codexBadge) return;
    if (!data.forecasts) {
        renderForecastBadge(codexBadge,data,'codex');
        return;
    }
    defaultAgents.forEach(function(agent,index){
        var card=agentCards[index];
        var badge=card.querySelector('.reset-probability');
        if (!badge) {
            badge=codexBadge.cloneNode(true);
            badge.removeAttribute('id');
            card.appendChild(badge);
        }
        renderForecastBadge(badge,data.forecasts[agent] || {},agent);
    });
}
function resetPressMarkup(agent) {
    var uid=(agent||'codex').replace(/[^a-z0-9]/gi,'');
    return '<svg viewBox="0 0 68 58" aria-hidden="true">'
        +'<defs>'
        +'<radialGradient id="rpDome-'+uid+'" cx="38%" cy="32%" r="65%">'
        +'<stop offset="0%" stop-color="#ff7a7a"/><stop offset="52%" stop-color="#ec3636"/><stop offset="100%" stop-color="#c41c1c"/>'
        +'</radialGradient>'
        +'<linearGradient id="rpCyl-'+uid+'" x1="0" y1="0" x2="1" y2="0">'
        +'<stop offset="0%" stop-color="#961515"/><stop offset="35%" stop-color="#c92323"/><stop offset="75%" stop-color="#b51b1b"/><stop offset="100%" stop-color="#871111"/>'
        +'</linearGradient>'
        +'</defs>'
        +'<ellipse class="q-ripple q-anim" cx="34" cy="40" rx="22" ry="9" fill="none" stroke-width="2.2"/>'
        +'<g class="q-base q-anim">'
        +'<rect x="6" y="45" width="56" height="12.5" rx="6" fill="rgba(15,35,45,.16)"/>'
        +'<path class="q-base-side" d="M9 43 L59 43 L62 49.5 C62.5 51.5,60.8 53.5,58.2 53.5 L9.8 53.5 C7.2 53.5,5.5 51.5,6 49.5 Z" stroke-width="1.8" stroke-linejoin="round"/>'
        +'<path class="q-base-top" d="M12.5 34.5 L55.5 34.5 C57.6 34.5,59.3 36,59.8 38 L61.6 44.5 C62.2 46.8,60.4 48.8,57.8 48.8 L10.2 48.8 C7.6 48.8,5.8 46.8,6.4 44.5 L8.2 38 C8.7 36,10.4 34.5,12.5 34.5 Z" stroke-width="1.8" stroke-linejoin="round"/>'
        +'<circle class="q-rivet" cx="12.5" cy="38.2" r="1.35"/><circle class="q-rivet" cx="55.5" cy="38.2" r="1.35"/>'
        +'<circle class="q-rivet" cx="11.2" cy="45.4" r="1.45"/><circle class="q-rivet" cx="56.8" cy="45.4" r="1.45"/>'
        +'<ellipse class="q-socket" cx="34" cy="41.5" rx="20.5" ry="7.4" stroke-width="1.3"/>'
        +'</g>'
        +'<g class="q-cap q-anim">'
        +'<path class="q-cap-part" d="M16 34 L16 40.5 A18 6.8 0 0 0 52 40.5 L52 34 Z" fill="url(#rpCyl-'+uid+')" stroke-width="1.8" stroke-linejoin="round"/>'
        +'<ellipse class="q-cap-part" cx="34" cy="34" rx="18" ry="8.4" fill="url(#rpDome-'+uid+')" stroke-width="1.8"/>'
        +'<path d="M21.5 31.2 C24.5 28.6,30.5 27.8,35 28.3" fill="none" stroke="#ffffff" stroke-width="2" stroke-linecap="round" opacity=".72"/>'
        +'<circle cx="19.8" cy="33" r="1" fill="#ffffff" opacity=".7"/>'
        +'<text x="34" y="37" text-anchor="middle" font-family="Segoe UI,Arial,sans-serif" font-size="8.2" font-weight="900" letter-spacing=".3" fill="#ffffff" style="paint-order:stroke;stroke:rgba(130,15,15,.55);stroke-width:1.1px">RESET</text>'
        +'</g>'
        +'<g class="q-burst q-anim" stroke-linecap="round">'
        +'<line class="q-burst-a" x1="20" y1="23" x2="14.5" y2="18.5" stroke-width="2"/>'
        +'<line class="q-burst-b" x1="28.5" y1="19.5" x2="27" y2="13.5" stroke-width="2"/>'
        +'<line class="q-burst-b" x1="15.5" y1="30" x2="10" y2="29" stroke-width="1.8"/>'
        +'<circle class="q-burst-dot" cx="13.5" cy="23.5" r="1.35"/>'
        +'</g>'
        +'<g class="q-whoosh q-anim" fill="none" stroke="currentColor" stroke-width="1.4" stroke-linecap="round" opacity=".65">'
        +'<path d="M51 3.5 C56 3.8,60.5 6,63.5 9.5"/><path d="M54.5 1.2 C59 1.6,62.5 3.4,65 6.5" stroke-dasharray="2.5 2.5"/>'
        +'</g>'
        +'<g transform="translate(-7,-1) rotate(-8 56 18)"><g class="q-hand q-anim">'
        +'<path class="q-cuff" d="M63.5 10.5 L71.5 7.4 C73.2 6.7,75 7.6,75.7 9.3 L77.6 14.3 C78.3 16,77.4 17.8,75.7 18.5 L67.7 21.8 Z" stroke-width="1.75" stroke-linejoin="round"/>'
        +'<path d="M65 12.1 L67.4 18.2" stroke="#ffffff" stroke-width="1.8" stroke-linecap="round" opacity=".65"/>'
        +'<path class="q-glove" d="M64.2 12.6 C58.8 11.8,52.5 13.8,48.8 17.6 L38.2 26.2 C36.2 27.8,36.6 30.6,38.8 31.2 C40.4 31.6,42 31,43.5 29.8 L50.4 24.4 C50.8 26.8,52.8 28.2,55.2 27.6 C56.8 28.8,59.4 28.4,60.8 27 C63.1 27.3,65.5 26,66.7 23.8 L68.4 20.4 Z" stroke-width="1.8" stroke-linejoin="round"/>'
        +'<path class="q-glove-shade" d="M50.8 23.8 C52 26.2,54.6 27,57.2 26.5 C59.8 27.4,63.4 25.8,65.8 22.4" fill="none" stroke-width="2" stroke-linecap="round"/>'
        +'<path class="q-ink" d="M53.6 22.8 C54.4 24.3,55.1 25.5,55.5 26.7" fill="none" stroke-width="1.35" stroke-linecap="round"/>'
        +'<path class="q-ink" d="M57.6 21.6 C58.5 23,59.2 24.2,59.7 25.5" fill="none" stroke-width="1.35" stroke-linecap="round"/>'
        +'<path class="q-glove" d="M51.4 15.6 C48.9 13.6,45.3 14.2,44.8 16.7 C44.3 18.7,46.6 20.1,49.2 19.6" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"/>'
        +'<ellipse cx="57.8" cy="16" rx="2.4" ry="1.1" transform="rotate(-18 57.8 16)" fill="#ffffff" opacity=".85"/>'
        +'</g></g></svg>';
}
function resetPressPeriod(value) {
    if (!finiteNumber(value) || value<=0) return 0;
    var clamped=Math.max(1,Math.min(100,value));
    return +(2+4*(1-clamped/100)).toFixed(2);
}
function updateResetPress(badge, value, agent) {
    var press=badge.querySelector('.reset-press');
    if (!press) return;
    if (value===null) {
        press.hidden=true;
        return;
    }
    if (press.dataset.agent!==agent) {
        press.dataset.agent=agent;
        press.innerHTML=resetPressMarkup(agent);
    }
    press.hidden=false;
    var period=resetPressPeriod(value);
    var anims=press.querySelectorAll('.q-anim');
    if (!period) {
        press.setAttribute('data-idle','true');
        for (var i=0;i<anims.length;i++) {
            anims[i].style.animationDuration='';
            anims[i].style.webkitAnimationDuration='';
        }
        return;
    }
    press.setAttribute('data-idle','false');
    var dur=period+'s';
    for (var j=0;j<anims.length;j++) {
        anims[j].style.animationDuration=dur;
        anims[j].style.webkitAnimationDuration=dur;
    }
}
function renderForecastBadge(badge, data, agent) {
    var value=data.probability;
    if (!finiteNumber(value) || value<0 || value>100) value=null;
    var label=value===null?'—':value+'%';
    badge.querySelector('b').textContent=label;
    badge.setAttribute('data-stale',value!==null && data.stale===true?'true':'false');
    var description=tr('未来 24 小时提前重置概率 ','Early reset chance in 24h: ')+(value===null?tr('暂无数据','No data'):label)+' · UsageReset';
    if (agent==='grok') description+=tr(' · Grok Build 预测',' · Grok Build forecast');
    if (value!==null && data.at) description+=tr(' · 读取于 ',' · Read at ')+new Date(data.at).toLocaleString(tr('zh-CN','en-US'));
    if (value!==null && data.stale) description+=tr(' · 刷新失败，显示上次数据',' · Refresh failed, showing cached data');
    badge.title=description;
    badge.setAttribute('aria-label',description);
    badge.hidden=false;
    badge.parentNode.classList.add('has-forecast');
    updateResetPress(badge,value,agent);
    drawMeteorRail(badge.querySelector('.meteor-canvas'),value,agent);
}
function refreshLanguage() {
    clock();
    if(latest)render(latest);
    if(latestClaude)renderClaude(latestClaude);
    if(latestAntigravity)renderAntigravity(latestAntigravity);
    if(latestGrok)renderGrok(latestGrok);
    if(latestForecast)renderResetForecast(latestForecast);
    if(latestNetwork)paintNetwork(latestNetwork.result || {}, latestNetwork.state==='checking', latestNetwork.state);
    if(latestScores)renderNetworkScores(latestScores);
    showConnection(el('networkIcon').dataset.state || 'checking');
}
if (webview) webview.addEventListener('message',function(e){
    if(e.data.type === 'network') renderNetwork(e.data);
    else if (e.data.type === 'networkScores') {
        if (navigator.onLine) renderNetworkScores(e.data);
    }
    else if (e.data.type === 'resetForecast') renderResetForecast(e.data);
    else if (e.data.type === 'claude') renderClaude(e.data);
    else if (e.data.type === 'antigravity') renderAntigravity(e.data);
    else if (e.data.type === 'grok') renderGrok(e.data);
    else if (e.data.type === 'agentActivity') rememberAgent(e.data.agent);
    else if (e.data.type === 'codex') render(e.data);
});
showConnection('checking');
if (!lanPanel) {
    arrangeAgentCards();
    if (webview) {
        if (!networkDisabled) renderResetForecast({forecasts:{}});
        var orbToggle=el('showOrb');
        orbToggle.hidden=false;
        orbToggle.onclick=function(){webview.postMessage('showOrb:'+agentOrder[0]);};
        el('close').onclick=function(){webview.postMessage('close');};
        webview.postMessage('ready');
    }
}
if (!lanPanel && !networkDisabled) {
    setInterval(watchExit,30000);
    addEventListener('online',function(){ networkRevision++; showConnection('checking'); watchExit(); });
    addEventListener('offline',function(){ networkRevision++; showConnection('offline'); renderNetworkScores({state:'offline'}); });
}
setInterval(function(){if(latest)render(latest)},30000);
