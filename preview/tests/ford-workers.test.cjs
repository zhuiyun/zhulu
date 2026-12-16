// node --test preview/tests/ford-workers.test.cjs
const test = require('node:test');
const assert = require('node:assert/strict');
const {readFileSync} = require('node:fs');
const {join} = require('node:path');
const {runInThisContext} = require('node:vm');
const source = ['map','economy'].map(n=>readFileSync(join(__dirname,'..','ford-'+n+'.js'),'utf8')).join('\n');
const {FordMap:M,FordEconomy:E}=runInThisContext('(()=>{'+source+'\nreturn {FordMap,FordEconomy}})()');
const copy = s => JSON.parse(JSON.stringify(s));
function setup(era='kingdom',map='valley') {
  M.configure(map,67,era);
  return E.init({tick:0,mode:'lords',units:[],era,events:[]});
}
function spawn(s,side=0,kind='builder',x=8,y=25) {
  const u = {id:s.units.length+1,side,kind,x,y,hp:90,maxHp:90,role:E.catalog(s)[kind].role};
  s.units.push(u);
  return u;
}
const emit = (s,...event) => s.events.push([s.tick,...event]);
function advance(s,ticks) {
  for (let i=0;i<ticks;i++) {s.tick++;M.step(s);E.step(s,spawn,emit)}
}
function until(s,condition,limit=500) {
  for(let i=0;i<limit;i++) {if(condition()) return;advance(s,1)}
  assert.ok(condition(),'超时：'+s.tick+'步');
}
const act = (s,cmd) => assert.equal(E.action(s,0,cmd),'');
const funds = (s,side=0) => [s.players[side].food,s.players[side].metal];
const camp = {type:'build',kind:'camp',slot:'0-land0'};
const mine = {type:'build',kind:'mine',slot:'0-home'};

test('领主模式两岸镜像，八图两时代均可抵达资源，空基地保底恢复招募',()=>{
  for(const map of Object.keys(M.names))for(const era of ['kingdom','industry']){
    const s=setup(era,map);
    assert.deepEqual(s.buildings.map(b=>b.kind),['base','base']);
    assert.deepEqual(funds(s),[330,100]);
    assert.equal(s.resources.length,12);
    for(let i=0;i<6;i++){
      const a=s.resources[i],b=s.resources[i+6];
      assert.deepEqual([a.kind,a.left,a.x,a.y],[b.kind,b.left,84-b.x,b.y]);
      assert.equal(a.total,a.left);
      for(const [j,r] of [a,b].entries()) assert.ok(M.path(s.buildings[j],r,'builder',0));
    }
    const c=E.catalog(s,0).builder;
    assert.deepEqual([c.name,c.food,c.metal,c.seconds,c.level,c.building],['平民',50,0,10,1,'base']);
    assert.equal(c,E.catalog(s).builder);
    assert.match(E.action(s,0,camp),/平民/);
    assert.deepEqual(funds(s),[330,100]);
  }
  const s=setup();
  Object.assign(s.players[0],{food:0,metal:0});
  advance(s,2500);
  assert.deepEqual(funds(s),[50,8]);
  act(s,{type:'train',kind:'builder',building:s.buildings[0].id});
  assert.equal(E.pop(s,0),1);
  advance(s,99);assert.equal(s.units.length,0);
  advance(s,1);assert.equal(s.units[0].kind,'builder');
  for(const [level,cap] of [[1,10],[2,13],[3,16]]){
    s.players[0].level=level;assert.equal(E.cap(s,0),cap);
  }
});

test('资源只在采完扣减，交付才入账，手动改令保存货物，换矿后先送木材',()=>{
  const s=setup(),u=spawn(s),p=s.players[0],r=s.resources[0];
  assert.equal(E.gather(s,0,[u.id],r.id),'');
  until(s,()=>u.harvest.ticks===39);
  const reload=copy(s);
  assert.equal(r.left,r.total);
  for(const state of [s,reload])advance(state,1);
  assert.deepEqual(s,reload);
  assert.equal(r.left,r.total-20);
  assert.deepEqual(u.load,{kind:'wood',amount:20});
  assert.equal(p.food,330+Math.floor(s.tick*12/600));
  assert.equal(M.order(s,[u.id],[{x:11,y:19}]),'');
  E.release(s,[u.id]);
  advance(s,150);
  assert.equal(u.harvest,undefined);
  assert.deepEqual([u.x,u.y],[11,19]);
  assert.deepEqual(u.load,{kind:'wood',amount:20});
  act(s,{type:'gather',ids:[u.id],target:'r2'});
  assert.equal(u.harvest.phase,'return');
  until(s,()=>!u.load);
  assert.equal(p.food,350+Math.floor(s.tick*12/600));
  until(s,()=>u.load?.kind==='ore');
  assert.equal(p.metal,100+Math.floor(s.tick*2/600));
  until(s,()=>!u.load);
  assert.equal(p.metal,108+Math.floor(s.tick*2/600));
});

test('真实寻路两岸同步，重复采集指令不清零，枯竭转移与多工人分配读档一致',()=>{
  const s=setup();
  for(const side of [0,1])for(let i=0;i<4;i++){
    const u=spawn(s,side,'builder',side?76:8,22+i*2);
    assert.equal(E.gather(s,side,[u.id],s.resources[side*6+(i===3?1:0)]),'');
  }
  for(const i of [0,6])s.resources[i].left=33;
  advance(s,75);
  const reload=copy(s);
  for(let t=0;t<600;t++){
    for(const u of s.units){
      const node=s.resources.find(r=>r.id===u.harvest.target);
      const verdict=E.gather(s,u.side,[u.id],u.harvest.target);
      if(node.left)assert.equal(verdict,'');
      else assert.match(verdict,/耗尽/);
    }
    advance(s,1);advance(reload,1);
  }
  assert.deepEqual(s,reload);
  assert.equal(s.resources[0].left,0);
  assert.equal(s.events.filter(e=>e[2]==='supply').length,2);
  assert.deepEqual(funds(s),funds(s,1));
  for(const side of [0,1]){
    const group=s.units.filter(u=>u.side===side);
    assert.equal(new Set(group.slice(0,3).map(u=>u.harvest.slot)).size,3);
    assert.ok(group.slice(0,3).every(u=>u.harvest.target===(side?'r9':'r3')));
    const nodes=s.resources.slice(side*6,side*6+6);
    const actual=nodes.filter(r=>r.kind==='wood').reduce((n,r)=>n+(r.id==='r1'||r.id==='r7'?33:r.total)-r.left,0);
    const held=group.reduce((n,u)=>n+(u.load?.kind==='wood'?u.load.amount:0),0);
    assert.equal(s.players[side].food-330-Math.floor(s.tick*12/600),actual-held);
  }
});

test('建造自动选最近工人，走到场才动工，工人受阻暂停，完工续采并在营地招募',()=>{
  const s=setup(),a=spawn(s,0,'builder',8,25),b=spawn(s,0,'builder',7,21);
  assert.equal(E.gather(s,0,[a.id,b.id],'r1'),'');
  act(s,camp);
  const build=s.buildings.at(-1);
  assert.equal(build.worker,b.id);
  assert.equal(b.buildSite,build.id);
  advance(s,10);
  assert.equal(build.work,2000);
  assert.ok(build.paused);
  until(s,()=>build.progress>0);
  assert.equal(build.work,1990);
  assert.ok(Math.hypot(b.x-build.x,b.y-build.y)<=2);
  b.engaged=true;
  advance(s,30);
  assert.equal(build.work,1990);
  assert.ok(build.paused);
  b.engaged=false;
  advance(s,198);assert.equal(build.ready,false);
  const reload=copy(s);
  for(const state of [s,reload])advance(state,1);
  assert.deepEqual(s,reload);
  assert.ok(build.ready);
  assert.equal(b.buildSite,undefined);
  assert.equal(b.harvest.target,'r1');
  act(s,{type:'train',building:build.id,kind:'guard'});
  assert.match(E.action(s,0,{type:'train',building:build.id,kind:'builder'}),/主基地/);
  advance(s,150);
  assert.equal(s.units.at(-1).kind,'guard');
});

test('指定工人校验，改派后保留工时，工人返回工地复工，阵亡后替补，取消退款并续采',()=>{
  const s=setup(),u=spawn(s,0,'builder',10,20),v=spawn(s,0,'guard'),w=spawn(s,1);
  const before=copy(s);
  for(const worker of [v.id,w.id,42,null])assert.ok(E.action(s,0,{...camp,worker}));
  for(const ids of [[v.id],[u.id,w.id],[u.id,u.id],[]])assert.ok(E.gather(s,0,ids,'r1'));
  assert.deepEqual(s,before);
  act(s,{...camp,worker:u.id});
  const b=s.buildings.at(-1);
  advance(s,25);
  assert.equal(b.work,1750);
  assert.equal(E.gather(s,0,[u.id],'r2'),'');
  advance(s,100);
  assert.equal(b.work,1750);
  assert.ok(b.paused);
  assert.equal(M.order(s,[u.id],[{x:10,y:20}]),'');
  E.release(s,[u.id]);
  until(s,()=>b.work===1740);
  u.hp=0;
  advance(s,1);assert.equal(b.worker,null);
  const replacement=spawn(s);
  assert.equal(E.gather(s,0,[replacement.id],'r1'),'');
  advance(s,1);
  assert.equal(b.worker,replacement.id);
  const food=s.players[0].food;
  act(s,{type:'cancelBuild',building:b.id});
  assert.equal(s.players[0].food,food+60);
  assert.equal(replacement.buildSite,undefined);
  advance(s,1);
  assert.equal(replacement.harvest.target,'r1');
  assert.ok(replacement.route.length);
});

test('采集站就近交付开拓加成，运输途中失站改回主基地，无工人仅有保底',()=>{
  for(const lost of [false,true]){
    const s=setup('industry'),p=s.players[0],u=spawn(s,0,'builder',6,15);
    p.branch='expand';
    act(s,mine);
    advance(s,200);
    const station=s.buildings.at(-1);
    assert.ok(station.ready);
    assert.deepEqual(E.income(s,0),{food:12,metal:2});
    assert.equal(E.gather(s,0,[u.id],'r3'),'');
    until(s,()=>!!u.load);
    assert.equal(u.harvest.depot,station.id);
    if(lost){
      station.hp=0;advance(s,1);
      assert.equal(u.harvest.depot,s.buildings[0].id);
    }
    until(s,()=>!u.load);
    assert.equal(p.food,330-160+Math.floor(s.tick*12/600)+(lost?20:25));
    u.hp=0;
    const before=p.food;
    advance(s,600);
    assert.equal(p.food,before+12);
  }
});

test('工地内手动停止保持待命，重新进场才接续，失去未竣工的建筑后恢复原采集任务',()=>{
  const s=setup(),u=spawn(s,0,'builder',10,20);
  act(s,camp);
  const b=s.buildings.at(-1);
  advance(s,40);
  M.stop(s,[u.id]);E.release(s,[u.id]);
  advance(s,40);
  assert.equal(b.work,1600);
  assert.equal(b.worker,null);
  assert.equal(M.order(s,[u.id],[{x:11,y:21}]),'');
  E.release(s,[u.id]);
  until(s,()=>b.work<1600);
  assert.equal(b.worker,u.id);
  assert.equal(E.gather(s,0,[u.id],'r2'),'');
  const v=spawn(s,0,'builder',8,19);
  assert.equal(E.gather(s,0,[v.id],'r1'),'');
  advance(s,1);
  assert.equal(b.worker,v.id);
  b.hp=0;
  advance(s,1);
  assert.equal(v.buildSite,undefined);
  assert.equal(v.harvest.target,'r1');
  assert.ok(v.route.length);
  assert.ok(!s.buildings.includes(b));
});

test('旧经济无资源或工人限制，旧营地保留原营造队',()=>{
  for(const mode of ['base','points','trade']){
    const s=E.init({mode,tick:0,units:[],events:[]});
    assert.equal(s.resources,undefined);
    assert.equal(E.cap(s,0),6);
    assert.equal(E.catalog(s,0).builder.building,'camp');
    assert.ok(E.gather(s,0,[1],'r1'));
    act(s,mine);advance(s,200);
    assert.ok(s.buildings.at(-1).ready);
    assert.deepEqual(E.income(s,0),{food:100,metal:30});
  }
});
