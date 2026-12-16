const test=require('node:test'),assert=require('node:assert/strict');
const {readFileSync}=require('node:fs'),{join}=require('node:path');
const {runInThisContext}=require('node:vm');
const files=['map','economy','trade','lords','rules','game','lan'];
const source=files.map(k=>readFileSync(join(__dirname,'..','ford-'+k+'.js'),'utf8')).join('\n');
const [Lan,createHost]=runInThisContext('(()=>{'+source+';return [FordLan,createLanHost]})()');

const ip='192.168.50.2:31718';

function pair(army=2,mode='points'){
  // Neither a socket nor a browser is necessary. Exercise both actual native
  // callback signatures with mock transport and the full simulation engine.
  const h={ZhuLan:{start:()=>JSON.stringify({address:ip}),stop(){},
    reply:(id,text)=>g.zhuLanResponse(id,text)}};
  const g={ZhuLan:{request:(address,text,id)=>{
    assert.equal(address,ip);h.zhuLanReceive(id,text);
  }}};
  const host=createHost({era:'industry',seed:5,army,mode});
  const server=Lan.bridge(h),guest=Lan.bridge(g);
  const key=Lan.token();
  assert.deepEqual(server.open(host),{address:ip});
  const a=Lan.client(0,q=>host.handle(q,true)),b=Lan.client(1,q=>guest.request(ip,q),key);
  return {a,b,host,server,guest,key,h,g};
}
async function begin(a,b,host){
  assert.equal((await a.sync('join')).started,false);
  assert.equal((await b.sync('join',host.code)).started,false);
  assert.equal((await a.sync('ready')).started,false);
  assert.equal((await b.sync('ready')).started,true);
  assert.equal((await a.sync()).started,true);
}
test('开疆立国局域网两端各自采集和建筑，保留可见守卫和己方科技',async()=>{
  const {a,b,host}=pair(2,'lords');
  await begin(a,b,host);
  const state=(await b.sync()).state;
  assert.equal(state.resources.length,12);assert.equal(state.camps.length,7);
  assert.equal(state.units.length,4);
  const [u,v]=state.units;
  assert.equal(b.send({type:'gather',ids:[u.id],target:'r8'}),'');
  assert.equal(a.send({type:'research',branch:'craft'}),'');
  assert.equal(b.send({type:'build',kind:'camp',slot:'1-land0',worker:v.id}),'');
  for(let i=0;i<8;i++){await a.sync();await b.sync();host.step()}
  const B=(await b.sync()).state,A=(await a.sync()).state;
  assert.equal(B.units.find(t=>t.id===u.id).harvest.target,'r8');
  assert.equal(B.buildings.find(t=>t.kind==='camp').worker,v.id);
  assert.equal(A.players[0].study.key,'craft');assert.equal(B.players[0],null);
  assert.ok(b.send({type:'gather',ids:[u.id],target:'r13'}));
  assert.ok(b.send({type:'hero',kind:'unknown'}));
  assert.equal(b.send({type:'move',ids:[u.id],points:[{x:67,y:12}]}),'');
  for(let i=0;i<130;i++){await a.sync();await b.sync();host.step()}
  assert.ok((await b.sync()).state.units.some(t=>t.side===2));
});
test('开疆立国客方自由选址，房主按客方视野和工人校验，拒绝混用地块与坐标',async()=>{
  const {a,b,host}=pair(2,'lords');await begin(a,b,host);
  const state=(await b.sync()).state;
  const worker=state.units[0].id;
  const cmd={type:'build',kind:'camp',point:{x:75,y:20},worker};
  assert.ok(b.send({...cmd,slot:'1-land0'}));
  assert.ok(b.send({...cmd,point:{x:90,y:20}}));
  assert.equal(b.send(cmd),'');
  for(let i=0;i<8;i++){await a.sync();await b.sync();host.step()}
  const guest=(await b.sync()).state;
  const camp=guest.buildings.find(v=>v.kind==='camp'&&v.side===1);
  assert.ok(camp,JSON.stringify(guest.events));
  assert.equal(camp.worker,worker);assert.equal(camp.free,true);
  assert.equal(camp.x,cmd.point.x);assert.equal(camp.y,cmd.point.y);
  assert.equal((await a.sync()).state.buildings.some(v=>v.id===camp.id),false);
});
test('商路局域网两端可签约并预订护送首班车，接受后续发车快照',async()=>{
  const {a,b,host}=pair(2,'trade');await begin(a,b,host);
  assert.equal(b.send({type:'convoy',ids:[3],target:1}),'');
  assert.equal(b.send({type:'charter',branch:'relay'}),'');
  for(let i=0;i<407;i++){await a.sync();await b.sync();host.step()}
  const B=(await b.sync()).state;
  assert.equal(B.players[1].charter,'relay');
  assert.equal(B.trade.next.id,2);assert.equal(B.trade.carts[0].id,1);
  assert.equal(B.units.find(t=>t.id===3).convoyId,1);
});
test('大编制房间对等开局，客方可进攻移动和追加路线',async()=>{
  const {a,b,host}=pair(12);
  await begin(a,b,host);
  const seat=await b.sync();
  assert.equal(seat.settings.army,12);
  assert.equal(seat.state.units.filter(u=>u.side===1).length,12);
  assert.equal(b.send({type:'advance',ids:[3],points:[{x:66,y:25}]}),'');
  await b.sync();host.step();
  assert.equal(b.send({type:'append',ids:[3],points:[{x:60,y:25}]}),'');
  await b.sync();host.step();
  const u=(await b.sync()).state.units.find(o=>o.id===3);
  assert(u.advance);assert.equal(u.waypoints.length,2);
  assert.ok(b.send({type:'append',ids:[3],points:[{x:-1,y:7}]}));
});
test('两端就绪后同步开局，房主和客机异步下令、收到各自的战场视图',async()=>{
  const {a,b,server,guest,host}=pair();
  await begin(a,b,host);
  assert.equal(a.send({type:'move',ids:[1],points:[{x:42,y:25}]}),'');
  assert.equal(b.send({type:'move',ids:[3],points:[{x:42,y:7}]}),'');
  for(let i=0;i<10;i++){
    await a.sync();await b.sync();host.step();
  }
  const A=(await a.sync()).state,B=(await b.sync()).state;
  assert.equal(A.tick,10);assert.equal(B.tick,10);
  assert.equal(A.players[1],null);assert.equal(B.players[0],null);
  assert.equal(B.orders,undefined);assert.equal(A.lastSeen,undefined);
  assert.equal(A.units.length,2);assert.equal(B.units.length,2);
  assert.ok(A.units[0].x>10);assert.ok(B.units[0].x<74);
  assert.deepEqual(B.seq,[null,1]);assert.deepEqual(A.seq,[1,null]);
  assert.equal(b.send({type:'stop',ids:[1]}),'');
  await b.sync();host.step();
  assert.equal((await b.sync()).state.events.at(-1).code,'reject');
  const aAfter=(await a.sync()).state;
  assert.ok(aAfter.units[0].route.length);
  assert.ok(!aAfter.events.some(e=>e.side===1));
  server.close();guest.close();
});
test('网络丢包后幂等重送，重连同一席位，双方恢复前不会追算掉线时间',async()=>{
  const {a,b,server,guest,host,key}=pair();await begin(a,b,host);
  const train={v:1,op:'poll',token:key,room:(await a.sync()).room,seq:1,cmd:{type:'train',building:'b4',kind:'guard'}};
  host.step();
  host.handle(train);
  assert.equal(host.handle(train).state.seq[1],1);
  host.step();
  const ok=host.handle(train);
  assert.equal(ok.state.players[1].food,180);
  assert.equal(ok.state.buildings.find(b=>b.id==='b4').queue.length,1);
  assert.ok(host.handle({...train,seq:3}).error);
  for(let i=0;i<50;i++){host.step();await a.sync()}
  const pause=await a.sync();
  assert.ok(pause.paused);assert.ok(a.send({type:'stop',ids:[1]}));
  for(let i=0;i<10;i++)host.step();
  assert.equal((await a.sync()).state.tick,pause.state.tick);
  const fresh=Lan.client(1,q=>guest.request(ip,q),key);
  const join=await fresh.sync('join',host.code);
  assert.equal(join.paused,false);
  assert.equal(join.state.tick,pause.state.tick);
  assert.equal(fresh.send({type:'stop',ids:[3]}),'');
  await fresh.sync();host.step();
  const resumed=await fresh.sync();
  assert.equal(resumed.state.seq[1],2);assert.equal(resumed.state.tick,pause.state.tick+1);
  server.close();guest.close();
});
test('访客不能选择房主席位、插入脚本字段、替换已就绪的玩家或越权连接地址',async()=>{
  const {a,b,host,server,guest,key}=pair();
  assert.ok((await b.sync('join','000000')).error);
  await begin(a,b,host);
  const q={v:1,op:'poll',token:key,room:(await a.sync()).room};host.step();
  assert.ok((await guest.request(ip,{...q,side:0})).error);
  assert.ok((await guest.request(ip,{...q,extra:'<script>'})).error);
  assert.ok((await guest.request(ip,{...q,extra:'a'.repeat(4200)})).error);
  assert.ok((await guest.request(ip,{v:1,op:'join',code:host.code,token:Lan.token()})).error);
  assert.ok(a.send({type:'train',building:'b2',kind:'constructor'}));
  assert.equal(a.send({type:'upgrade',branch:'third'}),'');
  assert.ok(b.send({type:'move',ids:[3],points:[{x:1000,y:5}]}));
  assert.ok(b.send({type:'move',ids:[3],points:[{x:5,y:5,side:0}]}));
  for(const name of ['127.0.0.1','192.168.01.8','192.168.1.256','http://192.168.1.8','192.168.1.1:80','0.0.0.0','172.32.0.1'])
    assert.equal(Lan.addressOf(name),'');
  assert.equal(Lan.addressOf('172.31.255.2'),'172.31.255.2:31718');
  server.close();guest.close();
});
test('单帧限流，消息中断可恢复，关闭连接时释放未返回的请求',async()=>{
  const {a,b,host,server,guest,key,g}=pair();await begin(a,b,host);
  host.step();
  const room=(await a.sync()).room;
  for(let i=0;i<6;i++)assert.ok(host.handle({v:1,op:'poll',room,token:key}).state);
  assert.ok(host.handle({v:1,op:'poll',room,token:key}).error);
  host.step();assert.ok((await b.sync()).state);
  g.ZhuLan.request=()=>{};
  const waiting=b.sync();guest.close();server.close();
  assert.ok((await waiting).error);
  assert.equal(g.zhuLanResponse,undefined);
});
test('非法 ready 消息不会改变准备状态。新房忽略上一房间的延迟命令',async()=>{
  const {a,b,server,guest,key,host}=pair();
  await a.sync('join');const joined=await b.sync('join',host.code);
  const request={v:1,room:joined.room,token:key,op:'ready'};
  assert.ok(host.handle({...request,seq:1}).error);
  assert.equal((await a.sync('ready')).started,false);
  assert.equal((await b.sync('ready')).started,true);
  const other=createHost({});
  const newGuest=Lan.client(1,req=>other.handle(req),key);
  const next=await newGuest.sync('join',other.code);
  assert.notEqual(next.room,joined.room);
  assert.ok(other.handle(request).error);
  server.close();guest.close();
});
test('错误状态包不能取代最后的有效快照。重连后恢复下令',async()=>{
  const {host,a,key,server,guest}=pair();
  let inject=null;
  const b=Lan.client(1,q=>{
    const result=host.handle(q);
    if(inject)inject(result);
    return result;
  },key);
  await begin(a,b,host);
  for(const alter of [
    r=>r.state.units[0].x=1234,
    r=>r.state.players[0]={food:9},
    r=>r.state.groups[1]=[],
    r=>r.settings.factions=null,
    r=>r.state.units[0].route=[null],
    r=>r.state.events.push({text:'?'})
  ]){
    host.step();inject=alter;
    assert.ok((await b.sync()).error);assert.ok(b.send({type:'stop',ids:[3]}));
    inject=null;assert.ok((await b.sync()).state);
  }
  assert.equal(b.send({type:'stop',ids:[3]}),'');
  server.close();guest.close();
});
test('重复进入房间时移除旧定时器，网络异常后停止推进，退出只释放一次',async()=>{
  const tasks=new Set(),listeners=new Set(),nodes={};
  let stops=0,clock=100000,problem=false;
  const w={ZhuLan:{start:()=>JSON.stringify({address:ip}),stop:()=>stops++,
      status:()=>JSON.stringify(problem?{error:'等待原网络'}:{address:ip})},
    addEventListener:(k,fn)=>listeners.add(fn),removeEventListener:(k,fn)=>listeners.delete(fn)};
  const doc={createElement:()=>({})};
  const root={querySelector:id=>nodes[id]??={appendChild(a){if(!this.value)this.value=a.value}}};
  const make=runInThisContext('(window,document,setInterval,clearInterval,Date)=>{'+source+';return mountLan}');
  const show=make(w,doc,fn=>{tasks.add(fn);return fn},fn=>tasks.delete(fn),{now:()=>clock});
  for(let i=0;i<3;i++){
    show(root,()=>assert.fail('仅房主不会自动开局'),()=>{});
    assert.equal(tasks.size,0);assert.equal(listeners.size,1);
    await nodes['#zl-host'].onclick();await Promise.resolve();
    assert.equal(tasks.size,2);assert.equal(listeners.size,1);
  }
  clock+=2500;problem=true;
  for(const fn of tasks)await fn();
  assert.equal(nodes['#zl-tip'].textContent,'等待原网络');
  const finish=show.dispose;finish();finish();
  assert.equal(stops,3);assert.equal(tasks.size,0);assert.equal(listeners.size,0);
  assert.equal(w.zhuLanReceive,undefined);assert.equal(w.zhuLanResponse,undefined);
});
test('两端按真实指令顺序跑过生产、升级、巡逻、地图变化与整局结算',async()=>{
  const {host,a,b,server,guest}=pair();await begin(a,b,host);
  assert.equal(a.send({type:'train',kind:'bow',building:'b2'}),'');
  assert.equal(b.send({type:'upgrade',branch:'expand'}),'');
  assert.equal(a.send({type:'move',ids:[1],points:[{x:42,y:25}]}),'');
  assert.equal(b.send({type:'patrol',ids:[3],points:[{x:42,y:7},{x:42,y:24}]}),'');
  let state;
  for(let tick=0;tick<=12000;tick++){
    if(tick%15===0){
      const left=await a.sync(),right=await b.sync();
      assert.ok(left.state);assert.ok(right.state);
      assert.equal(left.state.tick,right.state.tick);assert.deepEqual(left.state.score,right.state.score);
      if(tick===600){
        assert.ok(left.state.units.some(u=>u.side===0&&u.kind==='bow'));
        assert.equal(right.state.players[1].level,2);
      }
      state=right.state;
      if(state.result)break;
    }
    host.step();
  }
  assert.ok(state.result);assert.ok(state.tick>=3600);
  server.close();guest.close();
});
