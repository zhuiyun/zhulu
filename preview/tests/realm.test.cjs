const test=require('node:test');
const assert=require('node:assert/strict');
const {readFileSync}=require('node:fs');
const {join}=require('node:path');
const {runInThisContext}=require('node:vm');
const R=runInThisContext('(()=>{'+readFileSync(join(__dirname,'..','realm.js'),'utf8')+';return Realm})()');
const clone=s=>JSON.parse(JSON.stringify(s));
const H=3600;
const vault=()=>({
  data:new Map(),setItem(k,v){this.data.set(k,v);},getItem(k){return this.data.get(k)||null;},
  removeItem(k){this.data.delete(k);}
});

test('地形与局势独立，36 区旧地位置和六类地貌可复现',()=>{
  const s=R.create();
  assert.equal(s.cells[21].name,'双河谷');
  assert.equal(s.cells[30].name,'河冠城');
  assert.equal(s.cells[21].owner,4);
  for(const size of R.sizes){
    for(let biome=0;biome<6;biome++){
      const a=R.create({size,biome,seed:731,count:4});
      const b=R.create({size,biome,seed:731,count:4,alignment:19,era:'industry'});
      const digest=y=>y.cells.map(r=>[r.b,r.name,r.richness]);
      assert.deepEqual(a,R.create({size,biome,seed:731,count:4}));
      assert.deepEqual(digest(a),digest(b));
      assert.equal(a.cells.length,size);
      const visited=new Set([0]);
      for(const i of visited)for(const j of R.nearby(a,i)){
        assert.ok(R.nearby(a,j).includes(i));visited.add(j);
      }
      assert.equal(visited.size,size);
      assert.equal(a.cells.filter(c=>c.cap).length,4);
    }
  }
});

test('订单有工期，排队不能重复扣款，调动完整抵达后变更归属和连通数',()=>{
  const s=R.create({count:2}),a=s.factions[0],home=s.cells[a.city];
  assert.equal(R.build(s,0,a.city,'road'),'');
  assert.ok(R.build(s,0,a.city,'mine'));
  assert.deepEqual([a.grain,a.metal],[200,90]);
  R.advance(s,59);assert.equal(home.road,0);
  R.advance(s,1);assert.equal(home.road,1);
  const id=home.id+1,old=s.cells[id].n;
  const t=R.road(s,0,home.id,id).seconds;
  assert.ok(R.march(s,0,home.id,id,8));
  assert.equal(R.march(s,0,home.id,id,6),'');
  R.advance(s,t-1);assert.equal(s.cells[id].owner,-1);
  R.advance(s,1);
  assert.equal(home.n,2);assert.equal(s.cells[id].owner,0);
  assert.equal(s.cells[id].n,6-old);assert.equal(R.connected(s,a),2);
  assert.ok(R.march(s,0,home.id,s.factions[1].city,1));
});

test('走通行捷径，停战期间拒绝争夺，贸易先锁库存后交割，重复签署不重复扣款',()=>{
  const s=R.create({count:2}),[a,b]=s.factions,id=a.city+1;
  s.cells[id].owner=b.id;
  const ordinary=R.road(s,a.id,a.city,id);
  assert.equal(R.pact(s,a.id,b.id,'pass',2),'');
  assert.ok(R.road(s,a.id,a.city,id).seconds<ordinary.seconds);
  assert.equal(R.pact(s,a.id,b.id,'peace',6),'');
  assert.ok(R.march(s,a.id,a.city,id,2));
  assert.equal(R.pact(s,a.id,b.id,'trade',2),'');
  assert.ok(R.pact(s,a.id,b.id,'trade',2));
  assert.deepEqual([a.grain,b.metal],[196,92]);
  R.advance(s,7200-1);assert.equal(a.done,0);assert.equal(a.trade,false);
  R.advance(s,1);assert.equal(a.done,1);assert.equal(a.trade,true);
  assert.equal(R.has(s,0,1,'pass'),false);assert.equal(R.has(s,0,1,'peace'),true);
  R.advance(s,4*H);assert.equal(a.done,1);assert.ok(a.score>=1);
});

test('分治与合并只转移资产，退出者不继承声望，副本读档不会重发在途库存',()=>{
  const s=R.create(),[a,b]=s.factions,cell=s.cells[a.city+1];cell.owner=0;
  a.score=7;
  const totals=()=>['grain','metal'].map(k=>s.factions.reduce((x,y)=>x+y[k],0));
  const before=totals();
  assert.equal(R.split(s,cell.id),true);
  const local=s.factions[cell.owner];assert.equal(local.score,0);
  assert.deepEqual(before,totals());
  assert.equal(R.pact(s,local.id,b.id,'trade',2),'');
  const pledged=totals();
  assert.equal(R.merge(s,a.id,local.id),true);
  assert.deepEqual(pledged,totals());assert.equal(a.score,7);
  assert.equal(local.active,false);
  const copy=clone(s);R.advance(s,2*H);R.advance(copy,2*H);assert.deepEqual(s,copy);
  assert.equal(a.done,1);
});

test('同一委托与跨周手令分段补算、进程恢复和连续运行结果完全一致',()=>{
  const s=R.create({size:144,seed:89,count:11,player:2});
  const me=s.factions[2];
  assert.equal(R.delegate(s,me.city,'develop'),'');
  R.advance(s,167*H+50*60);
  assert.equal(s.delegation,null);
  assert.equal(s.round,27);assert.equal(s.history.length,0);
  assert.equal(R.pact(s,s.player,0,'trade',2),'');
  const frame={s:clone(s),wall:1000000};
  const recovered=R.resume(frame,frame.wall+2*H*1000);
  const days=[];
  R.advance(s,2*H,stage=>days.push(stage.time));
  assert.deepEqual(days,[168*H]);
  assert.deepEqual(recovered,s);
  assert.equal(s.round,28);assert.equal(s.history.length,1);
  assert.equal(s.time,169*H+50*60);
  assert.equal(me.trade,true);
  const manual=R.resume(frame,frame.wall+2*H*1000,true);
  assert.equal(manual.paused,true);assert.equal(manual.time,frame.s.time);
  R.advance(manual,3600);assert.equal(manual.time,frame.s.time);
  const invalid=R.resume(frame,frame.wall-5000);assert.equal(invalid.paused,true);
  const paused=clone(s);paused.paused=true;
  assert.deepEqual(R.resume({s:paused,wall:5000},5000+3600000),paused);
});

test('三个自动槽轮换，损坏优先恢复上份有效记录；阶段档、手动档保留',()=>{
  const db=vault(),s=R.create({size:6});
  for(let i=0;i<10;i++){
    R.advance(s,4);
    assert.ok(R.save(db,s,'auto',1000+i));
  }
  assert.equal(R.latest(db).s.time,40);
  assert.equal(db.data.size,4);
  assert.ok(R.save(db,s,'stage0'));assert.ok(R.save(db,s,'save4'));
  db.setItem('zhulu.realm.v1.auto1','bad');
  assert.equal(R.latest(db).s.time,36);
  assert.equal(R.load(db,'save4').s.time,40);
  assert.equal(R.load(db,'stage0').s.time,40);
  db.setItem=()=>{throw Error('quota')};
  assert.equal(R.save(db,s),false);assert.equal(R.latest(db).s.time,36);
});

test('6 到 576 区都能连续跨两届，定期存读与一次快进对照一致',()=>{
  for(const size of R.sizes){
    const s=R.create({size,count:Math.min(size-2,15),seed:343}),copy=clone(s);
    R.advance(s,336*H);
    for(const delta of [90,6*H-90,18*H,144*H,168*H])R.advance(copy,delta);
    assert.deepEqual(s,copy);
    assert.equal(s.round,56);assert.equal(s.history.length,2);
    assert.ok(s.history.every(win=>win.score<=84));
    assert.ok(s.factions.every(f=>f.score===0&&f.grain>=0&&f.metal>=0));
    assert.ok(s.cells.every(c=>c.owner<0||s.factions[c.owner].active));
  }
});

test('暂停中冻结调动和工程意图，读档继续时复核重复提交且只扣一次',()=>{
  const s=R.create(),city=s.factions[s.player].city;
  R.pause(s,true);
  const args=[city,'road'];
  assert.equal(R.submit(s,'build',args),'');
  assert.equal(R.submit(s,'build',args),'');
  args[0]=city+1;
  assert.equal(s.factions[0].grain,260);
  const copy=clone(s);
  assert.equal(R.pause(copy,false),1);
  assert.equal(copy.jobs.length,1);assert.equal(copy.jobs[0].to,city);
  assert.equal(copy.factions[0].grain,200);
  assert.equal(copy.pending.length,0);
});

test('全境界面在本地 Node 消息桩中可开局、签约、暂停、存读、退出并解绑',()=>{
  const ui=readFileSync(join(__dirname,'..','realm-ui.js'),'utf8');
  const mount=runInThisContext('((Realm,window,document,setInterval,clearInterval,setTimeout,clearTimeout)=>{'+ui+';return mountRealm})');
  function node(){
    const handlers={};
    return {
      handlers,clientWidth:800,clientHeight:400,
      addEventListener(k,h){handlers[k]=h;},
      removeEventListener(k,h){assert.equal(handlers[k],h);delete handlers[k];}
    };
  }
  const dom={},root=node(),doc=node(),win=node();
  win.localStorage=vault();
  root.querySelector=k=>dom[k]||(dom[k]=node());
  root.querySelectorAll=()=>[];
  const values={size:'36',count:'6',seed:'2718',alignment:'2718',player:'0',era:'kingdom',biome:'-1'};
  for(const [k,v] of Object.entries(values))root.querySelector('#rr-'+k).value=v;
  let stopped=false,closed=false;
  mount(R,win,doc,()=>123,id=>{stopped=id===123;},()=>0,()=>{})(root,()=>{closed=true;});
  const click=a=>root.handlers.click({target:{closest:()=>({dataset:{a}})}});
  assert.match(dom['.card'].innerHTML,/千川全境/);
  click('start');assert.match(dom['.side'].innerHTML,/河冠城/);
  click('diplomacy');click('pact:pass');click('close');
  assert.equal(R.latest(win.localStorage).s.treaties.length,1);
  click('pause');click('mine');click('storage');click('save:save1');
  assert.equal(R.load(win.localStorage,'save1').s.pending.length,1);
  click('close');click('pause');click('log');click('close');
  assert.equal(R.latest(win.localStorage).s.jobs.length,1);
  click('storage');click('load:save1');click('read:save1');
  click('exit');
  assert.ok(stopped&&closed);assert.equal(root.innerHTML,'');
  assert.deepEqual([root.handlers,doc.handlers,win.handlers],[{},{},{}]);
});
