const test=require('node:test'),assert=require('node:assert/strict');
const {readFileSync}=require('node:fs'),{join}=require('node:path');
const src=['map','economy','rules'].map(n=>readFileSync(join(__dirname,'..','ford-'+n+'.js'),'utf8')).join('\n');
const [M,E]=new Function(src+';return [FordMap,FordEconomy]')();
function setup(mode='lords'){
  M.configure('valley',3,'kingdom');
  const s=E.init({mode,tick:0,units:[],points:[],camps:[{x:17,y:12}]});
  Object.assign(s.players[0],{food:4000,metal:4000,level:3});
  s.units.push({id:1,side:0,kind:'builder',hp:90,x:10,y:21},
    {id:2,side:0,kind:'builder',hp:90,x:6,y:27});
  return s;
}
const point={x:11.59,y:20.25},cmd={type:'build',point,kind:'camp',worker:2};
const check=(s,x,y,kind='camp')=>E.site(s,0,kind,{x,y}).reason;
function advance(s,n){
  for(let i=0;i<n;i++){s.tick++;M.step(s);E.step(s,()=>{})}
}
test('选址取整与指定工人，固定地块互斥，施工和读档一致',()=>{
  const s=setup(),site=E.site(s,0,'camp',point);
  assert.deepEqual([site.x,site.y,site.reason],[12,20,'']);
  assert.equal(E.action(s,0,cmd),'');
  const b=s.buildings.at(-1);
  assert.deepEqual([b.slot,b.worker,b.x,b.y],[site.id,2,12,20]);
  assert.match(E.slots(s,0,'camp')[0].reason,/4格/);
  assert.ok(E.action(s,0,{type:'build',kind:'camp',slot:'0-land0'}));
  const reload=JSON.parse(JSON.stringify(s));
  advance(s,400);advance(reload,400);
  assert.equal(b.ready,true);assert.deepEqual(s,reload);
  assert.equal(E.action(s,0,{type:'build',kind:'camp',slot:'0-land1'}),'');
  assert.match(check(s,7,20),/4格/);
});
test('资源距离、近矿、视野、地形、野营和边缘，拒绝时没有扣费或派工',()=>{
  const s=setup(),before=JSON.stringify(s);
  assert.match(check(s,3,21),/资源/);
  assert.match(check(s,12,20,'mine'),/6格/);
  assert.equal(check(s,9,18,'mine'),'');
  assert.match(check(s,10,25),/道路/);
  assert.match(check(s,50,12),/视野/);
  assert.match(check(s,1,20),/边缘/);
  for(const bad of [{worker:999},{slot:'0-land0'},{point:null},{point:{x:NaN,y:5}},{kind:'base'}])
    assert.ok(E.action(s,0,{...cmd,...bad}));
  assert.equal(JSON.stringify(s),before);
  Object.assign(s.units[0],{x:16,y:12});
  assert.match(check(s,17,12),/营地/);
  Object.assign(s.units[0],{x:26,y:25});
  assert.match(check(s,27,25),/桥面/);
  assert.ok(check(s,27,22));
  assert.match(E.action(setup('trade'),0,cmd),/领主/);
});
test('不可见敌人不改变选址提示；发现近敌后拒绝；无路可达的指定工人不能开工',()=>{
  const s=setup(),r=check(s,15,21);
  assert.equal(r,'');
  const enemy={id:3,side:1,kind:'guard',x:17,y:21,hp:80};
  s.units.push(enemy);
  assert.equal(check(s,15,21),r);
  enemy.x=16;assert.match(check(s,15,21),/敌方/);
  Object.assign(s.units[1],{x:27,y:18});
  assert.match(E.action(s,0,cmd),/到达/);
  assert.equal(E.action(s,0,{...cmd,worker:1}),'');
});
test('固定和自由建造合计限额包含主基地、施工中建筑和两座哨所',()=>{
  const s=setup();
  for(let i=0;i<7;i++)s.buildings.push({id:'fake'+i,side:0,hp:80,x:30+i*5,y:40,kind:'camp',queue:[]});
  assert.equal(E.action(s,0,cmd),'');
  assert.match(check(s,6,20),/9座/);
  assert.match(E.slots(s,0,'camp')[1].reason,/9座/);
  assert.equal(E.action(s,0,{type:'cancelBuild',building:s.buildings.at(-1).id}),'');
  s.buildings[2].kind=s.buildings[3].kind='tower';
  assert.match(check(s,6,20,'tower'),/两座哨所/);
  assert.equal(check(s,6,20,'workshop'),'');
});
test('派工后发现视野外旧建筑才撤单，不提前泄露占位，退还全额',()=>{
  const s=setup();
  s.buildings.push({id:'other',kind:'camp',side:1,x:17,y:21,hp:500,maxHp:500,ready:true,queue:[]});
  assert.equal(check(s,15,21),'');
  assert.equal(E.action(s,0,{...cmd,point:{x:15,y:21},worker:1}),'');
  advance(s,1);assert.equal(s.buildings.length,4);
  advance(s,40);assert.equal(s.buildings.length,3);
  assert.deepEqual([s.players[0].food,s.players[0].metal],[4000,4000]);
  assert.equal(s.units[0].buildSite,undefined);
});
