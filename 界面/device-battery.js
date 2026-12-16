(function() {
    'use strict';
    var illustrations={
        'Razer DeathAdder V2 X HyperSpeed':'deathadder-v2-x',
        'Logitech PRO X Wireless':'logitech-pro-x-superlight-2',
        'Logitech PRO X 2':'logitech-pro-x-superlight-2',
        'Logitech PRO X SUPERLIGHT 2':'logitech-pro-x-superlight-2',
        '迈从 K99 V2':'mchose-k99-v2'
    };
    var shapes={
        'mouse':'<rect x="7" y="3" width="10" height="18" rx="5"/><path d="M12 3v6m-5 1h10"/>',
        'keyboard':'<rect x="2" y="6" width="20" height="12" rx="2"/><path d="M6 10h.1m4 0h.1m4 0h.1m4 0h.1M7 14h10"/>',
        'headphones':'<path d="M3 14v-2a9 9 0 0 1 18 0v2"/><rect x="3" y="13" width="5" height="7" rx="2"/><rect x="16" y="13" width="5" height="7" rx="2"/>',
        'usb':'<rect x="6" y="10" width="12" height="11" rx="2"/><path d="M8 10V3h8v7m-6-4h.1m3.9 0h.1"/>',
        'other':'<rect x="2" y="7" width="17" height="10" rx="2"/><path d="M22 10v4"/>'
    };

    function icon(kind) {
        return '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.4" stroke-linecap="round" stroke-linejoin="round">'+
            (shapes[kind]||shapes.other)+'</svg>';
    }

    function kindOf(device) {
        if(Object.prototype.hasOwnProperty.call(shapes,device.kind))return device.kind;
        if(/鼠标|mouse|deathadder|superlight|\bpro x\b/i.test(device.name))return 'mouse';
        if(/键盘|keyboard/i.test(device.name))return 'keyboard';
        if(/耳机|headphones|headset|airpods/i.test(device.name))return 'headphones';
        return 'other';
    }

    function deviceName(name) {
        var names={'蓝牙设备':'Bluetooth device','2.4G 无线键盘':'2.4G keyboard',
            '迈从 K99 V2':'MCHOSE K99 V2','Logitech LIGHTSPEED 接收器':'Logitech LIGHTSPEED receiver'};
        return english && Object.prototype.hasOwnProperty.call(names,name)?names[name]:name;
    }

    function batteryCard(device) {
        var card=document.createElement('li');
        var low=device.level<=20;
        var kind=kindOf(device);
        card.className='device-battery-card'+(low?' device-battery-low':'');
        card.dataset.kind=kind;
        card.innerHTML='<div class="device-battery-art" aria-hidden="true"></div><div class="device-battery-detail">'+
            '<h3></h3><div class="device-battery-reading"><span class="device-battery-shell" aria-hidden="true"><i></i></span>'+
            '<b class="device-battery-value"></b><span class="device-battery-low-note" hidden>'+tr('电量低','Low')+'</span></div></div>';
        card.querySelector('h3').textContent=deviceName(device.name);
        var art=card.firstElementChild;
        var source=illustrations[device.name];
        if(source) {
            var img=document.createElement('img');
            img.alt='';
            img.onerror=function(){img.onerror=null;art.innerHTML=icon(kind);};
            img.src=document.body.classList.contains('tablet-tabs')?'/tablet/devices/'+source+'.png':'devices/'+source+'.webp';
            art.appendChild(img);
        } else art.innerHTML=icon(kind);
        card.querySelector('.device-battery-shell i').style.width=device.level+'%';
        card.querySelector('.device-battery-value').textContent=device.level+'%';
        card.querySelector('.device-battery-low-note').hidden=!low;
        return card;
    }

    function deviceStatus(device) {
        var row=document.createElement('li');
        row.innerHTML='<span class="device-battery-status-name"><span aria-hidden="true">'+
            icon(device.connection==='USB 接收器'?'usb':'other')+'</span><b></b></span><small></small>';
        row.querySelector('b').textContent=deviceName(device.name);
        row.querySelector('small').textContent=[device.connection==='USB 接收器'?tr('USB 接收器','USB receiver'):device.connection==='蓝牙'?tr('蓝牙','Bluetooth'):device.connection,tr('未报告电量','No battery reading')].filter(Boolean).join(' · ');
        return row;
    }

    document.addEventListener('DOMContentLoaded',function() {
        var tablet=document.body.classList.contains('tablet-tabs');
        var bridge=tablet?window.quotaTablet:window.chrome && window.chrome.webview;
        if(!bridge || (document.body.classList.contains('lan-panel') && !tablet))return;
        var main=document.querySelector('main');
        var header=main && main.querySelector('header');
        if(!header)return;
        var stylesheet=document.createElement('link');
        stylesheet.rel='stylesheet';
        var rev=document.body.getAttribute('data-tablet-revision');
        stylesheet.href=tablet?('/tablet/device-battery.css'+(rev?'?v='+rev:'')):'device-battery.css';
        document.head.appendChild(stylesheet);

        var tabIcons={
            quota:'<svg class="desktop-tab-icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 20a8 8 0 1 0-8-8"/><path d="M12 14l4-4"/><circle cx="12" cy="14" r="1.5" fill="currentColor" stroke="none"/></svg>',
            battery:'<svg class="desktop-tab-icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><rect x="2" y="7" width="18" height="10" rx="2"/><path d="M22 11v2"/><path d="M6 11h6v2H6z" fill="currentColor" stroke="none"/></svg>',
            match:'<svg class="desktop-tab-icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><circle cx="12" cy="12" r="9"/><path d="M12 7v5l3 2"/></svg>'
        };
        function tabInner(iconKey,label) {
            return tabIcons[iconKey]+'<span class="desktop-tab-label">'+label+'</span>';
        }

        var tabs=document.createElement('nav');
        tabs.className='desktop-page-tabs';
        tabs.setAttribute('role','tablist');
        tabs.setAttribute('aria-label','桌面看板');
        tabs.innerHTML='<button type="button" id="desktopQuotaTab" role="tab" aria-controls="desktopQuotaPage" aria-selected="true">'+tabInner('quota','余量观测')+'</button>'+
            '<button type="button" id="deviceBatteryTab" role="tab" aria-controls="deviceBatteryPage" aria-selected="false" tabindex="-1">'+tabInner('battery','设备电量')+'</button>';
        var buttons=Array.prototype.slice.call(tabs.children);
        var quotaTab=buttons[0], batteryTab=buttons[1];
        var quotaPage=document.createElement('div');
        quotaPage.id='desktopQuotaPage';
        quotaPage.setAttribute('role','tabpanel');
        quotaPage.setAttribute('aria-labelledby',quotaTab.id);
        while(header.nextElementSibling)quotaPage.appendChild(header.nextElementSibling);

        var batteryPage=document.createElement('section');
        batteryPage.id='deviceBatteryPage';
        batteryPage.setAttribute('role','tabpanel');
        batteryPage.setAttribute('aria-labelledby',batteryTab.id);
        batteryPage.hidden=true;
        batteryPage.innerHTML='<h2>已连接的无线设备</h2><p id="deviceBatteryStatus" role="status"></p>'+
            '<ul class="device-battery-grid" aria-label="无线设备电量" hidden></ul>'+
            '<ul class="device-battery-status-list" aria-label="未报告电量的设备" hidden></ul>';
        var status=batteryPage.querySelector('p'), grid=batteryPage.querySelector('.device-battery-grid');
        var devicesWithoutLevel=batteryPage.querySelector('.device-battery-status-list');
        var tools=header.querySelector('.tools');
        header.classList.add('has-inline-tabs');
        if(tools)header.insertBefore(tabs,tools);
        else header.appendChild(tabs);
        main.appendChild(quotaPage);
        main.appendChild(batteryPage);

        var pages=[quotaPage,batteryPage];
        if((!window.quotaOptions || window.quotaOptions.matches) && typeof window.createMatchPage==='function') {
            var matches=window.createMatchPage();
            matches.tab.innerHTML=tabInner('match',matches.tab.textContent || '比赛预告');
            tabs.appendChild(matches.tab);
            main.appendChild(matches.page);
            buttons.push(matches.tab);
            pages.push(matches.page);
        }
        var active=0;
        function select(index) {
            if(active===index)return;
            if(pages[active].id==='deviceBatteryPage')bridge.postMessage('deviceBatteryClose');
            if(pages[active].id==='matchSchedulePage')bridge.postMessage('matchScheduleClose');
            active=index;
            buttons.forEach(function(button,i) {
                pages[i].hidden=i!==index;
                button.setAttribute('aria-selected',String(i===index));
                button.tabIndex=i===index?0:-1;
            });
            if(pages[index].id==='deviceBatteryPage') {
                if(!grid.childElementCount && !devicesWithoutLevel.childElementCount)status.textContent=tr('正在读取设备电量…','Reading batteries…');
                bridge.postMessage('deviceBatteryOpen');
            }
            if(pages[index].id==='matchSchedulePage')bridge.postMessage('matchScheduleOpen');
        }

        buttons.forEach(function(button,i) {
            button.addEventListener('click',function(){select(i);});
        });
        tabs.addEventListener('keydown',function(event) {
            var next;
            switch(event.key) {
                case 'ArrowLeft': next=(active+buttons.length-1)%buttons.length; break;
                case 'ArrowRight': next=(active+1)%buttons.length; break;
                case 'Home': next=0; break;
                case 'End': next=buttons.length-1; break;
                default: return;
            }
            event.preventDefault();
            select(next);
            buttons[next].focus();
        });

        var lastBatteries;
        document.addEventListener('quota-language',function(){
            if(lastBatteries)window.showDeviceBatteries(lastBatteries);
            else if(active===1)status.textContent=tr('正在读取设备电量…','Reading batteries…');
        });
        window.showDeviceBatteries=function(data) {
            lastBatteries=data;
            var devices=data.devices || [];
            grid.textContent='';
            devicesWithoutLevel.textContent='';
            status.hidden=!!devices.length;
            status.textContent=data.failed?tr('暂时无法读取设备电量','Battery readings unavailable'):devices.length?'':tr('未发现已连接的受支持设备','No supported devices connected');
            devices.forEach(function(device) {
                var available=typeof device.level==='number' && Math.floor(device.level)===device.level && device.level>=0 && device.level<=100;
                if(available)grid.appendChild(batteryCard(device));
                else devicesWithoutLevel.appendChild(deviceStatus(device));
            });
            grid.setAttribute('data-device-count',grid.childElementCount);
            grid.hidden=!grid.childElementCount;
            devicesWithoutLevel.hidden=!devicesWithoutLevel.childElementCount;
        };
    });
})();
