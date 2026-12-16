// node --test preview/tests/ford-economy.test.cjs
const test = require('node:test');
const assert = require('node:assert/strict');
const {readFileSync} = require('node:fs');
const {join} = require('node:path');
const {runInThisContext} = require('node:vm');
const source = readFileSync(join(__dirname,'..','ford-economy.js'),'utf8');
const E = runInThisContext('(()=>{'+source+'\nreturn FordEconomy})()');
const copy = s => JSON.parse(JSON.stringify(s));
function spawn(s,side,kind,x,y) {
  const u = {id:s.units.length+1,side,kind,x,y,hp:50,maxHp:50,role:E.catalog(s)[kind].role};
  s.units.push(u);
  return u;
}
function setup(extra = {}) {
  const s = E.init({tick:0,units:[],events:[],...extra});
  spawn(s,0,'guard',9,25);
  spawn(s,0,'scout',10,25);
  return s;
}
const emit = (s,...event) => s.events.push([s.tick,...event]);
function advance(s,ticks) {
  for (let i=0; i<ticks; ++i) { s.tick++; E.step(s,spawn,emit); }
}
const p = s => s.players[0];
const bank = s => [p(s).food,p(s).metal];
const act = (s,cmd) => assert.equal(E.action(s,0,cmd),'');
const camp = s => s.buildings.find(b => b.kind === 'camp' && b.side === 0);
const train = (s,kind,b=camp(s)) => ({type:'train',building:b.id,kind});
const build = (s,kind,n=0) => ({type:'build',kind,slot:E.slots(s,0,kind)[n].id});

test('采集开局、完工前一步读档、收入余数和单次交付',()=>{
  const s = setup();
  act(s,build(s,'mine'));
  act(s,train(s,'bow'));
  assert.deepEqual(bank(s),[0,50]);
  assert.equal(E.pop(s,0),3);
  advance(s,199);
  const reload = copy(s);
  assert.equal(s.events.length,0);
  advance(s,601);
  advance(reload,601);
  assert.deepEqual(s,reload);
  // Two opening units for 800 ticks plus the new bow for 600 cost 7 supplies.
  assert.deepEqual(bank(s),[113,86]);
  assert.equal(E.pop(s,0),3);
  assert.deepEqual(s.events.map(e=>e[2]),['built','trained']);
});

test('兵力开局、预占、队列上限、按订单号退款，重复撤销无效',()=>{
  const s=setup();
  for (const kind of ['guard','guard','scout']) act(s,train(s,kind));
  assert.deepEqual(bank(s),[20,80]);
  assert.equal(E.pop(s,0),5);
  assert.match(E.action(s,0,train(s,'guard')),/三队/);
  const b=camp(s);
  const cancel={type:'cancelTrain',building:b.id,order:b.queue[1].id};
  act(s,cancel);
  assert.ok(E.action(s,0,cancel));
  act(s,{...cancel,order:b.queue[0].id});
  assert.deepEqual(bank(s),[140,80]);
  assert.equal(E.pop(s,0),3);
  assert.equal(b.queue[0].kind,'scout');
  assert.equal(E.action(s,1,train(s,'guard')),'请先选中己方建筑');
  assert.ok(E.action(s,0,train(s,'__proto__')));
});

test('同格重发只扣一次，地产互斥，旧建筑号不能操作重建项目',()=>{
  const s=setup(), cmd=build(s,'camp',1);
  act(s,cmd);
  assert.ok(E.action(s,0,cmd));
  assert.ok(E.action(s,0,build(s,'tower',1)));
  assert.deepEqual(bank(s),[140,70]);
  const cancel={type:'cancelBuild',building:s.buildings.at(-1).id};
  act(s,cancel);
  assert.deepEqual(bank(s),[200,75]);
  act(s,cmd);
  assert.ok(E.action(s,0,cancel));
  assert.deepEqual(bank(s),[80,65]);
  assert.ok(E.action(s,0,{...cmd,slot:E.slots(s,1,'camp')[1].id}));
});

test('外矿开工时重验占领和争夺，不提前泄漏敌军位置',()=>{
  const s=setup(),cmd=build(s,'mine',1);
  const hidden=E.action(s,0,cmd);
  assert.match(hidden,/派己方/);
  const enemy=spawn(s,1,'guard',12,7);
  assert.equal(E.action(s,0,cmd),hidden);
  spawn(s,0,'scout',11,7);
  assert.match(E.action(s,0,cmd),/未稳/);
  assert.deepEqual(bank(s),[260,80]);
  enemy.hp=0;
  act(s,cmd);
});

test('丢失营地逐单退款，主基地在时可重建，主基地丢失即停止生产',()=>{
  const s=setup(), old=camp(s);
  act(s,train(s,'bow'));
  act(s,train(s,'guard'));
  old.hp=0;
  advance(s,1);
  assert.deepEqual(bank(s),[210,75]);
  assert.equal(E.pop(s,0),2);
  assert.equal(camp(s),undefined);
  act(s,build(s,'camp'));
  advance(s,200);
  assert.ok(camp(s).ready);
  assert.notEqual(old.id,camp(s).id);
  act(s,train(s,'guard'));
  s.buildings[0].hp=0;
  const frozen=bank(s);
  advance(s,1000);
  assert.deepEqual(bank(s),frozen);
  assert.equal(s.units.length,2);
});

test('二级分支、三级保留分支、工坊门槛与开拓收益',()=>{
  const s=setup();
  assert.ok(E.action(s,0,train(s,'builder')));
  assert.ok(E.action(s,0,build(s,'workshop',1)));
  p(s).food=p(s).metal=2000;
  act(s,{type:'upgrade',branch:'expand'});
  assert.ok(E.action(s,0,{type:'upgrade',branch:'drill'}));
  act(s,build(s,'mine'));
  act(s,train(s,'guard'));
  advance(s,349);
  assert.equal(s.units.length,3);
  assert.equal(p(s).level,1);
  advance(s,1);
  assert.equal(E.upkeep(s,0),5); // 两名盾卫各 2，轻装斥候 1
  assert.deepEqual(E.income(s,0),{food:110,metal:30});
  act(s,{type:'upgrade',branch:'drill'});
  act(s,build(s,'workshop',1));
  advance(s,250);
  const workshop=s.buildings.at(-1);
  assert.ok(E.action(s,0,train(s,'cavalry',workshop)));
  advance(s,250);
  assert.equal(E.upkeep(s,0),5);
  assert.equal(p(s).branch,'expand');
  act(s,train(s,'cavalry',workshop));
  assert.ok(E.action(s,0,train(s,'cavalry')));
  advance(s,350);
  assert.equal(s.units.at(-1).kind,'cavalry');
});

test('两时代 48 个招募项逐一核算实扣，特色兵独立计价，平民自给',()=>{
  for(const era of ['kingdom','industry']){
    const s=setup({era});
    const cards=Object.values(E.catalog(s));
    assert.equal(cards.length,24);
    for(const card of cards){
      const battle=setup({era});
      battle.units=[];
      const u=spawn(battle,0,card.kind,9,25);
      assert.ok(Number.isInteger(card.upkeep)&&card.upkeep>0);
      assert.equal(E.ration(battle,u),card.upkeep);
      const start=p(battle).food;
      advance(battle,600);
      assert.equal(p(battle).food,start+60-card.upkeep,card.name);
      assert.equal(p(battle).supplyCarry,0);
    }
    const lords=setup({mode:'lords',era});
    assert.equal(E.ration(lords,{kind:'builder'}),0);
    assert.ok(E.ration(lords,{kind:'mason',base:'builder'})>0);
  }
});

test('电脑对混编预留半分钟净支出，排队单位只进入预算，不提前收费',()=>{
  const s=setup({era:'industry'}),cards=E.catalog(s);
  assert.equal(E.reserve(s,0)(cards.cavalry),0);
  for(let i=0;i<6;i++)spawn(s,0,'cavalry',9+i,25);
  assert.equal(E.upkeep(s,0),64);
  act(s,train(s,'bow'));
  const reserve=E.reserve(s,0);
  assert.equal(reserve(cards.guard),5);
  assert.equal(reserve(cards.cavalry),9);
  assert.equal(E.upkeep(s,0),64);
});

test('混编军需只计算己方在场部队，伤亡和读档保留之前的零头',()=>{
  for(const era of ['kingdom','industry']){
    const s=setup({era});s.units=[];
    const team=['guard','bow','pike','cavalry','breaker'].map(k=>spawn(s,0,k,9,25));
    const prices=era==='kingdom'?[2,3,4,6,8]:[2,4,5,10,9];
    assert.deepEqual(team.map(u=>E.ration(s,u)),prices);
    const full=prices.reduce((a,b)=>a+b);
    spawn(s,1,'cavalry',75,25);
    assert.equal(E.upkeep(s,0),full);
    assert.equal(E.upkeep(s,0,team.slice(0,2)),prices[0]+prices[1]);
    const start=p(s).food;
    advance(s,253);
    team[4].hp=0;
    assert.equal(E.upkeep(s,0),full-prices[4]);
    const back=copy(s);
    advance(back,347);
    const due=full*253+(full-prices[4])*347;
    assert.equal(p(back).food,start+60-Math.floor(due/600));
    assert.equal(p(back).supplyCarry,due%600);
  }
});

test('协助不叠加，调离按剩余工作继续，修理耗物资且战时停止',()=>{
  const s=setup();
  act(s,build(s,'camp',2));
  const b=s.buildings.at(-1);
  const a=spawn(s,0,'builder',b.x,b.y), d=spawn(s,0,'builder',b.x,b.y);
  advance(s,80);
  assert.equal(b.progress,0.5);
  assert.equal(a.working,b.id);
  assert.ok(!d.working);
  a.route=[{x:3,y:10}]; d.engaged=true;
  advance(s,100);
  assert.ok(b.ready);
  b.hp-=20;
  advance(s,10);
  assert.equal(b.hp,480);
  d.engaged=false;
  const before=p(s).food;
  advance(s,10);
  assert.equal(b.hp,485);
  assert.equal(before,p(s).food);
});

test('整备工时，出口拥堵期间不丢订单，恢复只生成一支队伍',()=>{
  const s=setup();
  act(s,{type:'upgrade',branch:'drill'});
  advance(s,350);
  act(s,train(s,'guard'));
  for (const [x,y] of [[13.5,20],[13.5,18.5],[13.5,21.5],[11,17.5],[11,22.5]]) spawn(s,1,'guard',x,y);
  advance(s,127);
  assert.equal(camp(s).queue[0].blocked,false);
  advance(s,100);
  assert.equal(camp(s).queue[0].blocked,true);
  const reload = copy(s);
  reload.units.at(-1).hp=0;
  advance(reload,40);
  assert.equal(camp(reload).queue.length,0);
  assert.equal(reload.events.filter(e=>e[2]==='blocked').length,1);
  assert.equal(reload.events.filter(e=>e[2]==='trained').length,1);
});

test('双年代四势力共48项招募逐个完成，非本家特色拒绝',()=>{
  const names=new Set();
  for (const era of ['kingdom','industry']) for (const faction of ['河冠','赤岩','雾港','长原']) {
    const s=setup({era,factions:[faction]});
    assert.equal(Object.keys(E.catalog(s)).length,24);
    assert.equal(Object.keys(E.catalog(s,0)).length,18);
    Object.assign(p(s),{level:3,food:99999,metal:99999});
    act(s,build(s,'workshop',1));
    advance(s,250);
    for (const c of Object.values(E.catalog(s))) {
      const b=c.building==='workshop' ? s.buildings.at(-1) : camp(s);
      const cmd=train(s,c.kind,b);
      if (c.faction && c.faction!==faction) {
        assert.match(E.action(s,0,cmd),/本势力/);
        continue;
      }
      act(s,cmd);
      advance(s,c.seconds*10);
      const u=s.units.at(-1);
      assert.equal(u.kind,c.kind);
      u.hp=0;
      names.add(c.name);
    }
  }
  assert.equal(names.size,48);
});

test('工业调度须按时开通，途中失站时回原营地或改交备用站',()=>{
  for (const mode of ['direct','lost','backup']) {
    const s=setup({era:'industry',points:[7,25,43].map(y=>({x:42,y,name:'站',owner:0,active:0}))});
    p(s).level=2;
    if (mode==='backup') spawn(s,0,'banner',3,3);
    act(s,train(s,'guard'));
    const b=camp(s);
    const cmd={type:'dispatch',building:b.id,order:b.queue[0].id,site:0};
    assert.match(E.action(s,0,cmd),/铁路/);
    s.tick=3600;
    act(s,cmd);
    assert.ok(E.action(s,0,cmd));
    advance(s,149);
    if (mode!=='direct') s.points[0].contested=true;
    const reload=copy(s);
    advance(reload,1);
    const u=reload.units.at(-1);
    assert.equal(u.y,mode==='lost' ? 20 : mode==='backup' ? 43 : 7);
    assert.equal(reload.flagReady[0],4350);
  }
});
