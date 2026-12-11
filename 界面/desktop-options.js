(function(){
    var config=window.quotaOptions, bridge=window.chrome && window.chrome.webview;
    if(!config || !bridge)return;
    document.addEventListener('DOMContentLoaded',function(){
        var menu=document.getElementById('themeMenu'), toggle=document.getElementById('themeToggle');
        toggle.title='主题、功能与更新';
        toggle.setAttribute('aria-label',toggle.title);
        var box=document.createElement('div');
        box.className='desktop-options';
        box.innerHTML='<h2>本机功能</h2>'+
            '<label><input type="checkbox" id="optMatches">比赛预告和提醒</label>'+
            '<label><input type="checkbox" id="optNetwork">联网检测和重置预报</label>'+
            '<label><input type="checkbox" id="optLan">iPhone / iPad 看板</label>'+
            '<p id="lanGuide"></p><button class="theme-option" id="saveOptions" hidden>保存并重启</button>'+
            '<h2>v'+config.version+' · 测试版</h2>'+
            '<button class="theme-option" id="checkUpdate">检查更新</button><p role="status" id="updateState"></p>';
        menu.appendChild(box);
        var matches=box.querySelector('#optMatches'), network=box.querySelector('#optNetwork'), lan=box.querySelector('#optLan');
        var save=box.querySelector('#saveOptions'), update=box.querySelector('#checkUpdate'), state=box.querySelector('#updateState');
        matches.checked=config.matches;
        network.checked=config.network;
        lan.checked=config.lan;
        var busy=false;
        function refresh(){
            save.hidden=matches.checked===config.matches && network.checked===config.network && lan.checked===config.lan;
            box.querySelector('#lanGuide').textContent=lan.checked ?
                (config.lan?(config.url || '连接未成功，请检查局域网和端口'):'保存后显示访问地址')+'\n同一子网免密，仅限可信网络。':'';
            update.disabled=!save.hidden || busy;
        }
        refresh();
        box.onchange=refresh;
        save.onclick=function(){
            bridge.postMessage('preferences:'+JSON.stringify({matches:matches.checked,network:network.checked,lan:lan.checked}));
        };
        update.onclick=function(){
            busy=true;
            update.disabled=true;
            save.disabled=true;
            state.textContent='正在检查 GitHub…';
            bridge.postMessage('checkUpdate');
        };
        bridge.addEventListener('message',function(e){
            if(e.data.type!=='updateStatus')return;
            state.textContent=e.data.text;
            busy=!!e.data.busy;
            save.disabled=busy;
            update.disabled=busy || !save.hidden;
        });
    });
})();
