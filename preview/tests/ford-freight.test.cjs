'use strict';
const test=require('node:test'),assert=require('node:assert/strict');
const {readFileSync}=require('node:fs'),{join}=require('node:path');
const source=['map','economy','trade','trade-ai','lords','lords-ai','rules','game','archive']
  .map(k=>readFileSync(join(__dirname,'..','ford-'+k+'.js'),'utf8')).join('\n');
const data=new Map();
const [G,E,R,A]=new Function('localStorage',source+';return [FordGame,FordEconomy,FordRules,FordArchive]')({
  getItem:k=>data.get(k)||null,setItem:(k,v)=>data.set(k,v)
});
function setup(){
  const s=G.create({mode:'lords',factions:['雾港','长原']});
  assert.equal(G.issue(s,0,{type:'build',kind:'mine',point:{x:6,y:21}}),'');
  for(let i=0;i<350;i++)G.step(s);
  assert.ok(s.buildings.find(b=>b.kind==='mine')?.ready);
  for(const u of s.units)delete u.harvest;
  return s;
}
function advance(s,n=1){
  for(let i=0;i<n;i++){
    s.tick++;
    E.step(s,R.spawn,(state,side,code,text)=>state.events.push({side,code,text}));
  }
}
const deliveries=s=>s.events.filter(e=>e.code==='cargo'&&e.side===0);

test('开疆立国合法近城采集站与主城重叠时，驮运队停车不会刷物资',()=>{
  const s=setup(),p=s.players[0],before=p.food;
  const u=R.spawn(s,0,'porter',6,23);
  advance(s,100);
  assert.equal(p.food,before+2); // 10 秒基础收入
  assert.equal(deliveries(s).length,0);
  assert.ok(!u.cargo);
  u.y=21;advance(s);
  assert.equal(u.cargo,20);
  u.y=23;advance(s,300);
  assert.equal(deliveries(s).length,1);
  assert.equal(u.cargo,0);
});

test('取货按站点共用 15 秒间隔，跨边界和存读均不能提前取第二份',()=>{
  const s=setup();
  const a=R.spawn(s,0,'porter',6,21.9),b=R.spawn(s,0,'merchant',7,21);
  advance(s);
  assert.equal(a.cargo,20);
  assert.ok(!b.cargo);
  a.y=22;advance(s);
  assert.equal(a.cargo,0);
  a.y=21.9;advance(s);
  assert.ok(!a.cargo);
  a.y=24;
  assert.equal(A.save(s,0,'manual1'),'');
  const back=A.read('manual1').state,cart=back.units.find(u=>u.id===b.id);
  advance(back,147);
  assert.ok(!cart.cargo);
  advance(back);
  assert.equal(cart.cargo,20);
});

test('联运行商队在己方据点交付七成，停在与采集站重叠处不会续装',()=>{
  const s=setup(),u=R.spawn(s,0,'merchant',6,21);
  advance(s);
  assert.equal(u.cargo,20);
  Object.assign(s.points[0],{active:0,x:6,y:19});
  const before=s.players[0].food;
  advance(s);
  assert.equal(s.players[0].food,before+14);
  advance(s,300);
  assert.equal(u.cargo,0);
  assert.equal(deliveries(s).length,1);
});

test('工业时代回收队照常回收，船坞回收队保留重建抵扣',()=>{
  const s=G.create({era:'industry',factions:['雾港','长原']}),p=s.players[0],start=p.metal;
  R.spawn(s,0,'porter',6,25);
  R.spawn(s,0,'merchant',6,15);
  p.wrecks.push({kind:'camp',x:6,y:25},{kind:'mine',x:6,y:15});
  advance(s);
  assert.equal(p.metal,start+5);
  assert.deepEqual(p.credit,{kind:'mine',metal:10,until:s.tick+600});
  assert.equal(p.wrecks.length,0);
});
