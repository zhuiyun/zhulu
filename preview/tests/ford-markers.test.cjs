// node --test preview/tests/ford-markers.test.cjs
'use strict';
const test=require('node:test'),assert=require('node:assert/strict');
const {readFileSync}=require('node:fs'),{join}=require('node:path');
const file=name=>readFileSync(join(__dirname,'..',name));
const source=['ford-geometry','renderer','ford-map','ford-props','ford-industry','actors','ford-east','ford-scene','ford-overlay',
  'ford-game','ford-rules','ford-economy','ford-trade','ford-lords']
  .map(name=>file(name+'.js').toString()).join('\n');
const assets=(folder,list)=>Object.fromEntries(list.map(name=>[name,file('assets/'+folder+'/'+name+'.glb').toString('base64')]));
function canvas(){
  const calls=[];
  const ctx={measureText:text=>({width:text.length*10}),createRadialGradient:()=>({addColorStop(){}})};
  for(const op of ['save','restore','beginPath','closePath','stroke','fill','moveTo','lineTo','setTransform',
    'fillText','strokeText','setLineDash','arc','ellipse','strokeRect','fillRect','clearRect','drawImage']){
    ctx[op]=(...args)=>calls.push([op,...args]);
  }
  return {clientWidth:720,clientHeight:360,calls,getContext:()=>ctx};
}
// Keep the real rig, projection, spatial culling and mesh loader. Only the two
// device drawing endpoints are replaced, so tests need neither a GPU nor a DOM.
const api=new Function('window','document','FordUnitAssets','FordPropAssets','FordEastAssets',
  '"use strict";'+source+`
    let actors,styles=0;
    hardwareRenderer=()=>({draw(){},setStyle(){styles++}});
    squadGL=()=>({render(c,parts){actors=parts}});
    return {fordView,fordOverlays,fordBoxIds,fordHit,fordDeposits,modelBuilder,FordImported,FordGame,FordEconomy,skinID,
      actors:()=>actors,styles:()=>styles};`)(
    {devicePixelRatio:1},{createElement:canvas},assets('units',['horse','knight','industrial','helmet']),
    assets('nature',['tree_oak','tree_pine','rock_large','rock_medium']),
    assets('east',['fir-tree','cypress-tree','japanese-black-pine-tree','mossy-boulder']));
const frame=()=>{
  const root={querySelector:()=>canvas()},mini=canvas();
  return {view:api.fordView(root),mini,draw:api.fordOverlays(mini)};
};
const unit=(id,x=42,y=25)=>({id,x,y,side:0,name:'卫队',base:'guard',role:'guard',hp:100,maxHp:100});
const state=mode=>({mode,tick:100,era:'kingdom',map:'valley',seed:1,groups:[[],[]],
  points:[7,25,43].map((y,i)=>({x:42,y,owner:-1,name:'据点'+i})),units:[unit(1)],buildings:[]});
const camera=(span=32,x=0,z=0)=>({x,y:0,z,span,yaw:0,pitch:48});
const cargo=()=>({id:1,lane:1,x:42,y:25,owner:0,value:2,kind:'deed',expires:1300,
  contested:true,moving:false,challenger:1,progress:35});
const resource=(id,kind,x,y)=>({id,kind,x,y,left:420,total:560});
function overlay(s,cam,ids=[],slots=[]){
  const {view,mini,draw}=frame();
  const scene=view.draw(s,cam,1000);
  const hits=draw(scene,s,0,cam,ids,slots,[],null,null);
  return {hits,ink:view.ink.calls,mini:mini.calls};
}

test('选择框依据身体或足点，排除框外浮签、非友军、阵亡单位和建筑，反向和加选等效',()=>{
  const hit=(id,x,y)=>({kind:'unit',obj:unit(id),x:25,y:25,foot:{x,y:y+15,d:3},body:{x,y,d:3,rx:9,ry:15}});
  const a={x:10,y:10},b={x:45,y:40};
  const hits=[hit(1,22,36),hit(2,42,0),hit(3,60,25),hit(4,21,16),hit(5,12,32),hit(6,21,26),hit(7,28,24)];
  hits[3].obj.side=1;hits[4].obj.hp=0;hits[5].kind='building';hits[6].obj.side=2;
  assert.deepEqual(api.fordBoxIds(hits,0,{a,b},[3]),[1,2]);
  assert.deepEqual(api.fordBoxIds(hits,0,{a:b,b:a,append:true},[3,1]),[3,1,2]);
  assert.deepEqual(api.fordBoxIds(hits,1,{a,b},[]),[4]);
});

test('缩放始终保持一名士兵和一个独立指挥 ID，近景选中圈与士兵模型对齐',()=>{
  const s=state('points'),{view,draw}=frame();
  for(const span of [8,36,80]){
    const cam=camera(span),scene=view.draw(s,cam,1000+span*10);
    const actors=api.actors().filter(v=>v.u.asset==='knight');
    assert.deepEqual(actors.map(v=>v.u.id),[1]);
    const hits=draw(scene,s,0,cam,[1],[],[],null,null);
    const h=hits.find(o=>o.kind==='unit');
    assert.equal(api.fordHit(hits,h.body).obj.id,1);
    assert.ok(view.ink.calls.some(([op,x,y])=>op==='ellipse'&&x===h.foot.x&&y===h.foot.y));
  }
});

test('近景骑兵让位后，两个点击中心跟随真实马匹各自分离',()=>{
  const s=state('points'),{view,draw}=frame(),cam=camera(9);
  s.units=[1,2].map(id=>({...unit(id),base:'cavalry',role:'cavalry'}));
  const scene=view.draw(s,cam,1000),hits=draw(scene,s,0,cam,[],[],[],null,null);
  const riders=hits.filter(h=>h.kind==='unit');
  assert.equal(riders.length,2);
  assert.ok(Math.hypot(riders[0].body.x-riders[1].body.x,riders[0].body.y-riders[1].body.y)>8);
  for(const r of riders)assert.equal(api.fordHit(hits,r.body).obj.id,r.obj.id);
});

test('同号商队与小队分开蒙皮，王国和工业均使用原马匹骨骼及慢行动作',()=>{
  for(const era of ['kingdom','industry']){
    const s={...state('trade'),era,trade:{carts:[cargo()],next:null}};
    const {view}=frame(),cam=camera();
    view.draw(s,cam,1000);
    const parts=api.actors(),horses=parts.filter(a=>a.u.convoy);
    assert.equal(horses.length,2);
    assert.ok(horses.every(a=>a.u.asset==='horse'&&!a.u.walk));
    const ids=parts.filter(a=>a.u.asset!=='helmet').map(a=>a.u.id);
    assert.equal(ids.length,new Set(ids).size);
    const u=horses[0].u;
    const pose=flags=>{
      const bones=new Float32Array(api.FordImported.jointCount(u)*16);
      api.FordImported.pose({...u,...flags},.41,bones);
      return bones;
    };
    assert.notDeepEqual(pose({walk:true}),pose({walk:false}));
    assert.notDeepEqual(pose({walk:true}),pose({walk:true,convoy:false}));
    Object.assign(s.trade.carts[0],{moving:true,owner:1,contested:false});
    view.draw(s,cam,1100);
    const moved=api.actors().find(a=>a.u.convoy);
    assert.ok(moved.u.walk&&moved.u.yaw>0&&u.yaw<0);
    s.mode='points';
    view.draw(s,cam,1200);
    assert.ok(!api.actors().some(a=>a.u.convoy));
  }
});

test('发货与据点重合时优先点选商队，预告倒数和离屏指引可点，末班后不残留',()=>{
  const cart=cargo(),next={id:2,lane:2,x:42,y:43,at:495,kind:'ore',value:1};
  const s={...state('trade'),trade:{carts:[cart],next}};
  const {hits,mini,ink}=overlay(s,camera(),[1]);
  const current=hits.at(-1),future=hits.find(h=>h.obj===next);
  assert.equal(current.kind,'convoy');
  assert.equal(current.obj,cart);
  assert.ok(current.body&&!current.edge);
  assert.match(current.title,/城契.*2.*争夺/);
  assert.ok(!hits.some(h=>h.kind==='point'&&h.obj===s.points[1]));
  assert.ok(future.edge&&future.kind==='convoy'&&future.y<360&&future.y>50);
  assert.match(future.title,/南矿.*40秒/);
  assert.ok(mini.some(([op,x,y])=>op==='lineTo'&&x===14*3&&y===25*3));
  assert.ok(mini.some(([op,x,y])=>op==='arc'&&x===126&&y===43*3));
  assert.ok(ink.some(([op,,,w,h])=>op==='fillRect'&&h===3&&w===(current.sw-2)*.35));
  const behind=overlay(s,camera(6,0,-40)).hits.filter(h=>h.kind==='convoy');
  assert.equal(behind.length,2);
  assert.ok(behind.every(h=>h.edge&&h.x>0&&h.x<720&&h.y>50&&h.y<360));
  assert.notEqual(behind[0].y,behind[1].y);
  s.trade.next=null;s.trade.carts=[];
  const last=overlay(s,camera());
  assert.ok(!last.hits.some(h=>h.kind==='convoy'));
  assert.ok(last.hits.some(h=>h.kind==='point'&&h.obj===s.points[1]));
});

test('资源实体来自包内树石 GLB，数量变化不重建地表，耗尽后移除',()=>{
  const s=state('lords');
  s.resources=[resource('r1','wood',3,21),resource('r2','ore',3,29)];
  const draw=()=>{
    const g=api.modelBuilder(60);
    api.fordDeposits(g,s.resources,()=>0);
    return g.finish().length/27;
  };
  const {view}=frame(),cam=camera(36,-72);
  view.draw(s,cam,1000);
  const before=api.styles();
  assert.equal(draw(),718+520+858+630*3);
  s.resources[0].left--;
  view.draw(s,cam,1100);
  assert.equal(api.styles(),before);
  s.resources[0].left=0;
  view.draw(s,cam,1200);
  assert.equal(api.styles(),before+1);
  assert.equal(draw(),630*3);
  s.resources[1].left=0;
  assert.equal(draw(),0);
});

test('中桥拱面拾取与模型脚底投影一致，两岸桥头不改变地图命令',()=>{
  const s=api.FordGame.create({map:'valley',mode:'lords'});
  for(const x of [27,57]){
    const {view}=frame(),cam={...camera(18,x*2-84),y:1.4};
    const scene=view.draw(s,cam,100);
    for(const dx of [-4,-2,0,2,4]){
      const point={x:x+dx,y:25};
      const p=scene.project(point);
      const back=view.pick(p.x,p.y);
      assert.ok(back&&Math.hypot(back.x-point.x,back.y-point.y)<.12);
    }
  }
});

test('基地发展模式隐藏据点，选中平民后资源、野营与可建地块可分别点选',()=>{
  const s=state('lords'),slot={id:'lot',x:6,y:20};
  s.camps=[{id:1,x:13,y:23,name:'林营',tier:2},{id:2,x:14,y:23,cleared:true}];
  s.resources=[resource('r1','wood',3,21),resource('r2','ore',3,29),{...resource('r3','wood',8,27),left:0}];
  s.units=[{...unit(1,5,21),role:'builder',base:'builder',harvest:{target:'r1',phase:'gather'}},
    {...unit(2,13,23),side:2},unit(3,12,26)];
  const {hits,ink,mini}=overlay(s,camera(35,-72),[1],[slot]);
  assert.ok(!hits.some(h=>h.kind==='point'||h.kind==='convoy'));
  assert.equal(hits.find(h=>h.kind==='slot').obj,slot);
  assert.deepEqual(hits.filter(h=>h.kind==='resource'&&h.body).map(h=>h.obj),s.resources.slice(0,2));
  assert.deepEqual(hits.filter(h=>h.kind==='camp').map(h=>h.obj),s.camps.slice(0,1));
  assert.ok(ink.some(([op,text])=>op==='fillText'&&text==='伐木'));
  assert.ok(mini.some(([op,x,y])=>op==='arc'&&x===9&&y===63));
  const parts=api.actors(),worker=parts.find(a=>a.u.livery==='worker').u;
  const normal=parts.find(a=>!a.u.livery&&a.u.asset==='knight').u;
  const neutral=parts.find(a=>a.u.livery==='wild'&&a.u.asset==='knight').u;
  assert.ok(!parts.some(a=>a.u.livery==='worker'&&a.u.asset==='helmet'));
  assert.ok(parts.some(a=>!a.u.livery&&a.u.asset==='helmet'));
  assert.equal(new Set([worker,normal,neutral].map(api.skinID)).size,3);
  const [a,b,c]=[worker,normal,neutral].map(api.FordImported.mesh);
  assert.deepEqual(a.skin,b.skin);
  assert.deepEqual(b.skin,c.skin);
  assert.notDeepEqual(a,b);assert.notDeepEqual(b,c);
});

test('实际双方受限视图能命中本地资源与预告班次，渲染不改动战局',()=>{
  const {FordGame:game,FordEconomy:economy}=api;
  const s=game.create({mode:'lords'});
  for(const side of [0,1]){
    const snapshot=game.view(s,side),worker=snapshot.units.find(u=>u.side===side&&u.base==='builder');
    const target=snapshot.resources.find(r=>r.id===worker.harvest.target);
    const slots=economy.slots(s,side,'camp'),before=JSON.stringify(snapshot);
    const {view,draw}=frame(),cam=camera(36,side?66:-66);
    const hits=draw(view.draw(snapshot,cam,1000),snapshot,side,cam,[worker.id],slots,[],null,null);
    assert.ok(hits.some(h=>h.kind==='resource'&&h.obj===target));
    assert.ok(hits.some(h=>h.kind==='slot'));
    assert.equal(JSON.stringify(snapshot),before);
  }
  const trade=game.create({mode:'trade'});
  const before=game.view(trade,0);
  assert.ok(overlay(before,camera()).hits.some(h=>h.kind==='convoy'&&h.obj===before.trade.next));
  while(trade.tick<before.trade.next.at)game.step(trade);
  const after=game.view(trade,0);
  const hit=overlay(after,camera()).hits.at(-1);
  assert.equal(hit.kind,'convoy');
  assert.equal(hit.obj,after.trade.carts[0]);
  assert.equal(hit.obj.id,before.trade.next.id);
});
