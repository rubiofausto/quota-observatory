var QuotaDisplay = (function () {
    function finite(n) { return typeof n === 'number' && isFinite(n); }
    function secondsToReset(win,now) {
        return win && finite(win.resetsAt) && win.resetsAt>0 ? win.resetsAt-now/1000 : null;
    }
    function estimatedReset(win,now) {
        return secondsToReset(win,now)===null && win && finite(win.estimatedResetsAt) &&
            win.estimatedResetsAt>now/1000 ? win.estimatedResetsAt : null;
    }
    function remaining(win,cached,now) {
        var seconds=secondsToReset(win,now);
        return win && finite(win.usedPercent) && (cached || seconds===null || seconds>0)
            ? Math.max(0,Math.min(100,100-win.usedPercent)) : null;
    }
    function shortRemaining(win,cached,now) {
        var seconds=secondsToReset(win,now);
        return win && win.windowDurationMins===300 && seconds!==null && seconds<=0
            ? 100 : remaining(win,cached,now);
    }
    function shortCountdown(win,cached,now,compact) {
        var estimate=estimatedReset(win,now);
        var seconds=estimate===null?secondsToReset(win,now):estimate-now/1000;
        if(seconds===null) {
            if(!cached && win && win.estimatedResetsAt===undefined && win.windowDurationMins===300 && win.usedPercent===0)
                return compact?'5h':'5 小时';
            return '—';
        }
        if(seconds<=0)return win.windowDurationMins===300?'已重置':'待更新';
        var prefix=estimate!==null?(compact?'预计 ':''):cached?'约 ':'';
        if(seconds<60)return prefix+(compact?'<1m':'不到 1 分钟');
        var minutes=Math.ceil(seconds/60), hours=Math.floor(minutes/60);
        if(compact)return prefix+(hours?hours+'h':'')+(minutes%60 || !hours?minutes%60+'m':'');
        return prefix+(hours?hours+' 小时 ':'')+(minutes%60)+' 分钟';
    }
    function snapshotCountdown(win,now,compact) {
        if(secondsToReset(win,now)!==null)return shortCountdown(win,false,now,compact);
        if(win && win.usedPercent===0 && (win.windowDurationMins==null || win.windowDurationMins===300))
            return '未开始';
        return '未知';
    }
    function longCountdown(win,cached,now) {
        var estimate=estimatedReset(win,now);
        var seconds=estimate===null?secondsToReset(win,now):estimate-now/1000;
        if(seconds===null)return win && win.resetLabel || '—';
        if(seconds<=0)return '待更新';
        var hours=Math.floor(seconds/3600),days=Math.floor(hours/24);
        var time=hours?(hours%24)+'小时':Math.ceil(seconds/60)+'分钟';
        return (estimate!==null?'预计 ':cached?'约 ':'')+(days?days+'天':'')+time;
    }
    function recordTime(at,now) {
        var d=new Date(at);
        if(!at || isNaN(d.getTime()))return '';
        function pad(x){return ('0'+x).slice(-2);}
        return '上次 '+(d.toDateString()===new Date(now).toDateString()?pad(d.getHours())+':'+pad(d.getMinutes()):(d.getMonth()+1)+'/'+d.getDate());
    }
    function readings(data,now) {
        var week=remaining(data.secondary,data.cached,now);
        var dial=data.weeklyOnly?week:shortRemaining(data.primary,data.cached,now);
        return {dial:dial===null?null:Math.round(dial),week:week===null?null:Math.round(week)};
    }
    function status(data) {
        if(data.state==='offline')return '电脑离线';
        if(data.cached) {
            if(data.state==='waiting')return '未连接 · 缓存';
            if(data.state==='error')return '读取失败 · 缓存';
            return '上次记录 · 缓存';
        }
        var plan=data.planType?data.planType.toUpperCase()+' · ':'';
        var states={syncing:'同步中',signedOut:'未连接',waiting:'未连接',error:'读取失败',openUsage:'请打开用量页',snapshot:plan+'待更新'};
        return states[data.state] || (data.ok || data.state==='ready'?plan+'已连接':'待更新');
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
        if(win && win.estimatedResetsAt!==undefined && secondsToReset(win,now)===null)return '未知';
        return snapshotCountdown(win,now,compact);
    }
    return {readings:readings,status:status,recordTime:recordTime,cloneRow:cloneRow,backupReset:backupReset,remaining:remaining,shortRemaining:shortRemaining,shortCountdown:shortCountdown,
        snapshotCountdown:snapshotCountdown,longCountdown:longCountdown,estimatedReset:estimatedReset};
})();
