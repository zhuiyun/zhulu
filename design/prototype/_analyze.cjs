// 临时分析脚本：验证经济死局、节奏与手感阈值。不属于交付物。
const fs = require('fs');
const html = fs.readFileSync(__dirname + '/index.html', 'utf8');
const Sim = eval(html.match(/<script id="sim">([\s\S]*?)<\/script>/)[1] + '\nSim;');

// 给玩家一侧装一个和电脑同级的镜像 bot，用来观察一局的资源与节奏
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

function run(label, drivePlayer, secs) {
  const g = Sim.createGame();
  const rows = [];
  let peakSilver = 0, wasted = 0;
  for (let i = 0; i < secs * 30 && !g.over; i++) {
    if (drivePlayer && i % 30 === 0) botThink(g, 0);
    Sim.step(g, 1 / 30);
    if (g.silver[0] > peakSilver) peakSilver = g.silver[0];
    // 兵团已满时还在涨的银，就是花不出去的银
    if (g.squads.filter(s => s.side === 0).length >= 8) wasted += (2.5 + 1.2 * g.points.filter(p => p.owner === 0).length) / 30;
    if (i % (60 * 30) === 0) rows.push({
      t: Math.round(g.t), silver0: Math.round(g.silver[0]), silver1: Math.round(g.silver[1]),
      n0: g.squads.filter(s => s.side === 0).length, n1: g.squads.filter(s => s.side === 1).length,
      pts: g.points.map(p => p.owner < 0 ? '-' : p.owner).join(''),
      camp0: Math.round(g.camps[0].hp), camp1: Math.round(g.camps[1].hp)
    });
  }
  console.log('\n=== ' + label + ' ===');
  rows.forEach(r => console.log(JSON.stringify(r)));
  console.log('结束:', g.over ? JSON.stringify(g.over) + ' 用时 ' + Math.round(g.over.t) + ' 秒' : '未结束',
    '| 玩家峰值银', Math.round(peakSilver), '| 满编后花不掉的银', Math.round(wasted));
  return g;
}

run('玩家挂机（不抵抗）', false, 16 * 60);
run('玩家用同级 bot 对打', true, 16 * 60);

// 交战时长：同兵力镜像对拼要多久
function duel(a, b) {
  const g = Sim.createGame({ comp: [] });
  const base = Sim.mkSquad(g, 0, a, 900, 1200, 0);
  const B = Sim.mkSquad(g, 1, b, 980, 1200, Math.PI);
  g.squads = [base, B];
  for (let i = 0; i < 30 * 120 && g.squads.length === 2; i++) {
    g.t += 1 / 30;
    for (const s of g.squads) Sim.updateSquad(g, s, 1 / 30);
    g.acc += 1 / 30;
    while (g.acc >= 0.25) { g.acc -= 0.25; Sim.combatTick(g, 0.25); }
    g.squads = g.squads.filter(s => s.str > 0);
  }
  return { t: Math.round(g.t), left: g.squads.map(s => s.cls + ':' + Math.round(s.str)) };
}
console.log('\n=== 单挑时长（24 对 24） ===');
[['spear', 'spear'], ['spear', 'cavalry'], ['cavalry', 'archer'], ['archer', 'spear'], ['infantry', 'archer'], ['artillery', 'spear']]
  .forEach(p => console.log(p.join(' vs '), JSON.stringify(duel(p[0], p[1]))));

// 占领一个中立据点要多久
{
  const g = Sim.createGame({ comp: [] });
  const s = Sim.mkSquad(g, 0, 'spear', 1100, 1090, 0);
  g.squads = [s];
  let t = 0;
  while (g.points[4].owner !== 0 && t < 60) { Sim.step(g, 1 / 30); t += 1 / 30; }
  console.log('\n占领中立据点（单支枪阵）用时', t.toFixed(1), '秒');
}
