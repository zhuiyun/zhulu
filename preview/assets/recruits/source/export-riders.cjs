'use strict';
// Offline repack of two vinish.dev characters (CC BY 4.0). Source positions,
// topology, normals, tangents, skinning, skeleton and motions stay intact.
// Run with Node and sharp. The application loads the resulting GLBs directly.
const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto');
const sharp=require('sharp');
const hash=b=>crypto.createHash('sha256').update(b).digest('hex');
const jobs=[
  ['plate-armour-knight','plate','d16b0bcffe9eff4967425675bb9b685f18e494b7b668b3e276a32312edd34881',1024,{
    Mail:[0,0,768,544],Leather_Black:[768,0,256,544],
    Leather_Brown:[0,544,448,480],Face_A:[448,544,576,288],Hair_Dark_Brown:[448,832,448,192]
  }],
  ['samurai-warrior','lamellar','b930dc74dd63058d205a0d814c70170bcd2891102d16b95ae204d360f3bca319',2048,{
    Lamellar_Red:[0,0,1280,1536],Kote:[1280,0,384,544],Leather_Black:[1664,0,384,544],
    Splint:[1280,544,768,512],Face_A:[1280,1056,768,384],Hakama_Black:[1280,1440,768,96],
    Kimono_Indigo:[0,1536,576,384],Obi_Black:[0,1920,576,128],Tabi_White:[576,1536,448,512],
    Sole_Straw:[1024,1536,224,512],Tsuka_Wrap:[1248,1536,352,512],Hair_Black:[1600,1536,448,224]
  }]
];
const align=n=>(n+3)&~3;
const linear=v=>v<.04045?v/12.92:Math.pow((v+.055)/1.055,2.4);
const srgb=v=>Math.round(255*(v<.0031308?v*12.92:1.055*Math.pow(v,1/2.4)-.055));
const frac=v=>v-Math.floor(v);
const levels=Array.from({length:256},(_,i)=>linear(i/255));

async function convert([name,dest,expected,edge,tiles]){
  const src=fs.readFileSync(path.join(__dirname,name+'.glb'));
  if(hash(src)!==expected)throw Error('Wrong source file: '+name);
  const end=20+src.readUInt32LE(12),doc=JSON.parse(src.toString('utf8',20,end)),bin=src.subarray(end+8);
  const views=doc.bufferViews,blocks=[];
  let offset=0;
  doc.bufferViews=[];
  function add(buf,attrs={}){
    const id=doc.bufferViews.push({...attrs,buffer:0,byteOffset:offset,byteLength:buf.length})-1;
    blocks.push(buf,Buffer.alloc(align(buf.length)-buf.length));offset+=align(buf.length);
    return id;
  }
  const slice=v=>bin.subarray(v.byteOffset||0,(v.byteOffset||0)+v.byteLength);
  const images=await Promise.all(doc.images.map(async image=>{
    const pic=await sharp(slice(views[image.bufferView])).raw().toBuffer({resolveWithObject:true});
    if(pic.info.channels!==3)throw Error('Expected RGB image');
    return {data:pic.data,w:pic.info.width,h:pic.info.height};
  }));
  const texture=ref=>ref&&images[doc.textures[ref.index].source];
  // Reuse each original non-image view byte-for-byte, including interleaved
  // geometry. The only in-place edit is the atlas transform of UV coordinates.
  const kept=new Map();
  for(const a of doc.accessors){
    const id=a.bufferView;
    if(!kept.has(id))kept.set(id,add(slice(views[id]),views[id]));
    a.bufferView=kept.get(id);
  }
  function attribute(arr,type){
    const bufferView=add(Buffer.from(arr.buffer),{target:34962});
    return doc.accessors.push({bufferView,type,componentType:5126,count:arr.length/(type==='VEC3'?3:2)})-1;
  }
  const albedo=Buffer.alloc(3*edge*edge),normals=Buffer.alloc(3*edge*edge,Buffer.from([128,128,255]));
  // The source repeats each fabric at its own scale. Retain those repeats
  // inside the tile, with a wrapped gutter for bilinear and mip filtering.
  function paint(out,img,x,y,w,h,u0,v0,du,dv,factor){
    const lookup=factor?.map(f=>levels.map(c=>srgb(c*f)));
    for(let j=0;j<h;j++){
      const v=frac(v0+(j+.5-8)*dv),sy=img?v*img.h-.5:0;
      const row=Math.floor(sy),t=sy-row;
      const row0=img?((row+img.h)%img.h)*img.w:0,row1=img?((row+1)%img.h)*img.w:0;
      for(let i=0;i<w;i++){
        const u=frac(u0+(i+.5-8)*du),sx=img?u*img.w-.5:0;
        const col=Math.floor(sx),s=sx-col,to=3*((y+j)*edge+x+i);
        const x0=img?(col+img.w)%img.w:0,x1=img?(col+1)%img.w:0;
        for(let k=0;k<3;k++){
          const b=img?.data;
          const value=b?Math.round((1-t)*((1-s)*b[3*(row0+x0)+k]+s*b[3*(row0+x1)+k])+
            t*((1-s)*b[3*(row1+x0)+k]+s*b[3*(row1+x1)+k])):255;
          out[to+k]=lookup?lookup[k][value]:value;
        }
      }
    }
  }
  let plain=0,triangles=0;
  for(const p of doc.meshes[0].primitives){
    const a=p.attributes,m=doc.materials[p.material],pbr=m.pbrMetallicRoughness;
    const n=doc.accessors[a.POSITION].count,rgba=pbr.baseColorFactor||[1,1,1,1];
    const color=texture(pbr.baseColorTexture),normal=texture(m.normalTexture);
    const uv=new Float32Array(2*n),rgb=new Float32Array(3*n);
    let u0=0,u1=0,v0=0,v1=0,raw,stride;
    if(a.TEXCOORD_0!=null){
      const acc=doc.accessors[a.TEXCOORD_0],view=doc.bufferViews[acc.bufferView];
      if(acc.componentType!==5126||acc.type!=='VEC2'||acc.count!==n)throw Error('Expected FLOAT UVs');
      stride=(view.byteStride||8)/4;
      const chunk=blocks[acc.bufferView*2];
      raw=new Float32Array(chunk.buffer,chunk.byteOffset+(acc.byteOffset||0),stride*(n-1)+2);
      u0=v0=Infinity;u1=v1=-Infinity;
      for(let j=0;j<n;j++){
        const u=raw[j*stride],v=raw[j*stride+1];
        uv[2*j]=u;uv[2*j+1]=v;
        u0=Math.min(u0,u);u1=Math.max(u1,u);v0=Math.min(v0,v);v1=Math.max(v1,v);
      }
    }
    const tile=tiles[m.name];
    if((color||normal)&&(!tile||!raw))throw Error('Missing tile or UVs: '+m.name);
    // The bottom-right strip is reserved for constant-colour materials.
    const [x,y,w,h]=tile||[edge-128+32*(plain%4),edge-32-32*Math.floor(plain++/4),32,32];
    const du=(u1-u0||1)/(w-16),dv=(v1-v0||1)/(h-16);
    paint(albedo,color,x,y,w,h,u0,v0,du,dv,rgba);
    if(normal)paint(normals,normal,x,y,w,h,u0,v0,du,dv);
    for(let j=0;j<n;j++){
      const px=x+(raw?8+(uv[2*j]-u0)/du:w/2),py=y+(raw?8+(uv[2*j+1]-v0)/dv:h/2);
      uv[2*j]=px/edge;uv[2*j+1]=py/edge;
      if(raw){raw[j*stride]=uv[2*j];raw[j*stride+1]=uv[2*j+1]}
      const t=3*(Math.floor(py)*edge+Math.floor(px));
      for(let k=0;k<3;k++)rgb[3*j+k]=albedo[t+k]/255;
    }
    if(!raw)a.TEXCOORD_0=attribute(uv,'VEC2');
    a.COLOR_0=attribute(rgb,'VEC3');
    pbr.baseColorTexture={index:0};delete pbr.baseColorFactor;
    pbr.metallicFactor??=1;pbr.roughnessFactor??=1;
    // Unmapped regions sample the unperturbed (0,0,1) tangent normal.
    if(normal)m.normalTexture={...m.normalTexture,index:1};
    triangles+=doc.accessors[p.indices].count/3;
  }
  doc.images=[];doc.textures=[];doc.samplers=[{wrapS:33071,wrapT:33071}];
  for(const image of [albedo,normals]){
    const encoded=await sharp(image,{raw:{width:edge,height:edge,channels:3}})
      .jpeg({quality:image===albedo?93:95,chromaSubsampling:'4:4:4'}).toBuffer();
    doc.textures.push({sampler:0,source:doc.images.length});
    doc.images.push({mimeType:'image/jpeg',bufferView:add(encoded)});
  }
  doc.asset.extras.modification='Merged colour and tangent-space normal textures, remapped UVs and added software-renderer fallback colours. Original geometry, skin and animation retained.';
  doc.buffers[0].byteLength=offset;
  const json=Buffer.from(JSON.stringify(doc)),len=align(json.length),out=Buffer.alloc(28+len+offset);
  out.write('glTF');out.writeUInt32LE(2,4);out.writeUInt32LE(out.length,8);
  out.writeUInt32LE(len,12);out.write('JSON',16);json.copy(out,20);out.fill(32,20+json.length,20+len);
  out.writeUInt32LE(offset,20+len);out.write('BIN\0',24+len);
  Buffer.concat(blocks).copy(out,28+len);
  fs.writeFileSync(path.join(__dirname,'..',dest+'.glb'),out);
  console.log(dest,triangles,'triangles',out.length,'bytes',hash(out));
}
(async()=>{for(const job of jobs)await convert(job)})().catch(e=>{console.error(e);process.exitCode=1});
