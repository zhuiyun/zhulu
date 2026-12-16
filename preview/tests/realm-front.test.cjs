// node --test preview/tests/realm-front.test.cjs
'use strict';
const test=require('node:test');
const assert=require('node:assert/strict');
const {readFileSync}=require('node:fs');
const {join}=require('node:path');
const {runInThisContext}=require('node:vm');
const read=k=>readFileSync(join(__dirname,'..',k+'.js'),'utf8');
const source=['ford-map','ford-economy','ford-rules','ford-game','realm','ford-front'].map(read).join('\n');
const [R,F]=runInThisContext('(()=>{'+source+';return [Realm,FordFront]})()');
const vault=()=>({
  data:new Map(),setItem(k,v){this.data.set(k,v);},getItem(k){return this.data.get(k)||null;},
  removeItem(k){this.data.delete(k);}
});
const count=s=>s.cells.reduce((n,c)=>n+c.n,0)+s.jobs.filter(j=>j.type==='move').reduce((n,j)=>n+j.n,0)+
  (s.front?s.front.attack+s.front.defense:0)+(s.displaced||0);
const result=(f,winner=0,remaining=[f.attack,f.defense])=>({token:f.token,winner,remaining});
const clone=s=>JSON.parse(JSON.stringify(s));
function contested(){
  const s=R.create({count:6,era:'industry'}),from=30,to=31;
  s.cells[to].owner=1;s.cells[to].n=15;
  return {s,from,to};
}

test('实战接管只从全境扣一次军粮，按双方存活兵种计费，四分之一队余数可存读',()=>{
  // 首排五人是盾卫、弓手、斥候、长枪兵和骑卫。两年代共计 16 和 23 点军需。
  for(const [era,points,cavalry] of [['kingdom',16,6],['industry',23,10]]){
    const s=R.create({era,count:2}),db=vault();
    s.time=299;
    s.cells[30].n=25;Object.assign(s.cells[31],{owner:1,n:5});
    assert.equal(R.startFront(s,30,31,5),'');
    assert.equal(R.supply(s).weight,25);
    const run=F.open({s,front:s.front}),battle=run.battle,weight=20+points/4;
    assert.equal(R.supply(s).total,25);
    assert.equal(R.supply(s).weight,weight);
    assert.equal(R.supply(s,1).weight,8+points/4);
    for(let i=0;i<10;i++)F.step(run);
    assert.equal(s.time,300);
    assert.equal(s.factions[0].grain,260+18-Math.floor(weight/25));
    assert.equal(s.factions[0].rations,weight%25);
    assert.equal(s.factions[1].rations,8+points/4);
    assert.ok(battle.players.every(p=>!p.food&&!p.supplyCarry));
    assert.ok(F.save(run,db,false,1000));
    const back=R.latest(db).s;
    assert.deepEqual(R.supply(back),R.supply(s));
    const units=back.front.resume.state.units;
    units.find(u=>u.side===0&&u.kind==='guard').hp=0;
    units.find(u=>u.side===1&&u.kind==='cavalry').hp=0;
    assert.equal(R.supply(back).front,4);
    assert.equal(R.supply(back).weight,weight-2/4);
    assert.equal(R.supply(back,1).frontWeight,(points-cavalry)/4);
  }
});

test('全境电脑按前线兵种军需预留三轮补给，余粮充足才继续扩军',()=>{
  for(const [era,expected] of [['kingdom',37],['industry',35]]){
    const s=R.create({era,count:2}),ai=s.factions[1],home=s.cells[ai.city];
    Object.assign(home,{level:2,road:1,n:35});
    for(const id of R.nearby(s,home.id))s.cells[id].cap=true;
    Object.assign(s.cells[31],{owner:1,n:5});
    ai.grain=94; // 60 共建 + 30 征募，剩余 4 只够王国军需。
    assert.equal(R.startFront(s,30,31,5),'');
    F.open({s,front:s.front});
    R.advance(s,135);
    assert.equal(home.n,expected);
  }
});

test('接管须接壤、留守、非首府、无停战。预览和无效指令不扣队数',()=>{
  const {s,from,to}=contested();
  const original=clone(s);
  for(const [a,b,n] of [[from,to,0],[from,to,1.5],[from,to,8],[from,to,13],[from,1,1],[to,from,1],[from,from,2],[-1,to,2]])
    assert.ok(R.startFront(s,a,b,n));
  assert.deepEqual(s,original);
  s.cells[to].cap=true;assert.ok(R.startFront(s,from,to,4));s.cells[to].cap=false;
  assert.equal(R.pact(s,0,1,'peace',2),'');
  assert.match(R.startFront(s,from,to,4),/停战/);
  assert.equal(s.front,null);
  R.pause(s,true);assert.ok(R.startFront(s,from,24,1));
});

test('守军全员转交，胜方进驻、守方余队回首府；拒绝错误令牌、人数越界和重复结算',()=>{
  const {s,from,to}=contested();
  const garrison=s.cells[s.factions[1].city],old=garrison.n,n=count(s);
  assert.equal(R.startFront(s,from,to,5),'');
  const f=s.front;
  assert.deepEqual([f.attack,f.defense,f.attacker,f.defender,f.era,f.region],[5,15,0,1,'industry','南田']);
  assert.equal(s.cells[to].n,0);assert.equal(s.cells[from].n,3);assert.equal(count(s),n);
  const before=clone(s);
  assert.ok(R.startFront(s,from,24,1));
  assert.ok(R.resolveFront(s,{...result(f),token:'old'}));
  for(const bad of [[-1,2],[1.1,1],[6,2],[0,16],[1]])assert.ok(R.resolveFront(s,result(f,0,bad)));
  assert.deepEqual(s,before);
  const report=result(f,0,[3,4]);
  assert.equal(R.resolveFront(s,report),'');
  assert.equal(s.cells[to].owner,0);assert.equal(s.cells[to].n,3);assert.equal(garrison.n,old+4);
  assert.equal(count(s),n-13);assert.deepEqual(s.lastFront.losses,[2,11]);
  const saved=clone(s);
  assert.ok(R.resolveFront(s,report));
  assert.deepEqual(s,saved);
  assert.equal(R.startFront(s,from,24,2),'');
  assert.notEqual(s.front.token,f.token);
  assert.ok(R.resolveFront(s,report));
});

test('争夺区冻结施工与管理，既有外援改返首府，撤回时按剩余工期复工且不补兵',()=>{
  const {s,from,to}=contested();
  s.topic=to;
  assert.equal(R.build(s,1,to,'raise'),'');
  s.cells[32].owner=4;s.cells[32].n=4;
  assert.equal(R.march(s,4,32,to,3),'');
  R.advance(s,12);
  const before=count(s),n=s.cells[s.factions[4].city].n;
  assert.equal(R.startFront(s,from,to,4),'');
  const f=s.front;
  assert.equal(f.works.length,1);
  assert.ok(R.build(s,1,to,'road'));
  assert.ok(R.march(s,1,to,32,1));assert.ok(R.march(s,4,32,to,1));
  assert.ok(R.pact(s,0,1,'peace',6));
  assert.equal(R.split(s,to),false);assert.equal(R.merge(s,2,1),false);
  R.advance(s,72);
  assert.equal(s.held[1],12);
  assert.equal(s.cells[to].n,0);
  assert.equal(count(s),before);
  const due=s.jobs.find(j=>j.type==='move').due;
  R.advance(s,due-s.time);
  assert.equal(s.cells[s.factions[4].city].n,n+3);
  s.cells[from].cap=false;
  s.cells[24].owner=0;s.cells[24].cap=true;s.factions[0].city=24;
  s.cells[from].owner=3;
  const home=s.cells[24].n;
  assert.equal(R.resolveFront(s,result(f,-1,[2,10])),'');
  assert.equal(s.cells[24].n,home+2);
  assert.equal(s.cells[to].n,10);
  R.advance(s,32);assert.equal(s.cells[to].n,10);
  R.advance(s,1);assert.equal(s.cells[to].n,12);
});

test('接管期间长局仍结算合约、收支、议会。跨两届后只有令牌对应战局能改换归属',()=>{
  const {s,from,to}=contested();
  assert.equal(R.pact(s,0,2,'trade',2),'');
  assert.equal(R.startFront(s,from,to,5),'');
  const f=clone(s.front),copy=clone(s);
  R.advance(s,336*3600);
  R.advance(copy,7199);assert.equal(copy.factions[0].done,0);R.advance(copy,1);
  assert.equal(copy.factions[0].done,1);
  R.advance(copy,334*3600);
  assert.deepEqual(copy,s);
  assert.equal(s.cells[to].owner,1);assert.equal(s.cells[to].n,0);
  assert.deepEqual(s.front,f);assert.equal(s.history.length,2);
  assert.ok(s.factions[0].grain>260);
  assert.equal(R.resolveFront(s,result(f,1,[1,2])),'');
  assert.equal(s.cells[to].owner,1);assert.equal(s.cells[to].n,2);
});

test('中立守方与最后一处无主地区守卫单独记账，双方均无余队时不凭空增兵',()=>{
  for(const last of [false,true]){
    const s=R.create({size:6,player:0,count:2});
    if(last)for(const c of s.cells)if(c.id!==4&&c.owner===-1)c.owner=0;
    const before=count(s),n=s.cells[4].n;
    assert.equal(R.startFront(s,3,4,5),'');
    assert.equal(s.front.defender,-1);
    assert.equal(R.resolveFront(s,result(s.front,0,[5,n])),'');
    assert.equal(count(s),before);
    if(last)assert.equal(s.displaced,n);
  }
  const s=R.create({size:6});
  assert.equal(R.startFront(s,3,4,5),'');
  assert.equal(R.resolveFront(s,result(s.front,-1,[0,0])),'');
  assert.equal(s.cells[4].n,0);assert.equal(s.cells[4].owner,-1);
});

// Minimal local event surfaces exercise mountRealm with the real combat clock.
// No WebView, mobile device, socket or rendering context is opened.
function harness(store,launch){
  const mount=runInThisContext('((Realm,window,document,setInterval,clearInterval,setTimeout,clearTimeout)=>{'+read('realm-ui')+';return mountRealm})');
  const elements={};
  function el(){
    const handlers={};
    return {handlers,style:{},clientWidth:696,clientHeight:540,offsetHeight:130,offsetWidth:260,
      addEventListener(k,h){handlers[k]=h;},removeEventListener(k){delete handlers[k];},
      setPointerCapture(){},getBoundingClientRect(){return {left:0,top:0,width:696,height:540};},
      querySelector(k){return elements[k]||(elements[k]=el());},querySelectorAll(){return [];}};
  }
  const root=el(),doc=el(),win=el();win.localStorage=store;
  for(const [key,value] of Object.entries({size:'36',count:'6',seed:'2718',alignment:'2718',era:'kingdom',biome:'-1',player:'0'}))
    root.querySelector('#rr-'+key).value=value;
  const calls=[];
  mount(R,win,doc,()=>1,()=>{},()=>0,()=>{})(root,()=>{},ctx=>{calls.push(ctx);if(launch)launch(ctx);});
  const click=a=>root.handlers.click({target:{closest:()=>({dataset:{a}})}});
  const pointer=(event,id,k=1)=>elements['.atlas'].handlers['pointer'+event]({
    clientX:116*(id%6+.5),clientY:90*(Math.floor(id/6)+.5),type:'pointer'+event,pointerId:k,
    target:{closest:()=>({dataset:{region:String(id)}})}});
  const tap=id=>{pointer('down',id);pointer('up',id);};
  return {calls,root,elements,doc,click,tap,pointer};
}

test('原位点选后直接调兵，拖动接管，第二指取消，真实战场进度可封存重入并只结算一次',()=>{
  const db=vault(),ui=harness(db);
  ui.click('start');ui.tap(30);ui.tap(31);
  assert.equal(R.latest(db).s.jobs.length,1);
  ui.pointer('down',30);ui.pointer('down',31,2);
  ui.pointer('up',31,2);ui.pointer('up',30);
  assert.equal(ui.calls.length,0);
  ui.pointer('down',30);ui.pointer('move',24);ui.pointer('up',24);
  assert.match(ui.elements['.callout'].innerHTML,/3D 接管/);
  ui.click('take');
  const context=ui.calls[0],battle=F.open(context);
  assert.equal(ui.root.hidden,true);
  assert.equal(context.front.to,24);
  F.catchUp(battle,4000);
  const saved=clone(battle.battle);
  assert.equal(context.s.time,4);
  assert.equal(F.leave(battle,'suspend',db),'');
  assert.equal(ui.root.hidden,false);
  assert.equal(context.s.front.resume.running,false);
  assert.ok(context.onReturn(result(context.front)));
  ui.click('reenter');
  const second=F.open(ui.calls[1]);
  assert.deepEqual(clone(second.battle),saved);
  const total=count(context.s);
  assert.equal(F.leave(second,'withdraw',db),'');
  assert.equal(context.s.front,null);
  assert.equal(count(context.s),total);
  assert.equal(R.latest(db).s.front,null);
});

test('运行前线被回收后仅由接管方追时，手动读档保持暂停且可重新进入',()=>{
  const db=vault(),ui=harness(db);
  ui.click('start');ui.tap(31);ui.click('take');
  const run=F.open(ui.calls[0]);
  const now=Date.now(),stamp=now-9000;
  assert.equal(F.save(run,db,true,stamp),true);
  R.save(db,run.world,'save2',stamp);
  const again=harness(db);
  again.click('resume');
  const ctx=again.calls[0];
  assert.equal(ctx.wall,stamp);
  assert.equal(ctx.s.time,0);
  const resumed=F.open(ctx,now);
  assert.equal(resumed.battle.tick,90);assert.equal(ctx.s.time,9);
  const manual=harness(db);
  manual.click('load:save2');
  assert.equal(manual.calls.length,0);
  assert.equal(R.latest(db).s.paused,true);
  assert.equal(R.latest(db).s.front.resume.running,false);
  manual.click('reenter');
  const back=F.open(manual.calls[0],now+50000);
  assert.equal(back.battle.tick,0);assert.equal(back.world.time,0);
});

test('接管初始化失败退还投入，坏口令和存储失败不提交地区变化',()=>{
  const db=vault(),ui=harness(db,()=>{throw Error('尚未就绪');});
  ui.click('start');
  const initial=count(R.latest(db).s);
  ui.tap(31);ui.click('take');
  assert.equal(ui.root.hidden,false);assert.equal(R.latest(db).s.front,null);
  assert.equal(count(R.latest(db).s),initial);
  const ui2=harness(db);
  ui2.click('resume');ui2.tap(31);ui2.click('take');
  const ctx=ui2.calls[0];
  assert.ok(ctx.onReturn({...result(ctx.front),token:'stale'}));
  assert.equal(ui2.root.hidden,true);
  const write=db.setItem;db.setItem=()=>{throw Error('quota')};
  assert.ok(ctx.onReturn(result(ctx.front)));
  assert.equal(ctx.s.cells[31].owner,-1);
  db.setItem=write;
  assert.equal(ctx.onReturn(result(ctx.front)),'');
  assert.equal(ctx.s.cells[31].owner,0);
});
