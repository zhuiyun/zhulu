'use strict';
const assert=require('node:assert/strict'),test=require('node:test');
const fs=require('node:fs'),path=require('node:path');
const root=path.join(__dirname,'..'),tiles=require('../assets/terrain/tiles.json');
const source=['ford-geometry','ford-map','ford-east','ford-land','textures','ford-scene'].map(n=>fs.readFileSync(path.join(root,n+'.js'),'utf8')).join('\n');
const [map,land,stage,shore,separate,modelBuilder]=new Function('FordRelief',source+';return [FordMap,fordLand,fordStageHeight,fordShore,fordSeparateMounts,modelBuilder]')(tiles);
for(const id of Object.keys(map.names))test('walkable 3D terrain, deck and banks: '+id,()=>{
 map.configure(id,2718,'kingdom');
 for(const tick of [0,3600]){
  const field=land({map:id,tick});
  let count=0;
  const g={group(x,y,z,a,f){f()},tri(p,q,r){
    assert.equal(p.length,3);assert.ok(p!==r&&q!==p);
  }};
  for(let x=1;x<84;x++)for(let y=1;y<50;y++){
    const tile=field.stamp(g,x,y,'#aaaaaa');
    if(!tile)continue;
    count++;
    assert.equal(map.height(x,y,tick),0);
    assert.ok(Math.abs(field.offset(x+.5,y))<1e-6);
    assert.ok(Math.abs(field.offset(x,y-.5))<1e-6);
    assert.ok(Math.abs(field.offset(x+.14,y-.27))<.05);
  }
  assert.ok(count>700);
  for(const x of [27,57]){
    assert.ok(!field.stamp(g,x,25,'#aaaaaa'));
    assert.ok(stage(x,25,tick)>1.4);
  }
  const grove={'mossy-boulder':[]};
  shore(grove,tick,2718);
  for(const [x,,z] of grove['mossy-boulder']){
   assert.equal(map.terrain(42+x/2,25+z/2,tick),'water');
   assert.ok(Math.abs(z/2-10)>4);
  }
 }
});
test('rider separation moves the bodies apart at contact without moving a convoy',()=>{
 const units=[{x:1,z:0,yaw:Math.PI/2,role:3},{x:3,z:0,yaw:-Math.PI/2,role:3},{x:2,z:0,yaw:0,convoy:true,role:3}];
 separate(units);
 assert.ok(units[1].x-units[0].x>2.9);
 assert.equal(units[2].x,2);
});
test('GPU layout preserves original UV and normals without side arrays',()=>{
 const g=modelBuilder(4,true),up=[0,1,0];
 g.uvTri([0,0,0],[0,0,1],[1,0,0],[0,0],[0,1],[1,0],'#112233','tile',up,up,up);
 const data=g.finish();
 assert.equal(data.uvRuns[0].uv,null);
 assert.deepEqual([0,9,18].map(i=>[...data.subarray(i+6,i+9)]),[[24,0,0],[24,0,1],[24,1,0]]);
});
