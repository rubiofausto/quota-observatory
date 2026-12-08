const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const ui = path.resolve(__dirname, '../界面');
const panel = fs.readFileSync(path.join(ui, 'panel.js'), 'utf8');
const mobile = fs.readFileSync(path.join(ui, 'mobile.html'), 'utf8');
assert(panel.includes("未连接 · 缓存"), 'desktop missing disconnected-cache label');
assert(mobile.includes("未连接 · 缓存"), 'mobile missing disconnected-cache label');

const lines = panel.split(/\n/);
function sliceFn(name, nextNames) {
  const start = lines.findIndex(l => l.startsWith('function ' + name + '(') || l.startsWith('function ' + name + ' ('));
  assert(start >= 0, 'missing ' + name);
  let end = lines.length;
  for (const n of nextNames) {
    const i = lines.findIndex((l, idx) => idx > start && (l.startsWith('function ' + n + '(') || l.startsWith('function ' + n + ' (')));
    if (i > start && i < end) end = i;
  }
  return lines.slice(start, end).join('\n');
}

const end = Date.UTC(2026, 0, 2, 12);
let now = end - 1;
class Clock extends Date { static now() { return now; } }
const dash = '—';
const noop = () => {};
const elements = new Map();
const element = id => {
  if (!elements.has(id)) elements.set(id, {
    textContent: dash, title: '', style: {}, dataset: {},
    setAttribute: noop, removeAttribute: noop, getTotalLength: () => 100
  });
  return elements.get(id);
};
const context = vm.createContext({
  Date: Clock, el: element, lanPanel: false, navigator: { onLine: true },
  localStorage: { getItem: () => null, setItem: noop },
  gauges: [0,1,2,3].map(() => ({ quotaGauge: { color: '#0', value: null } })),
  draw(gauge, color, value) { gauge.quotaGauge = { color, value }; },
  showResetCards: noop, cardCountdown: noop, updateClaude: noop,
  Math, String, Number, Object, Array, JSON, isFinite, parseInt, parseFloat
});
const run = source => vm.runInContext(source, context);
run(sliceFn('finiteNumber', ['remaining']));
run(sliceFn('remaining', ['period']));
run('function localTime(date){return ("0"+date.getHours()).slice(-2)+":"+("0"+date.getMinutes()).slice(-2);}');
run(sliceFn('resetTime', ['longCountdown']));
run(sliceFn('cardPart', ['cardCountdown']));
run(sliceFn('renderQuotaCard', ['render']));
run(sliceFn('renderClaude', ['updateClaude']));
run(sliceFn('renderAntigravity', ['showCheck']));

const five = { windowDurationMins: 300, usedPercent: 37, resetsAt: end / 1000 + 3600 };
const week = { windowDurationMins: 10080, usedPercent: 99.7, resetsAt: end / 1000 + 86400 };
context.renderAntigravity({
  type: 'antigravity', state: 'waiting', cached: true, at: new Date(now).toISOString(),
  primary: five, secondary: week, planType: 'PRO'
});
assert.equal(element('antigravityStatus').textContent, '未连接 · 缓存');
assert.equal(String(element('antigravityLeft').textContent), '63');
assert.notEqual(String(element('antigravityWeekly').textContent), dash);
assert.notEqual(String(element('antigravityLeft').textContent), dash);

context.renderClaude({
  type: 'claude', state: 'waiting', cached: true, at: new Date(now).toISOString(),
  primary: five, secondary: week, planType: 'Max'
});
assert.equal(element('claudeStatus').textContent, '未连接 · 缓存');
assert.equal(String(element('claudeLeft').textContent), '63');

console.log('PASS: cache labels and non-empty meters for disconnected agents');
