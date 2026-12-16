'use strict';
// Offline conversion only. Original mesh data and animation belong to
// "War Horse" by vinish.dev, CC BY 4.0. See ../README.md for attribution.
const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto');
const sharp=require('sharp'),{MeshoptSimplifier}=require('meshoptimizer');
const hash=b=>crypto.createHash('sha256').update(b).digest('hex');
const input=fs.readFileSync(path.join(__dirname,'war-horse.glb'));
if(hash(input)!=='9a7081718a683712e8533c70040536f383c774ff8431de13d94dba6a7fddb732')
 throw Error('Unexpected source GLB');
const end=20+input.readUInt32LE(12),source=JSON.parse(input.toString('utf8',20,end)),bin=input.subarray(end+8);
const doc=structuredClone(source),blocks=[];
doc.accessors=[];doc.bufferViews=[];doc.samplers=[{wrapS:33071,wrapT:33071}];
delete doc.extensionsUsed;
const width={SCALAR:1,VEC2:2,VEC3:3,VEC4:4,MAT4:16};
function read(doc,bin,id){
 const a=doc.accessors[id],v=doc.bufferViews[a.bufferView];
 const Type=({5121:Uint8Array,5123:Uint16Array,5125:Uint32Array,5126:Float32Array})[a.componentType];
 const n=({VEC2:2,VEC3:3,VEC4:4,MAT4:16,SCALAR:1})[a.type],step=v.byteStride?v.byteStride/Type.BYTES_PER_ELEMENT:n;
 const src=new Type(bin.buffer,bin.byteOffset+(v.byteOffset||0)+(a.byteOffset||0),step*(a.count-1)+n);
 const arr=a.normalized?new Float32Array(a.count*n):new Type(a.count*n);
 for(let i=0;i<a.count;i++)for(let j=0;j<n;j++)arr[n*i+j]=src[step*i+j]/(a.normalized?(Type===Uint8Array?255:65535):1);
 return arr;
}
const align4=n=>(n+3)&~3;
let offset=0;
function add(data,target){
 const chunk=Buffer.from(data.buffer,data.byteOffset,data.byteLength);
 const id=doc.bufferViews.push({buffer:0,byteOffset:offset,byteLength:chunk.length,target})-1;
 blocks.push(chunk,Buffer.alloc(align4(chunk.length)-chunk.length));offset+=align4(chunk.length);
 return id;
}
function accessor(data,type,target,bounds){
 const componentType=data instanceof Float32Array?5126:data instanceof Uint32Array?5125:data instanceof Uint16Array?5123:5121;
 const a={type,componentType,count:data.length/width[type],bufferView:add(data,target)};
 if(bounds){
   const n=width[type];a.min=Array(n).fill(Infinity);a.max=Array(n).fill(-Infinity);
   for(let i=0;i<data.length;i++){a.min[i%n]=Math.min(a.min[i%n],data[i]);a.max[i%n]=Math.max(a.max[i%n],data[i])}
 }
 return doc.accessors.push(a)-1;
}
function pack(){
  doc.buffers[0].byteLength=offset;
  const json=Buffer.from(JSON.stringify(doc)),j=align4(json.length);
  const out=Buffer.alloc(28+j+offset);
  out.write('glTF');out.writeUInt32LE(2,4);out.writeUInt32LE(out.length,8);
  out.writeUInt32LE(j,12);out.write('JSON',16);
  json.copy(out,20);out.fill(0x20,20+json.length,20+j);
  out.writeUInt32LE(offset,20+j);out.write('BIN\0',24+j);
  Buffer.concat(blocks).copy(out,28+j);
  return out;
}
const tiles=[
  [0,0,1024,1024],[1024,0,256,1024],[1280,0,256,128],[1280,128,256,256],
  [1280,384,128,128],[1408,384,128,128],[1280,512,256,256],[1536,0,512,768],
  [1280,768,256,256],[1536,768,512,256],[0,1024,768,1024],
  [768,1024,1280,256],[768,1280,1280,768]
];
const edge=2048,atlas=Buffer.alloc(edge*edge*3);
// Same UV rectangles as the colour atlas, at half resolution. Unmapped
// materials get a flat tangent normal, including in their mip padding.
const normalEdge=edge/2;
const normals=Buffer.alloc(normalEdge*normalEdge*3,Buffer.from([128,128,255]));
const srgb=x=>x<.0031308?x*12.92:1.055*Math.pow(x,1/2.4)-.055;
const frac=x=>x-Math.floor(x);
const limits=[12300,3420,560,128,370,80,490,2620,250,1640,2460,1280,5250];
const raw=id=>read(source,bin,id);
async function pixels(ref){
 if(!ref)return null;
 const img=source.images[source.textures[ref.index].source];
 const b=source.bufferViews[img.bufferView];
 return sharp(bin.subarray(b.byteOffset,b.byteOffset+b.byteLength)).raw().toBuffer({resolveWithObject:true});
}
// Bilinear repeat, including samples straddling the edge of a repeated UV.
function sample(tex,u,v,out){
 const {data,info:{width:w,height:h,channels:c}}=tex;
 const x=frac(u)*w-.5,y=frac(v)*h-.5,i=Math.floor(x),j=Math.floor(y);
 const a=x-i,b=y-j,x0=(i+w)%w,x1=(i+1)%w,y0=(j+h)%h,y1=(j+1)%h;
 for(let k=0;k<3;k++){
   const top=(1-a)*data[(y0*w+x0)*c+k]+a*data[(y0*w+x1)*c+k];
   const bottom=(1-a)*data[(y1*w+x0)*c+k]+a*data[(y1*w+x1)*c+k];
   out[k]=(1-b)*top+b*bottom;
 }
}
// A material's original UV range may repeat several times. Expand those
// repeats in that tile, so the shader needs one lookup for the entire mount.
async function tile(index,uv,verts){
 const src=source.materials[index],pbr=src.pbrMetallicRoughness;
 const base=(pbr.baseColorFactor||[1,1,1,1]).map(srgb);
 const tex=await pixels(pbr.baseColorTexture),normal=await pixels(src.normalTexture);
 const [left,top,w,h]=tiles[index],pad=6;
 const min=[Infinity,Infinity],max=[-Infinity,-Infinity];
 for(let i=0;i<uv.length;i++){
   const k=i%2;min[k]=Math.min(min[k],uv[i]);max[k]=Math.max(max[k],uv[i]);
 }
 const du=(max[0]-min[0]||1)/(w-pad*2),dv=(max[1]-min[1]||1)/(h-pad*2);
 const rgb=[255,255,255],line=normal&&new Float32Array(w/2*3);
 for(let y=0;y<h;y++){
   const v=min[1]+(y+.5-pad)*dv;
   if(normal&&!(y%2))line.fill(0);
   for(let x=0;x<w;x++){
     const u=min[0]+(x+.5-pad)*du;
     const to=3*(edge*(top+y)+left+x);
     if(tex)sample(tex,u,v,rgb);
     for(let k=0;k<3;k++)atlas[to+k]=Math.round(base[k]*rgb[k]);
     if(normal){
       sample(normal,u,v,rgb);
       for(let k=0;k<3;k++)line[(x>>1)*3+k]+=rgb[k];
     }
   }
   if(normal&&y%2){
     const start=3*(normalEdge*((top+y)>>1)+left/2);
     for(let i=0;i<line.length;i++)normals[start+i]=Math.round(line[i]/4);
   }
 }
 for(let i=0;i<verts;i++){
    uv[2*i]=(left+pad+(uv[2*i]-min[0])/du)/edge;
    uv[2*i+1]=(top+pad+(uv[2*i+1]-min[1])/dv)/edge;
 }
}
async function convert(){
 await MeshoptSimplifier.ready;
 const weight=[.08,.08,.08,.025,.025,.025,.025],types={POSITION:'VEC3',NORMAL:'VEC3',TEXCOORD_0:'VEC2',WEIGHTS_0:'VEC4',JOINTS_0:'VEC4',COLOR_0:'VEC3',COLOR_1:'VEC3'};
 let total=0;
 for(const p of doc.meshes[0].primitives){
   const i=p.material,src=source.materials[i],a=p.attributes,ids=Uint32Array.from(raw(p.indices));
   const pos=raw(a.POSITION),norm=raw(a.NORMAL),weights=raw(a.WEIGHTS_0),joints=raw(a.JOINTS_0);
   const n=pos.length/3,uv=a.TEXCOORD_0==null?new Float32Array(n*2):raw(a.TEXCOORD_0);
   const attrs=new Float32Array(n*7);
   for(let v=0;v<n;v++){
     attrs.set(norm.subarray(3*v,3*v+3),v*7);
     const sum=weights[4*v]+weights[4*v+1]+weights[4*v+2]+weights[4*v+3];
     if(sum<=0)throw Error('Unbound vertex');
     for(let j=0;j<4;j++)weights[v*4+j]/=sum;
     attrs.set(weights.subarray(4*v,4*v+4),v*7+3);
   }
   const [idx,err]=MeshoptSimplifier.simplifyWithAttributes(ids,pos,3,attrs,7,weight,null,limits[i]*3,.05,['Regularize']);
   const used=[...new Set(idx)],map=new Map(used.map((id,v)=>[id,v]));
   total+=idx.length/3;
   console.log(src.name,ids.length/3,'->',idx.length/3,'error',err.toFixed(5));
   await tile(i,uv,n);
   const rgb=new Float32Array(n*3),ao=a.COLOR_0!=null?raw(a.COLOR_0):null;
   const tint=ao?new Float32Array(n*3):null;
   for(let v=0;v<n;v++){
     const t=3*(Math.floor(uv[2*v+1]*edge)*edge+Math.floor(uv[2*v]*edge));
     for(let k=0;k<3;k++){
        const shade=ao?srgb(ao[v*4+k]):1;
        if(tint)tint[v*3+k]=shade;
        rgb[v*3+k]=atlas[t+k]/255*shade;
     }
   }
   const fields={POSITION:pos,NORMAL:norm,WEIGHTS_0:weights,JOINTS_0:joints,TEXCOORD_0:uv,COLOR_0:rgb};
   if(tint)fields.COLOR_1=tint;
   p.attributes={};
   for(const [key,arr] of Object.entries(fields)){
     const size=width[types[key]],small=new arr.constructor(used.length*size);
     for(let j=0;j<used.length;j++)for(let k=0;k<size;k++)small[j*size+k]=arr[used[j]*size+k];
     p.attributes[key]=accessor(small,types[key],34962,key==='POSITION');
   }
   p.indices=accessor(Uint16Array.from(idx,id=>map.get(id)),'SCALAR',34963);
   const {roughnessFactor,metallicFactor}=src.pbrMetallicRoughness;
   doc.materials[i]={name:src.name,doubleSided:src.doubleSided,pbrMetallicRoughness:{baseColorTexture:{index:0},metallicFactor,roughnessFactor}};
   if(src.normalTexture)doc.materials[i].normalTexture={index:1};
 }
 // Preserve actions, skin hierarchy and inverse bind matrices exactly.
 const channels=new Map();
 function copy(id){
   if(!channels.has(id)){
     const a=source.accessors[id],array=raw(id);
     channels.set(id,accessor(array,a.type,undefined,a.min!=null));
   }
   return channels.get(id);
 }
 for(const s of doc.skins)s.inverseBindMatrices=copy(s.inverseBindMatrices);
 for(const m of doc.animations)for(const s of m.samplers){s.input=copy(s.input);s.output=copy(s.output)}
 const png=await sharp(atlas,{raw:{width:edge,height:edge,channels:3}}).png().toBuffer();
 const detail=await sharp(normals,{raw:{width:normalEdge,height:normalEdge,channels:3}}).png().toBuffer();
 doc.images=[png,detail].map(bytes=>({mimeType:'image/png',bufferView:add(bytes)}));
 doc.textures=doc.images.map((_,source)=>({source,sampler:0}));
 doc.asset.extras.modification='Reduced triangle count for mobile close-ups, merged source colour and normal maps, converted normalized attributes and baked fallback vertex colours.';
 const file=pack();console.log(total,'triangles',file.length,'bytes',hash(file));
 fs.writeFileSync(path.join(__dirname,'..','warhorse.glb'),file);
}
convert().catch(e=>{console.error(e);process.exitCode=1});

