const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const ui = path.resolve(__dirname, '../界面');
const read = file => fs.readFileSync(path.join(ui, file), 'utf8');
const panel = read('panel.js');
const lanPanel = read('lan-panel.js');
const deviceBattery = read('device-battery.js');
const matchSchedule = read('match-schedule.js');
const index = read('index.html');
const mobile = read('mobile.html');
const shared = read('quota-display.js');
assert(index.indexOf('src="quota-display.js"') >= 0);
assert(index.indexOf('src="quota-display.js"') < index.indexOf('src="panel.js"'));
assert(mobile.includes('<script src="quota-display.js"></script>'));
new vm.Script(panel);
new vm.Script(read('language.js'));
assert(index.includes('src="language.js"'));
new vm.Script(lanPanel);
new vm.Script(deviceBattery);
new vm.Script(read('desktop-options.js'));
new vm.Script(matchSchedule);
new vm.Script(read('match-follows.js'));
for (const block of mobile.matchAll(/<script>([\s\S]*?)<\/script>/g)) new vm.Script(block[1]);

function part(source, start, end) {
    const from = source.indexOf(start);
    const to = source.indexOf(end, from + start.length);
    assert(from >= 0 && to > from, start);
    return source.slice(from, to);
}

const end = Date.UTC(2026, 0, 2, 12);
let now = end - 1;
class Clock extends Date { static now() { return now; } }
const fiveHour = { windowDurationMins: 300, usedPercent: 89, resetsAt: end / 1000 };
const week = { windowDurationMins: 10080, usedPercent: 97, resetsAt: end / 1000 + 3600 };
const estimate = '已重置';
const dash = '—';
const noop = () => {};

function createPage() {
    const elements = new Map();
    const element = id => {
        if (!elements.has(id)) elements.set(id, {
            textContent: dash, style: {}, setAttribute: noop, removeAttribute: noop, insertBefore: noop, getTotalLength: () => 100
        });
        return elements.get(id);
    };
    const context = vm.createContext({
        Date: Clock, window:{}, el: element, lanPanel: false, navigator: { onLine: true },
        document: { createElementNS: () => ({setAttribute(name, value) {this[name]=value;}}) },
        localStorage: { getItem: () => null, setItem: noop },
        gauges: ['#1', '#2', '#3', '#4'].map(color => ({ quotaGauge: { color, value: null } })),
        draw(gauge, color, value) { gauge.quotaGauge = { color, value }; },
        showResetCards: noop, finishSnapshotFlip: noop, updateAccountSnapshot: noop,
        renderNetwork: noop, renderNetworkScores: noop, renderResetForecast: noop, rememberAgent: noop,
        updateMobileAgentOrder: noop, showSnapshot: noop, showTickets: noop
    });
    const run = source => vm.runInContext(source, context);
    run(shared);
    return { context, run, text: id => element(id).textContent };
}

const desktop = createPage();
let deliver;
desktop.context.webview = { addEventListener(_, handler) { deliver = data => handler({ data }); } };
desktop.run([
    part(panel, 'function localTime(', 'function clock('),
    part(panel, 'function finiteNumber(', 'function updateAccountSnapshot('),
    part(panel, 'function weeklyResetTooltip(', 'function showResetCards('),
    part(panel, 'function renderQuotaDial(', 'function showCheck('),
    part(panel, "if (webview) webview.addEventListener('message'", "showConnection('checking');")
].join('\n'));

const reading = (extra = {}) => ({
    ok: true, at: new Date(now).toISOString(), primary: fiveHour, secondary: week, ...extra
});
const betaBackup = reading({ key: 'B', accountName: 'Beta', planType: 'plus' });
const active = (key, name, extra = {}) => deliver(reading({
    type: 'codex', accountKey: key, accountName: name, backupAccounts: key === 'A' ? [betaBackup] : [], ...extra
}));
active('B', 'Beta');
active('A', 'Alpha');
for (const type of ['matchSchedule', 'matchFollows', 'matchFollowsSaved', 'network', 'networkScores', 'resetForecast', 'agentActivity', 'a-new-feature', undefined]) deliver({ type });
assert.deepEqual([desktop.text('left'), desktop.text('accountAlias')], [11, 'Alpha'], 'Feature refresh overwrote Codex');
deliver({ type: 'codex', state: 'syncing' });
assert.deepEqual([desktop.text('left'), desktop.text('accountAlias')], [dash, ''], 'Old account persisted into switch');
active('B', 'Beta', { primary: { ...fiveHour, usedPercent: 25 } });
assert.deepEqual([desktop.text('left'), desktop.text('accountAlias')], [75, 'Beta']);
active('A', 'Alpha', { ok: false, cached: true, state: 'error' });
assert.deepEqual([desktop.text('left'), desktop.text('accountAlias'), desktop.context.accountViews[''].others.length], [11, 'Alpha', 1]);
active('A', 'Alpha', { primary: null, secondary: null });
assert.equal(desktop.context.accountViews[''].others[0].primary, fiveHour, 'Empty response lost the backup reading');
active('A', 'Alpha', { ok: false, cached: true, state: 'error' });
deliver(reading({ type: 'claude', state: 'waiting', ok: false, cached: true }));
deliver(reading({ type: 'antigravity', state: 'waiting', cached: true, ok: false }));

const phone = createPage();
phone.run([
    part(mobile, 'function showMeters(', 'function showSnapshot('),
    part(mobile, 'function show(data)', 'function showTickets(')
].join('\n'));
const mobilePayload = data => ({ ...data, claude: { ...data }, antigravity: { ...data } });
phone.context.show(mobilePayload(reading({ state: 'ready' })));
assert.equal(phone.text('claudeShort'), 11);
assert(!desktop.context.el('soon').estimateIcon && !phone.context.el('shortReset').estimateIcon);

now = end;
desktop.context.updateCountdown(now);
desktop.context.updateClaude();
phone.context.show(mobilePayload(reading({ cached: true, state: 'waiting' })));
for (const page of [desktop, phone]) {
    assert.equal(page.text('antigravityStatus'), '未连接 · 缓存');
    assert.match(page.text(page===desktop?'antigravityLater':'antigravityReset'), /^约 1小时$/);
}
for (const prefix of ['', 'claude', 'antigravity']) {
    const id = (plain, capital) => prefix ? prefix + capital : plain;
    assert.equal(desktop.text(id('left','Left')), 100);
    assert.equal(desktop.text(id('soon','Soon')), estimate);
    assert.equal(desktop.text(id('weekly','Weekly')), '3%');
    assert.equal(phone.text(id('short','Short')), 100);
    assert.equal(phone.text(id('shortReset','ShortReset')), estimate);
    assert.equal(desktop.context.el(id('soon','Soon')).estimateIcon['aria-label'],'预估');
    assert.equal(phone.context.el(id('shortReset','ShortReset')).estimateIcon['aria-label'],'预估');
    assert(!desktop.context.el(id('later','Later')).estimateIcon);
    assert.equal(phone.text(id('weekly','Weekly')), '3%');
}

const newWindow = { ...fiveHour, usedPercent: 20, resetsAt: end / 1000 + 7200 };
active('A', 'Alpha', { primary: newWindow });
deliver(reading({ type: 'claude', primary: newWindow, state: 'ready' }));
deliver(reading({ type: 'antigravity', primary: newWindow, state: 'ready' }));
phone.context.show(mobilePayload(reading({ primary: newWindow, state: 'ready' })));
for (const prefix of ['', 'claude', 'antigravity']) {
    const id = (plain, capital) => prefix ? prefix + capital : plain;
    assert.equal(desktop.text(id('left','Left')), 80);
    assert.equal(desktop.text(id('soon','Soon')), '2 小时 0 分钟');
    assert.equal(phone.text(id('short','Short')), 80);
    assert.equal(phone.text(id('shortReset','ShortReset')), '2h');
    assert(!desktop.context.el(id('soon','Soon')).estimateIcon);
    assert(!phone.context.el(id('shortReset','ShortReset')).estimateIcon);
}
const sameTimeFull = { ...newWindow, usedPercent: 0 };
assert.equal(desktop.context.QuotaDisplay.shortCountdown(sameTimeFull, false, now), '2 小时 0 分钟');
assert.equal(phone.context.QuotaDisplay.shortCountdown(sameTimeFull, false, now, true), '2h');

now = end + 3600000;
desktop.context.updateCountdown(now);
desktop.context.updateClaude();
phone.context.show(mobilePayload(reading({ primary: newWindow, state: 'ready' })));
assert.equal(desktop.text('weekly'), dash);
assert.equal(desktop.text('later'), '待更新');
assert.equal(phone.text('weekly'), dash);
assert.equal(phone.text('reset'), '待更新');
assert.equal(phone.context.QuotaDisplay.remaining(week, true, now), 3, 'Cached weekly history was lost');
assert.equal(phone.context.QuotaDisplay.shortRemaining({ ...fiveHour, windowDurationMins: 60 }, true, now), 11);
assert.equal(phone.context.QuotaDisplay.shortRemaining({ ...fiveHour, resetsAt: null }, true, now), 11);

const beforeEstimate = now;
const expectedReset = (now + 3600000) / 1000;
const claudeWithEstimates = reading({
    type: 'claude', state: 'ready',
    primary: { windowDurationMins: 300, usedPercent: 8, resetsAt: null, estimatedResetsAt: expectedReset },
    secondary: { windowDurationMins: 10080, usedPercent: 14, resetsAt: null, estimatedResetsAt: expectedReset }
});
deliver(claudeWithEstimates);
phone.context.show(mobilePayload(claudeWithEstimates));
assert.equal(desktop.text('claudeShortLabel'), '重置');
assert.equal(desktop.text('claudeSoon'), '1 小时 0 分钟');
assert.equal(desktop.text('claudeLater'), '1小时');
assert.match(desktop.context.el('claudeSoon').title, /^预计重置时间/);
assert.match(desktop.context.el('claudeLater').title, /预计重置时间/);
assert.equal(phone.text('claudeShortReset'), '1h');
assert.equal(phone.text('claudeReset'), '1小时');
assert(desktop.context.el('claudeSoon').estimateIcon && desktop.context.el('claudeLater').estimateIcon);
assert(phone.context.el('claudeShortReset').estimateIcon && phone.context.el('claudeReset').estimateIcon);
now = expectedReset * 1000;
desktop.context.updateClaude();
phone.context.show(mobilePayload(claudeWithEstimates));
assert.deepEqual([desktop.text('claudeLeft'), desktop.text('claudeWeekly')], [100, '86%']);
assert.deepEqual([phone.text('claudeShort'), phone.text('claudeWeekly')], [100, '86%']);
assert.deepEqual([desktop.text('claudeSoon'), desktop.text('claudeLater')], [estimate, dash]);
assert.deepEqual([phone.text('claudeShortReset'), phone.text('claudeReset')], [estimate, dash]);
assert.equal(desktop.text('claudeShortLabel'), '重置');
assert.doesNotMatch(desktop.context.el('claudeSoon').title, /—$/);
assert(desktop.context.el('claudeSoon').estimateIcon && !desktop.context.el('claudeLater').estimateIcon);
assert(phone.context.el('claudeShortReset').estimateIcon && !phone.context.el('claudeReset').estimateIcon);
const cachedClaude = reading({
    type: 'claude', state: 'waiting', ok: false, cached: true, at: claudeWithEstimates.at,
    primary: { ...claudeWithEstimates.primary, usedPercent: 41 },
    secondary: { ...claudeWithEstimates.secondary, usedPercent: 48, estimatedResetsAt: expectedReset + 86400 }
});
now += 7 * 3600000;
deliver(cachedClaude);
phone.context.show(mobilePayload(cachedClaude));
assert.deepEqual([desktop.text('claudeLeft'), desktop.text('claudeWeekly'), desktop.text('claudeSoon')], [100, '52%', estimate]);
assert.deepEqual([phone.text('claudeShort'), phone.text('claudeWeekly'), phone.text('claudeShortReset')], [100, '52%', estimate]);
const display = desktop.context.QuotaDisplay;
assert.equal(display.backupReset(cachedClaude,now,true),estimate);
assert.equal(display.shortRemaining(cachedClaude.primary,true,expectedReset*1000-1),59);
assert.equal(display.shortRemaining({...cachedClaude.primary,resetsAt:now/1000+60},true,now),59);
assert.equal(display.shortRemaining({...cachedClaude.primary,estimatedResetsAt:0},true,now),59);
assert.equal(display.shortRemaining({...cachedClaude.primary,windowDurationMins:60},true,now),59);
const actualAfterEstimate = reading({
    type: 'claude', state: 'ready',
    primary: { windowDurationMins: 300, usedPercent: 13, estimatedResetsAt: null },
    secondary: { windowDurationMins: 10080, usedPercent: 18, estimatedResetsAt: null }
});
deliver(actualAfterEstimate);
phone.context.show(mobilePayload(actualAfterEstimate));
assert.deepEqual([desktop.text('claudeLeft'), desktop.text('claudeWeekly'), desktop.text('claudeSoon')], [87, '82%', dash]);
assert.deepEqual([phone.text('claudeShort'), phone.text('claudeWeekly'), phone.text('claudeShortReset')], [87, '82%', dash]);
assert(!desktop.context.el('claudeSoon').estimateIcon && !phone.context.el('claudeShortReset').estimateIcon);
now = beforeEstimate;

const snapShortFill = { textContent: '', dataset: {}, style: {} };
const snapLongFill = { textContent: '', dataset: {}, style: {} };
const snapResetParent = { toggled: null, classList: { toggle(name, state) { snapResetParent.toggled = [name, state]; } } };
const snapEls = {
    snapshotShort: { firstElementChild: snapShortFill, getAttribute: () => '', setAttribute: noop },
    snapshotLong: { firstElementChild: snapLongFill, getAttribute: () => '', setAttribute: noop },
    snapshotReset: { textContent: '', parentElement: snapResetParent, insertBefore: noop }
};
const origEl = desktop.context.el;
desktop.context.el = id => snapEls[id] || origEl(id);
desktop.context.updateSnapshot({ primary: { usedPercent: 0 }, secondary: week }, now);
assert.equal(snapShortFill.textContent, '100%');
assert.equal(snapEls.snapshotReset.textContent, '未开始');
assert.deepEqual(snapResetParent.toggled, ['done', false]);
desktop.context.updateSnapshot({ primary: { windowDurationMins: 300, usedPercent: 10 }, secondary: week }, now);
assert.equal(snapEls.snapshotReset.textContent, '未知');
desktop.context.updateSnapshot({ primary: sameTimeFull, secondary: week }, end);
assert.equal(snapEls.snapshotReset.textContent, '2 小时 0 分钟');
desktop.context.updateSnapshot({ primary: fiveHour, secondary: week }, end - 1000);
assert.deepEqual(snapResetParent.toggled, ['done', false]);
desktop.context.updateSnapshot({ primary: fiveHour, secondary: week }, end);
assert.deepEqual(snapResetParent.toggled, ['done', true]);
assert.equal(snapShortFill.textContent, '100%');
assert.equal(snapEls.snapshotReset.textContent, '已重置');
assert(snapEls.snapshotReset.estimateIcon);
phone.run(part(mobile, 'function showSnapshot(', 'function show(data)'));
for (const id of ['mobileSnapshotShort', 'mobileSnapshotLong','claudeMobileSnapshotShort','claudeMobileSnapshotLong','antigravityMobileSnapshotShort','antigravityMobileSnapshotLong','grokMobileSnapshotShort','grokMobileSnapshotLong']) {
    Object.assign(phone.context.el(id), { firstElementChild: { style: {} }, lastElementChild: {} });
}
phone.context.show(mobilePayload(reading({ snapshot: { primary: { usedPercent: 0 }, secondary: week } })));
assert.equal(phone.text('mobileSnapshotReset'), '未开始');
phone.context.show(mobilePayload(reading({ snapshot: { primary: newWindow, secondary: week } })));
assert.equal(phone.text('mobileSnapshotReset'), '1h');
const snapPanel = { hidden: true, title: '' };
const snapName = { textContent: '', title: '' };
snapEls.otherAccount = snapPanel;
snapEls.snapshotName = snapName;
desktop.context.showSnapshot({ name: 'Beta', primary: fiveHour, secondary: { resetsAt: Math.floor(now / 1000) + (2 * 24 + 5) * 3600 } }, now);
assert.equal(snapPanel.title, '还有 2天5小时 周额度重置');
assert.equal(snapName.title, '');
desktop.context.showSnapshot({ name: 'Beta', primary: fiveHour, secondary: { resetsAt: Math.floor(now / 1000) + 3600 } }, now);
assert.equal(snapPanel.title, '还有 0天1小时 周额度重置');
desktop.context.showSnapshot({ name: 'Beta', primary: fiveHour, secondary: { resetsAt: Math.floor(now / 1000) + 1800 } }, now);
assert.equal(snapPanel.title, '还有 不到 1 小时 周额度重置');
desktop.context.showSnapshot({ name: 'Beta', primary: fiveHour, secondary: { resetsAt: Math.floor(now / 1000) - 60 } }, now);
assert.equal(snapPanel.title, '周额度重置待更新');
desktop.context.showSnapshot({ name: 'Beta', primary: fiveHour, secondary: null }, now);
assert.equal(snapPanel.title, '周额度重置时间未知');

desktop.run(part(panel, 'function updateAccountSnapshot(', 'function finishSnapshotFlip('));
desktop.context.flipSnapshotPage = noop;
let syncedSnapshot;
desktop.context.webview.postMessage = message => {
    assert(message.startsWith('phoneAlias:FREE:'));
    syncedSnapshot = JSON.parse(message.slice('phoneAlias:FREE:'.length)).snapshot;
};
desktop.context.showAccounts({ accountKey: 'FREE', accountName: 'Free main', backupAccounts: [
    betaBackup, reading({ key: 'C', accountName: 'Charlie' }), reading({ key: 'D', accountName: 'Delta' })
] });
assert.equal(desktop.text('accountAlias'), 'Free main');
for (const [index, name] of ['Beta', 'Charlie', 'Delta'].entries()) {
    desktop.context.updateAccountSnapshot(now + index * 10000);
    assert.equal(snapName.textContent, name);
    assert.equal(syncedSnapshot.name, name);
}
desktop.context.showAccounts({ accountKey: 'FREE', accountName: 'Free main', backupAccounts: [] });
desktop.context.updateAccountSnapshot(now);
assert.equal(snapPanel.hidden, true);
assert(!snapEls.snapshotReset.estimateIcon);
assert.equal(syncedSnapshot, null);

for (const agent of ['claude','antigravity','grok']) {
    const backup = { ...betaBackup, weeklyOnly: agent==='grok', primary: agent==='grok'?null:fiveHour };
    const name = agent+'SnapshotName', key=agent+'-A';
    desktop.context.webview.postMessage = message => {
        assert(message.startsWith('phoneAlias:'+key+':'));
        const row = JSON.parse(message.split(':').slice(2).join(':'));
        assert.equal(row.agent,agent);
        assert.equal(row.snapshot.name,'Beta');
        assert(!('key' in row.snapshot));
    };
    for (const id of ['Short','Long']) {
        const meter = desktop.context.el(agent+'Snapshot'+id);
        Object.assign(meter, { getAttribute:()=>'', firstElementChild:{style:{},dataset:{}}, parentElement:{} });
    }
    desktop.context.el(agent+'SnapshotReset').parentElement=snapResetParent;
    deliver(reading({type:agent,accountKey:key,accountName:'Name',state:'ready',backupAccounts:[backup]}));
    assert.equal(desktop.text(agent+'AccountAlias'),'Name');
    assert.equal(desktop.text(name),'Beta');
    assert.equal(desktop.context.el(agent+'SnapshotShort').parentElement.hidden,agent==='grok');
    phone.context.show({[agent]:reading({displayName:'Name',state:'ready',snapshot:{...backup,name:'Beta'}})});
    assert.equal(phone.text(agent+'MobileSnapshotName'),'Beta');
    assert.equal(phone.text(agent+'Alias'),'Name');
    deliver({type:agent,state:'syncing'});
    assert.equal(desktop.text(agent+'AccountAlias'),'');
    assert.equal(desktop.context.el(agent+'OtherAccount').hidden,true);
    phone.context.show({[agent]:{state:'signedOut'}});
    assert.equal(phone.context.el(agent+'MobileSnapshot').hidden,true);
}
assert.equal(desktop.context.QuotaDisplay.backupReset({primary:{estimatedResetsAt:now/1000+3600}},now,true),'1h');
assert.equal(desktop.context.QuotaDisplay.backupReset({primary:{estimatedResetsAt:null,usedPercent:0}},now,true),'未知');
for (const prefix of ['', 'claude','antigravity','grok']) {
    const id=prefix || 'codex';
    const field=name=>prefix?prefix+name[0].toUpperCase()+name.slice(1):name;
    const weekly={...week,usedPercent:96.8,resetsAt:now/1000+7200};
    for (const [state,cached,label] of [['ready',false,'已连接'],['waiting',true,'未连接 · 缓存'],['error',true,'读取失败 · 缓存']]) {
        const onlyWeek=reading({type:id,primary:null,secondary:weekly,weeklyOnly:true,state,cached,ok:!cached});
        deliver(onlyWeek);
        phone.context.show(prefix?{[prefix]:onlyWeek}:onlyWeek);
        const countdown=(cached?'约 ':'')+'2小时';
        assert.equal(desktop.text(field('left')),3);
        assert.equal(phone.text(field('short')),3);
        for(const page of [desktop,phone]) {
            assert.equal(page.text(field('weekly')),'3%');
            assert.equal(page.text(field('status')),label);
        }
        assert.equal(desktop.text(field('shortLabel')),'周额度重置');
        assert.equal(desktop.text(field('later')),countdown);
        assert.equal(desktop.text(field('soon')),countdown);
        assert.equal(phone.text(field('reset')),countdown);
        assert.equal(phone.text(field('shortReset')),'周额度 · '+countdown);
    }
    const restored=reading({type:id,primary:newWindow,secondary:weekly,state:'ready'});
    deliver(restored);
    phone.context.show(prefix?{[prefix]:restored}:restored);
    assert.equal(desktop.text(field('left')),80);
    assert.equal(phone.text(field('short')),80);
    assert.equal(desktop.text(field('shortLabel')),'重置');
    assert.equal(phone.text(field('status')),'已连接');
}
assert(!/weekly-only[^{}]*\.battery-metric/.test(read('panel.css')));
assert(!/weekly-only[^{}]*\.side/.test(mobile));
assert(lanPanel.includes('safe(renderGrok, data.grok'));
console.log('PASS: independent agent names, mobile snapshots, weekly-only and sign-out.');

const rider = vm.runInNewContext(shared + part(panel, 'function meteorPhrase(', 'var riderMotion=') +
    '({ phrase: meteorPhrase, cadence: meteorCadence })');
assert.equal(rider.phrase(null), '');
assert.equal(rider.cadence(null), 0);
assert.equal(rider.cadence(0), 0);
for (let n = 0; n <= 100; n++) {
    assert.equal(rider.phrase(n), n === 0 ? '歇一歇' : n <= 30 ? '稳稳骑' : n < 70 ? '匀速蹬' : '站起来蹬');
    if (n) assert(rider.cadence(n) > rider.cadence(n - 1));
}
assert(!read('panel.css').includes('.has-snapshot .reset-probability'));
console.log('PASS: forecast rider labels, speed and common rail height.');

const bilingual = createPage();
bilingual.run(part(panel, 'function localTime(', 'function clock('));
bilingual.run(part(panel, 'function paintNetwork(', 'var meteorPalettes='));
bilingual.context.mainlandWarning=true;
bilingual.context.showCheck=noop;
bilingual.context.el('country').parentElement={classList:{toggle:noop}};
bilingual.context.el('address').classList={toggle:noop};
for (const english of [false,true,false]) {
    bilingual.context.english=english;
    const display=bilingual.context.QuotaDisplay;
    const weekly={...week,resetsAt:now/1000+167*3600};
    const short={...fiveHour,resetsAt:now/1000+13200};
    bilingual.context.cardCountdown('',{weeklyOnly:true, secondary:weekly},now);
    assert.equal(bilingual.text('soon'),english?'6d 23h':'6天23小时');
    assert.equal(bilingual.text('shortLabel'),english?'Weekly reset':'周额度重置');
    assert.equal(display.shortCountdown(short,false,now),english?'3h 40m':'3 小时 40 分钟');
    assert.equal(display.status({cached:true,state:'error'}),english?'Error · Cached':'读取失败 · 缓存');
    assert.equal(display.status({ok:true,planType:'plus'}),english?'PLUS · Online':'PLUS · 已连接');
    assert.equal(display.shortCountdown({...short,resetsAt:now/1000},false,now),english?'Reset':'已重置');
    for (const [regionCode,zh,en] of [['us','美国','US'],['JP','日本','JP'],['CN','⚠ 中国大陆出口','⚠ CN']]) {
        bilingual.context.paintNetwork({ip:'192.0.2.8',regionCode},false,'online');
        assert.equal(bilingual.text('country'),english?en:zh);
        assert.equal(bilingual.text('address'),'192.0.2.8');
    }
}
bilingual.context.lanPanel=true;
bilingual.run(part(panel,'function finiteNumber(', 'function updateAccountSnapshot('));
bilingual.run(part(panel,'function weeklyResetTooltip(', 'function updateSnapshot('));
const tabletReading={displayName:'账号 1',snapshot:{name:'账号 2'}};
for (const english of [false,true,false]) {
    bilingual.context.english=english;
    bilingual.context.showAccounts(tabletReading,'');
    bilingual.context.showSnapshot(tabletReading.snapshot,now,'');
    assert.equal(bilingual.text('accountAlias'),english?'Account 1':'账号 1');
    assert.equal(bilingual.text('snapshotName'),english?'Account 2':'账号 2');
    assert.equal(tabletReading.snapshot.name,'账号 2');
}
console.log('PASS: Chinese/English countdowns, cached status, region codes, exit warning and iPad account labels.');

// Legacy iPad Safari JS & CSS compatibility guard
const babelPath = path.resolve(__dirname, '../源码/tablet-build/node_modules/@babel/standalone');
if (fs.existsSync(babelPath)) {
    const Babel = require(babelPath);
    for (const file of ['quota-display.js', 'panel.js', 'lan-panel.js', 'device-battery.js', 'match-schedule.js', 'language.js']) {
        const ast = Babel.packages.parser.parse(read(file), { sourceType: 'script' });
        const checkNode = (node, ancestors) => {
            if (!node || typeof node !== 'object') return;
            if (node.type === 'FunctionDeclaration') {
                const parent = ancestors[ancestors.length - 1];
                const gp = ancestors[ancestors.length - 2];
                assert(!(parent && parent.type === 'BlockStatement' && gp && !/Function/.test(gp.type)),
                    `${file}:L${node.loc.start.line} block-scoped function declaration breaks old iPad Safari strict mode`);
            }
            assert(!(node.type === 'VariableDeclaration' && node.kind !== 'var'),
                `${file}:L${node.loc && node.loc.start.line} uses ${node.kind} (ES6)`);
            assert(!['ArrowFunctionExpression', 'TemplateLiteral', 'SpreadElement', 'OptionalMemberExpression', 'ClassDeclaration'].includes(node.type),
                `${file}:L${node.loc && node.loc.start.line} uses ${node.type} (ES6+)`);
            ancestors.push(node);
            for (const key of Object.keys(node)) {
                if (key === 'loc' || key === 'start' || key === 'end') continue;
                const child = node[key];
                if (Array.isArray(child)) child.forEach(c => checkNode(c, ancestors));
                else if (child && typeof child.type === 'string') checkNode(child, ancestors);
            }
            ancestors.pop();
        };
        checkNode(ast, []);
    }
}
for (const file of ['panel.css', 'device-battery.css', 'match-schedule.css', 'lan-panel.css']) {
    const css = read(file);
    assert(!/\bfont\s*:\s*\d*50\b/.test(css), `${file} uses non-100 font-weight in font shorthand`);
    assert(!/\bfont-weight\s*:\s*\d*50\b/.test(css), `${file} uses non-100 font-weight`);
    assert(!/color-mix\(/.test(css), `${file} uses color-mix() unsupported on old iPad Safari`);
    assert(!/:focus-visible\b/.test(css), `${file} uses :focus-visible which drops rule in old Safari`);
    assert(!/\b(padding|margin)-(inline|block)\s*:/.test(css), `${file} uses logical padding/margin unsupported on old Safari`);
    assert(!/\bplace-items\s*:/.test(css), `${file} uses place-items unsupported on Safari 10`);
    assert(!/#[0-9a-fA-F]{8}\b/.test(css), `${file} uses 8-digit hex color unsupported on old Safari`);
    if (file !== 'panel.css') {
        assert(!/var\(--/.test(css), `${file} uses CSS custom properties unsupported/unreliable on old iPad Safari`);
    } else {
        const themeVars = (css.match(/var\(--[a-zA-Z0-9_-]+/g) || [])
            .filter(v => !['var(--scale', 'var(--start-y', 'var(--end-y', 'var(--start-tilt', 'var(--end-tilt'].includes(v));
        assert.equal(themeVars.length, 0, `panel.css still has theme CSS variables: ${themeVars.join(', ')}`);
    }
}

console.log('PASS: feature refresh, account switch, read failure, snapshot reset, desktop/iPad and iPhone expiry.');
