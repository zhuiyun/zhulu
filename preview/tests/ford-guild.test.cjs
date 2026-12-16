// node --test preview/tests/ford-guild.test.cjs
const test = require('node:test');
const assert = require('node:assert/strict');
const {readFileSync} = require('node:fs');
const {join} = require('node:path');
const {runInThisContext} = require('node:vm');
const src = readFileSync(join(__dirname,'..','ford-economy.js'),'utf8');
const E = runInThisContext('(()=>{'+src+'\nreturn FordEconomy})()');
const copy = s => JSON.parse(JSON.stringify(s));
const setup = (mode='trade',era='kingdom') => E.init({
  tick:0,mode,era,units:[],events:[],points:[7,25,43].map(y=>({x:42,y,active:-1,owner:-1}))
});
const site = (s,side,kind) => s.buildings.find(b=>b.side===side && b.kind===kind);
const funds = p => [p.food,p.metal];
const sign = (s,side,branch) => E.action(s,side,{type:'charter',branch});
const train = (s,b,kind) => assert.equal(E.action(s,b.side,{type:'train',building:b.id,kind}),'');
function spawn(s,side,kind,x,y) {
  const u = {id:s.units.length+1,kind,side,x,y,hp:50,maxHp:50,start:s.tick};
  s.units.push(u);
  return u;
}
const emit = (s,...args) => s.events.push([s.tick,...args]);
function advance(s,n) {
  for(let i=0;i<n;i++) {s.tick++;E.step(s,spawn,emit)}
}

test('商路专属收益按有效控制权逐步结算，易手不丢余数，整分可与开拓叠加',()=>{
  const s=setup(), [a,b]=s.players;
  Object.assign(s.points[0],{owner:1,active:0});
  Object.assign(s.points[2],{owner:0,active:1});
  assert.deepEqual(E.income(s,0),{food:100,metal:20});
  assert.deepEqual(E.income(s,1),{food:60,metal:32});
  advance(s,151);
  s.points[0].active=s.points[2].active=-1;
  advance(s,73);
  s.points[0].active=1;s.points[2].active=0;
  advance(s,376);
  assert.deepEqual(funds(a),[330,107]);
  assert.deepEqual(funds(b),[345,103]);
  assert.deepEqual([a.foodCarry,a.metalCarry,b.foodCarry,b.metalCarry],[40,312,40,12]);
  a.branch='expand';
  assert.equal(E.action(s,0,{type:'build',kind:'mine',slot:'0-home'}),'');
  advance(s,200);
  s.points[0].active=0;
  assert.deepEqual(E.income(s,0),{food:150,metal:42});
});

test('中镇只改变当前招募速度，营地、工坊可同时受益，不改变基地升级工时',()=>{
  for(const era of ['kingdom','industry']){
    const s=setup('trade',era),a=s.players[0],camp=site(s,0,'camp');
    Object.assign(a,{level:2,branch:'drill',food:2000,metal:2000});
    s.points[1].active=0;
    assert.equal(E.action(s,0,{type:'build',kind:'workshop',slot:'0-land1'}),'');
    const workshop=site(s,0,'workshop');
    advance(s,249);assert.equal(workshop.ready,false);
    advance(s,1);assert.ok(workshop.ready);
    assert.equal(E.action(s,0,{type:'upgrade'}),'');
    train(s,camp,'guard');train(s,workshop,'porter');train(s,site(s,1,'camp'),'guard');
    assert.equal(camp.queue[0].left,10.2);
    assert.equal(workshop.queue[0].left,20);
    assert.equal(site(s,1,'camp').queue[0].left,15);
    advance(s,101);assert.equal(s.units.length,0);
    advance(s,99);
    assert.deepEqual(s.units.map(u=>[u.side,u.kind,u.start]),[[0,'guard',352],[1,'guard',400],[0,'porter',450]]);
    assert.equal(a.upgrade.left,30);
  }
});

test('中镇易手保留累计工时，取消与下一单交接立即刷新剩余秒数',()=>{
  const s=setup(),c=site(s,0,'camp');
  train(s,c,'guard');train(s,c,'guard');train(s,c,'guard');
  advance(s,20);
  assert.equal(c.queue[0].left,13);
  s.points[1].active=0;
  advance(s,40);
  assert.equal(c.queue[0].left,6.4);
  assert.equal(c.queue[0].work,800);
  s.points[1].active=1;
  advance(s,40);
  assert.equal(c.queue[0].left,4);
  s.points[1].active=0;
  advance(s,32);
  assert.equal(s.units[0].start,132);
  assert.equal(c.queue[0].left,12);
  s.points[1].active=-1;
  assert.equal(E.action(s,0,{type:'cancelTrain',building:c.id,order:c.queue[0].id}),'');
  assert.equal(c.queue[0].left,15);
});

test('主基地免费签约，指令校验和双方独立冷却，拒绝时不修改任何资源和计时',()=>{
  const s=setup(),[a,b]=s.players;
  assert.deepEqual([a.charter,a.charterReady,a.guildNext],[null,0,0]);
  a.food=a.metal=0;
  const initial=copy(s);
  for(const branch of [null,'expand','__proto__',['guild']])assert.match(sign(s,0,branch),/商会/);
  for(const building of [site(s,0,'camp').id,site(s,1,'base').id,'gone'])
    assert.match(E.action(s,0,{type:'charter',branch:'relay',building}),/主基地/);
  assert.deepEqual(s,initial);
  assert.equal(E.action(s,0,{type:'charter',branch:'guild',building:site(s,0,'base').id}),'');
  assert.equal(sign(s,1,'relay'),'');
  assert.deepEqual(funds(a),[0,0]);
  assert.deepEqual([a.charter,a.charterReady,a.guildNext],['guild',900,300]);
  assert.deepEqual([b.charter,b.charterReady,b.guildNext],['relay',900,0]);
  assert.deepEqual(E.income(s,0),{food:60,metal:20});
  advance(s,299);assert.deepEqual(funds(a),[29,9]);
  advance(s,1);assert.deepEqual(funds(a),[50,15]);
  advance(s,599);
  const before=copy(s);
  assert.match(sign(s,0,'relay'),/1秒/);
  assert.match(sign(s,0,'guild'),/已签/);
  assert.match(sign(s,1,'guild'),/1秒/);
  assert.deepEqual(s,before);
  advance(s,1);
  assert.deepEqual(funds(a),[150,45]);
  assert.deepEqual(funds(b),[350,110]);
  assert.deepEqual(s.events.map(e=>e.slice(0,3)),[[300,0,'guild'],[600,0,'guild'],[900,0,'guild']]);
  assert.equal(sign(s,0,'relay'),'');
  assert.equal(sign(s,1,'guild'),'');
  assert.deepEqual([a.charterReady,a.guildNext,b.charterReady,b.guildNext],[1800,0,1800,1200]);
  advance(s,300);
  assert.deepEqual(funds(a),[180,55]);
  assert.deepEqual(funds(b),[400,125]);
});

test('转约恰逢到账步时先结旧约，仅得一次；提前中断的下一期不分红',()=>{
  const s=setup();advance(s,17);
  assert.equal(sign(s,0,'guild'),'');
  assert.equal(sign(s,1,'guild'),'');
  advance(s,899);
  // 主机在同一模拟步先按序处理命令，再进行经济结算。
  s.tick++;
  const before=funds(s.players[0]);
  assert.equal(sign(s,0,'relay'),'');
  assert.deepEqual(funds(s.players[0]),before);
  const reload=copy(s);
  E.step(s,spawn,emit);
  E.step(reload,spawn,emit);
  assert.deepEqual(s,reload);
  assert.ok(!('guildPending' in s.players[0]));
  assert.deepEqual(s.events.filter(e=>e[0]===917).map(e=>e.slice(1,3)),[[0,'guild'],[1,'guild']]);
  assert.deepEqual(funds(s.players[0]),[411,125]);
  assert.deepEqual(funds(s.players[0]),funds(s.players[1]));
  advance(s,299);
  assert.equal(sign(s,1,'relay'),'');
  advance(s,1);
  assert.deepEqual(funds(s.players[0]),funds(s.players[1]));
  assert.deepEqual(funds(s.players[0]),[441,135]);
});

test('商会分红前存档恢复，招募、余数和事件逐步一致，主基地失守后全部停止',()=>{
  const s=setup('trade','industry');advance(s,13);
  assert.equal(sign(s,0,'guild'),'');
  s.points[0].active=0;s.points[1].active=0;
  advance(s,267);train(s,site(s,0,'camp'),'bow');advance(s,32);
  const other=copy(s);
  for(const state of [s,other]){
    advance(state,150);
    state.points[1].active=1;
    advance(state,600);
  }
  assert.deepEqual(s,other);
  assert.equal(s.events.filter(e=>e[2]==='guild').length,3);
  site(s,0,'base').hp=0;
  const p=copy(s.players[0]);
  assert.match(sign(s,0,'relay'),/失守/);
  assert.deepEqual(E.income(s,0),{food:0,metal:0});
  advance(s,600);
  assert.deepEqual(s.players[0],p);
});

test('据点与基地模式按服役时长扣军需，保持原生产速度，禁止签约',()=>{
  for(const mode of ['points','base']){
    const s=setup(mode);
    s.points.forEach(point=>point.active=0);
    for(const p of s.players)for(const key of ['charter','charterReady','guildNext'])assert.ok(!(key in p));
    assert.match(sign(s,0,'guild'),/商路/);
    train(s,site(s,0,'camp'),'guard');
    advance(s,600);
    // 450 ticks of service at 2 per 600 ticks = 1 paid, 300 carried.
    assert.deepEqual(funds(s.players[0]),[239,100]);
    assert.equal(s.players[0].supplyCarry,300);
    assert.equal(s.units[0].start,150);
    assert.deepEqual(s.events.map(e=>e[2]),['trained']);
  }
});
