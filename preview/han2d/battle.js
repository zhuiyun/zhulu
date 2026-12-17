// Positions are the feet of each sprite, in a 1280 by 720 field.
(() => {
  'use strict';
  const clamp = (x, lo, hi) => Math.max(lo, Math.min(hi, x));
  const distance = (a, b) => Math.hypot(a.x - b.x, a.y - b.y);
  const mounted = new Set(['cavalry', 'lightHorse', 'wind', 'relay']);
  const units = {
    //              health  damage  reach  speed  interval
    cavalry:        [440,   36,     94,    108,   1.25],
    lightHorse:     [255,   20,     292,   123,   1.35],
    wind:           [370,   35,     92,    106,   1.24],
    relay:          [305,   32,     92,    117,   1.12],
    guard:          [400,   20,     63,     61,   1.09],
    palace:         [330,   31,     65,     75,   1.05],
    pike:           [274,   26,    106,     67,   1.19],
    bow:            [177,   20,    410,     71,   1.42],
    crossbow:       [209,   36,    352,     58,   1.94],
    tide:           [180,   21,    384,     76,   1.38]
  };
  const ranks = [
    ['cavalry', 434, 411], ['wind', 379, 275], ['relay', 369, 547],
    ['guard', 263, 331], ['pike', 270, 458], ['palace', 251, 576],
    ['bow', 155, 267], ['crossbow', 151, 387], ['tide', 146, 509]
  ];

  function keepInField(a) {
    a.x = clamp(a.x, 96, 1184);
    a.y = clamp(a.y, 232, 581);
    return a;
  }

  function soldier(era, side, position, id) {
    let [kind, x, y] = position;
    if (side) {
      x = 1280 - x;
      // The opposing vanguard defends behind a spear screen.
      kind = ({cavalry:'pike', pike:'cavalry', wind:'palace', palace:'wind', relay:'guard', guard:'lightHorse'})[kind] || kind;
    }
    const [hp, damage, reach, speed, interval] = units[kind];
    const horse = mounted.has(kind);
    return {
      id, side, key: era + '_' + kind, kind, x, y, hp, max:hp, damage, reach, speed, interval,
      horse, ranged:reach > 190, size: horse ? 44 : 30, height: horse ? 134 : 109,
      order:'guard', left:!!side, target:null, strike:null, dest:null,
      walking:false, stride:0, cooldown:0, hurt:0, fallen:0
    };
  }

  // Stable order for the front rank keeps melee fighters between the archers and the enemy.
  function form(group, point) {
    const rows = Math.ceil(Math.sqrt(group.length));
    const cols = Math.ceil(group.length / rows);
    const mx = (cols - 1) * 53, my = (rows - 1) * 54;
    const cx = clamp(point.x, 96 + mx, 1184 - mx);
    const cy = clamp(point.y, 232 + my, 581 - my);
    const toRight = cx > group.reduce((sum, a) => sum + a.x, 0) / group.length;
    const line = [...group].sort((a, b) => a.reach - b.reach);
    for (let col = 0; col < cols; col++) {
      const row = line.slice(col * rows, (col + 1) * rows).sort((a, b) => a.y - b.y);
      row.forEach((a, i) => {
        a.dest = {
          x:cx + (toRight ? 1 : -1) * (mx - col * 106),
          y:cy + (i - (row.length - 1) / 2) * 108
        };
      });
    }
    return {x:cx, y:cy};
  }

  class Battle {
    constructor(era = 'K') {
      this.era = era;
      this.units = [0, 1].flatMap(side => ranks.map((r, i) => soldier(era, side, r, i + ranks.length * side)));
      this.actors = this.units.slice();
      this.elapsed = 0;
      this.started = false;
      this.result = '';
      this.effects = [];
      this.arrows = [];
    }
    command(order, group, target) {
      if (this.result || !group.length) return;
      if (!this.started && order !== 'guard') {
        this.started = true;
        for (const a of this.actors) if (a.side) a.order = 'advance';
      }
      for (const a of group) {
        a.order = order;
        a.target = order === 'attack' ? target : null;
        a.dest = null;
        a.walking = false;
      }
      if (order === 'move') this.effect('move', form(group, target), 0.66);
      if (order === 'attack') this.effect('aim', target, 0.6);
    }
    effect(kind, p, duration, value = 0) {
      this.effects.push({kind, x:p.x, y:p.y, duration, age:0, value});
    }
    choose(a) {
      if (a.target && a.target.hp > 0) {
        if (a.order !== 'guard' || distance(a, a.target) < a.reach + 8) return a.target;
      }
      if (a.order === 'attack') a.order = 'advance';
      let chosen = null, best = Infinity;
      for (const b of this.actors) {
        if (b.side === a.side || b.hp <= 0) continue;
        const dist = distance(a, b);
        if (a.order === 'guard' && dist > a.reach) continue;
        const weight = dist + Math.abs(a.y - b.y) * 0.45;
        if (weight < best) { best = weight; chosen = b; }
      }
      return chosen;
    }
    hit(a, b) {
      if (b.hp <= 0) return;
      let damage = a.damage;
      if (a.kind === 'pike' && b.horse) damage *= 1.75;
      if (a.horse && !a.ranged && b.ranged) damage *= 1.4;
      if (a.ranged && b.kind === 'guard') damage *= 0.52;
      if (a.kind === 'crossbow' && b.horse) damage *= 1.28;
      damage = Math.round(damage);
      b.hp = Math.max(0, b.hp - damage);
      b.hurt = 0.2;
      this.effect('hit', {x:b.x, y:b.y - b.height * 0.47}, 0.52, damage);
    }
    step(a, dt) {
      a.walking = false;
      a.hurt = Math.max(0, a.hurt - dt);
      a.cooldown = Math.max(0, a.cooldown - dt);
      if (a.strike) {
        const swing = a.strike;
        swing.phase += dt / 0.55;
        if (!swing.sent && swing.phase >= 0.5) {
          swing.sent = true;
          const b = swing.target;
          if (b.hp > 0 && a.ranged) {
            this.arrows.push({from:a, to:b, x:a.x, y:a.y - a.height * 0.57, age:0, duration:Math.max(0.16, distance(a,b) / 630)});
          } else if (distance(a, b) <= a.reach + 21) this.hit(a, b);
        }
        if (swing.phase >= 1) a.strike = null;
        else return;
      }
      if (!a.dest) a.target = this.choose(a);
      const target = a.dest || a.target;
      if (!target) return;
      const dx = target.x - a.x, dy = target.y - a.y, dist = Math.hypot(dx,dy);
      if (Math.abs(dx) > 3) a.left = dx < 0;
      if (a.dest && dist < 4) { a.dest = null; a.order = 'guard'; return; }
      if (!a.dest && dist <= a.reach + 0.1) {
        if (!a.cooldown) {
          a.strike = {target, phase:0, sent:false};
          a.cooldown = a.interval;
        }
        return;
      }
      if (a.order === 'guard') return;
      const step = Math.min(a.speed * dt, dist);
      a.walking = true;
      a.stride += step;
      a.x += dx * step / dist;
      a.y += dy * step / dist;
    }
    separate() {
      for (let i = 0; i < this.actors.length; i++) {
        const a = this.actors[i];
        for (let j = i + 1; j < this.actors.length; j++) {
          const b = this.actors[j];
          // Push formations apart without preventing a short weapon from reaching.
          const dx = b.x - a.x, dy = b.y - a.y;
          const minimum = a.side === b.side ? a.size + b.size + 16 :
            Math.min(a.reach - 4, b.reach - 4, a.size + b.size);
          if (Math.abs(dx) >= minimum || Math.abs(dy) >= minimum) continue;
          const d = Math.hypot(dx, dy);
          if (d >= minimum) continue;
          const force = (minimum - d) * 0.5;
          const sx = d ? force * dx / d : force, sy = d ? force * dy / d : 0;
          a.x -= sx; a.y -= sy;
          b.x += sx; b.y += sy;
        }
        keepInField(a);
      }
    }
    tick(dt) {
      if (!this.started || this.result) return;
      this.elapsed += dt;
      for (const a of this.units) {
        if (a.hp > 0) this.step(a, dt);
        else a.fallen += dt;
      }
      for (const arrow of this.arrows) {
        arrow.age += dt;
        if (arrow.age >= arrow.duration) this.hit(arrow.from, arrow.to);
      }
      this.arrows = this.arrows.filter(p => p.age < p.duration);
      for (const e of this.effects) e.age += dt;
      this.effects = this.effects.filter(e => e.age < e.duration);
      this.actors = this.actors.filter(a => a.hp > 0);
      this.separate();
      if (!this.actors.some(a => a.side === 1)) this.result = '我军告捷';
      else if (!this.actors.some(a => a.side === 0)) this.result = '我军败退';
    }
  }
  globalThis.HanBattle = Battle;
})();
