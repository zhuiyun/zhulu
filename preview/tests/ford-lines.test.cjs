const test=require('node:test');
const assert=require('node:assert/strict');
const {readFileSync}=require('node:fs');
const {join}=require('node:path');
const {runInThisContext}=require('node:vm');
const F=runInThisContext('(()=>{'+readFileSync(join(__dirname,'..','ford-map.js'),'utf8')+';return FordMap})()');
const point=(x,y)=>({x,y});
const near=(a,b)=>assert.ok(Math.abs(a-b)<1e-6,a+' ≠ '+b);
const copy=s=>JSON.parse(JSON.stringify(s));
const ids=s=>s.units.map(u=>u.id);
const step=(s,n=1)=>{for(let i=0;i<n;i++){s.tick++;F.step(s)}};
const squad=(n,x=10,y=25,side=0)=>({tick:0,units:Array.from({length:n},(_,i)=>({
  id:i+1,x,y:y+(i-(n-1)/2)*.18,side,kind:'guard',hp:100
}))});
const where=u=>point(u.x,u.y);
const last=u=>u.waypoints.at(-1);
const legal=(places,kind='guard',tick=0)=>{
  for(let i=0;i<places.length;i++){
    const a=places[i];
    assert.ok(F.canWalk(a.x,a.y,kind,tick));
    for(const b of places.slice(0,i))assert.ok(Math.hypot(a.x-b.x,a.y-b.y)>=1.0499);
  }
};

test('4～12队按行进方向横排、纵列和收拢，换边、反选与倒序读档保持同一队位',()=>{
  F.configure();
  for(let n=4;n<=12;n++)for(const form of ['line','column','compact']){
    const s=squad(n),mirror=squad(n,74,25,1);
    assert.equal(F.order(s,ids(s),[point(42,25)],false,form),'');
    assert.equal(F.order(mirror,ids(mirror).reverse(),[point(42,25)],false,form),'');
    const slots=s.units.map(last);
    legal(slots);
    for(let i=0;i<n;i++){
      const a=slots[i],b=last(mirror.units[i]);
      near(a.x,84-b.x);near(a.y,b.y);
      if(form==='line')near(a.x,42);
      if(form==='column')near(a.y,25);
      if(form==='compact')assert.ok(Math.hypot(a.x-42,a.y-25)<3);
    }
    near(slots.reduce((sum,p)=>sum+p.x,0)/n,42);
    near(slots.reduce((sum,p)=>sum+p.y,0)/n,25);
    const rerun=squad(n);
    rerun.units.reverse();
    assert.equal(F.order(rerun,ids(rerun),[point(42,25)],false,form),'');
    assert.deepEqual(rerun.units.reverse(),s.units);
  }
});

test('狭桥中间点收拢排队，保存后仍在出口恢复十二队横列',()=>{
  F.configure();
  const s=squad(12,17,25);
  assert.equal(F.order(s,ids(s),[point(27,25),point(42,25)],false,'line'),'');
  const slots=s.units.map(last);
  legal(s.units.map(u=>u.waypoints[0]));
  for(let i=0;i<200&&!s.units.some(u=>u.waiting==='桥头排队');i++)step(s);
  assert.ok(s.units.some(u=>u.waiting==='桥头排队'));
  const reload=copy(s);
  step(s,800);step(reload,800);
  assert.deepEqual(reload,s);
  assert.ok(s.units.every(u=>!u.waypoints&&!u.route.length&&!u.waiting));
  assert.deepEqual(s.units.map(where),slots);
  assert.ok(slots.every(a=>a.x===42));
});

test('退水重算和途中改令不丢站位，带车混编统一走桥',()=>{
  F.configure();
  for(const n of [4,8,12]){
    const s=squad(n,21,35);
    s.tick=3570;
    if(n===8)s.units[0].role='cart';
    assert.equal(F.order(s,ids(s),[point(42,25)],false,'line'),'');
    step(s,16);
    assert.equal(F.order(s,ids(s),[point(39,39)],false,'compact'),'');
    const slots=s.units.map(last);
    step(s,13);
    assert.equal(s.tick,3599);
    const replay=copy(s);
    let ford=false;
    for(let t=0;t<1000;t++){
      step(s);
      if(s.units.some(u=>F.terrain(u.x,u.y,s.tick)==='ford'))ford=true;
    }
    step(replay,1000);
    assert.deepEqual(replay,s);
    assert.equal(ford,n!==8);
    assert.deepEqual(s.units.map(where),slots);
  }
});

test('拥挤与边界启用就近回退，隐蔽敌队不改变落点，无效改令保留旧巡逻',()=>{
  F.configure();
  for(const form of ['line','column','compact']){
    const s=squad(12),team=ids(s);
    s.buildings=[{id:'b',hp:300,x:0,y:0,side:0}];
    s.units.push({id:14,side:0,x:1.2,y:0,hp:100,kind:'guard'});
    const fog=copy(s);
    fog.units.push({id:15,side:1,x:1.2,y:1.2,hp:100,kind:'guard'});
    for(const world of [s,fog]){
      assert.equal(F.order(world,team,[point(0,0),point(12,10)],true,form),'');
      const positions=world.units.slice(0,12).map(u=>u.patrol[0]);
      legal([...positions,world.units[12],world.buildings[0]]);
    }
    assert.deepEqual(s.units,fog.units.slice(0,-1));
    const snapshot=copy(s);
    assert.ok(F.order(s,team,[point(27,35)],false,form));
    assert.ok(F.order(s,team,[point(22,13)],false,'bogus'));
    assert.deepEqual(s,snapshot);
    step(s,750);
    assert.ok(s.units.slice(0,12).every(u=>u.patrol?.length===2));
  }
});

test('省略队形、自动队形和单队手动队形兼容原路线',()=>{
  F.configure();
  for(const n of [1,4,12]){
    const s=squad(n),r=copy(s);
    assert.equal(F.order(s,ids(s),[point(42,7)]),'');
    assert.equal(F.order(r,ids(r),[point(42,7)],false,n===1?'line':'auto'),'');
    step(s,600);step(r,600);
    assert.deepEqual(r,s);
  }
});
