'use strict';
// 提取 index.html 里的模拟核心，在 Node 里跑一遍逻辑冒烟测试。
const fs = require('node:fs'), path = require('node:path'), assert = require('node:assert/strict');
const html = fs.readFileSync(path.join(__dirname, 'index.html'), 'utf8');
const m = html.match(/<script id="sim">([\s\S]*?)<\/script>/);
assert.ok(m, '找不到 sim 脚本块');
const Sim = eval(m[1] + '\nSim;');

const run = (g, sec) => { for (let i = 0; i < sec * 30; i++) Sim.step(g, 1 / 30); };

// 1. 地图与寻路
{
  const g = Sim.createGame();
  assert.equal(g.grid.length, Sim.GW * Sim.GH);
  for (const p of g.points) assert.equal(Sim.waterAt(g.grid, p.x, p.y), false, p.name + ' 应在陆地上');
  for (const c of g.camps) assert.equal(Sim.waterAt(g.grid, c.x, c.y), false, '主营应在陆地上');
  const path = Sim.buildPath(g, 300, 1300, 1900, 200);
  assert.ok(path && path.length > 2, '跨海应有路径');
  assert.equal(Sim.waterAt(g.grid, path[path.length - 1].x, path[path.length - 1].y), false);
  for (let i = 0; i < path.length - 1; i++) {
    assert.equal(Sim.blocked(g.grid, path[i].x, path[i].y, path[i + 1].x, path[i + 1].y), false, '路径第 ' + i + ' 段穿过水面');
  }
  assert.ok(Sim.pathLen(path) > 1900, '路径应经过堤道，不应直线穿海');
  console.log('✓ 地图、据点、跨海寻路');
}

// 2. 命令与行军（清掉敌方，保证结果确定）
{
  const g = Sim.createGame();
  g.squads = g.squads.filter(s => s.side === 0);
  g.silver[1] = -1e9;
  const mine = g.squads.filter(s => s.side === 0);
  assert.equal(mine.length, 6);
  const cav = mine.find(s => s.cls === 'cavalry');
  assert.equal(Sim.setOrder(g, cav, 'station', g.points[4]), true);
  run(g, 60);
  assert.ok(Sim.dist(cav, g.points[4]) < 100, '骑兵应抵达南渡，实际距离 ' + Math.round(Sim.dist(cav, g.points[4])));
  assert.equal(g.points[4].owner, 0, '南渡应归我方');
  console.log('✓ 行军、占领');
}

// 3. 战斗与克制：同兵力单挑，克制方应明显占优
{
  const duel = (a, b) => {
    const g = Sim.createGame();
    const A = Sim.mkSquad(g, 0, a, 900, 1200, 0), B = Sim.mkSquad(g, 1, b, 960, 1200, Math.PI);
    g.squads = [A, B];
    for (let i = 0; i < 30 * 90; i++) {
      g.t += 1 / 30;
      for (const s of g.squads) if (s.str > 0) Sim.updateSquad(g, s, 1 / 30);
      g.acc += 1 / 30;
      while (g.acc >= 0.25) { g.acc -= 0.25; Sim.combatTick(g, 0.25); }
      g.squads = g.squads.filter(s => s.str > 0);
      if (g.squads.length < 2 || g.squads.some(s => s.routed)) break;
    }
    const alive = g.squads.filter(s => s.str > 0);
    const standing = alive.filter(s => !s.routed);
    const left = alive.map(s => Math.round(s.str));
    if (standing.length === 1) return { winner: standing[0].side, left };
    return { winner: -1, left };
  };
  const spearCav = duel('spear', 'cavalry'), cavArch = duel('cavalry', 'archer'), archSpear = duel('archer', 'spear');
  assert.equal(spearCav.winner, 0, '枪阵应克骑兵，实际 ' + JSON.stringify(spearCav));
  assert.equal(cavArch.winner, 0, '骑兵应克弓弩，实际 ' + JSON.stringify(cavArch));
  assert.equal(archSpear.winner, 0, '弓弩应克枪阵，实际 ' + JSON.stringify(archSpear));
  const mirror = duel('spear', 'spear');
  assert.ok(mirror.winner === -1 || mirror.left[0] < 8, '同兵种同兵力应两败俱伤，实际 ' + JSON.stringify(mirror));
  console.log('✓ 克制关系：枪克骑、骑克弓、弓克枪；同兵种两败俱伤');
}

// 4. 整局：双方各自为战直到分出胜负
{
  const g = Sim.createGame();
  let guard = 0;
  while (!g.over && guard++ < 30 * 60 * 20) {
    if (guard % 90 === 0) {
      const mine = g.squads.filter(s => s.side === 0 && !s.routed);
      mine.forEach((s, i) => {
        const pts = g.points.filter(p => p.owner !== 0).sort((a, b) => Sim.dist(a, s) - Sim.dist(b, s));
        if (pts.length) Sim.setOrder(g, s, 'station', pts[i % pts.length]);
        else Sim.setOrder(g, s, 'attack', g.camps[1]);
      });
    }
    Sim.step(g, 1 / 30);
  }
  assert.ok(g.over, '整局应在时限内结束');
  assert.ok([0, 1].includes(g.over.winner));
  console.log('✓ 整局可分胜负：' + (g.over.winner === 0 ? '我方' : '敌方') + ' 胜（' + g.over.reason + '），用时 ' + Math.round(g.over.t) + ' 秒');
}

// 5. 招募与经济
{
  const g = Sim.createGame();
  const before = g.squads.filter(s => s.side === 0).length;
  g.silver[0] = 1000;
  const s = Sim.recruit(g, 0, 'artillery');
  assert.ok(s, '应能招募');
  assert.equal(g.squads.filter(x => x.side === 0).length, before + 1);
  assert.equal(Math.floor(g.silver[0]), 1000 - Sim.COST.artillery);
  console.log('✓ 招募与扣费');
}

// 6. 溃退与回营
{
  const g = Sim.createGame();
  g.squads = g.squads.filter(s => s.side === 0);
  g.silver[1] = -1e9;
  const s = g.squads.find(x => x.side === 0 && x.cls === 'spear');
  s.x = 1100; s.y = 1100; s.str = 4;
  run(g, 2);
  assert.equal(s.routed, true, '兵力过低应溃退');
  assert.equal(s.order.type, 'retreat');
  run(g, 90);
  assert.ok(Sim.dist(s, g.camps[0]) < 160, '溃退后应回到主营附近');
  console.log('✓ 溃退与回营');
}

console.log('模拟核心冒烟测试全部通过');
