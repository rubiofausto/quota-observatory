// Bind the fixed labels once. Live readings and user-provided names are rendered separately.
document.addEventListener('DOMContentLoaded',function(){
    var labels={
        '余量观测台':'Quota Observatory','桌面看板':'Dashboard','余量观测':'Quotas','设备电量':'Batteries','比赛预告':'Matches',
        '切换主题':'Change theme','主题、功能与更新':'Theme, features and updates','主题':'Theme',
        '经典黑':'Classic dark','浅色':'Light','新粗野主义':'Neobrutalism','切换为悬浮球':'Floating orb','关闭看板':'Close dashboard',
        '本机功能':'Features','比赛预告和提醒':'Matches and alerts','联网检测和重置预报':'Network and forecasts',
        'iPhone / iPad 看板':'iPhone / iPad dashboard','保存并重启':'Save and restart','检查更新':'Check for updates',
        '账号额度':'Account quotas','其他账号额度':'Other accounts','副账号上次快照':'Last backup account reading',
        '连接中':'Connecting','等待客户端':'Waiting','未连接':'Offline','重置':'Resets in','当前周期剩余':'Current period left',
        '长周期剩余':'Long term left','5 小时剩余':'5h left','每周剩余':'Weekly quota left','长周期重置时间':'Weekly reset',
        '未来 24 小时提前重置概率暂无数据':'Early reset chance in 24h unavailable',
        '未来 24 小时提前重置概率 · UsageReset':'Early reset chance in 24h · UsageReset',
        '网络出口':'Network exit','网络出口与泄露检测':'Network exit and leak checks','Claude AI 出口 IP':'Claude AI exit IP',
        '电脑端未开启联网检测':'Network checks are off on the PC.',
        '联网检测已关闭，可在调色盘菜单中开启':'Network checks are off. Enable them in the theme menu.',
        '等待 Net.Coffee':'Waiting for Net.Coffee','DNS 检测中':'DNS …','WebRTC 检测中':'WebRTC …','WebRTC UDP 检测中':'Checking WebRTC UDP',
        'IP 纯净度':'IP purity','Claude 环境评分（英文测试环境）':'Claude environment score (English test)',
        '已连接的无线设备':'Connected wireless devices','无线设备电量':'Wireless batteries','未报告电量的设备':'Battery level unavailable',
        '管理关注':'Manage follows','赛事筛选':'Match filters','全部赛事':'All','⚽ 足球':'⚽ Football','仅看关注':'Following','北京时间':'Beijing time',
        '正在进行':'Live','实时比分自动刷新':'Scores refresh automatically','正在进行的比赛':'Live matches',
        '即将开赛焦点预告':'Featured matches','即将开赛 · 焦点预告':'Up next','下一场焦点战':'Featured matches',
        '后续赛程':'Upcoming','★ 关注球队 · CN 中国战队':'★ Following · CN Chinese team',
        '正在读取赛程…':'Loading matches…','数据来源：ESPN · OLLO':'Source: ESPN · OLLO'
    };
    ['IP 纯净度','Claude 环境评分（英文测试环境）'].forEach(function(label){
        labels[label+' · 检测中']=labels[label]+' · Checking';
        labels[label+'，检测中']=labels[label]+', checking';
    });
    if(window.quotaOptions && quotaOptions.version)labels['v'+quotaOptions.version+' · 测试版']='v'+quotaOptions.version+' · Beta';
    var bindings=[];
    function bind(node,property){
        var zh=node[property];
        if(Object.prototype.hasOwnProperty.call(labels,zh)){
            bindings.push(function(){node[property]=tr(zh,labels[zh]);});
        }
    }
    var walker=document.createTreeWalker(document.body,NodeFilter.SHOW_TEXT);
    while(walker.nextNode()){
        if(!walker.currentNode.parentElement.matches('.account-alias,.snapshot-name'))bind(walker.currentNode,'data');
    }
    Array.prototype.forEach.call(document.querySelectorAll('[title],[aria-label],[data-label]'),function(node){
        if(node.matches('.account-alias,.snapshot-name'))return;
        ['title','aria-label','data-label'].forEach(function(key){
            var attr=node.getAttributeNode(key);
            if(attr)bind(attr,'value');
        });
    });
    var toggle=document.createElement('button');
    toggle.type='button';
    toggle.id='languageToggle';
    var tools=document.querySelector('.tools');
    tools.insertBefore(toggle,tools.firstChild);
    function apply(){
        document.documentElement.lang=tr('zh-CN','en');
        document.title=tr('余量观测台','Quota Observatory');
        toggle.textContent=tr('EN','中');
        toggle.title=tr('Switch to English','切换到中文');
        toggle.setAttribute('aria-label',toggle.title);
        bindings.forEach(function(update){update();});
        refreshLanguage();
        document.dispatchEvent(new Event('quota-language'));
        if(webview)webview.postMessage(tr('language:zh','language:en'));
    }
    toggle.addEventListener('click',function(){
        english=!english;
        try {localStorage.setItem('quota.language',tr('zh','en'));} catch(e) {}
        apply();
    });
    try {english=localStorage.getItem('quota.language')==='en';} catch(e) {}
    apply();
});
