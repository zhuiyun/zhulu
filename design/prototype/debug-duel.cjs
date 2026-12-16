'use strict';
const fs = require('node:fs'), path = require('node:path');
const html = fs.readFileSync(path.join(__dirname, 'index.html'), 'utf8');
const Sim = eval(html.match(/<script id="sim">([\s\S]*?)<\/script>/)[1] + '\nSim;');
const g = Sim.createGame();
const A = Sim.mkSquad(g, 0, 'spear', 900, 1200, 0), B = Sim.mkSquad(g, 1, 'cavalry', 960, 1200, Math.PI);
g.squads = [A, B];
for (let i = 0; i < 30 * 40; i++) {
  g.t += 1 / 30;
  for (const s of g.squads) if (s.str > 0) Sim.updateSquad(g, s, 1 / 30);
  g.acc += 1 / 30;
  while (g.acc >= 0.25) { g.acc -= 0.25; Sim.combatTick(g, 0.25); }
  g.squads = g.squads.filter(s => s.str > 0);
  if (i % 30 === 0) console.log('t=' + g.t.toFixed(1), g.squads.map(s => s.cls + ' str=' + s.str.toFixed(2) + ' x=' + s.x.toFixed(0) + ' tgt=' + (s.target ? s.target.cls : '-') + ' fight=' + s.fighting + ' routed=' + s.routed + ' order=' + s.order.type).join(' | '));
  if (g.squads.length < 2) { console.log('有人阵亡 t=' + g.t.toFixed(1)); break; }
}
