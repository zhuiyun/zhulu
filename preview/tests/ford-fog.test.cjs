'use strict';
const test=require('node:test'),assert=require('node:assert/strict');
const {readFileSync}=require('node:fs'),{join}=require('node:path');
const source=['map','economy','trade','lords','rules','game','archive','lan','front']
  .map(name=>readFileSync(join(__dirname,'..','ford-'+name+'.js'),'utf8')).join('\n');
const storage=new Map();
const [M,R,G,A,L,F]=new Function('localStorage',source+
  ';return [FordMap,FordRules,FordGame,FordArchive,FordLan,FordFront]')({
    getItem:k=>storage.get(k)||null,setItem:(k,v)=>storage.set(k,v)
  });
const at=(grid,x,y)=>grid[85*y+x];

test('三态视野根据林地、据点、塔和侦察兵更新，旧格只存探索位',()=>{
  const s=G.create({map:'valley'}),[guard,scout]=s.units;
  const initial=R.explore(s,0);
  assert(initial instanceof Uint8Array);assert.equal(initial.length,4335);
  assert.equal(at(initial,10,24),2);assert.equal(at(initial,74,24),0);
  Object.assign(guard,{x:16,y:13});
  assert.equal(at(R.explore(s,0),22,13),0);
  Object.assign(guard,{x:16,y:25});
  assert.equal(at(R.explore(s,0),22,25),2);
  Object.assign(scout,{x:32,y:25});G.step(s);
  assert.equal(at(R.explore(s,0),41,25),2);
  scout.hp=0;
  assert.equal(at(R.explore(s,0),41,25),1);
  s.points[1].owner=0;
  assert.equal(at(R.explore(s,0),47,25),2);
  s.points[1].owner=1;
  assert.equal(at(R.explore(s,0),47,25),1);
  const tower={side:0,kind:'tower',x:64,y:25,hp:12,ready:false};
  s.buildings.push(tower);
  assert.equal(at(R.explore(s,0),74,25),0);
  tower.ready=true;
  assert.equal(at(R.explore(s,0),74,25),2);
  tower.hp=0;
  assert.equal(at(R.explore(s,0),74,25),1);
  assert.equal(at(initial,74,25),0);
});

test('同格与重叠视野不重复求射线，潮位和观察半径变化会更新遮挡',()=>{
  const s=G.create({map:'ridge'}),[u,v]=s.units;
  const visible=M.visible;
  let calls=0;
  M.visible=(...args)=>{calls++;return visible(...args)};
  try{
    const p=R.explore(s,0);
    for(let i=0;i<90;i++){
      u.x+=.003;
      assert.equal(R.explore(s,0),p);
    }
    assert.equal(calls,0);
    Object.assign(u,{x:36,y:25,base:'watch',stationary:19});
    R.explore(s,0);assert.ok(calls>0&&calls<150);
    u.stationary=20;assert.equal(at(R.explore(s,0),46,25),2);
    Object.assign(v,{x:36,y:25,base:'watch',stationary:20});
    calls=0;R.explore(s,0);u.hp=0;
    assert.equal(at(R.explore(s,0),46,25),2);assert.equal(calls,0);
    s.tick=3600;R.explore(s,0);assert.ok(calls>0);
  }finally{M.visible=visible}
});

test('无渲染时仍记录行军历史，存档恢复当前视野，缺字段旧档兼容，坏字段拒绝',()=>{
  const s=G.create(),u=s.units[1];
  Object.assign(u,{x:42,y:25});G.step(s);
  Object.assign(u,{x:14,y:25});G.step(s);
  assert.equal(A.save(s,0,'manual1'), '');
  const loaded=A.read('manual1').state;
  assert.equal(at(R.explore(loaded,0),42,25),1);
  assert.equal(at(R.explore(loaded,1),42,25),0);
  assert.equal(JSON.stringify(s),JSON.stringify(loaded));
  assert.equal(s.explored[0].length,136);
  delete s.explored;
  const legacy=G.restore(JSON.stringify(s));
  assert.equal(at(R.explore(legacy,0),14,25),2);
  assert.equal(at(R.explore(legacy,0),42,25),0);
  legacy.explored[1][135]=32768;
  assert.throws(()=>G.restore(JSON.stringify(legacy)));
  assert.ok(A.save(legacy,0,'manual1'));
  assert.deepEqual(A.read('manual1').state,loaded);
});

test('受限快照仅传递当前可见营地、资源和敌军，未探索目标不可猜号采集',()=>{
  const s=G.create({mode:'lords'}),u=s.units[0];
  const west=G.view(s,0),east=G.view(s,1);
  for(const [i,v] of [west,east].entries()){
    assert.match(v.fog,/^[012]{4335}$/);
    assert.equal(v.explored,undefined);assert.equal(v.camps.length,0);
    assert.ok(v.buildings.every(b=>b.side===i));
    assert.deepEqual(v.resources.map(r=>r.id),i?['r7','r8']:['r1','r2']);
  }
  assert.notEqual(west.fog,east.fog);
  const forged={type:'gather',ids:[u.id],target:'r7'};
  assert.match(G.issue(s,0,forged),/探索/);
  assert.equal(u.harvest.target,'r1');
  const eye=R.spawn(s,0,'scout',77,25),advanced=G.view(s,0);
  assert.ok(advanced.buildings.some(b=>b.side===1));
  assert.ok(advanced.resources.some(r=>r.id==='r7'));
  assert.ok(advanced.units.some(v=>v.side===1));
  Object.assign(eye,{x:17,y:12});
  const gone=G.view(s,0);
  assert.ok(gone.camps.some(c=>c.id==='n0'));
  assert.ok(!gone.buildings.some(b=>b.side===1));
  assert.ok(!gone.resources.some(r=>r.id==='r7'));
  assert.equal(G.issue(s,0,forged),'');
});

test('全境接管开局不会继承临时侦察队的探索范围',()=>{
  const front={token:'lease',region:1,attack:1,defense:1,factions:['河冠','长原'],era:'kingdom',map:'valley',seed:12};
  const b=F.open({s:{front},front}).battle;
  assert.equal(at(R.explore(b,0),19,26),0);
  assert.equal(at(R.explore(b,1),65,26),0);
});

async function room(options){
  const host=L.createHost(options);
  const a=L.client(0,q=>host.handle(q,true));
  const test={host,a};
  test.b=L.client(1,q=>{
    const r=host.handle(q);
    if(test.mutate&&r.state)test.mutate(r.state);
    return r;
  });
  await a.sync('join');await test.b.sync('join',host.code);await a.sync('ready');
  assert.ok((await test.b.sync('ready')).started);
  return test;
}
test('房主拒绝盲派工人，破损迷雾或伪造单位不会替换可用快照',async()=>{
  const r=await room({mode:'lords'}),{b,host}=r;
  const state=(await b.sync()).state;
  assert.ok(state.resources.some(v=>v.hidden&&v.x==null&&v.id==null));
  assert.ok(state.camps.every(v=>v.hidden&&v.x==null&&v.id==null));
  assert.equal(b.send({type:'gather',ids:[state.units[0].id],target:'r1'}),'');
  await b.sync();host.step();
  assert.equal((await b.sync()).state.events.at(-1).code,'reject');
  for(const mutate of [s=>s.fog='2'.repeat(4334),s=>s.fog='0'.repeat(4334)+'x',
    s=>s.units.push({...s.units[0]}),s=>s.groups[1][0]=[999],
    s=>s.resources.push({id:'r1',kind:'wood',x:3,y:21,total:1280,left:1280})]){
    r.mutate=mutate;host.step();assert.ok((await b.sync()).error);
    r.mutate=null;assert.ok((await b.sync()).state);
  }
});
test('联机 36 人整编、移动、重连快照，超字节指令不阻塞后续命令',async()=>{
  const {b,host}=await room({mode:'points',army:36});
  const ids=(await b.sync()).state.units.map(u=>u.id);
  assert.equal(ids.length,36);
  assert.match(b.send({type:'stop',ids:Array.from({length:1800},(_,i)=>i+1)}),/报文/);
  assert.equal(b.send({type:'group',ids,slot:2}),'');
  await b.sync();host.step();
  assert.deepEqual((await b.sync()).state.groups[1][2],ids);
  assert.equal(b.send({type:'move',ids,points:[{x:42,y:25}]}),'');
  await b.sync();host.step();
  assert.equal((await b.sync()).state.units.filter(u=>u.route.length).length,36);
});
test('单机选择和存档按真实名册校验，超过 36 名角色可独立编组',()=>{
  const s=G.create({mode:'points',army:36});
  for(let i=0;i<48;i++)R.spawn(s,0,'guard',12+i%4,3+Math.floor(i/4));
  const ids=s.units.filter(u=>u.side===0).map(u=>u.id);
  assert.equal(ids.length,84);
  assert.equal(G.issue(s,0,{type:'group',ids,slot:0}),'');
  assert.equal(A.save(s,0,'manual2'),'');
  assert.deepEqual(A.read('manual2').state.groups[0][0],ids);
  s.groups[0][0].push(ids[0]);
  assert.ok(A.save(s,0,'manual2'));
});
