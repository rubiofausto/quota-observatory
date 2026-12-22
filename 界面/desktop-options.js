(function(){
    var config=window.quotaOptions, bridge=window.chrome && window.chrome.webview;
    if(!config || !bridge)return;
    document.addEventListener('DOMContentLoaded',function(){
        var menu=document.getElementById('themeMenu'), toggle=document.getElementById('themeToggle');
        toggle.title='主题、功能与更新';
        toggle.setAttribute('aria-label',toggle.title);
        var row=document.createElement('div');
        row.className='theme-row';
        Array.prototype.slice.call(menu.querySelectorAll('[data-theme-option]')).forEach(function(option){row.appendChild(option);});
        menu.appendChild(row);
        menu.classList.add('desktop-menu');
        var box=document.createElement('div');
        box.className='desktop-options';
        box.innerHTML='<h2>功能</h2>'+
            '<label><input type="checkbox" id="optMatches">比赛提醒</label>'+
            '<label><input type="checkbox" id="optNetwork">联网预报</label>'+
            '<label id="lanLabel"><input type="checkbox" id="optLan">手机 / iPad 看板</label>'+
            '<p class="lan-url" id="lanGuide"></p><button class="theme-option" id="saveOptions" hidden>保存并重启</button>'+
            '<div class="options-foot"><span>v'+config.version+' · 测试版</span>'+
            '<button class="theme-option" id="checkUpdate">检查更新</button></div><p role="status" id="updateState"></p>';
        menu.appendChild(box);
        var matches=box.querySelector('#optMatches'), network=box.querySelector('#optNetwork'), lan=box.querySelector('#optLan');
        var save=box.querySelector('#saveOptions'), update=box.querySelector('#checkUpdate'), state=box.querySelector('#updateState');
        matches.checked=config.matches;
        network.checked=config.network;
        lan.checked=config.lan;
        var busy=false;
        function refresh(){
            save.hidden=matches.checked===config.matches && network.checked===config.network && lan.checked===config.lan;
            var guide=box.querySelector('#lanGuide');
            guide.textContent=lan.checked ?
                (config.lan?(config.url ? config.url.replace(/^https?:\/\//,'')+' ⓘ' : tr('连接未成功，请检查局域网和端口','Check your network and port.')):tr('保存后显示访问地址','Save to see the address.')):'';
            guide.title=box.querySelector('#lanLabel').title=tr('同一子网免密，仅限可信网络。','No password on this subnet. Trusted networks only.');
            update.disabled=!save.hidden || busy;
        }
        var updateText='', newVersion='';
        function showNewVersion(){
            if(!newVersion)return;
            toggle.classList.add('has-update');
            toggle.title=tr('发现新版本 v','New version v')+newVersion;
            toggle.setAttribute('aria-label',toggle.title);
            update.classList.add('has-update');
            update.textContent=tr('更新到 v','Update to v')+newVersion;
        }
        function showUpdate(){
            var messages={
                '正在检查 GitHub…':'Checking GitHub…','已是最新版本':'Up to date','正在下载并校验…':'Downloading and verifying…',
                '无法访问公开发布页，请稍后再试。':'Release page unavailable. Try again later.',
                '连接超时，请稍后再试。':'Connection timed out. Try again later.',
                '更新包校验失败，已取消。':'Verification failed. Update canceled.',
                '更新失败，请检查目录权限或手动下载。':'Update failed. Check folder permissions or download manually.'
            };
            state.textContent=tr(updateText,messages[updateText] || updateText.replace(/^发现新版本 v/,'New version v'));
        }
        document.addEventListener('quota-language',function(){refresh();showUpdate();showNewVersion();});
        refresh();
        box.onchange=refresh;
        save.onclick=function(){
            bridge.postMessage('preferences:'+JSON.stringify({matches:matches.checked,network:network.checked,lan:lan.checked}));
        };
        update.onclick=function(){
            busy=true;
            update.disabled=true;
            save.disabled=true;
            updateText='正在检查 GitHub…';
            showUpdate();
            bridge.postMessage('checkUpdate');
        };
        bridge.addEventListener('message',function(e){
            if(e.data.type==='lanUrl'){config.url=e.data.url;refresh();return;}
            if(e.data.type==='updateAvailable'){newVersion=e.data.version;showNewVersion();return;}
            if(e.data.type!=='updateStatus')return;
            updateText=e.data.text || '';
            showUpdate();
            busy=!!e.data.busy;
            save.disabled=busy;
            update.disabled=busy || !save.hidden;
        });
    });
})();
