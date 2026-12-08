function el(id){return document.getElementById(id);}
var webview=window.chrome && window.chrome.webview;
var lanPanel=document.body.classList.contains('lan-panel');
if (!lanPanel) el('networkScores').hidden=false;
function localTime(date){return ('0'+date.getHours()).slice(-2)+':'+('0'+date.getMinutes()).slice(-2);}
function resetTime(win, roundMinute){if(!win || !win.resetsAt)return '—';var seconds=roundMinute?Math.round(win.resetsAt/60)*60:win.resetsAt;var d=new Date(seconds*1000);return (d.toDateString()===new Date().toDateString()?'今天':(d.getMonth()+1)+'/'+d.getDate())+' '+localTime(d)}
var latest, latestClaude, latestAntigravity, latestGrok;
function longCountdown(win, now) {
    if (!win || !finiteNumber(win.resetsAt) || win.resetsAt <= 0) return '—';
    var seconds = win.resetsAt - now / 1000;
    if (seconds <= 0) return '等待额度更新';
    var hours = Math.floor(seconds / 3600);
    var days = Math.floor(hours / 24);
    var time = hours ? (hours % 24)+'小时' : Math.ceil(seconds / 60)+'分钟';
    return (days ? days+'天' : '')+time;
}
function shortCountdown(window, now, preferReset) {
    var reset = window && window.resetsAt;
    var seconds = reset - now / 1000;
    var label = '—';
    if (window && window.windowDurationMins === 300 && window.usedPercent === 0 && (!preferReset || !reset)) label = '5 小时';
    else if (finiteNumber(reset) && reset > 0) {
        if (seconds <= 0) label = '等待额度更新';
        else if (seconds < 60) label = '不到 1 分钟';
        else {
            var minutes = Math.ceil(seconds / 60);
            var hours = Math.floor(minutes / 60);
            label = hours ? hours + ' 小时 ' + (minutes % 60) + ' 分钟' : minutes + ' 分钟';
        }
    }
    return label;
}
function cardPart(prefix, name) {
    return el(prefix ? prefix+name.charAt(0).toUpperCase()+name.slice(1) : name);
}
function cardCountdown(prefix, data, now) {
    var later=cardPart(prefix,'later'), soon=cardPart(prefix,'soon');
    var longLabel=longCountdown(data && data.secondary,now), shortLabel=shortCountdown(data && data.primary,now,prefix==='claude');
    if (later.textContent !== longLabel) later.textContent=longLabel;
    if (soon.textContent !== shortLabel) soon.textContent=shortLabel;
}
function updateCountdown(now) {
    cardCountdown('',latest,now);
    if (latestAntigravity) cardCountdown('antigravity',latestAntigravity,now);
    if (latestGrok) cardCountdown('grok',latestGrok,now);
    if (latest && !el('otherAccount').hidden) {
        var snapshot = lanPanel ? latest.snapshot : accounts.find(function(a){return a.key !== latest.accountKey;});
        updateSnapshot(snapshot, now);
    }
}
function clock(){updateCountdown(Date.now());if(latestClaude)updateClaude();var d=new Date();el('clock').textContent=localTime(d);el('date').textContent=(d.getMonth()+1)+' 月 '+d.getDate()+' 日';}
function scale(){document.documentElement.style.setProperty('--scale',Math.min(innerWidth/1024,innerHeight/768));}
if (!lanPanel) {scale();addEventListener('resize',scale);}
clock();setInterval(clock,1000);
function draw(canvas,color,value){
canvas.quotaGauge={color:color,value:value};
var light=document.documentElement.getAttribute('data-theme')==='light';
if(light)color=getComputedStyle(canvas.parentNode).getPropertyValue('--accent').trim() || color;
var k=2,w=175,h=163;canvas.width=w*k;canvas.height=h*k;var g=canvas.getContext('2d');g.scale(k,k);var x=87.5,y=88,start=.76*Math.PI,sweep=1.48*Math.PI;
function arc(radius,begin,end,stroke,width){g.beginPath();g.arc(x,y,radius,begin,end);g.strokeStyle=stroke;g.lineWidth=width;g.stroke()}
arc(63,start,start+sweep,light?'#b9cad0':'#293434',7);if(value>0)arc(63,start,start+sweep*value/100,color,7);
for(var i=0;i<=48;i++){var a=start+sweep*i/48,r=i%4===0?72:75;g.beginPath();g.moveTo(x+Math.cos(a)*r,y+Math.sin(a)*r);g.lineTo(x+Math.cos(a)*79,y+Math.sin(a)*79);g.strokeStyle=i%4===0?color:light?'#8199a3':'#64706a';g.lineWidth=i%4===0?1.5:1;g.stroke()}
if(value!==null){var a=start+sweep*value/100;g.beginPath();g.arc(x+Math.cos(a)*63,y+Math.sin(a)*63,3.5,0,2*Math.PI);g.fillStyle='#f4ffff';g.fill()}}
var gauges=document.querySelectorAll('canvas');draw(gauges[0],'#7eeaff',null);draw(gauges[1],'#ffbc94',null);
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
    e.preventDefault();
    if (wheelLocked) return;
    switchPage(pageIndex===0?1:0);
    wheelLocked=true; setTimeout(function(){wheelLocked=false},600);
},{passive:false});
function finiteNumber(n){return typeof n === 'number' && isFinite(n);}
function remaining(w){return w&&finiteNumber(w.usedPercent)&&(!w.resetsAt||w.resetsAt*1000>Date.now())?Math.max(0,Math.min(100,100-w.usedPercent)):null}
function period(w,fallback){var m=w && w.windowDurationMins;if(!m)return fallback;if(m===10080)return '每周';return m%60===0?(m/60)+' 小时':m+' 分钟'}
var accountStore = 'quota.accounts.v1';
var backupKey = '';
var boxBinding = 'quota.box.key';
var boxKey = '';
var accounts = [];
if (!lanPanel) try {
    boxKey = localStorage.getItem(boxBinding) || '';
    var saved = JSON.parse(localStorage.getItem(accountStore));
    if (Array.isArray(saved)) accounts = saved.filter(function(a){return a && a.key;}).slice(0,2);
} catch (e) {}
function accountName(key) {
    if (key === backupKey) return 'backup';
    if (!boxKey && key) {
        boxKey = key;
        try { localStorage.setItem(boxBinding,key); } catch (e) {}
    }
    return key === boxKey ? 'BOX' : '';
}
function recordAccount(data) {
    if (!data.ok || !data.accountKey || !data.at) return;
    var current = accounts.find(function(a){return a.key === data.accountKey;});
    if (current && current.at === data.at) return;
    var other = accounts.find(function(a){return a.key !== data.accountKey;});
    var snapshot = {
        key:data.accountKey,
        at:data.at, primary:data.primary, secondary:data.secondary
    };
    accounts = other ? [snapshot, other] : [snapshot];
    try { localStorage.setItem(accountStore,JSON.stringify(accounts)); } catch (e) {}
}
function showAccounts(data) {
    if (lanPanel) {
        el('accountAlias').textContent = data.displayName || '';
        showSnapshot(data.snapshot, data.snapshot && data.snapshot.name);
        return;
    }
    recordAccount(data);
    var current = accounts.find(function(a){return a.key === data.accountKey;});
    el('accountAlias').textContent = current ? accountName(current.key) : '';
    var other = current && accounts.find(function(a){return a.key !== current.key;});
    if (current && webview) {
        var snapshot = other ? {name:accountName(other.key),at:other.at,primary:other.primary,secondary:other.secondary} : null;
        webview.postMessage('phoneAlias:'+current.key+':'+el('accountAlias').textContent+':'+JSON.stringify(snapshot));
    }
    showSnapshot(other, other && accountName(other.key));
}
function showSnapshot(other, name) {
    var panel = el('otherAccount');
    panel.hidden = !other;
    if (lanPanel) document.body.classList.toggle('has-snapshot', !!other);
    if (!other) return;
    var seen = new Date(other.at);
    el('snapshotName').textContent = name || '';
    var observed = (seen.toDateString() === new Date().toDateString() ? '' : (seen.getMonth()+1)+'/'+seen.getDate()+' ') + localTime(seen);
    el('snapshotShort').title = period(other.primary,'短期')+'剩余';
    el('snapshotLong').title = period(other.secondary,'长期')+'剩余';
    panel.title = '上次快照 '+observed+' · 短周期重置 '+resetTime(other.primary);
}
function updateSnapshot(snapshot, now) {
    var reset = snapshot.primary && snapshot.primary.resetsAt;
    var hasResetTime = finiteNumber(reset) && reset > 0;
    var resetReached = hasResetTime && now >= reset * 1000;
    var ids = ['snapshotShort', 'snapshotLong'];
    for (var i = 0; i < ids.length; i++) {
        var id = ids[i], win = i === 0 ? snapshot.primary : snapshot.secondary;
        var value = id === 'snapshotShort' && resetReached ? 100 : remaining(win);
        var label = value === null ? '—' : value+'%';
        var battery = el(id);
        var description = battery.title+' '+label;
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
    var label = '未知';
    if (hasResetTime) {
        var minutes = Math.ceil((reset*1000 - now)/60000);
        var hours = Math.floor(minutes/60);
        label = resetReached ? '已重置' :
            (hours ? hours+'小时' : '') + (minutes%60 || !hours ? minutes%60+'分' : '');
    }
    var countdown = el('snapshotReset');
    countdown.parentElement.classList.toggle('done', resetReached);
    if (countdown.textContent !== label) countdown.textContent = label;
}
function showResetCards(value, holder, expiries) {
    holder = holder || el('resetCards');
    var known = typeof value === 'number' && isFinite(value) && Math.floor(value) === value && value >= 0;
    var title = known ? '可用重置卡：'+value+' 张' : '重置卡数量未返回';
    if (expiries && expiries.length) title += '\n到期 '+expiries.map(function(at){return new Date(at*1000).toLocaleString('zh-CN');}).join('、');
    if (holder.title === title) return;
    holder.title = title;
    holder.setAttribute('aria-label',holder.title);
    holder.textContent = '';
    if (known) for (var i=0; i<value; i++) holder.appendChild(document.createElement('i'));
}
function renderQuotaCard(data, prefix, gauge, color) {
    var short=remaining(data.primary), weekly=remaining(data.secondary);
    if (data.weeklyOnly && weekly !== null) short=100;
    if (prefix && short !== null) short=Math.round(short);
    if (prefix && weekly !== null) weekly=Math.round(weekly);
    cardPart(prefix,'left').textContent=short===null?'—':short;
    cardPart(prefix,'unit').textContent=short===null?'':'%';
    cardPart(prefix,'weekly').textContent=weekly===null?'—':weekly+'%';
    var fill=cardPart(prefix,'batteryFill');
    fill.style.height=(weekly || 0)+'%';
    if (weekly===null) fill.removeAttribute('data-quota-band');
    else fill.setAttribute('data-quota-band',weekly>=50?'green':weekly>=25?'yellow':'red');
    cardPart(prefix,'later').title='长周期重置时间：'+resetTime(data.secondary,prefix==='claude');
    var plan=data.planType?data.planType.toUpperCase()+' · ':'';
    var states={offline:'电脑离线',syncing:'同步中',signedOut:'未连接',waiting:'未连接',error:'读取失败',openUsage:'请打开用量页',snapshot:plan+'待更新'};
    cardPart(prefix,'status').textContent=states[data.state] || (data.ok || data.state==='ready'?plan+'已连接':'待更新');
    cardCountdown(prefix,data,Date.now());
    draw(gauge,color,short);
}
function render(data) {
    latest=data;
    showResetCards(data.resetCardCount);
    showAccounts(data);
    el('shortDial').title=period(data.primary,'当前周期')+'剩余';
    el('longMetric').title=period(data.secondary,'长周期')+'剩余';
    renderQuotaCard(data,'',gauges[0],'#7eeaff');
    updateCountdown(Date.now());
}
function renderClaude(data) {
    latestClaude = data;
    renderQuotaCard(data,'claude',gauges[1],'#ffbc94');
    el('claudeStatus').title = data.at ? 'Claude 更新于 '+new Date(data.at).toLocaleString('zh-CN') : 'Claude 桌面客户端 → 设置 → 使用情况';
    el('claudeSoon').title = '5 小时重置时间：'+resetTime(data.primary,true);
    updateClaude();
}
function updateClaude() {
    var data=latestClaude, now=Date.now();
    var short=remaining(data.primary), weekly=remaining(data.secondary);
    if ((short===null && el('claudeLeft').textContent!=='—') || (weekly===null && el('claudeWeekly').textContent!=='—'))
        renderQuotaCard(data,'claude',gauges[1],'#ffbc94');
    else cardCountdown('claude',data,now);
    if (data.state==='ready' && now-new Date(data.at).getTime()>300000)
        el('claudeStatus').textContent=(data.planType?data.planType.toUpperCase()+' · ':'')+'待更新';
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
    el('antigravityStatus').title=data.at ? '读取于 '+new Date(data.at).toLocaleString('zh-CN') : '反重力客户端';
}
function showCheck(id, check, hasExit, pending) {
    var badge = el(id + 'State');
    var name = id === 'dns' ? 'DNS' : 'WebRTC';
    check = check || {};
    var label = pending ? '检测中' : '未取得结果';
    var tone = '';
    var dnsInChina = id === 'dns' && (/^cn$/i.test(check.regionCode) || check.note === '中国DNS');
    if (id === 'dns' && (dnsInChina || check.state === '可能泄露')) {
        label = '⚠ DNS 不安全';
        tone = 'danger';
    } else if (check.state === '可能泄露') {
        label = '⚠ ' + name + ' 可能泄露';
        tone = 'warning';
    } else if (check.state === '未检测到泄露' && hasExit && (id !== 'dns' || check.ip && check.regionCode)) {
        label = '✓ ' + name + ' 安全';
        tone = 'clear';
    } else if (check.state) {
        label = check.state === '未检测到泄露' ? '出口未确认' : check.state;
    }
    badge.textContent = tone ? label : name + ' ' + label;
    badge.title = dnsInChina ? '检测到中国大陆 DNS ' + (check.ip || '') :
        (id === 'dns' ? 'DNS' : 'WebRTC UDP') + ' ' + (tone ? check.state : label);
    badge.dataset.tone = tone;
}
var purityBands = [[15,'#166534','极度纯净'],[25,'#22c55e','纯净'],[40,'#84cc16','中性'],
    [50,'#eab308','轻度风险'],[70,'#f97316','中度风险'],[100,'#dc2626','极度风险']];
var environmentBands = [[30,'#52a447','低风险'],[60,'#dfa143','中等风险'],[100,'#d94343','高风险']];
function showNetworkScore(id, score, unit, bands, unavailable) {
    var badge = el(id);
    var band = Number.isInteger(score) && score >= 0 && bands.find(function(item){return score <= item[0];});
    var display = band ? score + unit : '—';
    badge.querySelector('b').textContent = display;
    badge.toggleAttribute('data-scored',!!band);
    if (band) {
        badge.style.setProperty('--level',score+'%');
        badge.style.setProperty('--band',band[1]);
    }
    badge.title = badge.dataset.label + ' · ' + (band ? display + ' · ' + band[2] : unavailable);
    badge.setAttribute('aria-label',badge.title);
}
function renderNetworkScores(message) {
    if (lanPanel) return;
    var unavailable = message.state === 'checking' ? '检测中' : message.state === 'offline' ? '电脑离线' : '暂未取得评分';
    var purityUnavailable = {noExit:'出口 IP 未确认',differentExit:'IPPure 与左侧出口 IP 不同'}[message.purityState] || unavailable;
    showNetworkScore('purityScore',message.purity,'%',purityBands,purityUnavailable);
    showNetworkScore('environmentScore',message.environment,'/100',environmentBands,unavailable);
}
var observedExit = '';
var networkRevision = 0;
var fullCheckRunning = false;
var readingExit = false;
function showConnection(state) {
    if (!navigator.onLine) state = 'offline';
    var icon = el('networkIcon');
    icon.dataset.state = state;
    icon.title = {checking:'正在确认网络连接', online:'网络已连接', uncertain:'暂时无法确认外网连接', offline:'网络已断开'}[state];
    icon.setAttribute('aria-label',icon.title);
}
function renderNetwork(message) {
    var r = message.result || {};
    var pending = message.state === 'checking';
    fullCheckRunning = pending;
    if (pending || message.state === 'offline') renderNetworkScores(message);
    networkRevision++;
    if (r.ip) observedExit = r.ip.toLowerCase();
    if (!pending) showConnection(message.state === 'offline' ? 'offline' : r.ip ? 'online' : 'uncertain');
    var country = r.country || '';
    if (typeof Intl !== 'undefined' && Intl.DisplayNames && /^[a-z]{2}$/i.test(r.regionCode || '')) {
        country = new Intl.DisplayNames('zh-CN',{type:'region'}).of(r.regionCode.toUpperCase());
    }
    var mainland = r.ip && /^(CN|China|Mainland China|中国|中国大陆)$/i.test(r.regionCode || country);
    var origin = el('country').parentElement;
    if (pending && origin.classList.contains('mainland')) {
        el('geo').textContent = '上次检测为中国大陆出口，正在复查…';
    } else {
        origin.classList.toggle('mainland', !!mainland);
        el('country').textContent = mainland ? '⚠ 中国大陆出口' : country;
        el('address').textContent = r.ip || '—';
        el('address').classList.toggle('ipv6', (r.ip || '').indexOf(':') !== -1);
        el('geo').textContent = r.geo || (pending ? '等待 Net.Coffee' : message.state === 'offline' ? '电脑离线' : '位置未返回');
    }
    if (!lanPanel) el('geo').title = el('geo').textContent;
    showCheck('dns',r.dns,!!r.ip,pending);
    showCheck('udp',r.udp,!!r.ip,pending);
}
function renderResetForecast(data) {
    var codexBadge=el('codexResetProbability');
    if (!codexBadge) return;
    if (!data.forecasts) {
        renderForecastBadge(codexBadge,data,'codex');
        return;
    }
    defaultAgents.forEach(function(agent,index){
        var battery=agentCards[index].querySelector('.battery-metric');
        var badge=battery.querySelector('.reset-probability');
        if (!badge) {
            badge=codexBadge.cloneNode(true);
            badge.removeAttribute('id');
            battery.appendChild(badge);
        }
        renderForecastBadge(badge,data.forecasts[agent] || {},agent);
    });
}
function renderForecastBadge(badge, data, agent) {
    var value=data.probability;
    if (!finiteNumber(value) || value<0 || value>100) value=null;
    var label=value===null?'—':value+'%';
    badge.querySelector('b').textContent=label;
    badge.style.setProperty('--probability',value===null?'0%':label);
    badge.setAttribute('data-stale',value!==null && data.stale===true?'true':'false');
    var description='未来 24 小时额外重置概率 '+(value===null?'暂无数据':label)+' · UsageReset';
    if (agent==='grok') description+=' · Grok Build 预测';
    if (value!==null && data.at) description+=' · 读取于 '+new Date(data.at).toLocaleString('zh-CN');
    if (value!==null && data.stale) description+=' · 刷新失败，显示上次数据';
    badge.title=description;
    badge.setAttribute('aria-label',description);
    badge.hidden=false;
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
    else render(e.data);
});
showConnection('checking');
if (!lanPanel) {
    arrangeAgentCards();
    if (webview) {
        renderResetForecast({});
        var orbToggle=el('showOrb');
        orbToggle.hidden=false;
        orbToggle.onclick=function(){webview.postMessage('showOrb:'+agentOrder[0]);};
        el('close').onclick=function(){webview.postMessage('close');};
        webview.postMessage('ready');
    }
    setInterval(watchExit,30000);
    addEventListener('online',function(){ networkRevision++; showConnection('checking'); watchExit(); });
    addEventListener('offline',function(){ networkRevision++; showConnection('offline'); renderNetworkScores({state:'offline'}); });
}
setInterval(function(){if(latest)render(latest)},30000);
