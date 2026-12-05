(function() {
    'use strict';
    var illustrations=new Map([
        ['Razer DeathAdder V2 X HyperSpeed','devices/deathadder-v2-x.webp'],
        ['迈从 K99 V2','devices/mchose-k99-v2.webp']
    ]);
    var shapes=new Map([
        ['mouse','<rect x="7" y="3" width="10" height="18" rx="5"/><path d="M12 3v6m-5 1h10"/>'],
        ['keyboard','<rect x="2" y="6" width="20" height="12" rx="2"/><path d="M6 10h.1m4 0h.1m4 0h.1m4 0h.1M7 14h10"/>'],
        ['headphones','<path d="M3 14v-2a9 9 0 0 1 18 0v2"/><rect x="3" y="13" width="5" height="7" rx="2"/><rect x="16" y="13" width="5" height="7" rx="2"/>'],
        ['usb','<rect x="6" y="10" width="12" height="11" rx="2"/><path d="M8 10V3h8v7m-6-4h.1m3.9 0h.1"/>'],
        ['other','<rect x="2" y="7" width="17" height="10" rx="2"/><path d="M22 10v4"/>']
    ]);

    function icon(kind) {
        return '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.4" stroke-linecap="round" stroke-linejoin="round">'+
            (shapes.get(kind)||shapes.get('other'))+'</svg>';
    }

    function kindOf(device) {
        if(shapes.has(device.kind))return device.kind;
        if(/鼠标|mouse|deathadder|superlight/i.test(device.name))return 'mouse';
        if(/键盘|keyboard/i.test(device.name))return 'keyboard';
        if(/耳机|headphones|headset|airpods/i.test(device.name))return 'headphones';
        return 'other';
    }

    function batteryCard(device) {
        var card=document.createElement('li');
        var low=device.level<=20;
        var kind=kindOf(device);
        card.className='device-battery-card'+(low?' device-battery-low':'');
        card.dataset.kind=kind;
        card.innerHTML='<div class="device-battery-art" aria-hidden="true"></div><div class="device-battery-detail">'+
            '<h3></h3><div class="device-battery-reading"><span class="device-battery-shell" aria-hidden="true"><i></i></span>'+
            '<b class="device-battery-value"></b><span class="device-battery-low-note" hidden>电量低</span></div></div>';
        card.querySelector('h3').textContent=device.name;
        var art=card.firstElementChild;
        var source=illustrations.get(device.name);
        if(source) {
            var img=document.createElement('img');
            img.alt='';
            img.addEventListener('error',function(){art.innerHTML=icon(kind);},{once:true});
            img.src=source;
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
        row.querySelector('b').textContent=device.name;
        row.querySelector('small').textContent=[device.connection,'未报告电量'].filter(Boolean).join(' · ');
        return row;
    }

    document.addEventListener('DOMContentLoaded',function() {
        var bridge=window.chrome && window.chrome.webview;
        if(!bridge || !document.body || document.body.classList.contains('lan-panel'))return;
        var main=document.querySelector('main');
        var header=main && main.querySelector('header');
        if(!header)return;
        var stylesheet=document.createElement('link');
        stylesheet.rel='stylesheet';
        stylesheet.href='device-battery.css';
        document.head.appendChild(stylesheet);

        var tabs=document.createElement('div');
        tabs.className='desktop-page-tabs';
        tabs.setAttribute('role','tablist');
        tabs.setAttribute('aria-label','桌面看板');
        tabs.innerHTML='<button type="button" id="desktopQuotaTab" role="tab" aria-controls="desktopQuotaPage" aria-selected="true">余量观测</button>'+
            '<button type="button" id="deviceBatteryTab" role="tab" aria-controls="deviceBatteryPage" aria-selected="false" tabindex="-1">设备电量</button>';
        var quotaTab=tabs.firstElementChild, batteryTab=tabs.lastElementChild;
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
        main.append(tabs,quotaPage,batteryPage);

        function select(showBattery) {
            if(quotaPage.hidden===showBattery)return;
            quotaPage.hidden=showBattery;
            batteryPage.hidden=!showBattery;
            quotaTab.setAttribute('aria-selected',String(!showBattery));
            batteryTab.setAttribute('aria-selected',String(showBattery));
            quotaTab.tabIndex=showBattery?-1:0;
            batteryTab.tabIndex=showBattery?0:-1;
            if(showBattery && !grid.childElementCount && !devicesWithoutLevel.childElementCount)status.textContent='正在读取设备电量…';
            bridge.postMessage(showBattery?'deviceBatteryOpen':'deviceBatteryClose');
        }
        quotaTab.addEventListener('click',function(){select(false);});
        batteryTab.addEventListener('click',function(){select(true);});
        tabs.addEventListener('keydown',function(event) {
            var key=event.key;
            if(key!=='ArrowLeft' && key!=='ArrowRight' && key!=='Home' && key!=='End')return;
            event.preventDefault();
            var showBattery=key==='End' || (key!=='Home' && event.target===quotaTab);
            select(showBattery);
            (showBattery?batteryTab:quotaTab).focus();
        });

        window.showDeviceBatteries=function(data) {
            var devices=data.devices || [];
            grid.replaceChildren();
            devicesWithoutLevel.replaceChildren();
            status.hidden=!!devices.length;
            status.textContent=data.failed?'暂时无法读取设备电量':devices.length?'':'未发现已连接的受支持设备';
            devices.forEach(function(device) {
                var available=Number.isInteger(device.level) && device.level>=0 && device.level<=100;
                if(available)grid.appendChild(batteryCard(device));
                else devicesWithoutLevel.appendChild(deviceStatus(device));
            });
            grid.hidden=!grid.childElementCount;
            devicesWithoutLevel.hidden=!devicesWithoutLevel.childElementCount;
        };
    });
})();
