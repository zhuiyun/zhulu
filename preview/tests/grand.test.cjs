// Run from the project root with node --test preview/tests/grand.test.cjs
const test = require('node:test');
const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const { join } = require('node:path');
const { runInThisContext } = require('node:vm');
const source = ['skirmish.js', 'grand.js'].map(file =>
  readFileSync(join(__dirname, '..', file), 'utf8')).join('\n');
const { createGrandBattle, restoreGrandBattle, battleChecksum } = runInThisContext(
  `(() => { "use strict"; ${source}\nreturn {createGrandBattle, restoreGrandBattle, battleChecksum}; })()`);
const tick = 1 / 60;
const range = (a,b) => Math.hypot(a.x-b.x, a.z-b.z);
const inBounds = u => Math.abs(u.x)<=42 && Math.abs(u.z)<=27;
const near = (a,b) => assert.ok(Math.abs(a-b)<1e-6, `${a} != ${b}`);

test('三种规模均为两军对称列阵，八个兵种的模型与分组匹配', () => {
  assert.equal(createGrandBattle(0).perSide, 72);
  assert.throws(() => createGrandBattle(0, 0));
  for (const n of [36,72,108]) {
    const s=createGrandBattle(8,n);
    assert.ok(s.grand && !s.campaign);
    assert.deepEqual(s.bounds,{x:42,z:27});
    assert.equal(s.units.length, 2*n);
    for (let role=0;role<8;role++) {
      const east=s.ids(true,role), west=s.ids(false,role);
      assert.ok(east.length>0 && east.length===west.length);
      if (role===6 || role===7) assert.equal(east.length,n/36+(role===6?1:0));
      for (let k=0;k<east.length;k++) {
        const u=s.units[east[k]], v=s.units[west[k]];
        assert.ok(u.east && !v.east && u.role===role && v.role===role);
        assert.ok(u.x<0 && inBounds(u) && Math.sin(u.yaw)>0 && Math.sin(v.yaw)<0);
        near(u.x,-v.x); near(u.z,-v.z);
        if (role>=3) assert.equal(u.slot,[1,4,6,8,8][role-3]);
        if (role===3) assert.ok(u.pace>5);
      }
    }
    for (const u of s.units) for (const v of s.units) {
      if (u.id<v.id) assert.ok(range(u,v)>=u.radius+v.radius);
    }
  }
});

test('单骑行进步幅、车轮里程和转向连续，成组指令在边缘留出间距', () => {
  const s=createGrandBattle(19);
  for (const role of [3,7]) {
    const u=s.units[s.ids(true,role)[0]];
    assert.ok(s.move([u.id], 2, u.z));
    for (let i=0;i<65;i++) {
      const old={...u};
      s.step(tick);
      const d=range(old,u);
      near(d/tick,u.speed);
      assert.ok(Math.abs(old.yaw-u.yaw)<.06);
      if (role===3) near((old.stride+d*2*Math.PI/4.4)%(2*Math.PI),u.stride);
      else near(u.roll-old.roll,d/.56);
    }
    assert.ok(u.speed>1);
  }
  const ids=s.ids(false,3);
  assert.ok(s.move(ids,100,100));
  const spots=ids.map(id=>s.units[id].goal);
  assert.ok(spots.every(inBounds));
  s.step(34);
  assert.equal(s.phase,'ready');
  ids.forEach((id,i)=>assert.ok(range(s.units[id],spots[i])<.5));
});

test('指定攻击开战，双方均能即时撤销和重新指定移动', () => {
  const s=createGrandBattle(6,36);
  assert.equal(s.attack([0],1),false);
  assert.equal(s.attack([0],1000),false);
  assert.equal(s.move([],0,0),false);
  assert.equal(s.move([0],NaN,0),false);
  const group=s.ids(false,3);
  assert.ok(s.attack(group,0));
  assert.equal(s.phase,'fighting');
  s.step(.5);
  assert.ok(group.every(i=>s.units[i].focus===0 && s.units[i].target===0));
  assert.ok(s.move(group,36,-22));
  assert.ok(group.every(i=>s.units[i].goal && s.units[i].focus===null && s.units[i].target===null));
  assert.ok(s.attack([0],group[0]));
  assert.equal(s.units[0].focus,group[0]);
});

test('飞行期间不结算伤害，落点区分单体与范围，允许落空', () => {
  for (const role of [4,6]) {
    const s=createGrandBattle(183,36);
    const u=s.units[s.ids(true,role)[0]], v=s.units[36], neighbour=s.units[37];
    // Remove unrelated actors to isolate one projectile in flight.
    for (const a of s.units) if (a!==u && a!==v && a!==neighbour) a.hp=0;
    v.x=neighbour.x=u.x+9; v.z=u.z; neighbour.z=v.z+1.6;
    s.attack([u.id],v.id);
    v.delay=neighbour.delay=1e4;
    for (let i=0;i<600 && !s.arrows.length;i++) s.step(tick);
    assert.equal(s.arrows.length,1);
    const a=s.arrows[0];
    assert.ok(a.from===u.id && a.to===v.id && a.role===role);
    assert.ok(a.arc>0 && a.start===s.time && a.duration>0 && u.swing>=.5);
    assert.ok([a.x0,a.z0,a.x1,a.z1].every(Number.isFinite));
    const copy=restoreGrandBattle(s.snapshot());
    copy.units[v.id].z+=8;
    while (s.time+tick<a.start+a.duration) {
      s.step(tick); copy.step(tick);
      assert.equal(v.hp,v.maxHp);
    }
    s.step(tick); copy.step(tick);
    assert.ok(v.hp<v.maxHp);
    assert.equal(copy.units[v.id].hp,v.maxHp);
    assert.equal(neighbour.hp<neighbour.maxHp,role===6);
    assert.ok(s.events.some(e=>e.from===u.id && e.to===v.id && e.time>=a.start+a.duration-1e-8));
  }
});

test('包含飞行物、手动命令的存档可精确续算，校验失败或数据异常时拒绝读取', () => {
  const s=createGrandBattle(4829);
  s.start();
  for (let i=0;i<1200 && !(s.arrows.some(a=>a.role===6) && s.arrows.some(a=>a.role===4));i++) s.step(tick);
  assert.ok(s.arrows.some(a=>a.role===6) && s.arrows.some(a=>a.role===4));
  s.move(s.ids(true,1),-39,21);
  const save=s.snapshot();
  const restored=restoreGrandBattle(JSON.parse(JSON.stringify(save)));
  for (let i=0;i<1500;i++) { s.step(tick); restored.step(tick); }
  assert.deepEqual(restored.snapshot(),s.snapshot());
  assert.ok(save.time<s.time && save.arrows.length>0);
  assert.throws(()=>restoreGrandBattle({...save,mode:'skirmish'}));
  assert.throws(()=>restoreGrandBattle({...save,time:-1}));
  const {checksum,...fields}=save;
  fields.arrows[0].to=-1;
  assert.throws(()=>restoreGrandBattle({...fields,checksum:battleChecksum(JSON.stringify(fields))}));
});

test('自动混战各规模都能结束，八类角色产生事件并保持场内姿态有效', () => {
  const roles=new Set();
  for (const count of [36,72,108]) {
    const s=createGrandBattle(4829,count);
    s.start();
    for (let i=0;i<60*180 && s.phase==='fighting';i++) {
      s.step(tick);
      if (i%30) continue;
      for (const e of s.events) roles.add(e.role);
      const living=s.units.filter(u=>u.hp);
      for (const u of living) {
        assert.ok(inBounds(u) && Number.isFinite(u.yaw+u.speed+u.stride+u.roll));
        assert.ok([u.walk,u.ready,u.block,u.dodge,u.hurt,u.fall,u.swing].every(v=>v>=0 && v<=1));
        if (u.partner!==null) assert.equal(s.units[u.partner].partner,u.id);
        for (const v of living) if (u.id<v.id) assert.ok(range(u,v)>.7*(u.radius+v.radius));
      }
    }
    assert.equal(s.phase,'finished');
    assert.equal(s.arrows.length,0);
    const e=s.ids(true).length,w=s.ids(false).length;
    assert.ok(!e || !w);
    assert.equal(s.winner,e?true:w?false:null);
    const t=s.time; s.step(1);
    assert.equal(s.time,t);
    assert.equal(s.move(s.ids(true),0,0),false);
  }
  assert.equal(roles.size,8);
});

test('两翼走弧线，分批进场，骑兵和冲车避免整场与同类对顶', () => {
  let horses=0, mountedPairs=0, rams=0, ramPairs=0, retreats=0;
  const bends=new Set();
  for (const seed of [2930,2985,3040,3095]) {
    const s=createGrandBattle(seed);
    s.start();
    const riders=s.ids(true,3).map(i=>s.units[i]);
    assert.ok(riders.some(u=>u.delay>4) && riders.some(u=>u.delay<1));
    const outside=riders.find(u=>Math.abs(u.way.z)>18);
    assert.ok(outside && Math.abs(outside.turn.z)<Math.abs(outside.way.z));
    bends.add(Math.sign(outside.way.z));
    for (let i=0;i<25*60;i++) {
      s.step(tick);
      for (const e of s.events) if (e.time===s.time) {
        if (e.role===3) { horses++; if (s.units[e.to].role===3) mountedPairs++; }
        if (e.role===7) { rams++; if (s.units[e.to].role===7) ramPairs++; }
      }
      if (i===600) {
        const rows=s.units.filter(u=>u.hp && u.east && [0,1,2,5].includes(u.role));
        const x=rows.map(u=>u.x);
        assert.ok(Math.max(...x)-Math.min(...x)>9);
      }
      if (i%10) continue;
      const live=s.units.filter(u=>u.hp), mounted=live.filter(u=>u.role===3);
      for (const u of live) {
        if (u.role===4 && u.dx*Math.sin(u.yaw)+u.dz*Math.cos(u.yaw)<-.5) retreats++;
        if (u.role>=6) for (const v of live) {
          if (v.role<6) assert.ok(range(u,v)>u.radius+v.radius-.28);
        }
      }
      for (const u of mounted) for (const v of mounted) if (u.id<v.id) {
        const head=a=>({x:a.x+1.44*Math.sin(a.yaw),z:a.z+1.44*Math.cos(a.yaw)});
        assert.ok(range(head(u),head(v))>.39);
      }
    }
  }
  assert.equal(bends.size,2);
  assert.ok(horses>0 && mountedPairs<horses*.5);
  assert.ok(rams>0 && ramPairs<rams*.5);
  assert.ok(retreats>0);
});

test('攻门只接管选中的器械，移动和指定攻击能分别取消，普通交战不自动攻门', () => {
  const s=createGrandBattle(7359);
  const [ram]=s.ids(true,7),[cart]=s.ids(true,6);
  assert.equal(s.siege([0,8,999]),false);
  assert.equal(s.phase,'ready');
  assert.ok(s.siege([ram,cart,0]));
  assert.equal(s.phase,'fighting');
  assert.deepEqual(s.units.filter(u=>u.siege).map(u=>u.id),[cart,ram]);
  assert.ok(s.move([ram],-30,12));
  assert.ok(s.attack([cart],s.perSide));
  assert.ok(!s.units[ram].siege && s.units[ram].goal);
  assert.ok(!s.units[cart].siege && s.units[cart].focus===s.perSide);
  s.step(25);
  assert.ok(s.gates.every(g=>g.hp===g.maxHp && !g.hurt && !g.fall));
});

test('双方冲车均可从布阵点攻门，关门受击冒尘、倒塌后结算，动画中可续存', () => {
  for (const east of [true,false]) {
    const s=createGrandBattle(86019,36), gate=s.gates[east?1:0];
    const ids=s.ids(east,7);
    s.move(ids,east?39:-39,-3);
    s.step(60);
    assert.ok(s.siege(ids));
    let dust=false;
    for (let i=0;i<60*15 && gate.hp;i++) {
      s.step(tick);
      if (gate.hurt>0) dust ||= s.events.some(e=>e.gate && e.to===gate.id && e.role===7);
    }
    assert.ok(dust && gate.hp===0 && gate.hurt===1);
    s.step(.8);
    assert.ok(gate.fall>.3 && gate.fall<.6);
    assert.equal(s.phase,'fighting');
    const copy=restoreGrandBattle(s.snapshot());
    s.step(1.2); copy.step(1.2);
    assert.deepEqual(copy.snapshot(),s.snapshot());
    assert.ok(gate.fall===1 && gate.hurt===0);
    assert.equal(s.phase,'finished');
    assert.equal(s.winner,east);
    assert.ok(s.ids(!east).length>0);
  }
});

test('投石落门遵循飞行时间，保留空中目标，非法门索引与生命值拒绝恢复', () => {
  const s=createGrandBattle(86019), gate=s.gates[1];
  s.siege(s.ids(true,6));
  for (let i=0;i<60*35 && !s.arrows.some(a=>a.gate);i++) s.step(tick);
  const a=s.arrows.find(a=>a.gate);
  assert.ok(a && a.role===6 && a.to===gate.id && a.x1===gate.x && Math.abs(a.z1-gate.z)<4);
  assert.ok(a.duration>1 && a.arc>1);
  const save=s.snapshot(), copy=restoreGrandBattle(save);
  for (let i=0;i<180 && gate.hp===gate.maxHp;i++) {
    s.step(tick); copy.step(tick);
    if (s.time<a.start+a.duration-1e-8) assert.equal(gate.hp,gate.maxHp);
  }
  assert.ok(gate.hp<gate.maxHp && gate.hurt>0);
  assert.deepEqual(copy.snapshot(),s.snapshot());
  const {checksum,...fields}=save;
  const shot=fields.arrows.find(a=>a.gate);
  shot.to=-3;
  assert.throws(()=>restoreGrandBattle({...fields,checksum:battleChecksum(JSON.stringify(fields))}));
  shot.to=gate.id;
  fields.gates[1].hp=-4;
  assert.throws(()=>restoreGrandBattle({...fields,checksum:battleChecksum(JSON.stringify(fields))}));
});

// Optional longer check: node preview/tests/grand.test.cjs --balance
// Pair each seed with a run that swaps the sides' opening routes, speed
// samples and action delays. Both use the same simulation RNG from launch.
if (process.argv.includes('--balance')) test('各档规模换边统计', () => {
  function swapOpening(s) {
    const mirror=p=>p && ({x:-p.x,z:-p.z});
    for (let i=0;i<s.perSide;i++) {
      const a=s.units[i],b=s.units[s.perSide+i];
      for (const k of ['pace','delay','cooldown','until']) [a[k],b[k]]=[b[k],a[k]];
      for (const k of ['way','turn']) [a[k],b[k]]=[mirror(b[k]),mirror(a[k])];
    }
  }
  for (const n of [36,72,108]) {
    const results=[[0,0,0],[0,0,0]], duration=[];
    for (let i=0;i<48;i++) for (let swapped=0;swapped<=1;swapped++) {
      const s=createGrandBattle(7359+i*131,n);
      s.start();
      if (swapped) swapOpening(s);
      for (let j=0;j<60*180 && s.phase!=='finished';j++) {
        s.step(1/60);
      }
      if (s.phase!=='finished') throw Error('stall '+n+' '+i);
      duration.push(s.time);
      results[swapped][s.winner===null?2:s.winner?0:1]++;
    }
    duration.sort((a,b)=>a-b);
    const east=results[0][0]+results[1][0], west=results[0][1]+results[1][1];
    console.log(n,'每方人数，原始与换边［东方胜、西方胜、平局］',results,
      '时长秒数［最短、中位、最长］',[duration[0],duration[48],duration.at(-1)].map(t=>t.toFixed(1)));
    assert.ok(Math.abs(east/(east+west)-.5)<.16);
  }
});
