const test=require('node:test');
const assert=require('node:assert/strict');
const {readFileSync}=require('node:fs');
const {join}=require('node:path');
const {runInThisContext}=require('node:vm');
const F=runInThisContext('(()=>{'+readFileSync(join(__dirname,'..','ford-map.js'),'utf8')+';return FordMap})()');
const pt=(x,y)=>({x,y});
const unit=(id,x,y,kind='guard')=>({id,x,y,kind,hp:100,side:0});
const run=(s,n)=>{for(let k=0;k<n;k++){s.tick++;F.step(s)}};

test('桥面覆盖河床，林线遮挡，混合地面速度与计时可重算',()=>{
  F.configure();
  assert.equal(F.terrain(27,25,0),'bridge');
  assert.equal(F.height(27,25,0).toFixed(2),'0.38');
  assert.equal(F.terrain(27,35,3599),'water');
  assert.equal(F.terrain(27,35,3600),'ford');
  assert.equal(F.visible(pt(16,13),pt(22,13),0),false);
  assert.equal(F.visible(pt(16,25),pt(22,25),0),true);
  assert.equal(F.speed('guard','ford'),.75);
  assert.equal(F.speed('cart','ford'),0);
  assert.equal(F.eta(pt(6,25),F.path(pt(6,25),pt(42,25),'guard',0),'guard',0),36);
  const a=pt(21,35),b=pt(39,39);
  const travel=t=>F.eta(a,F.path(a,b,'guard',t),'guard',t);
  assert.ok(travel(0)-travel(3600)>3);
  assert.equal(F.path(a,pt(27,35),'cart',3600),null);
  assert.equal(F.path(a,pt(-2,10),'guard',0),null);
});
test('六队同向与十八队双向排队过桥，读档时队列次序不受数组顺序影响',()=>{
  for(const n of [6,18]){
    const s={tick:0,units:Array.from({length:n},(_,i)=>unit(i+1,i>=9?36:17,25))};
    for(const u of s.units)assert.equal(F.order(s,[u.id],[pt(u.x===17?36:17,25)]),'');
    run(s,62);assert.ok(s.units.some(u=>u.waiting));
    const copy=JSON.parse(JSON.stringify(s));copy.units.reverse();
    const entry=[];
    while(s.tick<900&&s.units.some(u=>u.route.length)){
      run(s,1);
      const bridge=s.units.filter(u=>F.terrain(u.x,u.y,s.tick)==='bridge');
      assert.ok(bridge.every(u=>(u.id>9)===(bridge[0].id>9)));
      for(const u of bridge)if(!entry.includes(u.id))entry.push(u.id);
    }
    run(copy,s.tick-copy.tick);copy.units.reverse();
    assert.deepEqual(copy,s);
    assert.equal(entry.length,n);
    for(const u of s.units)assert.equal(u.x,u.id<=9?36:17);
  }
});
test('巡逻跨退水点，车辆同行不涉水，失效命令不影响旧路线，单队停止不影响其他成员',()=>{
  const s={tick:3590,units:[unit(1,21,35),unit(2,21,36),unit(3,21,35)]};
  s.units[1].role='cart';
  assert.equal(F.order(s,[1,2],[pt(39,39)],true),'');
  assert.equal(F.order(s,[3],[pt(39,39)],true),'');
  const old=JSON.stringify(s);
  assert.ok(F.order(s,[1,2],[pt(27,35)]));
  assert.equal(JSON.stringify(s),old);
  run(s,9);
  const copy=JSON.parse(JSON.stringify(s)),seen=new Set();
  for(let i=0;i<520;i++){
    run(s,1);
    for(const u of s.units)if(F.terrain(u.x,u.y,s.tick)==='ford')seen.add(u.id);
  }
  assert.deepEqual([...seen],[3]);
  run(copy,520);assert.deepEqual(copy,s);
  F.stop(s,[2]);const anchor=pt(s.units[1].x,s.units[1].y);
  run(s,100);
  assert.equal(s.units[1].x,anchor.x);assert.equal(s.units[1].y,anchor.y);
  assert.equal(s.units[1].patrol,null);assert.ok(s.units[0].patrol);
});
test('双年代与六类生成地貌，同种子重跑稳定，基地、矿位与三桥对称可达',()=>{
  const sample=()=>Array.from({length:51},(_,y)=>Array.from({length:43},(_,x)=>F.terrain(x,y,0)).join()).join();
  for(const map of Object.keys(F.names)){
    F.configure(map,1,'industry');const first=sample();
    assert.notEqual(F.terrain(27,35,3700),'ford');
    F.configure(map,19103,'kingdom');
    if(map!=='valley'&&map!=='ridge')assert.notEqual(first,sample());
    F.configure(map,1,'kingdom');assert.equal(sample(),first);
    for(const t of [0,3600])for(const y of [7,25,43]){
      const times=[];
      for(const side of [0,1]){
        const a=pt(side?78:6,25),b=pt(42,y);
        assert.ok(F.canWalk(side?72:12,7,'guard',t));
        const route=F.path(a,b,'cart',t);
        assert.ok(route);times.push(F.eta(a,route,'cart',t));
      }
      assert.ok(Math.abs(times[0]-times[1])<1e-6);
    }
  }
  F.configure();
});
test('每张地图抽查一百种子，潮汐两阶段双方首争点路径可达，时间差不超过 10%',()=>{
  for(const map of Object.keys(F.names))for(let seed=1;seed<=100;seed++){
    F.configure(map,seed,'kingdom');
    for(const t of [3599,3600])for(const y of [7,25,43]){
      const times=[6,78].map(x=>{
        const a=pt(x,25),route=F.path(a,pt(42,y),'guard',t);
        assert.ok(route,[map,seed,t,y,x].join('/'));
        return F.eta(a,route,'guard',t);
      });
      assert.ok(Math.max(...times)/Math.min(...times)<=1.10);
    }
  }
  F.configure();
});
test('坡面插值跨格连续，入口不会横穿桥栏',()=>{
  F.configure();
  for(let i=30;i<39;i++){
    assert.ok(Math.abs(F.height(i+.49999,16,0)-F.height(i+.50001,16,0))<.001);
  }
  const s={tick:0,units:[unit(1,6,25)]},u=s.units[0];
  F.order(s,[1],[pt(42,7)]);
  let crossed=false;
  for(let i=0;i<650&&u.route.length;i++){
    const old=pt(u.x,u.y),was=F.terrain(old.x,old.y,0)==='bridge';
    run(s,1);
    if(was!==(F.terrain(u.x,u.y,0)==='bridge')){
      crossed=true;assert.equal(old.y,u.y);
    }
  }
  assert.equal(crossed,true);
  assert.deepEqual(pt(u.x,u.y),pt(42,7));
});
