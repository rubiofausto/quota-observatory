(function () {
    var panel = document.querySelector('main');
    function fitPanel() {
        var scale = window.innerWidth / 1024;
        panel.style.width = '1024px';
        panel.style.height = (window.innerHeight / scale) + 'px';
        panel.style.transform = 'scale(' + scale + ')';
        panel.style.webkitTransform = panel.style.transform;
    }
    fitPanel();
    window.addEventListener('resize', fitPanel);
    window.addEventListener('pageshow', fitPanel);
    el('close').disabled = true;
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
        if (e.touches.length !== 1 || !el('themeMenu').hidden) { finish(false); return; }
        if (!settling) start = {x:e.touches[0].clientX, y:e.touches[0].clientY, horizontal:null};
    }, false);
    document.addEventListener('touchmove', function(e) {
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
        if (!e.deltaY || settling || start || !el('themeMenu').hidden) return;
        e.preventDefault();
        drag(e.deltaY > 0 ? -1 : 1);
        finish(true);
    }, {passive:false});

    function offline() {
        render({state:'offline'});
        renderClaude({state:'offline'});
        renderAntigravity({state:'offline'});
        renderNetwork({state:'offline'});
    }
    function refresh() {
        var xhr = new XMLHttpRequest();
        xhr.open('GET', '/mobile-data?t='+Date.now(), true);
        xhr.timeout = 8000;
        xhr.onload = function() {
            if (xhr.status !== 200) { offline(); return; }
            var data;
            try { data = JSON.parse(xhr.responseText); } catch (e) { offline(); return; }
            pendingAgentOrder = data.agentOrder;
            applyAgentOrder();
            render(data);
            renderClaude(data.claude || {});
            renderAntigravity(data.antigravity || {});
            renderNetwork({state:data.networkState,result:data});
        };
        xhr.onerror = xhr.ontimeout = offline;
        xhr.onloadend = function() { setTimeout(refresh, 5000); };
        xhr.send();
    }
    refresh();
})();
