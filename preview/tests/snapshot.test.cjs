// node --test preview/tests/snapshot.test.cjs
const test=require('node:test');
const assert=require('node:assert/strict');
const {readFileSync}=require('node:fs');
const {join}=require('node:path');
const {runInThisContext}=require('node:vm');
const source=['skirmish.js','campaign.js'].map(file=>readFileSync(join(__dirname,'..',file),'utf8')).join('\n');
const {createSkirmish,restoreSkirmish,createCampaign,restoreCampaign,battleChecksum}=runInThisContext(
  `(()=>{"use strict";${source}\nreturn {createSkirmish,restoreSkirmish,createCampaign,restoreCampaign,battleChecksum}})()`);
const frame=1/60;
const json=value=>JSON.parse(JSON.stringify(value));
function roundtrip(sim){
  const saved=sim.snapshot(),data=json(saved);
  assert.deepEqual(saved,data);
  const copy=sim.campaign?restoreCampaign(data):restoreSkirmish(data);
  assert.deepEqual(copy.snapshot(),saved);
  return copy
}
function compare(a,b,frames){
  for(let i=0;i<frames;i++){
    a.step(frame);b.step(frame);
    // Compare the raw values too: serializing alone would hide -0 or Infinity.
    for(const key of ['units','events','time','phase','winner','sites','sides','played','reason'])
      assert.deepEqual(b[key],a[key],key+' at '+a.time);
    if(i%60===0)assert.deepEqual(b.snapshot(),a.snapshot())
  }
  assert.deepEqual(b.snapshot(),a.snapshot())
}

test('两种模式布阵中途可存读，保留目标、锚点、无穷距离及后续指令',()=>{
  for(const original of [createSkirmish(0),createCampaign(842.75,true)]){
    const clean=roundtrip(original);
    assert.ok(Object.is(clean.units[9].oldZ,-0));
    assert.equal(clean.units[0].bestDistance,Infinity);
    if(original.campaign){original.order(1);original.improve()}
    original.move([0,1,2],-.5,5.8);
    for(let i=0;i<13;i++)original.step(frame);
    const copy=roundtrip(original);
    assert.ok(copy.units[0].goal);
    assert.equal(copy.units[0].anchor,copy.units[0].goal);
    compare(original,copy,50);
    for(const sim of [original,copy]){sim.start();sim.move([4],-1,-5.8)}
    compare(original,copy,390)
  }
});

test('遭遇战交锋中读档保留随机序列、事件和最后退场倒计时',()=>{
  const a=createSkirmish(24);
  a.start();
  for(let i=0;i<1200&&!a.events.length;i++)a.step(frame);
  assert.ok(a.events.length&&a.units.some(u=>u.swing>0));
  const b=roundtrip(a);
  compare(a,b,600);
  for(let i=0;i<10000&&a.units.some(u=>u.hp&&u.east)&&a.units.some(u=>u.hp&&!u.east);i++)
    a.step(frame);
  assert.equal(a.phase,'fighting');
  assert.ok(a.snapshot().lastLoss>0);
  compare(a,roundtrip(a),75);
  assert.equal(a.phase,'finished');
  compare(a,roundtrip(a),5)
});

test('争夺战暂停存读后按原时机补员，恢复守点、经济和电脑计划',()=>{
  const a=createCampaign(37,false);
  a.order(1);a.order(0);a.start();
  for(let i=0;i<3600&&!a.units.some(u=>!u.east&&!u.hp);i++)a.step(frame);
  const slot=a.units.find(u=>!u.east&&!u.hp);
  assert.ok(slot&&slot.fall<1);
  assert.equal(a.sides[1].queue[0].left,0);
  assert.ok(a.sites.some(p=>p.owner!==null));
  a.paused=true;
  const b=roundtrip(a);
  const paused=b.time;
  compare(a,b,2);
  assert.equal(b.time,paused);
  a.paused=b.paused=false;
  compare(a,b,72);
  assert.equal(b.units[slot.id].role,1);
  assert.equal(b.units[slot.id].hp,b.units[slot.id].maxHp);
  for(const sim of [a,b]){
    assert.equal(sim.improve(),true);
    assert.equal(sim.move([slot.id],.7,0),true)
  }
  compare(a,b,550);
  a.step(180);
  assert.equal(a.phase,'finished');
  const end=roundtrip(a);
  compare(a,end,3)
});

test('快照及恢复实例互不共享可变状态',()=>{
  const sim=createCampaign(8);
  sim.move([0],0,5.8);sim.order(1);
  const saved=sim.snapshot(),copy=restoreCampaign(saved);
  const text=JSON.stringify(saved);
  sim.start();sim.step(.5);
  assert.equal(JSON.stringify(saved),text);
  saved.units[0].goal.z=4;saved.sides[0].queue[0].left=1;
  assert.equal(JSON.stringify(copy.snapshot()),text)
});

test('拒绝损坏、版本错误、模式不符及无效引用',()=>{
  const data=createCampaign(8).snapshot();
  assert.throws(()=>restoreSkirmish(data),/模式/);
  assert.throws(()=>restoreCampaign({...data,version:2}),/版本/);
  assert.throws(()=>restoreCampaign(null),TypeError);
  assert.throws(()=>restoreCampaign({...data,rng:0}),/损坏/);
  for(const invalidate of [
    d=>d.units.pop(),d=>d.units[1].mate=300,d=>d.posts[0]=5,
    d=>d.sides[0].queue.push({role:4,duration:7,left:3}),
    d=>d.sites[1].progress=-1.1,d=>d.nextPlan=null
  ]){
    const bad=json(data);
    delete bad.checksum;
    invalidate(bad);
    bad.checksum=battleChecksum(JSON.stringify(bad));
    assert.throws(()=>restoreCampaign(bad),/损坏/)
  }
});
