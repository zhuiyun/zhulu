// Run from the project root with node --test preview/tests/skirmish.test.cjs
const test = require('node:test');
const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const { join } = require('node:path');
const { runInThisContext } = require('node:vm');

// The offline page bundles plain scripts without module exports.
const source = ['skirmish.js', 'arms.js', 'pose.js'].map(file =>
  readFileSync(join(__dirname, '..', file), 'utf8')).join('\n');
const { createSkirmish, soldierPose } = runInThisContext(
  `(() => { "use strict"; ${source}\nreturn {createSkirmish, soldierPose}; })()`);
const tick = 1 / 60;
function advance(sim, seconds) {
  for (let i = 0; i < seconds * 60; i++) sim.step(tick);
}
function pose(unit, time) {
  const matrices = new Float32Array(22 * 16).fill(NaN);
  soldierPose(unit, time, matrices);
  assert.ok(matrices.every(Number.isFinite), `invalid pose for ${unit.id} at ${time}`);
  return matrices;
}

test('双方各九人，初始模型朝向对面', () => {
  const sim = createSkirmish(17);
  assert.equal(sim.units.length, 18);
  assert.equal(sim.units.filter(u => u.east).length, 9);
  for (const u of sim.units) {
    const sign = u.east ? 1 : -1;
    assert.ok(u.x * sign < 0);
    // X component of the chest's local +Z axis, column-major layout.
    assert.ok(pose(u, 0)[8] * sign > .99);
  }
});

test('单兵移动、步态和抵达后停止，未开战时其余单位待命', () => {
  const sim = createSkirmish(23), u = sim.units[0];
  const initial = sim.units.map(v => [v.x, v.z]);
  const phase = u.stride;
  assert.equal(sim.move([0], 0, 0), true);
  advance(sim, .5);
  assert.ok(u.x > initial[0][0] && u.x < 0 && u.walk > 0);
  assert.notEqual(u.stride, phase);
  pose(u, sim.time);
  advance(sim, 3);
  assert.equal(sim.phase, 'ready');
  assert.ok(Math.hypot(u.x, u.z) < .05);
  assert.equal(u.goal, null);
  assert.equal(u.walk, 0);
  assert.deepEqual(sim.units.slice(1).map(v => [v.x, v.z]), initial.slice(1));
});

test('整队前往边角，目标分散且全过程不越界', () => {
  const sim = createSkirmish(37), squad = sim.units.filter(u => !u.east);
  assert.ok(sim.move(squad.map(u => u.id), 40, 30));
  const slots = squad.map(u => u.goal);
  assert.equal(new Set(slots.map(p => [p.x, p.z].join(','))).size, 9);
  for (let i = 0; i < 900; i++) {
    sim.step(tick);
    for (const u of squad) assert.ok(Math.abs(u.x) <= 12 && Math.abs(u.z) <= 9);
  }
  for (const u of squad) {
    assert.equal(u.goal, null);
    assert.ok(u.x >= 8.8 && u.z >= 5.8);
  }
});

test('无效目标与友军不会触发开战，开战后可主动改发移动指令', () => {
  const sim = createSkirmish(41), u = sim.units[9];
  assert.equal(sim.attack([9], 10), false);
  assert.equal(sim.attack([9], 99), false);
  assert.equal(sim.attack([], 0), false);
  assert.equal(sim.move([9], NaN, 0), false);
  assert.equal(sim.phase, 'ready');
  assert.ok(sim.attack([9], 2));
  assert.equal(sim.phase, 'fighting');
  advance(sim, .25);
  assert.equal(u.target, 2);
  assert.ok(sim.move([9], 2, 4));
  assert.equal(u.target, null);
  advance(sim, .75);
  assert.ok(u.z > .4);
});

test('16 个固定种子自动交锋，动作与命中有效且能完成结算', () => {
  for (let i = 0; i < 16; i++) {
    const seed = 7359 + 131 * i, sim = createSkirmish(seed);
    assert.ok(sim.start());
    let contact = false;
    for (let frame = 0; frame < 60 * 70 && sim.phase !== 'finished'; frame++) {
      sim.step(tick);
      if (sim.events.length) contact = true;
      if (i === 0 && frame % 15 === 0) {
        for (const u of sim.units) pose(u, sim.time);
        for (const e of sim.events) assert.ok(sim.time - e.time <= 1.00001);
      }
    }
    assert.ok(contact);
    assert.equal(sim.phase, 'finished', `stalled seed ${seed}`);
    const survivors = sim.units.filter(u => u.hp > 0);
    assert.ok(survivors.length && survivors.every(u => u.east === sim.winner));
    assert.ok(sim.units.every(u => u.hp >= 0 && u.hp <= u.maxHp));
    assert.equal(sim.move([survivors[0].id], 0, 0), false);
  }
});
