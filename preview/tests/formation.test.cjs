// node --test preview/tests/formation.test.cjs
const test=require('node:test');
const assert=require('node:assert/strict');
const {readFileSync}=require('node:fs');
const {join}=require('node:path');
const {runInThisContext}=require('node:vm');
const src=['geometry','guards','arms','pose','horse','convoy','crew','tests/legacy-formation']
  .map(name=>readFileSync(join(__dirname,'..',name+'.js'),'utf8')).join('\n');
const {skinMesh,guardMeshes,soldierPose,seatRider,horsePose,convoyPose,convoyCrew}=runInThisContext(
  `(()=>{"use strict";${src}\nreturn {skinMesh,guardMeshes,soldierPose,seatRider,horsePose,convoyPose,convoyCrew}})()`);
const pose=()=>new Float32Array(22*16).fill(NaN);
const model=(role,east=true)=>({role,east,id:role+1,slot:[0,3,6,1,4,6,0,0,5][role],x:3,z:-7,yaw:1.3});
const at=(m,id,x,y,z)=>[0,1,2].map(k=>{
  const i=id*16+k;return m[i]*x+m[i+4]*y+m[i+8]*z+m[i+12]
});
const distance=(a,b)=>Math.hypot(...a.map((x,i)=>x-b[i]));

test('两军步兵、骑手、战马、车辆与随员的三档模型均有有效顶点及骨骼编号',()=>{
  for(const east of [true,false])for(let role=0;role<=9;role++){
    const u=model(role===9?3:role,east);
    let previous=0;
    for(const lod of [0,1,2]){
      const mesh=role===8?guardMeshes(lod,east,8,5):skinMesh(u,lod,role===9?'mount':undefined);
      const {start,end}=mesh.people[u.slot];
      assert.ok(end>start&&end*9===mesh.length&&mesh.length%27===0);
      assert.ok(mesh.length>previous&&mesh.every(Number.isFinite));
      previous=mesh.length;
      for(let i=6;i<mesh.length;i+=9)assert.ok(mesh[i]>=0&&mesh[i]<44)
    }
  }
});

test('混编步态、交锋及退场姿态完整，骑手与缰绳保持连接',()=>{
  for(let role=0;role<=5;role++){
    const u=model(role),body=pose(),horse=pose();
    for(let i=0;i<=60;i++){
      Object.assign(u,{stride:i*.29,walk:i<20?1:0,ready:1,swing:i/60,fall:Math.max(0,(i-45)/15)});
      soldierPose(u,i/60,body.fill(NaN));
      if(role===3){
        seatRider(u,i/60,body);horsePose(u,i/60,horse.fill(NaN));
        assert.ok(horse.every(Number.isFinite));
        const glove=at(body,16,.302,1.044+.032*Math.sin(4.3)-.054,.295);
        for(const k of [20,21])assert.ok(distance(at(horse,k,0,0,1),glove)<1e-5)
      }
      assert.ok(body.every(Number.isFinite))
    }
  }
});

test('两辆车转向时随员分站车尾，手掌随车架起伏，退场同步',()=>{
  for(const role of [6,7])for(let i=0;i<=48;i++){
    const u={...model(role),walk:1,stride:i*.23,yaw:i*.17,swing:i/48,fall:Math.max(0,(i-40)/8)};
    const cart=pose();convoyPose(u,i/60,cart);
    for(const index of [0,1]){
      const body=convoyCrew(u,i/60,index,pose());
      assert.ok(body.every(Number.isFinite));
      if(u.fall)continue;
      const palm=index?at(body,13,-.318,1.089-.076,.329):
        at(body,16,.302,1.044+.032*Math.sin(21.5)-.076,.295);
      assert.ok(distance(palm,at(cart,0,index?.382:-.382,.769,-1.799))<1e-4)
    }
  }
});
