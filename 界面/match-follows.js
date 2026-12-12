// Windows editor. Only the resulting schedule is shared with tablet viewers.
(function(){
    'use strict';
    window.attachMatchFollows=function(page) {
        const bridge=window.chrome.webview;
        const open=document.createElement('button');
        open.type='button';
        open.className='match-follow-btn manage-follows';
        open.innerHTML='<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M3 7h5m5 0h8M3 17h9m5 0h4"/><circle cx="10" cy="7" r="2.5"/><circle cx="14" cy="17" r="2.5"/></svg><span>管理关注</span>';
        const right=page.querySelector('.match-toolbar-right');
        right.insertBefore(open,right.querySelector('.match-tz'));

        const css=document.createElement('link');
        css.rel='stylesheet';
        css.href='match-follows.css';
        document.head.appendChild(css);
        const modal=document.createElement('dialog');
        modal.id='matchFollows';
        modal.setAttribute('aria-labelledby','mfTitle');
        document.body.appendChild(modal);
        const q=selector=>modal.querySelector(selector);
        const aliases={'巴塞罗那':'巴萨 barca','皇家马德里':'皇马','马德里竞技':'马竞','曼城':'man city',
            '曼联':'man utd','国际米兰':'国米 inter milan','巴黎圣日耳曼':'大巴黎 psg','热刺':'spurs',
            'XG':'xtreme gaming','国际邀请赛':'ti','欧冠':'uefa champions league','梦幻联赛':'dreamleague'};
        let data,choices,tab,group,busy=false;
        const name=n=>english && data.names[n] || n;
        const has=(k,n)=>choices[k].includes(n);
        const toggle=(k,n)=>{choices[k]=has(k,n)?choices[k].filter(v=>v!==n):choices[k].concat(n);};
        const escape=s=>String(s).replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;').replace(/"/g,'&quot;');
        const sym=(kind,on)=>'<svg aria-hidden="true" viewBox="0 0 24 24" width="20" height="20" fill="'+(on?'currentColor':'none')+'" stroke="currentColor" stroke-width="1.8" stroke-linejoin="round" stroke-linecap="round"><path d="'+
            (kind==='stars'?'M12 2L15.1 8.5 22 9.5 17 14.5 18.2 21.7 12 18.2 5.8 21.7 7 14.5 2 9.5 8.9 8.5Z':'M18 9a6 6 0 0 0-12 0c0 5-2.5 6-2.5 8h17C20.5 15 18 14 18 9ZM10 21h4')+'"/></svg>';
        const button=(k,n,label,cls)=>'<button type="button" class="'+cls+'" data-key="'+k+'" data-name="'+escape(n)+'" aria-pressed="'+has(k,n)+'" aria-label="'+escape(name(n)+' · '+(k==='bells'?tr('提醒','Alerts'):tr('关注','Follow')))+'">'+label+'</button>';

        function show(){
            const placeholder=tr('搜索球队或赛事','Search teams or competitions');
            modal.innerHTML='<div class="mf-head"><strong id="mfTitle">'+tr('管理关注','Manage follows')+'</strong>'+
                '<div class="mf-tabs"><button data-tab="football">'+tr('足球','Football')+'</button><button data-tab="dota">Dota 2</button>'+
                '<button data-tab="settings">'+sym('bells',false)+tr('提醒设置','Alerts')+'</button></div>'+
                '<button data-action="close" aria-label="'+tr('关闭','Close')+'">×</button></div>'+
                '<div class="mf-picker"><div class="mf-tags"></div><label class="mf-search">'+
                '<svg aria-hidden="true" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><circle cx="10" cy="10" r="7"/><path d="M15 15l6 6"/></svg>'+
                '<input type="search" autocomplete="off" placeholder="'+placeholder+'" aria-label="'+placeholder+'"></label>'+
                '<div class="mf-body"><div class="mf-nav"></div><div class="mf-results"></div></div></div>'+
                '<div class="mf-settings" hidden></div><div class="mf-foot"><span role="status"></span>'+
                '<button data-action="close">'+tr('取消','Cancel')+'</button><button data-action="save">'+tr('保存','Save')+'</button></div>';
            q('input').oninput=()=>draw(true);
            const selected=page.querySelector('.match-filter-btn[aria-pressed=true]');
            tab=selected && selected.dataset.filter==='dota'?'dota':'football';
            group=Object.keys(data[tab])[0];
            busy=false;
            draw(true);
            modal.showModal();
        }
        function count(){
            const a=choices.stars.length,b=choices.leagues.length,c=choices.types.length?choices.bells.length:0;
            q('[role=status]').textContent=tr('关注 '+a+' 支队伍 · '+b+' 项赛事　'+c+' 支队伍提醒',
                a+' teams · '+b+' competitions · Alerts for '+c+' teams');
        }
        function row(n){
            const id=data.ids[n];
            const crest=id?'<img alt="" loading="lazy" src="https://a.espncdn.com/i/teamlogos/soccer/500/'+id+'.png">':'';
            return '<div class="mf-row"><div class="mf-team"><span class="mf-crest">'+escape(name(n).slice(0,2))+crest+'</span>'+
                escape(name(n))+'</div>'+button('stars',n,sym('stars',has('stars',n)),'mf-star')+
                button('bells',n,sym('bells',has('bells',n)),'mf-bell')+'</div>';
        }
        function banner(n){
            return '<div class="mf-whole"><strong>'+escape(name(n))+'</strong>'+
                button('leagues',n,has('leagues',n)?tr('✓ 已关注','✓ Following'):tr('＋ 关注全部赛程','＋ Follow all fixtures'),'mf-all')+'</div>';
        }
        function draw(reset){
            modal.querySelectorAll('[data-tab]').forEach(b=>b.setAttribute('aria-pressed',b.dataset.tab===tab));
            const settings=tab==='settings';
            q('.mf-picker').hidden=settings;
            q('.mf-settings').hidden=!settings;
            count();
            if(settings){
                const types={early:tr('开赛前 30 分钟','30 minutes before'),start:tr('比赛开始','Match start'),
                    goal:tr('足球进球与比分更正','Football goals and corrections'),series:tr('Dota 2 大比分变化','Dota 2 series score'),
                    final:tr('比赛结束','Match end')};
                q('.mf-settings').innerHTML='<strong>'+tr('Windows 通知','Windows notifications')+'</strong><p>'+
                    tr('仅提醒已开启铃铛的队伍，同场比赛只提醒一次。','Only teams with alerts enabled. No duplicate alerts for the same event.')+'</p>'+
                    Object.keys(types).map(k=>'<label>'+types[k]+'<input type="checkbox" data-type="'+k+'" '+(has('types',k)?'checked':'')+'></label>').join('');
                return;
            }
            const groups=data[tab], keys=Object.keys(groups),pool=Array.from(new Set(Object.values(groups).flat()));
            const stars=choices.stars.filter(n=>pool.includes(n)),leagues=choices.leagues.filter(n=>keys.includes(n));
            const mine=tr('我的关注','Following');
            q('.mf-tags').innerHTML='<span>'+mine+'</span>'+stars.concat(leagues).map(n=>
                button(groups[n]?'leagues':'stars',n,escape(name(n))+'　×','mf-tag')).join('')+
                (!stars.length&&!leagues.length?'<span>'+tr('暂无关注','None yet')+'</span>':'');
            const search=q('[type=search]');
            search.placeholder=tab==='dota'?tr('搜索战队、赛区或赛事','Search teams, regions or tournaments'):tr('搜索球队或赛事','Search teams or competitions');
            search.setAttribute('aria-label',search.placeholder);
            const term=search.value.trim().toLowerCase();
            q('.mf-nav').innerHTML=['mine',...keys].map(n=>'<button data-group="'+escape(n)+'" aria-pressed="'+(!term&&group===n)+'">'+
                escape(n==='mine'?mine:name(n))+(leagues.includes(n)?'<span>★</span>':'')+'</button>').join('');
            const matches=n=>[n,data.names[n],aliases[n]].join(' ').toLowerCase().includes(term);
            const matching=keys.filter(matches);
            const names=term?pool.filter(n=>matches(n)||matching.some(k=>groups[k].includes(n))):group==='mine'?stars:groups[group];
            const title=term?matching.map(banner).join(''):group==='mine'?leagues.map(banner).join(''):banner(group);
            const results=q('.mf-results');
            const oldScroll=results.scrollTop;
            results.innerHTML=title+'<div class="mf-row mf-labels"><span>'+tr('球队 / 战队','Teams')+'</span><span>'+tr('关注','Follow')+
                '</span><span>'+tr('提醒','Alerts')+'</span></div>'+(names.map(row).join('')||'<p>'+tr('暂无匹配的队伍','No matching teams')+'</p>');
            results.scrollTop=reset?0:oldScroll;
        }
        modal.addEventListener('error',e=>{if(e.target.tagName==='IMG')e.target.remove();},true);
        modal.addEventListener('change',e=>{
            if(e.target.dataset.type){toggle('types',e.target.dataset.type);count();}
        });
        modal.addEventListener('cancel',e=>{if(busy)e.preventDefault();});
        modal.addEventListener('click',e=>{
            const b=e.target.closest('button');
            if(!b || busy)return;
            const {action,tab:t,group:g,key:k,name:n}=b.dataset;
            if(action==='close'){modal.close();return;}
            if(action==='save'){
                busy=true;
                b.disabled=true;
                bridge.postMessage('matchFollows:'+JSON.stringify(choices));
                return;
            }
            if(t||g){
                if(t)tab=t;
                group=g||(tab!=='settings'?Object.keys(data[tab])[0]:null);
                q('[type=search]').value='';
                draw(true);
            } else if(k){
                toggle(k,n);
                if(k==='stars'&&!has(k,n)&&has('bells',n))toggle('bells',n);
                if(k==='bells'&&has(k,n)&&!has('stars',n))toggle('stars',n);
                draw(false);
                const target=Array.from(q('.mf-results').querySelectorAll('button')).find(x=>x.dataset.key===k && x.dataset.name===n);
                if(target)target.focus({preventScroll:true});
            }
        });
        open.addEventListener('click',()=>bridge.postMessage('matchFollows'));
        bridge.addEventListener('message',event=>{
            const msg=event.data;
            if(msg.type==='matchFollows'&&!modal.open){
                data=msg;
                choices=msg.choices;
                show();
            } else if(msg.type==='matchFollowsSaved'&&busy){
                busy=false;
                if(msg.ok)modal.close();
                else {
                    q('[data-action=save]').disabled=false;
                    q('[role=status]').textContent=tr('保存失败，请重试','Save failed. Try again.');
                }
            }
        });
    };
})();
