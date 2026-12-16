'use strict';
// 在假的 DOM 里加载界面脚本，用模拟的指针事件验证手势命令。
const fs = require('node:fs'), path = require('node:path'), assert = require('node:assert/strict');
const html = fs.readFileSync(path.join(__dirname, 'index.html'), 'utf8');
const simSrc = html.match(/<script id="sim">([\s\S]*?)<\/script>/)[1];
const uiSrc = html.match(/<script id="ui">([\s\S]*?)<\/script>/)[1];
const Sim = eval(simSrc + '\nSim;');

function makeCtx() {
  const base = { measureText: () => ({ width: 20 }) };
  return new Proxy(base, {
    get(t, k) { if (k in t) return t[k]; if (typeof k === 'symbol') return undefined; return function () {}; },
    set(t, k, v) { t[k] = v; return true; }
  });
}
function makeEl(id) {
  const listeners = {};
  let html = '';
  const el = {
    id, style: {}, _listeners: listeners, _children: [], textContent: '', disabled: false, className: '',
    classList: { toggle() {}, add() {}, remove() {}, contains() { return false; } },
    addEventListener(t, f) { (listeners[t] = listeners[t] || []).push(f); },
    dispatch(t, ev) {
      const e = Object.assign({ preventDefault() {}, stopPropagation() {}, pointerId: 1, pointerType: 'touch', button: 0, clientX: 0, clientY: 0, deltaY: 0 }, ev);
      (listeners[t] || []).forEach(f => f(e));
    },
    appendChild(c) { this._children.push(c); return c; },
    querySelectorAll() { return []; },
    querySelector() { return makeEl('q'); },
    getBoundingClientRect() { return { left: 0, top: 0, width: 148, height: 101 }; },
    setPointerCapture() {}, getContext() { return makeCtx(); }
  };
  Object.defineProperty(el, 'innerHTML', {
    get() { return html; },
    set(v) { html = v; if (v === '') el._children = []; }
  });
  return el;
}
const els = {};
const document = {
  getElementById(id) { return els[id] || (els[id] = makeEl(id)); },
  createElement(tag) { return makeEl(tag); }
};
let rafCb = null;
const win = Object.create(null);
win.addEventListener = (t, f) => { (win._l = win._l || {})[t] = (win._l[t] || []).concat(f); };
win.dispatch = (t, ev) => {
  const e = Object.assign({ preventDefault() {}, stopPropagation() {}, pointerId: 1, pointerType: 'touch', button: 0, clientX: 0, clientY: 0 }, ev);
  ((win._l || {})[t] || []).forEach(f => f(e));
};
win.innerWidth = 390; win.innerHeight = 844; win.devicePixelRatio = 2;
const raf = fn => { rafCb = fn; return 1; };
new Function('document', 'window', 'Sim', 'performance', 'requestAnimationFrame', 'location', uiSrc)
  (document, win, Sim, performance, raf, { hash: '' });

const app = win.__proto;
const cv = document.getElementById('c');
const cards = document.getElementById('cards');
let ts = 1000;
const frames = n => { for (let i = 0; i < n; i++) { ts += 16; rafCb(ts); } };
const sleep = ms => new Promise(r => setTimeout(r, ms));

(async () => {
  // 开局
  document.getElementById('btnGo').dispatch('click');
  frames(5);
  const g = app.game;
  assert.equal(g.squads.filter(s => s.side === 0).length, 6, '我方应有 6 支兵团');
  console.log('✓ 开局：6 支兵团，界面脚本正常加载');

  // 1. 拖拽下令：按住兵团拖到据点
  const cav = g.squads.find(s => s.side === 0 && s.cls === 'cavalry');
  const from = app.w2s(cav.x, cav.y), to = app.w2s(g.points[4].x, g.points[4].y);
  cv.dispatch('pointerdown', { pointerId: 11, clientX: from.x, clientY: from.y });
  win.dispatch('pointermove', { pointerId: 11, clientX: (from.x + to.x) / 2, clientY: (from.y + to.y) / 2 });
  win.dispatch('pointermove', { pointerId: 11, clientX: to.x, clientY: to.y });
  assert.equal(app.gest.mode, 'command', '拖动后应进入命令模式');
  assert.equal(app.gest.target.kind, 'station', '应识别为占领据点');
  win.dispatch('pointerup', { pointerId: 11, clientX: to.x, clientY: to.y });
  assert.equal(cav.order.type, 'station');
  assert.equal(cav.order.point.name, '南渡');
  console.log('✓ 拖拽下令：骑兵 → 占领南渡');

  // 2. 拖回起点取消
  const spear = g.squads.find(s => s.side === 0 && s.cls === 'spear');
  const sp = app.w2s(spear.x, spear.y);
  cv.dispatch('pointerdown', { pointerId: 12, clientX: sp.x, clientY: sp.y });
  win.dispatch('pointermove', { pointerId: 12, clientX: sp.x + 120, clientY: sp.y - 120 });
  win.dispatch('pointermove', { pointerId: 12, clientX: sp.x + 5, clientY: sp.y - 5 });
  win.dispatch('pointerup', { pointerId: 12, clientX: sp.x + 5, clientY: sp.y - 5 });
  assert.equal(spear.order.type, 'idle', '拖回起点应取消命令');
  console.log('✓ 拖回起点：命令取消');

  // 3. 画线行军：手指绕一圈，路径应保留多个途经点
  const arch = g.squads.find(s => s.side === 0 && s.cls === 'archer');
  const a0 = app.w2s(arch.x, arch.y);
  cv.dispatch('pointerdown', { pointerId: 13, clientX: a0.x, clientY: a0.y });
  const pts = [[80, -60], [160, -40], [220, 40], [240, 120]];
  for (const p of pts) win.dispatch('pointermove', { pointerId: 13, clientX: a0.x + p[0], clientY: a0.y + p[1] });
  const drawn = app.gest.path.length;
  win.dispatch('pointerup', { pointerId: 13, clientX: a0.x + 240, clientY: a0.y + 120 });
  assert.ok(drawn >= 3, '画线应记录多个途经点，实际 ' + drawn);
  assert.equal(arch.order.type, 'move');
  assert.ok(arch.path.length >= 3, '行军路径应保留手指轨迹，实际 ' + arch.path.length);
  console.log('✓ 画线行军：路径保留 ' + arch.path.length + ' 个点');

  // 4. 长按轮盘：换成纵队
  const inf = g.squads.find(s => s.side === 0 && s.cls === 'infantry');
  const ip = app.w2s(inf.x, inf.y);
  cv.dispatch('pointerdown', { pointerId: 14, clientX: ip.x, clientY: ip.y });
  await sleep(480);
  assert.equal(app.gest.mode, 'wheel', '长按应打开轮盘');
  const ang = -Math.PI / 2 + Math.PI / 4; // 第 2 格：纵队
  win.dispatch('pointermove', { pointerId: 14, clientX: ip.x + Math.cos(ang) * 60, clientY: ip.y + Math.sin(ang) * 60 });
  assert.equal(app.gest.wheel.hover, 1, '应高亮第 2 格');
  win.dispatch('pointerup', { pointerId: 14, clientX: ip.x + Math.cos(ang) * 60, clientY: ip.y + Math.sin(ang) * 60 });
  assert.equal(inf.form, 'column', '阵型应改为纵队');
  console.log('✓ 长按轮盘：重步改为纵队');

  // 5. 兵团卡：点选 + 拖到地图下令
  const cardEls = cards._children.filter(c => c.className && c.className.indexOf('card') >= 0);
  assert.equal(cardEls.length, 6, '应有 6 张兵团卡');
  const target = g.squads.filter(s => s.side === 0)[4];
  cardEls[4].dispatch('pointerdown', { pointerId: 21, clientX: 200, clientY: 800 });
  win.dispatch('pointerup', { pointerId: 21, clientX: 200, clientY: 800 });
  assert.ok(app.sel.has(target), '点卡应选中对应兵团');
  const card2 = cards._children.filter(c => c.className && c.className.indexOf('card') >= 0)[0];
  const dest = app.w2s(g.points[1].x, g.points[1].y);
  card2.dispatch('pointerdown', { pointerId: 22, clientX: 60, clientY: 800 });
  win.dispatch('pointermove', { pointerId: 22, clientX: dest.x, clientY: dest.y });
  win.dispatch('pointerup', { pointerId: 22, clientX: dest.x, clientY: dest.y });
  const s0 = g.squads.filter(s => s.side === 0)[0];
  assert.equal(s0.order.type, 'station');
  assert.equal(s0.order.point.name, '西桥');
  console.log('✓ 兵团卡：点选与拖卡下令');

  // 6. 撤销
  document.getElementById('btnUndo').dispatch('click');
  assert.equal(s0.order.type, 'idle', '撤销应恢复原命令');
  console.log('✓ 撤销');

  // 7. 暂停中下令
  app.togglePause();
  const t0 = g.t;
  frames(20);
  assert.equal(g.t, t0, '暂停时战局时间不应推进');
  const art = g.squads.find(s => s.side === 0 && s.cls === 'artillery');
  const ap = app.w2s(art.x, art.y), ad = app.w2s(g.points[0].x, g.points[0].y);
  cv.dispatch('pointerdown', { pointerId: 31, clientX: ap.x, clientY: ap.y });
  win.dispatch('pointermove', { pointerId: 31, clientX: ad.x, clientY: ad.y });
  win.dispatch('pointerup', { pointerId: 31, clientX: ad.x, clientY: ad.y });
  assert.equal(art.order.type, 'station', '暂停中应照样能下令');
  console.log('✓ 暂停中下令');

  // 8. 双指轻点切换暂停
  const before = document.getElementById('btnPause').textContent;
  cv.dispatch('pointerdown', { pointerId: 41, clientX: 100, clientY: 300 });
  cv.dispatch('pointerdown', { pointerId: 42, clientX: 200, clientY: 320 });
  win.dispatch('pointerup', { pointerId: 42, clientX: 200, clientY: 320 });
  win.dispatch('pointerup', { pointerId: 41, clientX: 100, clientY: 300 });
  assert.notEqual(document.getElementById('btnPause').textContent, before, '双指轻点应切换暂停');
  console.log('✓ 双指轻点暂停');

  // 9. 双指缩放旋转
  const z0 = app.cam.zoom, r0 = app.cam.rot;
  cv.dispatch('pointerdown', { pointerId: 51, clientX: 150, clientY: 400 });
  cv.dispatch('pointerdown', { pointerId: 52, clientX: 250, clientY: 400 });
  win.dispatch('pointermove', { pointerId: 52, clientX: 300, clientY: 460 });
  win.dispatch('pointerup', { pointerId: 52, clientX: 300, clientY: 460 });
  win.dispatch('pointerup', { pointerId: 51, clientX: 150, clientY: 400 });
  assert.ok(app.cam.zoom > z0, '双指张开应放大');
  assert.ok(Math.abs(app.cam.rot - r0) > 0.05, '双指旋转应转动镜头');
  console.log('✓ 双指缩放与旋转');

  // 10. 全军按钮与招募
  document.getElementById('btnAtk').dispatch('click');
  assert.ok(g.squads.filter(s => s.side === 0).every(s => s.routed || s.order.type !== 'idle'), '全军进攻后不应有闲置兵团');
  g.silver[0] = 500;
  app.openCampMenu();
  const campBox = document.getElementById('camp');
  const recruitBtn = campBox._children[0];
  recruitBtn.dispatch('pointerdown', { pointerId: 61 });
  assert.equal(g.squads.filter(s => s.side === 0).length, 7, '招募后应有 7 支兵团');
  console.log('✓ 全军进攻与主营招募');

  // 11. 连续跑一段，确认渲染循环不报错
  frames(600);
  console.log('✓ 连续渲染 600 帧无异常');

  console.log('界面手势测试全部通过');
})().catch(e => { console.error(e); process.exit(1); });
