'use strict';
const test=require('node:test');
const assert=require('node:assert/strict');
const {readFileSync}=require('node:fs');
const {join}=require('node:path');
const {runInThisContext}=require('node:vm');
const read=f=>readFileSync(join(__dirname,'..',f+'.js'),'utf8');
const R=runInThisContext('(()=>{'+read('realm')+';return Realm})()');
const clone=x=>JSON.parse(JSON.stringify(x));
const store=()=>({
  data:new Map(),getItem(k){return this.data.get(k)||null},
  setItem(k,v){this.data.set(k,v)},removeItem(k){this.data.delete(k)}
});
const visible=s=>R.view(s).cells.filter(c=>c.sight==='live').map(c=>c.id);
const nextStop=s=>R.advance(s,s.jobs.find(j=>j.a===s.player&&j.type==='move').due-s.time);

test('全境电脑在城镇建成后仍能用富余粮食扩军，并给下轮军粮与共建留出预算',()=>{
  for(const [grain,expected] of [[300,42],[93,40]]){
    const s=R.create({count:2}),ai=s.factions[1],home=s.cells[ai.city];
    Object.assign(home,{level:2,road:1,n:40});
    for(const id of R.nearby(s,home.id))s.cells[id].cap=true;
    ai.grain=grain;
    R.advance(s,135);
    assert.equal(home.n,expected);
    assert.equal(ai.grain,grain-(expected>40?30:0));
  }
});

test('各地形开局只揭示本城和四邻，远区不向地图、路线估算或派遣提示暴露实时数据',()=>{
  for(const size of R.sizes){
    const s=R.create({size,player:1});
    const home=s.factions[1].city;
    assert.deepEqual(visible(s),[home,...R.nearby(s,home)].sort((a,b)=>a-b));
  }
  const a=R.create({count:2}),b=clone(a);
  assert.deepEqual(visible(a),[24,30,31]);
  assert.deepEqual(R.view(a).cells[5],{id:5,sight:'unknown'});
  Object.assign(b.cells[5],{name:'不可见城市',owner:-1,road:1,n:12345,cap:false,b:4,level:2});
  assert.deepEqual(R.view(a),R.view(b));
  assert.deepEqual(R.road(a,0,30,5),R.road(b,0,30,5));
  assert.equal(R.road(a,0,30,5).estimate,true);
  for(const s of [a,b])assert.equal(R.submit(s,'march',[30,5,1]),'');
  assert.deepEqual(a.jobs,b.jobs);
  assert.equal(R.view(a).cells[5].sight,'unknown');
  R.advance(a,2000);
  assert.equal(a.cells[30].n,8,'protected capital sends scouts home on arrival');
});

test('行军中逐站开雾，离开只保留旧报告，整段离线和逐站推进相同',()=>{
  const s=R.create({count:2}),db=store();
  assert.equal(R.submit(s,'march',[30,33,1]),'');
  const copy=clone(s);
  nextStop(s);
  const first=R.view(s).cells[25];assert.equal(first.sight,'live');
  nextStop(s);
  const memory=R.view(s).cells[25];
  assert.deepEqual(memory,{...first,sight:'memory',seenAt:s.time});
  nextStop(s);
  R.advance(copy,s.time);
  assert.deepEqual(s,copy);
  const plan=R.road(s,0,30,25);
  Object.assign(s.cells[25],{name:'雾中新名',n:987,cap:true,owner:1,level:2,road:1,b:5});
  assert.deepEqual(R.road(s,0,30,25),plan);
  assert.deepEqual(R.view(s).cells[25],memory);
  assert.ok(R.save(db,s,'save0',10000));
  const recovered=R.resume(R.load(db,'save0'),10000,true);
  assert.deepEqual(R.view(recovered).cells[25],memory);
  recovered.cells[31].owner=0;
  const again=R.view(recovered).cells[25];
  assert.equal(again.sight,'live');assert.equal(again.n,987);
  assert.equal(again.name,'雾中新名');
});

test('兼容旧版校验存档，未探索区不补发旧日志，驻地重开仍能接管南田',()=>{
  const db=store(),s=R.create();
  delete s.recon;
  for(const f of s.factions)delete f.rations;
  s.logs.unshift({at:5,t:0,text:'旧版远程通报'});
  const data=JSON.stringify({wall:500,no:1,s});
  let hash=2166136261;
  for(let i=0;i<data.length;i++)hash=Math.imul(hash^data.charCodeAt(i),16777619);
  db.setItem('zhulu.realm.v1.save1',(hash>>>0)+'|'+data);
  const restored=R.load(db,'save1').s;
  assert.deepEqual(visible(restored),[24,30,31]);
  assert.ok(!restored.logs.some(l=>l.at===5));
  assert.equal(R.supply(restored).arrears,0);
  assert.equal(R.startFront(restored,30,31,5),'');
  assert.ok(visible(restored).includes(32));
});

test('超过 12 队或 30 队的双方全额接管，可封存并按幸存者结算，兼容旧档预备队',()=>{
  const s=R.create(),db=store();
  s.cells[30].n=78;Object.assign(s.cells[31],{owner:1,n:54});
  assert.ok(R.startFront(s,30,31,78));
  assert.equal(R.startFront(s,30,31,77),'');
  assert.equal(s.front.defense,54);
  assert.equal(s.cells[30].n,1);assert.equal(s.cells[31].n,0);
  assert.ok(R.save(db,s,'save0',1000));
  const current=R.load(db,'save0').s;
  assert.equal(R.resolveFront(current,{token:current.front.token,winner:1,remaining:[62,46]}),'');
  assert.equal(current.cells[30].n,63);assert.equal(current.cells[31].n,46);
  s.front.defense=12;s.cells[31].n=42;
  assert.equal(R.resolveFront(s,{token:s.front.token,winner:1,remaining:[67,11]}),'');
  assert.equal(s.cells[31].n,53);
});

test('驻军、行军、接管部队只计一次，前线按存活数扣粮',()=>{
  const s=R.create();
  s.cells[30].n=80;Object.assign(s.cells[31],{owner:1,n:49});
  assert.equal(R.submit(s,'march',[30,18,8]),'');
  assert.equal(R.startFront(s,30,31,63),'');
  assert.deepEqual(R.supply(s),{stationed:9,travel:8,front:63,frontWeight:63,total:80,weight:80,due:3,accrued:80,arrears:0});
  const battle={lease:{token:s.front.token},units:[]};
  for(const [side,n] of [63,49].entries()){
    for(let i=0;i<n;i++)battle.units.push({side,kind:'guard',hp:i<10?0:1});
  }
  s.front.resume={state:battle};
  assert.equal(R.supply(s,0).total,70);
  assert.equal(R.supply(s,0).weight,70,'无战场兵种表时仍按存活队数计粮');
  assert.equal(R.supply(s,1).front,39);
  assert.equal(R.supply(s,1).total,47);
  battle.lease.token='stale';
  assert.equal(R.supply(s,0).weight,80,'旧前线的伤亡不会影响本次接管');
});

test('军粮余数随存读档累计，缺粮不裁军，欠额结清后恢复征募',()=>{
  const s=R.create({count:2}),db=store();s.cells[30].n=10;
  R.advance(s,600);
  assert.equal(s.factions[0].grain,296);assert.equal(R.supply(s).due,1);
  assert.ok(R.save(db,s,'save0',1000));
  const recovered=R.resume(R.load(db,'save0'),301000);
  assert.equal(recovered.factions[0].grain,313);
  assert.equal(recovered.factions[0].rations,5);
  const large=R.create({count:2}),f=large.factions[0];
  large.cells[30].n=2500;f.grain=0;
  R.advance(large,300);
  assert.equal(f.grain,0);assert.equal(R.supply(large).arrears,82);
  assert.equal(large.cells[30].n,2500);
  f.grain=250;
  assert.match(R.build(large,0,30,'raise'),/军粮/);
  R.advance(large,300);
  assert.equal(R.supply(large).arrears,0);assert.equal(f.grain,86);
  assert.equal(R.build(large,0,30,'raise'),'');
});

test('地图、地区栏、远程派遣和立体底图仅收到可见情报，议题可定位且未泄露受保护首府',()=>{
  const db=store(),s=R.create();
  s.cells[31].owner=0;R.view(s);
  s.time=7;s.cells[31].owner=-1;R.view(s);
  s.topic=5;s.cells[5].name='未探明城名';
  Object.assign(s.cells[32],{name:'离开后的新城名',n:98765,owner:4,cap:true});
  assert.ok(R.save(db,s,'save0',1000));
  const elements={};
  function el(){
    const handlers={};
    return {handlers,style:{},classList:{add(){}},clientWidth:696,clientHeight:540,offsetHeight:130,offsetWidth:260,
      addEventListener(k,h){handlers[k]=h},removeEventListener(k){delete handlers[k]},setPointerCapture(){},
      getBoundingClientRect(){return {left:0,top:0,width:696,height:540}},
      querySelector(k){return elements[k]||(elements[k]=el())},querySelectorAll(){return []}};
  }
  const root=el(),win=el(),doc=el();win.localStorage=db;
  let drawn;
  const land=()=>({update(data){drawn=data},close(){}});
  const setup=runInThisContext('((Realm,realmLand,window,document,setInterval,clearInterval,setTimeout,clearTimeout)=>{'+
    read('realm-ui')+';return mountRealm})');
  setup(R,land,win,doc,()=>1,()=>{},()=>0,()=>{})(root,()=>{},()=>{});
  const click=a=>root.handlers.click({target:{closest:()=>({dataset:{a}})}});
  const atlas=elements['.atlas'];
  const tap=region=>{
    const target={closest:()=>({dataset:{region:String(region)}})};
    for(const type of ['pointerdown','pointerup'])atlas.handlers[type]({type,target,pointerId:1,clientX:220,clientY:111});
  };
  click('load:save0');click('topic');
  const raw=()=>JSON.stringify([atlas.innerHTML,elements['.side'].innerHTML,elements['.callout'].innerHTML,
    elements['.tip'].textContent,drawn]);
  assert.deepEqual(drawn.cells[5],{id:5,sight:'unknown'});
  assert.equal(drawn.cells[32].sight,'memory');
  assert.equal(drawn.cells[31].sight,'live');
  assert.match(elements['.side'].innerHTML,/未探索/);
  click('fromhome');
  assert.match(elements['.callout'].innerHTML,/探路派遣/);
  assert.doesNotMatch(raw(),/未探明城名|离开后的新城名|98765|首府受旧约保护/);
  click('cancel');tap(32);
  assert.match(elements['.side'].innerHTML,/旧情报/);
  assert.match(elements['.side'].innerHTML,/最后侦察 00:00:07/);
  assert.doesNotMatch(raw(),/未探明城名|离开后的新城名|98765/);
  click('pause');tap(31);
  assert.match(elements['.callout'].innerHTML,/3D 接管/);
});
