// 临时分析脚本 3：把「占点即胜」压掉，观察设计时长（12～16 分钟）下的经济与兵力。不属于交付物。
const fs = require('fs');
const html = fs.readFileSync(__dirname + '/index.html', 'utf8');
const Sim = eval(html.match(/<script id="sim">([\s\S]*?)<\/script>/)[1] + '\nSim;');

function botThink(g, side) {
  for (const s of g.squads) {
    if (s.side !== side || s.routed) continue;
    const o = s.order;
    if (o.type === 'attack' && o.target && (o.target.isCamp ? o.target.hp > 0 : o.target.str > 0)) continue;
    if (o.type === 'station' && o.point && o.point.owner !== side) continue;
    const camp = g.camps[side];
    let threat = null, td = 430;
    for (const e of g.squads) { if (e.side === side || e.str <= 0) continue; const d = Sim.dist(e, camp); if (d < td) { td = d; threat = e; } }
    if (threat) { Sim.setOrder(g, s, 'attack', threat); continue; }
    const e = Sim.nearestEnemy(g, s, 380);
    if (e) { Sim.setOrder(g, s, 'attack', e); continue; }
    const pts = g.points.filter(p => p.owner !== side).sort((a, b) => Sim.dist(a, s) - Sim.dist(b, s));
    if (pts.length) { Sim.setOrder(g, s, 'station', pts[0]); continue; }
    Sim.setOrder(g, s, 'attack', g.camps[1 - side]);
  }
  const mine = g.squads.filter(s => s.side === side && s.str > 0).length;
  if (mine < 7 && g.silver[side] >= 160) {
    const cls = ['spear', 'cavalry', 'archer', 'infantry', 'artillery'][Math.floor(Math.random() * 5)];
    if (g.silver[side] >= Sim.COST[cls]) Sim.recruit(g, side, cls);
  }
}

const g = Sim.createGame();
let deaths = [0, 0], recruits = [0, 0], routs = [0, 0];
let prevIds = new Set(g.squads.map(s => s.id));
let prevCount = 6;
console.log('t(秒) | 银0 银1 | 兵团0 兵团1 | 据点 | 主营0 主营1');
for (let i = 0; i < 16 * 60 * 30; i++) {
  if (i % 30 === 0) botThink(g, 0);
  Sim.step(g, 1 / 30);
  if (g.over && g.over.reason === 'hold') g.over = null;   // 压掉占点胜利，只看 16 分钟
  const ids = new Set(g.squads.map(s => s.id));
  for (const id of prevIds) if (!ids.has(id)) deaths[0]++;   // 粗略：阵亡计数（双方合计）
  prevIds = ids;
  while (g.events.length) {
    const ev = g.events.shift();
    if (ev.type === 'rout') routs[ev.side]++;
  }
  if (i % (120 * 30) === 0) {
    console.log(String(Math.round(g.t)).padStart(4) + ' | ' +
      String(Math.round(g.silver[0])).padStart(4) + ' ' + String(Math.round(g.silver[1])).padStart(4) + ' | ' +
      g.squads.filter(s => s.side === 0).length + ' ' + g.squads.filter(s => s.side === 1).length + ' | ' +
      g.points.map(p => p.owner < 0 ? '-' : p.owner).join('') + ' | ' +
      Math.round(g.camps[0].hp) + ' ' + Math.round(g.camps[1].hp));
  }
}
console.log('16 分钟内溃退次数： 我方', routs[0], '敌方', routs[1]);
console.log('结束时是否已分胜负：', g.over ? JSON.stringify(g.over) : '否');

// 满编后银还能做什么：模拟一支兵团都没有损失时的收入
const g2 = Sim.createGame();
g2.points.forEach(p => { p.owner = 0; });
for (let i = 0; i < 16 * 60 * 30; i++) { g2.silver[0] += (2.5 + 1.2 * 5) / 30; }
console.log('若占满 5 点且不招兵，16 分钟末银：', Math.round(g2.silver[0]));
