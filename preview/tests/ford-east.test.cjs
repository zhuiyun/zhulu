'use strict';
const test=require('node:test'),assert=require('node:assert/strict');
const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto');
const base=path.join(__dirname,'..','assets','east');
const src=['ford-geometry','ford-map','ford-east','ford-scene'].map(n=>fs.readFileSync(path.join(__dirname,'..',n+'.js'),'utf8')).join('\n');
function runtime(decode=atob){
 const read=[];
 const blobs=new Proxy({}, {get(obj,name){
   read.push(name);
   return fs.readFileSync(path.join(base,name+'.glb'),'base64');
 }});
 return {...new Function('FordEastAssets','atob',src+';return {build:modelBuilder,place:placeKingdom,textures:fordEastTextures,motion:fordMarchFrame,land:FordKingdom.landscape,height:fordStageHeight,map:FordMap,highlands:FordKingdom.highlands};')(blobs,decode),read};
}
function render(api,faction,kind,side,ready=true){
 const builder=api.build(20500);
 let normals;
 const draw=builder.uvTri;
 builder.uvTri=(...args)=>{if(!normals)normals=args.slice(8);draw(...args)};
 api.place(builder,{kind,side,ready},faction,0,0,0,0);
 const data=builder.finish();
 assert.equal(data.uvRuns.length,1);
 assert.equal(data.uvRuns[0].uv.length,data.length/9*2);
 assert.equal(data.people.length,1);
 return {key:data.uvRuns[0].key,count:data.length/27,h:data.people[0].top,uv:data.uvRuns[0].uv,normals};
}
function assertMaterialBytes(raw,doc,end,textures,key){
 const mat=doc.materials[0],pbr=mat.pbrMetallicRoughness;
 const layers={'':pbr.baseColorTexture,':normal':mat.normalTexture,':orm':pbr.metallicRoughnessTexture};
 for(const [suffix,slot] of Object.entries(layers)){
   const image=doc.images[doc.textures[slot.index].source];
   const view=doc.bufferViews[image.bufferView],pos=end+8+view.byteOffset;
   const expected='data:image/jpeg;base64,'+raw.subarray(pos,pos+view.byteLength).toString('base64');
   // Avoid embedding entire data URLs in failed test output.
   assert.ok(textures[key+suffix]===expected,key+suffix);
 }
}
test('建筑三种材质均按需单独读入，光照贴图不阻塞首次几何载入',()=>{
 const reads=[];
 const api=runtime(s=>{reads.push(s.length);return atob(s)});
 const {key}=render(api,'河冠','base',0);
 assert.ok(reads.length>0&&Math.max(...reads)<600000);
 const textures=api.textures();
 const n=reads.length;
 assert.ok(textures[key+':normal']);assert.equal(reads.length,n+1);
 assert.ok(textures[key+':orm']);assert.equal(reads.length,n+2);
 assert.deepEqual(api.read,[key]);
});
test('十座王国建筑保留原网格、原 UV 与基色贴图，只解码已上场的模型',()=>{
 const api=runtime(),textures=api.textures(),seen=new Set();
 const manifest=fs.readFileSync(path.join(base,'README.md'),'utf8');
 assert.equal(Object.keys(textures).length,18);assert.deepEqual(api.read,[]);
 for(const faction of ['长原','河冠'])for(const kind of ['base','camp','mine','tower','workshop']){
   const {key,uv,count,normals}=render(api,faction,kind,0);
   assert.ok(!seen.has(key));seen.add(key);
   const raw=fs.readFileSync(path.join(base,key+'.glb'));
   assert.ok(manifest.includes(crypto.createHash('sha256').update(raw).digest('hex')));
   const end=20+raw.readUInt32LE(12),doc=JSON.parse(raw.toString('utf8',20,end));
   assertMaterialBytes(raw,doc,end,textures,key);
   const mesh=doc.meshes[0].primitives[0],expected=doc.accessors[mesh.indices].count/3;
   // The terrain renderer culls zero-area triangles, including a few in the source GLBs.
   assert.ok(count<=expected&&count>=expected-10);
   const acc=doc.accessors[mesh.indices],index=raw.readUInt32LE(end+8+doc.bufferViews[acc.bufferView].byteOffset+(acc.byteOffset||0));
   const normal=doc.accessors[mesh.attributes.NORMAL],n0=end+8+doc.bufferViews[normal.bufferView].byteOffset+(normal.byteOffset||0);
   const i0=end+8+doc.bufferViews[acc.bufferView].byteOffset+(acc.byteOffset||0);
   assert.equal(normals.length,3);
   for(let k=0;k<3;k++){
     const p=n0+raw.readUInt32LE(i0+4*k)*12;
     assert.deepEqual(normals[k],[raw.readFloatLE(p),raw.readFloatLE(p+4),raw.readFloatLE(p+8)]);
   }
   const tex=doc.accessors[mesh.attributes.TEXCOORD_0],start=end+8+doc.bufferViews[tex.bufferView].byteOffset+(tex.byteOffset||0)+index*8;
   assert.deepEqual(uv.slice(0,2),[raw.readFloatLE(start),raw.readFloatLE(start+4)]);
   assert.equal(api.read.length,seen.size);
 }
});
test('地物使用已减面的离线资产并保留原始基色贴图',()=>{
 const api=runtime(),textures=api.textures();
 const limits={'fir-tree':900,'cypress-tree':900,'japanese-black-pine-tree':900,'mossy-boulder':700,'stone-arch-bridge':18902,
   'snowy-mountain-peak':4700,'granite-cliff-rock':4200,'basalt-column-rock':4100};
 for(const [key,limit] of Object.entries(limits)){
   const b=api.build(3600);
   api.land(b,key,0,0,0,5,1.5);
   const mesh=b.finish();
   assert.ok(mesh.length/27<=limit&&mesh.length/27>450);
   assert.equal(mesh.uvRuns[0].key,key);
   assert.equal(mesh.uvRuns[0].uv.length,mesh.length/9*2);
   const raw=fs.readFileSync(path.join(base,'source',key+'.glb'));
   if(key==='stone-arch-bridge')assert.ok(raw.equals(fs.readFileSync(path.join(base,key+'.glb'))));
   const end=20+raw.readUInt32LE(12),doc=JSON.parse(raw.toString('utf8',20,end));
   assertMaterialBytes(raw,doc,end,textures,key);
 }
});
test('山体不进入地图边界，柱状岩只落在不可通行的悬崖上',()=>{
 const api=runtime();
 for(const map of ['valley','ridge','plateau']){
   api.map.configure(map,2718,'kingdom');
   const builder=api.build(78000,true);
   api.highlands(builder,map,0);
   const data=builder.finish(),keys=data.uvRuns.map(u=>u.key);
   assert.ok(keys.includes('snowy-mountain-peak')&&keys.includes('granite-cliff-rock'));
   assert.equal(keys.includes('basalt-column-rock'),map!=='valley');
   for(const {key,start,end} of data.uvRuns)for(let i=start*9;i<end*9;i+=9){
     const x=data[i],z=data[i+2];
     if(key!=='basalt-column-rock'){
       assert.ok(Math.abs(x)>85||Math.abs(z)>51);
     }else{
       assert.equal(api.map.terrain(x/2+42,z/2+25,0),'cliff');
     }
   }
 }
 assert.equal(api.read.length,3);
});
test('步行高度与拱桥实际三角面吻合，北南两桥保持原高度',()=>{
 const api=runtime(),b=api.build(3600);
 api.map.configure('valley',2718,'kingdom');
 let surfaceNormal;
 const draw=b.uvTri;
 b.uvTri=(...args)=>{if(!surfaceNormal)surfaceNormal=args[8];draw(...args)};
 api.land(b,'stone-arch-bridge',0,-2.075,0,4.375,0);
 const raw=fs.readFileSync(path.join(base,'stone-arch-bridge.glb'));
 const end=20+raw.readUInt32LE(12),doc=JSON.parse(raw.toString('utf8',20,end));
 const part=doc.meshes[0].primitives[0];
 const start=id=>{
   const a=doc.accessors[id];
   return end+8+(doc.bufferViews[a.bufferView].byteOffset||0)+(a.byteOffset||0);
 };
 const normal=start(part.attributes.NORMAL)+12*raw.readUInt32LE(start(part.indices));
 const expected=[5.35,4.375,7.8].map((s,i)=>raw.readFloatLE(normal+i*4)/s);
 assert.deepEqual(surfaceNormal,expected.map(n=>n/Math.hypot(...expected)));
 const mesh=b.finish();
 for(const x of [-8.5,-8.4,-8,-7,-4,-2,0,2,4,7,8,8.4,8.5]){
   let y=-Infinity;
   for(let i=0;i<mesh.length;i+=27){
     const [ax,ay,az]=mesh.subarray(i,i+3),[bx,by,bz]=mesh.subarray(i+9,i+12),[cx,cy,cz]=mesh.subarray(i+18,i+21);
     const det=(bz-cz)*(ax-cx)+(cx-bx)*(az-cz);
     if(Math.abs(det)<1e-8)continue;
     const a=((bz-cz)*(x-cx)-(cx-bx)*cz)/det;
     const d=((cz-az)*(x-cx)-(ax-cx)*cz)/det;
     if(a>=0&&d>=0&&a+d<=1)y=Math.max(y,ay*a+by*d+cy*(1-a-d));
   }
   // At 8.5 m the stone abutment is sunk below the road. The exposed
   // surface there is the road, not the buried portion of the stone mesh.
   const visible=Math.max(y,api.map.height(27+x/2,25,0));
   assert.ok(Math.abs(api.height(27+x/2,25,0)-visible)<.06);
   for(const row of [7,43])assert.equal(api.height(27+x/2,row,0),api.map.height(27+x/2,row,0));
 }
});
test('换岸保留建筑，换势力更换建筑，施工进度只改变尺寸不重新解码',()=>{
 const api=runtime();
 const east=render(api,'长原','base',0);
 const partial=render(api,'长原','base',1,false);
 assert.equal(east.key,partial.key);assert.equal(east.count,partial.count);
 assert.equal(partial.h,east.h*.6);
 assert.equal(render(api,'临川','base',1).key,east.key);
 assert.equal(render(api,'雾港','base',0).key,east.key);
 const west=render(api,'河冠','base',1);
 assert.notEqual(west.key,east.key);
 assert.equal(render(api,'赤岩','base',0).key,west.key);
 assert.equal(api.read.length,2);
});
test('行军在两次模拟之间插值且步距不会重复累加，丢失视野后不跨图滑行',()=>{
 const {motion}=runtime(),o={side:1,x:42,y:25,hp:100},s={units:[o],tick:1};
 const a=motion(s,o,null,0,100);
 s.tick++;o.x+=.125;
 const b=motion(s,o,a.track,.5,250);
 assert.equal(b.speed,2.5);assert.equal(b.stride,.125);assert.equal(b.x,.125);
 const c=motion(s,o,b.track,.75,275);
 assert.equal(c.stride,.1875);assert.equal(c.x,.1875);
 const sync=motion(s,o,c.track,null,300);assert.equal(sync.x,b.x);
 s.tick+=9;o.x+=4;
 const d=motion(s,o,c.track,.25,1200);
 assert.equal(d.speed,0);assert.equal(d.stride,.25);assert.equal(d.x,8.25);
});
test('客方接收不含攻击目标的交战快照时朝向最近可见敌队',()=>{
 const {motion}=runtime(),o={id:1,side:0,engaged:true,x:40,y:25,hp:100};
 const s={tick:1,units:[o,{x:39,y:25,side:0,hp:50},{x:40,y:26,side:1,hp:0},{x:40,y:23,side:1,hp:10},{x:37,y:25,side:1,hp:12}]};
 const origin=JSON.stringify(s);
 assert.equal(motion(s,o,null,1,0).yaw,Math.PI);
 assert.equal(JSON.stringify(s),origin);
});
