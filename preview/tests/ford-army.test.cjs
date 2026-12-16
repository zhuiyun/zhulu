'use strict';
const test=require('node:test'),assert=require('node:assert/strict');
const {readFileSync}=require('node:fs'),{join}=require('node:path');
const source=['map','economy','trade','trade-ai','lords','lords-ai','rules','game','archive']
  .map(k=>readFileSync(join(__dirname,'..','ford-'+k+'.js'),'utf8')).join('\n');
const data=new Map();
const [G,E,M,A]=new Function('localStorage',source+';return [FordGame,FordEconomy,FordMap,FordArchive]')({
  getItem:k=>data.get(k)||null,setItem:(k,v)=>data.set(k,v)
});
const own=(s,side=0)=>s.units.filter(u=>u.side===side);
const ids=(s,side=0)=>own(s,side).map(u=>u.id);
const unique=positions=>new Set(positions.map(p=>p.x+','+p.y)).size;

test('一级城可训练超过原限制，大会战可增员超过 36，征募只核算花费与队列',()=>{
  for(const army of [2,36]){
    const s=G.create({mode:'base',army}),p=s.players[0],camp=s.buildings.find(b=>!b.side&&b.kind==='camp');
    const order={type:'train',kind:'guard',building:camp.id};
    p.food=0;
    assert.match(G.issue(s,0,order),/物资/);
    p.food=5000;
    const level=p.level;
    for(let i=0;i<6;i++){
      const bill=E.upkeep(s,0);
      assert.equal(G.issue(s,0,order),'');
      assert.equal(E.upkeep(s,0),bill);
      for(let t=0;t<150;t++)G.step(s);
      assert.equal(own(s).length,army+i+1);
      assert.equal(E.upkeep(s,0),bill+2);
      const u=own(s).at(-1);
      assert.equal(G.issue(s,0,{type:'move',ids:[u.id],points:[{x:20,y:10+i*2}]}),'');
    }
    assert.equal(p.level,level);
    assert.equal(A.save(s,0,'manual1'),'');
    const back=A.read('manual1').state;
    assert.equal(own(back).length,army+6);
    assert.equal(back.players[0].supplyCarry,p.supplyCarry);
    assert.equal(G.issue(back,0,{type:'group',ids:ids(back),slot:1}),'');
    assert.equal(back.groups[0][1].length,army+6);
  }
});

test('补给不足不会出现负数、裁军或停止基础收入，重新获得物资可继续招募',()=>{
  const s=G.create({mode:'base',army:36}),p=s.players[0];
  p.food=0;
  for(let i=0;i<600;i++)G.step(s);
  assert.ok(p.food>=0&&p.food<2);assert.equal(own(s).length,36);
  const cmd={type:'train',kind:'guard',building:s.buildings.find(b=>!b.side&&b.kind==='camp').id};
  assert.match(G.issue(s,0,cmd),/物资/);
  p.food+=80;assert.equal(G.issue(s,0,cmd),'');
});

test('大会战两年代八地图各有 36 名独立角色，出生对称，均可整队过河',()=>{
  for(const era of Object.keys(G.eras))for(const map of Object.keys(G.maps)){
    const s=G.create({army:36,era,map,seed:33599});
    assert.equal(new Set(s.units.map(u=>u.id)).size,72);
    for(const side of [0,1]){
      const troops=own(s,side);
      assert.equal(troops.length,36);assert.equal(unique(troops),36);
      assert.ok(E.upkeep(s,side)>72);assert.equal(E.pop(s,side),36);
      assert(troops.every(u=>M.canWalk(u.x,u.y,u.role,s.tick)));
      assert(troops.every(u=>s.units.some(v=>v.side!==side&&v.kind===u.kind&&v.x===84-u.x&&v.y===u.y)));
      assert.equal(G.issue(s,side,{type:'move',ids:ids(s,side),points:[{x:42,y:25}]}),'');
      assert.equal(unique(troops.map(u=>u.waypoints[0])),36);
    }
  }
});

test('36 人横队、纵队及自动队形在狭桥和边角不重叠，非法地形不改原指令',()=>{
  const s=G.create({army:36,map:'ridge'});
  const move=(formation,x,y)=>G.issue(s,0,{type:'move',ids:ids(s),points:[{x,y}],formation});
  for(const form of ['auto','line','column','compact'])for(const [x,y] of [[27,25],[0,0],[42,7]]){
    assert.equal(move(form,x,y),'');
    const slots=own(s).map(u=>u.waypoints[0]);
    for(const [i,p] of slots.entries()){
      assert(M.canWalk(p.x,p.y,'guard',0));
      assert(slots.slice(0,i).every(q=>Math.hypot(q.x-p.x,q.y-p.y)>=1.0499));
    }
  }
  const before=JSON.stringify(s);
  assert.ok(move('auto',27,17));assert.equal(JSON.stringify(s),before);
});

test('大会战整队编组、单人改令、存档和回放保留各自路线与指令成员',()=>{
  const options={mode:'base',map:'bay',army:36,seed:115},s=G.create(options),all=ids(s);
  assert.equal(G.submit(s,0,{type:'group',slot:1,ids:all}),'');
  assert.equal(G.submit(s,0,{type:'move',ids:all,points:[{x:42,y:25}]}),'');
  G.step(s);
  assert.deepEqual(s.groups[0][1],all);
  assert.equal(G.submit(s,0,{type:'stop',ids:[all.at(-1)]}),'');
  assert.equal(A.save(s,0,'manual1'),'');
  const loaded=A.read('manual1').state;
  for(let i=0;i<25;i++){G.step(s);G.step(loaded)}
  assert.equal(own(s).filter(u=>u.route.length).length,35);
  assert.equal(own(s).at(-1).route.length,0);
  // A group order has no event coordinates, so undefined fields are omitted on disk.
  assert.equal(JSON.stringify(loaded),JSON.stringify(s));
  const replay=G.create(options);
  while(replay.tick<s.tick){
    for(const r of s.commands)if(r.tick===replay.tick+1)assert.equal(G.submit(replay,r.side,r.cmd,r.seq),'');
    G.step(replay);
  }
  assert.deepEqual(replay,s);
});

test('商路 36 人护送可存读，原有模式和开疆立国沿用原人数',()=>{
  const s=G.create({mode:'trade',army:36});
  assert.equal(G.issue(s,1,{type:'convoy',ids:ids(s,1),target:s.trade.next.id}),'');
  assert.equal(new Set(own(s,1).map(u=>u.convoySlot)).size,36);
  assert.equal(A.save(s,1,'manual2'),'');
  assert.deepEqual(A.read('manual2').state,s);
  for(const army of [2,6,12]){
    const old=G.create({army});
    assert.equal(own(old).length,army);
    assert.equal(E.pop(old,0),army);
  }
  const lords=G.create({mode:'lords',army:36});
  assert.equal(own(lords).length,4);assert.equal(E.upkeep(lords,0),0);
});
