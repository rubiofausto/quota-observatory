(function () {
    var panel = document.querySelector('main');
    var tablet = document.body.classList.contains('tablet-tabs');
    var tabletRevision = document.body.getAttribute('data-tablet-revision') || '';
    function quotaVisible() {
        var quota = el('desktopQuotaPage');
        return !quota || !quota.hidden;
    }
    function fitPanel() {
        var width = window.innerWidth || document.documentElement.clientWidth;
        var height = window.innerHeight || document.documentElement.clientHeight;
        if (width <= 0 || height <= 0) return;
        var scale = width / 1024;
        panel.style.width = '1024px';
        panel.style.height = (height / scale) + 'px';
        panel.style.transform = scale === 1 ? 'none' : 'scale(' + scale + ')';
        panel.style.webkitTransform = panel.style.transform;
    }
    fitPanel();
    window.addEventListener('resize', fitPanel);
    window.addEventListener('pageshow', fitPanel);
    if (tablet) el('close').hidden = true;
    else el('close').disabled = true;
    // Old Safari can draw the text star as a green emoji.
    document.querySelector('.asterisk').innerHTML = '<svg width="27" height="27" viewBox="0 0 28 28" aria-hidden="true"><path d="M14 1v26M1 14h26M5 5l18 18M5 23L23 5" fill="none" stroke="currentColor" stroke-width="2.6"/></svg>';

    var pages = panel.querySelectorAll('.cards');
    var viewport = document.createElement('div');
    viewport.className = 'page-window';
    panel.insertBefore(viewport, pages[0]);
    viewport.appendChild(pages[0]);
    viewport.appendChild(pages[1]);

    var active = 0, start = null, dragging = false, settling = false, side = 1;
    var pendingAgentOrder;
    function applyAgentOrder() {
        if (start || settling || !pendingAgentOrder) return;
        placeAgentCards(pendingAgentOrder);
        pendingAgentOrder = null;
    }
    function position(page, fraction, animate) {
        page.style.transition = animate ? 'transform 280ms cubic-bezier(.22,.75,.25,1)' : 'none';
        page.style.transform = 'translate3d(' + (fraction * 100) + '%,0,0)';
    }
    function drag(dx) {
        var offset = Math.max(-1, Math.min(1, dx / viewport.getBoundingClientRect().width));
        if (dx) side = dx < 0 ? 1 : -1;
        pages[1-active].hidden = false;
        position(pages[active], offset, false);
        position(pages[1-active], side + offset, false);
        dragging = true;
    }
    function finish(change) {
        start = null;
        if (!dragging) { applyAgentOrder(); return; }
        dragging = false;
        settling = true;
        viewport.offsetWidth;
        position(pages[active], change ? -side : 0, true);
        position(pages[1-active], change ? 0 : side, true);
        if (change) active = 1-active;
        setTimeout(function() {
            pages[1-active].hidden = true;
            pages[0].style.cssText = pages[1].style.cssText = '';
            settling = false;
            applyAgentOrder();
        }, 290);
    }
    document.addEventListener('touchstart', function(e) {
        if (!quotaVisible() || e.touches.length !== 1 || !el('themeMenu').hidden) { finish(false); return; }
        if (!settling) start = {x:e.touches[0].clientX, y:e.touches[0].clientY, horizontal:null};
    }, false);
    document.addEventListener('touchmove', function(e) {
        if (!quotaVisible()) return;
        if (e.cancelable) e.preventDefault();
        if (!start || e.touches.length !== 1) return;
        var dx = e.touches[0].clientX-start.x, dy = e.touches[0].clientY-start.y;
        if (start.horizontal === null && Math.max(Math.abs(dx),Math.abs(dy)) > 5)
            start.horizontal = Math.abs(dx) > Math.abs(dy);
        if (start.horizontal) drag(dx);
    }, {passive:false});
    document.addEventListener('touchend', function(e) {
        if (!start || !e.changedTouches.length) return;
        var dx = e.changedTouches[0].clientX-start.x, dy = e.changedTouches[0].clientY-start.y;
        var change = start.horizontal !== false && Math.abs(dx) >= 50 && (start.horizontal || Math.abs(dx) > Math.abs(dy));
        if (change) drag(dx);
        finish(change);
    }, false);
    document.addEventListener('touchcancel', function() { finish(false); }, false);
    window.addEventListener('wheel', function(e) {
        if (!quotaVisible() || !e.deltaY || settling || start || !el('themeMenu').hidden) return;
        e.preventDefault();
        drag(e.deltaY > 0 ? -1 : 1);
        finish(true);
    }, {passive:false});

    function safe(fn, arg) {
        try { fn(arg); } catch (e) {}
    }
    function offline() {
        safe(render, {state:'offline'});
        safe(renderClaude, {state:'offline'});
        safe(renderAntigravity, {state:'offline'});
        safe(renderGrok, {state:'offline'});
        safe(renderNetwork, {state:'offline'});
        if (tablet) safe(renderResetForecast, {forecasts:{}});
    }
    function refresh() {
        var xhr = new XMLHttpRequest();
        xhr.open('GET', (tablet?'/tablet/data':'/mobile-data')+'?t='+Date.now(), true);
        xhr.timeout = 8000;
        xhr.onload = function() {
            if (tablet && tabletRevision) {
                var latestRev = xhr.getResponseHeader('X-Quota-Tablet-Revision');
                if (latestRev && latestRev !== tabletRevision) {
                    window.location.replace('/?v=' + encodeURIComponent(latestRev));
                    return;
                }
            }
            if (xhr.status !== 200) { offline(); return; }
            var payload;
            try { payload = JSON.parse(xhr.responseText); } catch (e) { offline(); return; }
            var data = tablet ? payload.quota : payload;
            if (!data) { offline(); return; }
            pendingAgentOrder = data.agentOrder;
            applyAgentOrder();
            safe(render, data);
            safe(renderClaude, data.claude || {});
            safe(renderAntigravity, data.antigravity || {});
            safe(renderGrok, data.grok || {});
            safe(renderNetwork, {state:data.networkState,result:data});
            if (tablet) {
                safe(renderNetworkScores, payload.networkScores || {state:data.networkState});
                safe(renderResetForecast, {forecasts:payload.forecasts || {}});
            }
        };
        xhr.onerror = xhr.ontimeout = offline;
        xhr.onloadend = function() { setTimeout(refresh, 5000); };
        xhr.send();
    }
    if (tablet) {
        var batteryOpen = false, batteryTimer, batteryRequest;
        var matchesOpen = false, matchTimer, matchRetry, matchRequest, hasMatches = false;
        var readBattery = function() {
            if (!batteryOpen || batteryRequest) return;
            var xhr = batteryRequest = new XMLHttpRequest();
            xhr.open('GET','/tablet/battery?t='+Date.now(),true);
            xhr.timeout = 12000;
            xhr.onloadend = function() {
                batteryRequest = null;
                if (!batteryOpen) return;
                var payload;
                if(xhr.status===200) {
                    try { payload=JSON.parse(xhr.responseText); } catch(e) {}
                }
                if (typeof window.showDeviceBatteries === 'function')
                    window.showDeviceBatteries(payload || {failed:true});
            };
            xhr.send();
        }
        var readMatches = function() {
            if (!matchesOpen || matchRequest) return;
            clearTimeout(matchRetry);
            var xhr = matchRequest = new XMLHttpRequest();
            xhr.open('GET','/tablet/matches?t='+Date.now(),true);
            xhr.timeout = 12000;
            xhr.onloadend = function() {
                matchRequest = null;
                if (!matchesOpen) return;
                var payload;
                if (xhr.status === 200) {
                    try { payload = JSON.parse(xhr.responseText); } catch (e) {}
                }
                if (payload && payload.type === 'matchSchedule') {
                    hasMatches = true;
                    if (typeof window.showMatchSchedule === 'function') window.showMatchSchedule(payload);
                    var loading = (payload.football && payload.football.state === 'loading') ||
                        (payload.dota && payload.dota.state === 'loading');
                    if (loading) matchRetry = setTimeout(readMatches, 2500);
                } else if (!hasMatches && typeof window.showMatchSchedule === 'function') {
                    window.showMatchSchedule({
                        type:'matchSchedule',
                        football:{matches:[],live:[],state:'error'},
                        dota:{matches:[],live:[],state:'error'}
                    });
                }
            };
            xhr.send();
        }
        window.quotaTablet = {postMessage:function(command) {
            if (command === 'deviceBatteryOpen') {
                batteryOpen = true;
                readBattery();
                clearInterval(batteryTimer);
                batteryTimer = setInterval(readBattery, 30000);
            } else if (command === 'deviceBatteryClose') {
                batteryOpen = false;
                clearInterval(batteryTimer);
                if (batteryRequest) { batteryRequest.abort(); batteryRequest = null; }
            } else if (command === 'matchScheduleOpen') {
                matchesOpen = true;
                readMatches();
                clearInterval(matchTimer);
                matchTimer = setInterval(readMatches, 30000);
            } else if (command === 'matchScheduleClose') {
                matchesOpen = false;
                clearInterval(matchTimer);
                clearTimeout(matchRetry);
                if (matchRequest) { matchRequest.abort(); matchRequest = null; }
            }
        }};
    }
    refresh();
})();
