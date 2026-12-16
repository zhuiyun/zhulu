'use strict';
const test=require('node:test'),assert=require('node:assert/strict');
const fs=require('node:fs'),path=require('node:path');
const modules=['map','economy','trade','trade-ai','lords','lords-ai','rules','game','archive'];
const src=modules.map(n=>fs.readFileSync(path.join(__dirname,'../ford-'+n+'.js'),'utf8')).join('\n');
const entries=new Map();
const [G,E,A,T,L,R]=new Function('localStorage',src+';return [FordGame,FordEconomy,FordArchive,FordTrade,FordLords,FordRules]')({
  getItem:k=>entries.get(k)??null,setItem:(k,v)=>entries.set(k,v)
});
function run(s,n){for(let i=0;i<n;i++)G.step(s)}
function roundTrip(s){
  assert.equal(A.save(s,0,'manual1'),'');
  const loaded=A.read('manual1').state;
  assert.equal(loaded.tick,s.tick);
  return loaded;
}
for(const era of ['kingdom','industry'])test(era+' base start, worker rules and save round trip',()=>{
  const s=G.create({mode:'lords',era,army:12});
  for(const side of [0,1]){
    const workers=s.units.filter(u=>u.side===side);
    const buildings=s.buildings.filter(b=>b.side===side);
    assert.equal(buildings.length,1);assert.equal(buildings[0].kind,'base');
    assert.equal(workers.length,4);
    assert.ok(workers.every(u=>u.base==='builder'));
    const res=workers.map(u=>s.resources.find(r=>r.id===u.harvest.target).kind);
    assert.deepEqual(res.sort(),['ore','wood','wood','wood']);
    assert.equal(G.issue(s,side,{type:'train',kind:'builder',building:buildings[0].id}),'');
  }
  run(s,115);
  const crew=s.units.filter(u=>u.side===0);
  assert.equal(crew.length,5);assert.ok(crew.every(u=>u.power===crew[0].power));
  const loaded=roundTrip(s);
  run(s,100);run(loaded,100);
  assert.deepEqual(loaded.resources,s.resources);
  assert.deepEqual(loaded.units,s.units);
});
test('all encounter modes reject hero recruitment and have no hero entry',()=>{
  for(const mode of ['lords','trade','base','points'])for(const era of ['kingdom','industry']){
    const s=G.create({mode,era}),b=s.buildings.find(b=>b.side===0&&b.kind==='base');
    assert.equal(E.catalog(s).hero,undefined);
    assert.ok(G.issue(s,0,{type:'train',kind:'hero',building:b.id}));
    assert.ok(G.issue(s,0,{type:'recruitHero'}));
    assert.equal(b.queue.length,0);
    assert.ok(s.units.every(u=>u.kind!=='hero'));
  }
});
test('old court awards two shared plans exactly once, saved research respects town level',()=>{
  let s=G.create({mode:'lords'});
  for(const u of s.units.filter(u=>u.campId==='n5')){u.hp=1;R.spawn(s,0,'guard',u.x,u.y)}
  run(s,2);
  assert.equal(s.camps[5].winner,0);
  let p=s.players[0];assert.equal(p.plans,2);assert.equal(p.cleared,1);
  const {food,metal}=p;
  const study=branch=>G.issue(s,0,{type:'research',branch});
  assert.equal(study('care'),'');assert.equal(p.plans,1);
  assert.equal(p.food,food);assert.equal(p.metal,metal);
  assert.ok(study('craft'));
  run(s,130);s=roundTrip(s);p=s.players[0];run(s,L.duration-131);
  assert.deepEqual(p.tech,[]);run(s,1);
  assert.deepEqual(p.tech,['care']);assert.ok(study('craft'));
  p.level=2;assert.equal(study('craft'),'');assert.equal(p.plans,0);
  run(s,L.duration);assert.deepEqual(p.tech,['care','craft']);
  assert.equal(p.cleared,1);assert.equal(s.players[1].plans,0);
});
test('base mode skips the point timeout, then uses base durability before camps',()=>{
  const s=G.create({mode:'lords'});s.tick=11999;G.step(s);
  assert.equal(s.result,null);
  s.players[0].cleared=3;s.buildings.find(b=>b.side===0).hp-=120;
  s.tick=L.limit-1;G.step(s);assert.equal(s.result.winner,1);
});
test('caravan stalls while contested and changes hands before scoring on delivery',()=>{
  const s=G.create({mode:'trade'}),emit=()=>{};
  const step=n=>{for(let i=0;i<n;i++){s.tick++;T.step(s,emit)}};
  s.tick=s.trade.next.at-1;step(1);
  const c=s.trade.carts[0],a=s.units.find(u=>u.side===0),b=s.units.find(u=>u.side===1);
  const join=u=>Object.assign(u,{x:c.x,y:c.y});
  join(a);step(30);assert.equal(c.owner,0);
  join(b);const x=c.x;step(10);assert.equal(c.x,x);
  a.x=5;step(49);assert.equal(c.owner,0);step(1);
  assert.equal(c.owner,1);assert.deepEqual(s.score,[0,0]);
  for(let i=0;i<500&&s.trade.carts.length;i++){join(b);step(1)}
  assert.deepEqual(s.score,[0,1]);assert.equal(s.trade.log[0].changes,1);
  assert.deepEqual(roundTrip(s).trade,s.trade);
});
