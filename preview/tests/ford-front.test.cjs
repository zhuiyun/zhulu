// node --test preview/tests/ford-front.test.cjs
'use strict';
const test=require('node:test');
const assert=require('node:assert/strict');
const {readFileSync}=require('node:fs');
const {join}=require('node:path');
const {runInThisContext}=require('node:vm');
const source=['ford-map','ford-economy','ford-rules','ford-game','realm','ford-front']
  .map(k=>readFileSync(join(__dirname,'..',k+'.js'),'utf8')).join('\n');
const [World,Front,Game]=runInThisContext('(()=>{'+source+';return [Realm,FordFront,FordGame]})()');
const copy=o=>JSON.parse(JSON.stringify(o));
const storage=()=>({
  data:new Map(),getItem(k){return this.data.get(k)||null;},setItem(k,v){this.data.set(k,v);},
  removeItem(k){this.data.delete(k);}
});
function context(s,wall=10000){
  const ctx={s,front:s.front,wall,calls:0,reports:[]};
  ctx.onReturn=(result,at)=>{
    ctx.calls++;ctx.reports.push({result,at});
    return result?World.resolveFront(s,result):'';
  };
  return ctx;
}
function setup(attack=5,defense=3,era='kingdom'){
  const s=World.create({size:36,era,seed:177});
  s.cells[30].n=attack+2;
  s.cells[31].owner=1;s.cells[31].n=defense;
  assert.equal(World.startFront(s,30,31,attack),'');
  const ctx=context(s);
  return {s,ctx,run:Front.open(ctx,ctx.wall)};
}
function steps(run,k){
  for(let i=0;i<k;i++)Front.step(run);
}

test('全境 77 对 54 名士兵进入三维前线，每人独立出生和保存，整队接受移动命令',()=>{
  const {run}=setup(77,54,'kingdom'),battle=run.battle;
  assert.deepEqual(Front.remaining(battle),[77,54]);
  assert.equal(new Set(battle.units.map(u=>u.x+','+u.y)).size,131);
  const ids=battle.units.filter(u=>u.side===0).map(u=>u.id);
  assert.equal(Game.issue(battle,0,{type:'move',ids,points:[{x:42,y:25}]}),'');
  steps(run,2);
  const restored=Game.restore(JSON.stringify(battle));
  assert.equal(restored.units.filter(u=>u.side===0&&u.route.length).length,77);
  assert.deepEqual(Front.remaining(restored),[77,54]);
});

test('两年代接管均严格借用真实队数，禁用基地经营、征募和被动生产',()=>{
  for(const era of ['kingdom','industry']){
    const {run,s}=setup(12,12,era),b=run.battle;
    assert.equal(b.lease.token,s.front.token);assert.equal(b.lease.required,2);
    assert.equal(b.era,era);assert.equal(b.map,s.front.map);assert.equal(b.seed,s.front.seed);
    assert.equal(b.units.length,24);assert.deepEqual(Front.remaining(b),[12,12]);
    assert.deepEqual(b.players.map(p=>p.faction),s.front.factions);
    const camp=b.buildings.find(x=>x.kind==='camp'&&x.side===0);
    // Explicitly make the order affordable and free one slot. Refusal must
    // come from the tactical limit, not a temporary stock or population cap.
    b.units.splice(1,1);
    b.players[0].food=2000;b.players[0].metal=2000;
    assert.ok(Game.issue(b,0,{type:'train',building:camp.id,kind:'guard'}));
    assert.ok(Game.issue(b,0,{type:'build',kind:'mine',slot:'home'}));
    b.players[0].food=0;b.players[0].metal=0;
    steps(run,120);
    for(const p of b.players)assert.deepEqual([p.food,p.metal],[0,0]);
    assert.ok(b.buildings.every(x=>!x.queue.length));
    assert.deepEqual(Front.remaining(b),[11,12]);
    assert.equal(s.time,12);
  }
});

test('联合补算与逐步执行一致，存读边界不重复推进全境时钟',()=>{
  const {run,s}=setup(4,3,'industry'),db=storage();
  const other=Front.open(context(copy(s)),10000);
  const cmd={type:'move',ids:[1],points:[{x:42,y:25}]};
  for(const r of [run,other])assert.equal(Game.submit(r.battle,0,cmd),'');
  steps(run,217);
  assert.equal(Front.catchUp(other,21700),21.7);
  assert.deepEqual(copy(other.battle),copy(run.battle));
  assert.equal(other.world.time,s.time);assert.equal(s.time,21);
  assert.equal(Front.save(run,db,true,31700),true);
  const frame=World.latest(db),restored=Front.open(context(frame.s,frame.wall),34000);
  steps(run,23);
  assert.equal(restored.world.time,24);
  assert.deepEqual(copy(restored.battle),copy(run.battle));
  assert.deepEqual(copy(restored.world.cells),copy(s.cells));
  assert.equal(Front.catchUp(restored,-1),0);
  assert.equal(Front.catchUp(restored,Number.NaN),0);
  assert.equal(Front.save(restored,db,false,34000),true);
  const frozen=Front.open(context(World.latest(db).s,34000),999999);
  assert.equal(frozen.battle.tick,240);assert.equal(frozen.paused,true);
  assert.equal(frozen.world.time,24);
});

test('至少一方只有一队时允许单点计分；单点仍需满足三分钟和 420 分条件',()=>{
  for(const [x,y] of [[1,4],[4,1],[2,2]]){
    const {run}=setup(x,y),b=run.battle;
    const one=Math.min(x,y)===1;
    assert.equal(b.lease.required,one?1:2);
    b.points[0].owner=0;
    b.tick=1799;steps(run,1);assert.equal(b.score[0],0);
    steps(run,10);assert.equal(b.score[0],one?1:0);
    assert.equal(b.result,null);
    b.score[0]=419;steps(run,10);
    if(one)assert.equal(b.result.winner,0);
    else assert.equal(b.result,null);
  }
});

test('一方无余队即结算，战报、退回、失败重试和重复退出都不会生成新队伍',()=>{
  for(const dead of [0,1]){
    const {run,s,ctx}=setup(),db=storage(),b=run.battle;
    assert.ok(Front.leave(run,'result',db,11000));
    assert.equal(ctx.calls,0);
    b.units=b.units.filter(u=>u.side!==dead);
    Front.step(run);assert.equal(b.result.winner,1-dead);
    const end=copy(b);steps(run,10);assert.deepEqual(copy(b),end);
    assert.equal(Front.catchUp(run,30000),0);
    const failing=storage();failing.setItem=()=>{throw Error('quota');};
    assert.ok(Front.leave(run,'result',failing,12000));assert.equal(run.closed,false);
    assert.equal(ctx.calls,0);assert.ok(s.front);
    assert.equal(Front.leave(run,'result',db,13000),'');
    assert.equal(ctx.calls,1);assert.equal(run.closed,true);
    assert.equal(s.front,null);assert.equal(s.cells[31].owner,1-dead);
    assert.equal(s.cells[31].n,dead===0?3:5);
    const snapshot=copy(s);
    assert.ok(Front.leave(run,'withdraw',db,14000));assert.equal(Front.save(run,db,true),false);
    assert.deepEqual(copy(s),snapshot);
  }
  const {run,s}=setup();
  run.battle.units.splice(1,2);
  assert.equal(Front.leave(run,'withdraw',storage()),'');
  assert.equal(s.cells[30].n,5);assert.equal(s.cells[31].n,3);
  assert.deepEqual(s.lastFront.losses,[2,0]);
});

test('损坏的战场、错配令牌及重复编号不能作为接管快照恢复',()=>{
  const {s}=setup();
  assert.throws(()=>Front.open({...context(s),front:copy(s.front)}));
  for(const mutate of [
    b=>b.seed++,b=>b.lease.token='stale',b=>b.units[1].id=b.units[0].id,
    b=>b.units[0].side=1,b=>b.lease.origin[1].pop()
  ]){
    const derived=copy(s);
    mutate(derived.front.resume.state);
    assert.throws(()=>Front.open(context(derived)));
  }
});
