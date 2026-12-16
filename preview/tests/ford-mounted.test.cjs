'use strict';
const {readFileSync}=require('node:fs'),path=require('node:path');
const test=require('node:test'),assert=require('node:assert/strict');
const read=name=>readFileSync(path.join(__dirname,'..',name));
const files={};
for(const [folder,ids] of [['units',['knight','industrial','horse','helmet']],['recruits',['pikeman','trebuchet','worker','bowman','guard','warhorse']]]){
  for(const id of ids)files[id]=read('assets/'+folder+'/'+id+'.glb').toString('base64');
}
const {actors,frame,cpu}=new Function('FordUnitAssets','softwareRenderer',
  read('ford-industry.js')+'\n'+read('actors.js')+
  '\nreturn {actors:FordImported,frame:actorFrame,cpu:squadCPU}')(files,()=>({draw(c,n,data){c.result=data.slice()}}));
const c={eye:[0,1,-6],right:[1,0,0],forward:[0,0,1],up:[0,1,0],span:10,aspect:2,focal:1};
const horse={asset:'horse',role:3,x:0,z:0,yaw:0,id:21,floor:0,fall:0,east:false,hurt:0,walk:0,ready:.1};
const raster=cpu({});
function bounds(parts){
  raster.render(c,parts);
  const data=c.result;
  assert.ok(data.length>0&&data.every(Number.isFinite));
  let min=Infinity,max=-Infinity;
  for(let i=1;i<data.length;i+=9){min=Math.min(min,data[i]);max=Math.max(max,data[i])}
  return {min,max};
}
test('两年代各匹坐骑与独立骑手绑定，落地高度只加一次，商队保留无人马',()=>{
  const palettes=[];
  for(const era of ['kingdom','industry']){
    const u={...horse,era};
    const [animal,rider]=frame(c,{units:[u]},0,palettes);
    assert.equal(animal.u.asset,'horse');assert.equal(rider.u.asset,era==='industry'?'industrial':'guard');
    assert.equal(rider.u.mounted,true);
    const a=bounds([animal]),r=bounds([rider]);
    assert.ok(a.min<.05&&r.min>.65&&r.min<1.24&&r.max>a.max&&r.max<3.1);
    const old=rider.bones.slice();
    const moved=frame(c,{units:[{...u,floor:1.3}]},0,palettes)[1].bones;
    for(let i=0;i<old.length;i++)assert.ok(Math.abs(moved[i]-old[i]-(i%16===13?1.3:0))<1e-5);
    const back=frame(c,{units:[u]},0,palettes)[1].bones;
    assert.deepEqual(back,old);
    assert.equal(frame(c,{units:[{...u,convoy:true}]},0,palettes).length,1);
  }
});
test('骑兵躯干跟随原马背关节，路径里程控制步态，停表保持所有姿势',()=>{
  const sample=stride=>frame(c,{units:[{...horse,walk:1,speed:2.8,stride,era:'kingdom'}]},1,[]);
  const a=sample(0),b=sample(1.1);
  assert.notDeepEqual(a[0].bones,b[0].bones);
  assert.notDeepEqual(a[1].bones,b[1].bones);
  assert.deepEqual(a,sample(0));
  const u={...horse,era:'kingdom',walk:1,speed:2.8,stride:0};
  assert.deepEqual(a[0].bones.slice(),frame(c,{units:[u]},.2,[])[0].bones.slice());
  const pair=frame(c,{units:[horse,{...horse,id:22,x:1.5}]},0,[]);
  assert.equal(pair.length,4);assert.notEqual(pair[1].bones,pair[3].bones);
  assert.ok(Math.abs(pair[3].bones[12]-pair[1].bones[12])>1);
});
test('守卫和长阵卫的交锋上身动作不会触发原地跑动',()=>{
  for(const asset of ['pikeman','knight']){
    const u={...horse,asset,role:5};
    const idle=frame(c,{units:[u]},.3,[])[0],active=frame(c,{units:[{...u,ready:1}]},.3,[])[0];
    assert.notDeepEqual(idle.bones,active.bones);
    const a=bounds([idle]),b=bounds([active]);
    assert.ok(Math.abs(a.min)<.025&&Math.abs(b.min-a.min)<1e-5);
  }
});
test('王国部署独立长阵卫和攻城模型，离线原图、UV、顶点色与刚体落地有效',()=>{
  assert.equal(actors.pick({era:'kingdom'},{base:'pike'}),'pikeman');
  assert.equal(actors.pick({era:'industry'},{base:'pike'}),'industrial');
  const asset=actors.pick({era:'kingdom'},{base:'breaker'}),u={...horse,asset,role:7,floor:.75};
  assert.equal(asset,'trebuchet');assert.ok(actors.rigid(asset));
  const data=actors.mesh(u);
  assert.equal(data.uv.length,data.length/9*2);assert.ok(data.uv.every(Number.isFinite));
  assert.equal(data.atlas.mime,'image/jpeg');assert.deepEqual([...data.atlas.bytes.slice(0,2)],[255,216]);
  assert.ok(data.some((x,i)=>i%9===6&&x!==data[6]));
  const result=bounds(frame(c,{units:[u]},.2,[]));
  assert.ok(Math.abs(result.min-.75)<.01&&result.max-result.min>3);
});
test('采集工人沿用原图和原骨骼，施工、行进、待机、交锋有独立动作',()=>{
  const asset=actors.pick({mode:'lords',era:'kingdom'},{base:'builder'});
  assert.equal(asset,'worker');
  const u={...horse,role:0,asset,livery:'worker'};
  const mesh=actors.mesh(u);assert.ok(mesh.atlas.bytes.length>0);
  assert.equal(mesh.uv.length,mesh.length/9*2);
  const poses=[{},{working:true},{walk:1},{ready:1}].map(state=>
    frame(c,{units:[{...u,...state}]},.23,[])[0]);
  const idle=bounds([poses[0]]);
  assert.ok(idle.max>1.65&&idle.max<1.95&&Math.abs(idle.min)<.05);
  for(const [i,pose] of poses.entries()){
    assert.ok(pose.bones.every(Number.isFinite));
    for(const other of poses.slice(i+1))assert.notDeepEqual(pose.bones,other.bones);
  }
});
test('盾卫和弓手保持各自绑定和动作，阵营染色仅落在服装',()=>{
  for(const [base,model] of [['guard','guard'],['bow','bowman']]){
    const asset=actors.pick({era:'kingdom'},{base});
    assert.equal(asset,model);
    const u={...horse,asset,role:base==='bow'?4:0},v={...u,east:true};
    const left=actors.mesh(u),right=actors.mesh(v);
    assert.ok(left.uv&&left.atlas.bytes.length);
    assert.ok(left.dye.some(k=>k<0)&&right.dye.some(k=>k>0));
    assert.deepEqual(left.uv,right.uv);assert.deepEqual(left.skin,right.skin);
    for(let k=0;k<left.dye.length;k++)if(!left.dye[k])assert.equal(left[k*9+6],right[k*9+6]);
    const idle=frame(c,{units:[u]},0,[])[0],combat=frame(c,{units:[{...u,ready:1}]},.04,[])[0];
    assert.notDeepEqual(idle.bones,combat.bones);assert.ok(combat.bones.every(Number.isFinite));
  }
});
test('近景骑兵有独立的高鞍骨架，跨越镜头层级时保留骑手和阵营',()=>{
  const palettes=[];
  const u={...horse,era:'kingdom',eastern:true};
  const parts=(span,fast=true,unit=u)=>frame({...c,span},{units:[unit]},.1,palettes,fast);
  const [animal,rider]=parts(8);
  assert.equal(animal.u.asset,'warhorse');assert.equal(rider.u.asset,'guard');
  assert.equal(rider.u.eastern,true);assert.equal(u.asset,'horse');
  const rest=animal.bones.slice();
  assert.equal(parts(40)[0].u.asset,'horse');
  assert.equal(parts(8,false)[0].u.asset,'horse');
  assert.equal(parts(8,true,{...u,convoy:true}).length,1);
  assert.deepEqual(parts(8)[0].bones.slice(),rest);
  const mesh=actors.mesh(animal.u,true);
  assert.ok(mesh.length/27>20000&&mesh.length/27<50000);
  assert.ok(mesh.dye.includes(4)&&mesh.uv.length===mesh.length/9*2);
  const b=bounds([rider]);
  assert.ok(b.min>.77&&b.min<.89&&b.max>2.55&&b.max<2.83);
});
test('高鞍马步态按路程和速度切换，躯干俯身不改变同帧脚部位置',()=>{
  const sample=(speed,stride,ready=.1)=>frame(c,{units:[{...horse,walk:1,speed,stride,ready}]},.3,[],true);
  const walk=sample(1.4,.53),trot=sample(2.8,.53),gallop=sample(5,.53);
  assert.notDeepEqual(walk[0].bones.slice(),trot[0].bones.slice());
  assert.notDeepEqual(gallop[0].bones.slice(),trot[0].bones.slice());
  assert.notDeepEqual(sample(2.8,.11)[0].bones.slice(),trot[0].bones.slice());
  const fighting=sample(2.8,.53,1);
  const a=bounds([trot[1]]),b=bounds([fighting[1]]);
  assert.ok(Math.abs(a.min-b.min)<1e-5);
  assert.notDeepEqual(trot[1].bones,fighting[1].bones);
});
