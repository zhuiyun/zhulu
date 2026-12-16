// 临时分析脚本 2：核对单挑数值为什么和克制表对不上。不属于交付物。
const fs = require('fs');
const html = fs.readFileSync(__dirname + '/index.html', 'utf8');
const Sim = eval(html.match(/<script id="sim">([\s\S]*?)<\/script>/)[1] + '\nSim;');

function duel(a, b, useStep) {
  const g = Sim.createGame({ comp: [] });
  const A = Sim.mkSquad(g, 0, a, 900, 1200, 0);
  const B = Sim.mkSquad(g, 1, b, 980, 1200, Math.PI);
  g.squads = [A, B];
  g.silver = [0, 0];           // 防止电脑招募
  B.aiT = 1e9;                 // 电脑不思考
  const log = [];
  for (let i = 0; i < 30 * 120 && g.squads.length === 2; i++) {
    if (useStep) Sim.step(g, 1 / 30);
    else {
      g.t += 1 / 30;
      for (const s of g.squads) Sim.updateSquad(g, s, 1 / 30);
      g.acc += 1 / 30;
      while (g.acc >= 0.25) { g.acc -= 0.25; Sim.combatTick(g, 0.25); }
      g.squads = g.squads.filter(s => s.str > 0);
    }
    if (i % 300 === 0) log.push(Math.round(g.t) + 's d=' + Math.round(Sim.dist(A, B)) + ' A=' + A.str.toFixed(1) + ' B=' + B.str.toFixed(1) +
      ' fA=' + A.fighting + ' fB=' + B.fighting + ' tA=' + (A.target ? 'y' : 'n') + ' tB=' + (B.target ? 'y' : 'n'));
  }
  return { t: Math.round(g.t), left: g.squads.map(s => s.cls + ':' + Math.round(s.str)), log };
}

for (const [a, b] of [['spear', 'cavalry'], ['spear', 'spear']]) {
  console.log('\n=== ' + a + ' vs ' + b + '（用 step） ===');
  const r = duel(a, b, true);
  r.log.forEach(l => console.log('  ' + l));
  console.log('  结果', JSON.stringify({ t: r.t, left: r.left }));
}
