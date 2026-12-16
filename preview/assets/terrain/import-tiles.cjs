'use strict';
const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto');
const {MeshoptSimplifier}=require('meshoptimizer');
function read(doc,bin,id){
 const a=doc.accessors[id],v=doc.bufferViews[a.bufferView];
 const Type=({5121:Uint8Array,5123:Uint16Array,5125:Uint32Array,5126:Float32Array})[a.componentType];
 const n=({VEC2:2,VEC3:3,VEC4:4,MAT4:16,SCALAR:1})[a.type],step=v.byteStride?v.byteStride/Type.BYTES_PER_ELEMENT:n;
 const src=new Type(bin.buffer,bin.byteOffset+(v.byteOffset||0)+(a.byteOffset||0),step*(a.count-1)+n);
 const arr=a.normalized?new Float32Array(a.count*n):new Type(a.count*n);
 for(let i=0;i<a.count;i++)for(let j=0;j<n;j++)arr[n*i+j]=src[step*i+j]/(a.normalized?(Type===Uint8Array?255:65535):1);
 return arr;
}
const source=path.join(__dirname,'source');
const entries=[['grass','grass','Grass'],['sand','sand','Sand'],['dirt','farmland','Farm_Soil']];
const assert=require('node:assert/strict');
const sha256={
  grass:'B54533D4458611AA494E6DD23DD9F3B96B11BD3EF6D985CE1F3AB12DCE63574D',
  sand:'FE4160945F05D446D1FE2C9BFC31351E23BD7D25017F37D5F787963B11861C61',
  dirt:'02073234EF90F4C13C2C8102E9F6434FFEB73CDFE64F54A68C4A978BA38CE6D0'
};
// Select only the original top surface, never the skirt or decorations.
function tile(key,name,material){
 const file=fs.readFileSync(path.join(source,name+'-terrain-tile.glb'));
 assert.equal(crypto.createHash('sha256').update(file).digest('hex').toUpperCase(),sha256[key]);
 const end=20+file.readUInt32LE(12),doc=JSON.parse(file.toString('utf8',20,end)),bin=file.subarray(end+8);
 const prim=doc.meshes[0].primitives.find(p=>doc.materials[p.material].name===material);
 const pos=read(doc,bin,prim.attributes.POSITION),tri=Uint32Array.from(read(doc,bin,prim.indices));
 const verts=pos.length/3,lock=new Uint8Array(verts);
 const attrs=new Float32Array(verts);
 for(let v=0;v<verts;v++){
  const x=pos[3*v],z=pos[3*v+2],y=pos[3*v+1];
  const outer=Math.abs(x)===1||Math.abs(z)===1;
  attrs[v]=y;
  if(outer&&Number.isInteger(2*x)&&Number.isInteger(2*z))lock[v]=1;
 }
 // Attribute-aware simplification returns indices into the unmodified positions.
 // Lock identical corner and quarter-edge samples on all three surfaces.
 const [reduced]=MeshoptSimplifier.simplifyWithAttributes(tri,pos,3,attrs,1,[1.5],lock,3*54,1,['Regularize']);
 const ids=[...new Set(reduced)],lookup=new Map(ids.map((v,i)=>[v,i]));
 const list=ids.map(v=>[pos[3*v],pos[3*v+1]-Math.fround(.4),pos[3*v+2]]);
 const indices=Array.from(reduced,v=>lookup.get(v));
 return {verts:list,indices};
}
function validate({verts,indices}){
 const edge=verts.filter(([x,y,z])=>Math.abs(x)===1||Math.abs(z)===1);
 assert.equal(edge.length,16);
 for(const [x,y,z] of edge)assert(y===0&&Number.isInteger(x*2)&&Number.isInteger(z*2));
 assert(verts.every(([x,y,z])=>Math.abs(x)<=1&&Math.abs(z)<=1&&Math.abs(y)<.04));
 assert(verts.some(v=>v[1]<0)&&verts.some(v=>v[1]>0));
 assert(indices.length>=96&&indices.length<=192);
 let area=0;const edges=new Map();
 for(let i=0;i<indices.length;i+=3){
   const [a,b,c]=indices.slice(i,i+3),[u,v,w]=[verts[a],verts[b],verts[c]];
   const face=((v[2]-u[2])*(w[0]-u[0])-(v[0]-u[0])*(w[2]-u[2]))/2;
   assert(face>0);area+=face;
   for(const [p,q] of [[a,b],[b,c],[c,a]]){
     const key=p<q?p+'-'+q:q+'-'+p;
     edges.set(key,(edges.get(key)||0)+1);
   }
 }
 let borders=0;
 for(const [pair,n] of edges){
   if(n===2)continue;
   const [v,w]=pair.split('-').map(i=>verts[i]);
   assert.equal(n,1);
   assert([0,2].some(i=>Math.abs(v[i])===1&&v[i]===w[i]));
   assert.equal(Math.hypot(v[0]-w[0],v[2]-w[2]),.5);
   borders++;
 }
 assert.equal(borders,16);
 assert(Math.abs(area-4)<1e-8);
}
async function main(){
 await MeshoptSimplifier.ready;
 const out={};
 for(const args of entries){
   const t=tile(...args); validate(t);
   console.log(args[0],t.verts.length,'vertices',t.indices.length/3,'triangles');
   out[args[0]]=t;
 }
 fs.writeFileSync(path.join(__dirname,'tiles.json'),JSON.stringify(out)+'\n');
}
main().catch(e=>{console.error(e);process.exitCode=1});

