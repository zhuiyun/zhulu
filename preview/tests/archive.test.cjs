// Exercise the standalone persistence adapter with a controllable clock.
const test=require('node:test');
const assert=require('node:assert/strict');
const {readFileSync}=require('node:fs');
const {join}=require('node:path');
const {runInThisContext}=require('node:vm');
const source=['skirmish.js','campaign.js','archive.js'].map(file=>readFileSync(join(__dirname,'..',file),'utf8')).join('\n');
const boot=runInThisContext(`(storage,clock,war)=>{
 'use strict';
 const nodes={},el=key=>nodes[key]??={},stage={};
 const document={hidden:false,addEventListener:(name,f)=>document[name]=f};
 const Date={now:()=>clock.now};
 const localStorage={getItem:k=>storage.get(k)??null,setItem:(k,v)=>storage.set(k,v)};
 const setText=(node,value)=>node.textContent=value;
 const say=()=>{},resize=()=>{},within=()=>{},startView={x:0},view={x:0};
 const desk={reading:false,mode(){},reveal(){}};
 const requestAnimationFrame=fn=>fn();
 let sim=war?createCampaign(304):createSkirmish(220),paused=false;
 let archive,elapsed,clockStart=0,slow=false,acc,last,selection,following,action,beacon;
 ${source}
 return {get sim(){return sim},get paused(){return paused},archive,desk,
  slow(){slow=true},click:b=>el('.tr-'+b).onclick(),
  visible:value=>{document.hidden=!value;document.visibilitychange()}};
}`);
test('重复切后台再重启，从第一次离开时补算，读档后暂停',()=>{
 const files=new Map(),clock={now:10000},a=boot(files,clock,true);
 a.sim.improve();a.sim.order(2);a.sim.start();a.visible(false);
 clock.now+=7000;a.visible(false);clock.now+=6600;
 const b=boot(files,clock,true);b.click('resume');
 for(let i=0;i<816;i++)a.sim.step(1/60);
 assert.equal(b.paused,true);
 assert.deepEqual(b.sim.snapshot(),a.sim.snapshot());
 clock.now+=15000;b.visible(false);clock.now+=17000;b.visible(true);
 assert.deepEqual(b.sim.snapshot(),a.sim.snapshot())
});
test('手动档独立于自动档和另一模式，军情与暂停期间不推进',()=>{
 const files=new Map(),clock={now:20000},a=boot(files,clock,false);
 a.sim.start();a.desk.reading=true;
 a.visible(false);clock.now+=11000;a.visible(true);
 assert.equal(a.sim.time,0);a.desk.reading=false;
 a.click('write');const old=a.sim.snapshot();
 const b=boot(files,clock,true);b.sim.start();b.click('write');
 assert.equal(files.size,4);
 const c=boot(files,clock,false);c.click('read');
 assert.equal(c.paused,true);assert.deepEqual(c.sim.snapshot(),old)
});
test('慢放按原速率补算，长时间离开后停在胜负帧',()=>{
 const a=boot(new Map(),{now:1000},false);
 a.sim.start();
 const clock={now:1000},b=boot(new Map(),clock,false);
 b.sim.start();b.slow();b.visible(false);clock.now+=5000;b.visible(true);
 for(let i=0;i<120;i++)a.sim.step(1/60);
 assert.deepEqual(a.sim.snapshot(),b.sim.snapshot());
 b.visible(false);clock.now+=24*3600000;b.visible(true);
 assert.equal(b.sim.phase,'finished');assert.ok(b.sim.time<120);
 assert.equal(b.archive.busy,false)
});
