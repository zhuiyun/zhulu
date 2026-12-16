// Reproduce with node preview/tests/balance.cjs
const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const { join } = require('node:path');
const { runInThisContext } = require('node:vm');
const source = readFileSync(join(__dirname, '..', 'skirmish.js'), 'utf8');
const createSkirmish = runInThisContext(`(() => { "use strict"; ${source}\nreturn createSkirmish; })()`);

// Compare identical non-captain slots in an empty arena, swapping sides on
// the same sequence of seeds. A full battle is measured separately below.
const trials = 300, battles = 200, roles = [0, 1, 2];
const rates = roles.map(e => roles.map(w => {
  let wins = 0;
  for (let i = 0; i < trials; i++) {
    const seed = 857 + 5173 * i, s = createSkirmish(seed);
    s.freeplay = true;
    for (const u of s.units) {
      if (u.slot !== 1) { u.hp = 0; continue; }
      u.z = 0;
      assert.ok(s.setRole(u, u.east ? e : w));
    }
    s.start();
    const left = s.units[1], right = s.units[10];
    for (let t = 0; t < 4200 && left.hp && right.hp; t++) s.step(1 / 60);
    assert.ok(!left.hp || !right.hp, `stalled ${e} vs ${w}, seed ${seed}`);
    if (left.hp) wins++;
  }
  return wins / trials;
}));
const percent = value => (100 * value).toFixed(1) + '%';
console.log('1 对 1，行为东方兵种，列为西方兵种，表中为东方胜率，每格 ' + trials + ' 局');
console.table(rates.map(row => row.map(percent)));
for (const a of roles) {
  const b = (a + 1) % 3, rate = (rates[a][b] + 1 - rates[b][a]) / 2;
  console.log(`换边合计，${a} 对 ${b} 胜率 ${percent(rate)}`);
  assert.ok(rate > .50 && rate < .82, 'soft counter regression');
  assert.ok(Math.abs(rates[a][a] - .5) < .10, 'mirror matchup imbalance');
}

let east = 0, hits = 0, blocks = 0, gap = 0, close = 0;
const duration = [];
for (let i = 0; i < battles; i++) {
  const seed = 7359 + i * 131, s = createSkirmish(seed);
  s.start();
  for (let t = 0; t < 5400 && s.phase !== 'finished'; t++) {
    s.step(1 / 60);
    for (const e of s.events) if (e.time === s.time) {
      const a = s.units[e.from], b = s.units[e.to];
      assert.equal(a.partner, b.id);
      assert.equal(b.partner, a.id);
      assert.ok(a.swing >= .5 && b.swing === 0);
      assert.ok(a.gap <= 1.63);
      if (a.gap >= 1.40 && a.gap <= 1.58) close++;
      gap += a.gap;
      hits++;
      if (e.blocked) blocks++;
    }
  }
  assert.equal(s.phase, 'finished', `stalled battle seed ${seed}`);
  assert.notEqual(s.winner, null);
  duration.push(s.time);
  if (s.winner) east++;
}
console.log(`9 对 9，${battles} 局，东方胜 ${east}，西方胜 ${battles-east}，东方胜率 ${percent(east/battles)}`);
console.log(`平均 ${(duration.reduce((a,b)=>a+b,0)/battles).toFixed(1)} 秒，范围 ${Math.min(...duration).toFixed(1)}～${Math.max(...duration).toFixed(1)} 秒`);
console.log(`共 ${hits} 次接触，格挡 ${percent(blocks/hits)}，平均间距 ${(gap/hits).toFixed(3)} 米，1.40～1.58 米占 ${percent(close/hits)}`);
assert.ok(Math.abs(east / battles - .5) < .13, 'army imbalance');
