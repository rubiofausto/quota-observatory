var english=false;
function tr(zh,en) { return english?en:zh; }

var QuotaDisplay = (function () {
    function finite(n) { return typeof n === 'number' && isFinite(n); }
    function secondsToReset(win,now) {
        return win && finite(win.resetsAt) && win.resetsAt>0 ? win.resetsAt-now/1000 : null;
    }
    function estimatedReset(win,now) {
        if(!win || secondsToReset(win,now)!==null || !finite(win.estimatedResetsAt) || win.estimatedResetsAt<=0)return null;
        // Keep the five-hour deadline with the old reading until a new reading replaces it.
        return win.windowDurationMins===300 || win.estimatedResetsAt>now/1000 ? win.estimatedResetsAt : null;
    }
    function remaining(win,cached,now) {
        var seconds=secondsToReset(win,now);
        return win && finite(win.usedPercent) && (cached || seconds===null || seconds>0)
            ? Math.max(0,Math.min(100,100-win.usedPercent)) : null;
    }
    function awaitingReading(win,now) {
        if(!win || win.windowDurationMins!==300)return false;
        var seconds=secondsToReset(win,now);
        if(seconds!==null)return seconds<=0;
        var estimate=estimatedReset(win,now);
        return estimate!==null && estimate<=now/1000;
    }
    function shortRemaining(win,cached,now) {
        return awaitingReading(win,now)?100:remaining(win,cached,now);
    }
    function shortCountdown(win,cached,now,compact) {
        var estimate=estimatedReset(win,now);
        var seconds=estimate===null?secondsToReset(win,now):estimate-now/1000;
        if(seconds===null) {
            if(!cached && win && win.estimatedResetsAt===undefined && win.windowDurationMins===300 && win.usedPercent===0)
                return compact?'5h':tr('5 小时','5h');
            return '—';
        }
        if(seconds<=0)return win.windowDurationMins===300?tr('已重置','Reset'):tr('待更新','Pending');
        var prefix=cached && estimate===null?tr('约 ','~'):'';
        if(seconds<60)return prefix+(compact?'<1m':tr('不到 1 分钟','<1m'));
        var minutes=Math.ceil(seconds/60), hours=Math.floor(minutes/60);
        if(compact)return prefix+(hours?hours+'h':'')+(minutes%60 || !hours?minutes%60+'m':'');
        if(english)return prefix+(hours?hours+'h ':'')+(minutes%60)+'m';
        return prefix+(hours?hours+' 小时 ':'')+(minutes%60)+' 分钟';
    }
    function snapshotCountdown(win,now,compact) {
        if(secondsToReset(win,now)!==null)return shortCountdown(win,false,now,compact);
        if(win && win.usedPercent===0 && (win.windowDurationMins==null || win.windowDurationMins===300))
            return tr('未开始','Not yet');
        return tr('未知','Unknown');
    }
    function longCountdown(win,cached,now) {
        var estimate=estimatedReset(win,now);
        var seconds=estimate===null?secondsToReset(win,now):estimate-now/1000;
        if(seconds===null)return win && win.resetLabel || '—';
        if(seconds<=0)return tr('待更新','Pending');
        var hours=Math.floor(seconds/3600),days=Math.floor(hours/24);
        if(english)return (cached && estimate===null?'~':'')+(days?days+'d ':'')+(hours?(hours%24)+'h':Math.ceil(seconds/60)+'m');
        var time=hours?(hours%24)+'小时':Math.ceil(seconds/60)+'分钟';
        return (cached && estimate===null?'约 ':'')+(days?days+'天':'')+time;
    }
    var tip, activeIcon, hideTimer;
    function hideTip() {
        clearTimeout(hideTimer);
        if(tip)tip.hidden=true;
        activeIcon=null;
    }
    function showTip() {
        if(!tip) {
            tip=document.createElement('div');
            tip.setAttribute('role','tooltip');
            tip.style.cssText='position:fixed;z-index:9999;pointer-events:none;padding:5px 10px;border-radius:5px;background:#283940;color:white;font:14px/1.35 "Microsoft YaHei UI",sans-serif';
            document.body.appendChild(tip);
            window.addEventListener('resize',hideTip);
            document.addEventListener('keydown',function(e){if(e.key==='Escape')hideTip();});
        }
        clearTimeout(hideTimer);
        tip.textContent=tr('预估','Estimated');
        activeIcon=this;
        var box=this.getBoundingClientRect();
        tip.hidden=false;
        tip.style.left=Math.max(4,Math.min(innerWidth-tip.offsetWidth-4,(box.left+box.right-tip.offsetWidth)/2))+'px';
        tip.style.top=(box.bottom+tip.offsetHeight+6<innerHeight?box.bottom+5:box.top-tip.offsetHeight-5)+'px';
    }
    function estimateIcon() {
        var icon=document.createElementNS('http://www.w3.org/2000/svg','svg');
        icon.setAttribute('viewBox','0 0 20 20');
        icon.setAttribute('class','estimate-icon');
        icon.setAttribute('role','button');
        icon.setAttribute('aria-label',tr('预估','Estimated'));
        icon.setAttribute('tabindex','0');
        icon.setAttribute('title','');
        icon.innerHTML='<circle cx="10" cy="10" r="8.5" fill="none" stroke="currentColor" stroke-width="1.7"/><path d="M10 5.7v5.2M10 14v.2" stroke="currentColor" stroke-width="2" stroke-linecap="round"/>';
        icon.onmouseenter=icon.onfocus=showTip;
        icon.onmouseleave=icon.onblur=hideTip;
        icon.onclick=function(){showTip.call(icon);hideTimer=setTimeout(hideTip,1800);};
        icon.onkeydown=function(e){
            if(e.key==='Enter' || e.key===' '){e.preventDefault();showTip.call(icon);}
        };
        return icon;
    }
    function setCountdown(node,label,win,now) {
        var marked=estimatedReset(win,now)!==null || awaitingReading(win,now);
        var icon=node.estimateIcon, dial=node.ownerSVGElement;
        if(node.textContent===label && !!icon===marked){
            if(icon && icon.getAttribute && icon.getAttribute('aria-label')!==tr('预估','Estimated'))
                icon.setAttribute('aria-label',tr('预估','Estimated'));
            return;
        }
        if(icon && icon===activeIcon)hideTip();
        if(icon && dial)dial.removeChild(icon);
        node.textContent=label;
        node.estimateIcon=null;
        // Replace the snapshot clock/check instead of showing two icons.
        var previous=node.previousElementSibling;
        if(!dial && previous && previous.localName==='svg')previous.style.display=marked?'none':'';
        if(dial)node.setAttribute('x',marked?'99':'90');
        if(!marked)return;
        icon=node.estimateIcon=estimateIcon();
        if(dial) {
            // The phone countdown is SVG text, so its icon sits alongside it.
            icon.setAttribute('x',81-node.getComputedTextLength()/2);
            icon.setAttribute('y','121');
            icon.setAttribute('width','15');
            icon.setAttribute('height','15');
            dial.appendChild(icon);
        } else node.insertBefore(icon,node.firstChild);
    }
    function recordTime(at,now) {
        var d=new Date(at);
        if(!at || isNaN(d.getTime()))return '';
        function pad(x){return ('0'+x).slice(-2);}
        return tr('上次 ','Last ')+(d.toDateString()===new Date(now).toDateString()?pad(d.getHours())+':'+pad(d.getMinutes()):(d.getMonth()+1)+'/'+d.getDate());
    }
    function readings(data,now) {
        var week=remaining(data.secondary,data.cached,now);
        var dial=data.weeklyOnly?week:shortRemaining(data.primary,data.cached,now);
        return {dial:dial===null?null:Math.round(dial),week:week===null?null:Math.round(week)};
    }
    function status(data) {
        if(data.state==='offline')return tr('电脑离线','PC offline');
        if(data.cached) {
            if(data.state==='waiting')return tr('未连接 · 缓存','Off · Cached');
            if(data.state==='error')return tr('读取失败 · 缓存','Error · Cached');
            return tr('上次记录 · 缓存','Last · Cached');
        }
        var name=data.planType?data.planType.toUpperCase():'';
        if(english)name=name.replace(/^GOOGLE AI /,'').replace(/^SUPERGROK HEAVY$/,'HEAVY');
        var plan=name?name+' · ':'';
        var states={syncing:tr('同步中','Syncing'),signedOut:tr('未连接','Offline'),waiting:tr('未连接','Offline'),error:tr('读取失败','Read error'),openUsage:tr('请打开用量页','Open Usage'),snapshot:plan+tr('待更新','Pending')};
        return states[data.state] || (data.ok || data.state==='ready'?plan+tr('已连接',name.length>5?'✓':name?'Online':'Connected'):tr('待更新','Pending'));
    }
    function cloneRow(source,prefix) {
        var row=source.cloneNode(true);
        function rename(node){node.id=prefix+node.id.charAt(0).toUpperCase()+node.id.slice(1);}
        rename(row);
        Array.prototype.forEach.call(row.querySelectorAll('[id]'),rename);
        return row;
    }
    function backupReset(data,now,compact) {
        if(data.weeklyOnly)return longCountdown(data.secondary,false,now);
        var win=data.primary;
        if(estimatedReset(win,now)!==null)return shortCountdown(win,false,now,true);
        if(win && win.estimatedResetsAt!==undefined && secondsToReset(win,now)===null)return tr('未知','Unknown');
        return snapshotCountdown(win,now,compact);
    }
    return {setCountdown:setCountdown,readings:readings,status:status,recordTime:recordTime,cloneRow:cloneRow,backupReset:backupReset,remaining:remaining,shortRemaining:shortRemaining,shortCountdown:shortCountdown,
        snapshotCountdown:snapshotCountdown,longCountdown:longCountdown,estimatedReset:estimatedReset};
})();
