const test=require('node:test'),assert=require('node:assert/strict');
const {readFileSync}=require('node:fs'),{join}=require('node:path');
const {runInThisContext}=require('node:vm');
const files=['map','economy','rules','game','archive'];
const source=files.map(k=>readFileSync(join(__dirname,'..','ford-'+k+'.js'),'utf8')).join('\n');

const boot=runInThisContext('(localStorage)=>{'+source+';return {Game:FordGame,Archive:FordArchive}}');
function prepare(){
  const data=new Map();
  const storage={
    getItem:k=>data.get(k)||null,
    setItem(k,v){if(this.full)throw Error('quota');data.set(k,v)}
  };
  return {data,storage,...boot(storage)};
}

test('手动三档与旧模式相互独立，自动三代按写入顺序轮换，历史读档不补算',()=>{
  const {Game,Archive,data}=prepare(),s=Game.create({era:'industry',seed:1254});
  data.set('com.zhuiyun.zhulu.v1.war.auto','旧存档');
  for(let i=1;i<=3;i++){
    Game.step(s,[0]);
    assert.equal(Archive.save(s,1,'manual'+i,true,1000*i),'');
  }
  for(let i=1;i<=5;i++){
    Game.step(s,[0]);
    assert.equal(Archive.save(s,1,'auto',true,5000-i),'');
  }
  assert.equal(data.size,7);
  assert.equal(data.get('com.zhuiyun.zhulu.v1.war.auto'),'旧存档');
  const {list}=Archive;
  assert.deepEqual(list().map(a=>a.slot),['auto','auto1','auto2','manual1','manual2','manual3']);
  assert.match(list()[0].description,/工业时代/);
  for(let i=1;i<=3;i++){
    const result=Archive.read('manual'+i,20000);assert.equal(result.state.tick,i);
    assert.equal(result.side,1);assert.equal(result.elapsed,0);
  }
  assert.equal(Archive.read('auto1',16000).state.tick,7);
  assert.equal(Archive.read('auto2',16000).state.tick,6);
  assert.equal(Archive.read('auto',4200).elapsed,0);
});
test('进程中断后，过桥队列、巡逻轨迹、暂停中的订单与电脑记忆恢复，重复打开不再补算',()=>{
  const {Game,Archive,storage}=prepare(),s=Game.create({seed:25,map:'bay'});
  Game.submit(s,0,{type:'group',ids:[1,2],slot:0});
  Game.submit(s,0,{type:'patrol',ids:[1,2],points:[{x:42,y:25},{x:12,y:7}]});
  for(let i=0;i<140;i++)Game.step(s,[1]);
  Game.submit(s,0,{type:'build',kind:'mine',slot:'0-home'});
  assert.equal(Archive.save(s,0,'auto',true,5000),'');
  for(let i=0;i<400;i++)Game.step(s,[1]);
  const resumed=boot(storage).Archive;
  const result=resumed.read('auto',45099);
  assert.equal(result.elapsed,40);assert.equal(JSON.stringify(result.state),JSON.stringify(s));
  assert.equal(resumed.read('auto',70000).elapsed,0);
  assert.equal(resumed.read('auto',71000).state.tick,s.tick);
});
test('第六分钟只执行一次地图事件，超长离开按原始步进到终局即停',()=>{
  const {Game,Archive}=prepare(),s=Game.create();
  s.tick=3590;
  assert.equal(Archive.catchUp(s,1,99),0);
  assert.equal(Archive.catchUp(s,1,2000),2);
  assert.equal(s.events.filter(e=>e.code==='tide').length,1);
  assert.ok(Archive.catchUp(s,1,168*3600*1000)<=839);
  assert.ok(s.result);assert.ok(s.tick<=12000);
  assert.equal(Archive.catchUp(s,1,600000),0);
});
test('最新自动档损坏后退回上一代，写入失败保留快照，损坏的手动档不列出',()=>{
  const {Game,Archive,data,storage}=prepare(),s=Game.create();
  for(let i=1;i<=3;i++){
    Game.step(s);assert.equal(Archive.save(s,0,'auto',false,7000+i),'');
  }
  const newest=[...data].find(([,v])=>JSON.parse(JSON.parse(v).data).revision===3)[0];
  data.set(newest,data.get(newest).replace('valley','forest'));
  assert.equal(Archive.read('auto').state.tick,2);
  assert.equal(Archive.list().length,2);
  storage.full=true;
  assert.match(Archive.save(s,0,'auto'),/空间/);
  assert.equal(Archive.read('auto').state.tick,2);
  storage.full=false;
  assert.equal(Archive.save(s,0,'manual2'),'');
  data.set([...data.keys()].find(k=>k.endsWith('manual2')),'{');
  assert.throws(()=>Archive.read('manual2'),/损坏/);
  assert.equal(Archive.list().length,2);
});
test('拒绝保存局域网视图和损坏的规则状态，手动暂停不补算',()=>{
  const {Game,Archive}=prepare(),s=Game.create({mode:'base'});
  assert.match(Archive.save(Game.view(s,1),1,'auto'),/局域网/);
  assert.equal(Archive.save(s,0,'auto',false,42),'');
  assert.equal(Archive.read('auto',123456789).elapsed,0);
  assert.equal(Archive.save(s,0,'manual1'),'');
  s.units[0].route=[{x:101,y:60}];
  assert.ok(Archive.save(s,0,'manual1'));
  assert.equal(Archive.read('manual1').state.units[0].route.length,0);
});
test('可轮换保存长局面且不影响即时模拟',()=>{
  const {Game,Archive}=prepare();
  for(const era of ['kingdom','industry']){
    const s=Game.create({era,map:'forest',seed:9954});
    while(!s.result){
      for(let j=0;j<150&&!s.result;j++)Game.step(s,[0,1]);
      assert.equal(Archive.save(s,0,'auto',false,1000+s.tick*100),'');
      const state=Archive.read('auto').state;
      assert.equal(JSON.stringify(s),JSON.stringify(state));
    }
  }
});
