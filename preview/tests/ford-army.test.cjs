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

test('大会战两年代八地图各有 36 名独立角色，出生对称，均可整队过河',()=>{
  for(const era of Object.keys(G.eras))for(const map of Object.keys(G.maps)){
    const s=G.create({army:36,era,map,seed:33599});
    assert.equal(new Set(s.units.map(u=>u.id)).size,72);
    for(const side of [0,1]){
      const troops=own(s,side);
      assert.equal(troops.length,36);assert.equal(unique(troops),36);
      assert.equal(E.cap(s,side),36);assert.equal(E.pop(s,side),36);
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
    assert.equal(own(old).length,army);assert.equal(E.limit(old),12);
    assert.equal(E.cap(old,0),3+3*old.players[0].level);
  }
  const lords=G.create({mode:'lords',army:36});
  assert.equal(own(lords).length,4);assert.equal(E.limit(lords),16);
});
