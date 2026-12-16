// Offline LOD authoring only. Original geometry from Mint, original UVs and image
// bytes retained. meshoptimizer is not needed by the APK or the regular build.
// npm install --prefix tmp/ford-lod --ignore-scripts meshoptimizer@1.0.1
// node preview/assets/east/source/reduce.cjs
'use strict';
const fs=require('node:fs'),path=require('node:path');
const {MeshoptSimplifier:simplify}=require(path.join(__dirname,'../../../../tmp/ford-lod/node_modules/meshoptimizer'));
const sizes={'mossy-boulder':630,'japanese-black-pine-tree':860,'stone-arch-bridge':0,'fir-tree':720,'cypress-tree':520,
 'snowy-mountain-peak':4700,'granite-cliff-rock':4200,'basalt-column-rock':4100};
function convert(name,max){
 const raw=fs.readFileSync(path.join(__dirname,name+'.glb'));
 if(!max){
   fs.writeFileSync(path.join(__dirname,'../'+name+'.glb'),raw);
   console.log(name,'full resolution');
   return;
 }
 const end=20+raw.readUInt32LE(12),doc=JSON.parse(raw.toString('utf8',20,end));
 const mesh=doc.meshes[0].primitives[0],attr=mesh.attributes;
 if(doc.meshes.length!==1||mesh.indices!==3||attr.POSITION!==0||attr.NORMAL!==1||attr.TEXCOORD_0!==2)throw Error(name);
 function stream(id,T,count){
   const a=doc.accessors[id],v=doc.bufferViews[a.bufferView];
   return new T(raw.buffer,raw.byteOffset+end+8+(v.byteOffset||0)+(a.byteOffset||0),a.count*count);
 }
 const pos=stream(0,Float32Array,3),norm=stream(1,Float32Array,3),uv=stream(2,Float32Array,2),indices=stream(3,Uint32Array,1);
 // Keep every UV seam on mountain views to avoid texture stretching.
 const flags=max>=4000?[]:['Permissive','Prune'];
 const [idx,error]=simplify.simplifyWithAttributes(indices,pos,3,uv,2,[.06,.06],null,max*3,1,flags);
 const [map,n]=simplify.compactMesh(idx);
 if(idx.length>max*3||idx.length<max*2.75)throw Error(name+' '+idx.length/3+' triangles');
 function rearrange(src,size){
   const out=new Float32Array(n*size);
   for(let i=0;i<map.length;i++)if(map[i]<n)
     out.set(src.subarray(i*size,(i+1)*size),map[i]*size);
   return out;
 }
 const arrays=[rearrange(pos,3),rearrange(norm,3),rearrange(uv,2),idx];
 arrays.forEach((a,i)=>{
   const dims=[3,3,2,1][i],acc=doc.accessors[i];
   acc.count=a.length/dims;acc.byteOffset=0;
   if(acc.min||i===0){
     acc.min=Array(dims).fill(Infinity);acc.max=Array(dims).fill(-Infinity);
     for(let j=0;j<a.length;j++){
       acc.min[j%dims]=Math.min(acc.min[j%dims],a[j]);acc.max[j%dims]=Math.max(acc.max[j%dims],a[j]);
     }
   }
 });
 const chunks=[];let total=0;
 for(const [i,v] of doc.bufferViews.entries()){
   const offset=end+8+(v.byteOffset||0);
   const bytes=i<4?Buffer.from(arrays[i].buffer):raw.subarray(offset,offset+v.byteLength);
   v.byteOffset=total;v.byteLength=bytes.length;total+=bytes.length;
   chunks.push(bytes);
   if(total%4){chunks.push(Buffer.alloc(4-total%4));total+=4-total%4}
 }
 doc.buffers[0].byteLength=total;
 const json=Buffer.from(JSON.stringify(doc)),padded=Math.ceil(json.length/4)*4;
 const header=Buffer.alloc(28+padded,32);
 raw.copy(header,0,0,20);header.writeUInt32LE(header.length+total,8);header.writeUInt32LE(padded,12);
 json.copy(header,20);header.writeUInt32LE(total,20+padded);header.writeUInt32LE(0x004e4942,24+padded);
 fs.writeFileSync(path.join(__dirname,'../'+name+'.glb'),Buffer.concat([header,...chunks]));
 console.log(name,indices.length/3,'=>',idx.length/3,'triangles',n,'vertices',error.toFixed(4),'error');
}
simplify.ready.then(()=>{
 const selected=process.argv.slice(2);
 for(const [name,max] of Object.entries(sizes))if(!selected.length||selected.includes(name))convert(name,max);
});
