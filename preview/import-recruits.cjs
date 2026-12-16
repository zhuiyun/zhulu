'use strict';
// Offline, optional source conversion. The APK build uses the checked-in result.
// Retain the exact positions, triangle order, normals, UVs and base colour JPEG.
// Some render paths accept RGB at vertices only. Bake this fallback from the
// authored colour map once so no JPEG decoder is required by the CPU renderer.
const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto');
const sharp=require('sharp');
const root=path.join(__dirname,'assets','recruits');
const align4=n=>(n+3)&~3;
const hash=b=>crypto.createHash('sha256').update(b).digest('hex');
function pack(doc,bin){
  doc.buffers[0].byteLength=bin.length;
  const json=Buffer.from(JSON.stringify(doc));
  const j=align4(json.length),n=align4(bin.length);
  const out=Buffer.alloc(28+j+n);
  out.write('glTF');out.writeUInt32LE(2,4);out.writeUInt32LE(out.length,8);
  out.writeUInt32LE(j,12);out.write('JSON',16);
  json.copy(out,20);out.fill(0x20,20+json.length,20+j);
  out.writeUInt32LE(n,20+j);out.write('BIN\0',24+j);
  bin.copy(out,28+j);return out;
}
async function convert(name,expected){
  const input=fs.readFileSync(path.join(root,'source',name));
  if(hash(input)!==expected)throw Error('Unrecognised source '+name);
  const end=20+input.readUInt32LE(12);
  const doc=JSON.parse(input.toString('utf8',20,end)),bin=input.subarray(end+8);
  const mesh=doc.meshes[0].primitives[0],uv=doc.accessors[mesh.attributes.TEXCOORD_0];
  const mat=doc.materials[mesh.material],img=doc.bufferViews[doc.images[0].bufferView];
  const view=doc.bufferViews[uv.bufferView];
  if(uv.type!=='VEC2'||uv.componentType!==5126||view.byteStride||
     img!==doc.bufferViews[4]||mat.pbrMetallicRoughness.baseColorTexture.index!==0)
     throw Error('Unexpected source layout');
  const jpeg=bin.subarray(img.byteOffset,img.byteOffset+img.byteLength);
  const {data,info:{width:w,height:h,channels:c}}=await sharp(jpeg).raw().toBuffer({resolveWithObject:true});
  const rgb=Buffer.alloc(12*uv.count);
  for(let i=0;i<uv.count;i++){
    const at=view.byteOffset+(uv.byteOffset||0)+8*i;
    const x=Math.max(0,Math.min(w-1,bin.readFloatLE(at)*w-.5));
    const y=Math.max(0,Math.min(h-1,bin.readFloatLE(at+4)*h-.5));
    const x0=Math.floor(x),y0=Math.floor(y),x1=Math.min(w-1,x0+1),y1=Math.min(h-1,y0+1);
    const a=x-x0,b=y-y0;
    for(let k=0;k<3;k++){
      const top=(1-a)*data[(y0*w+x0)*c+k]+a*data[(y0*w+x1)*c+k];
      const bottom=(1-a)*data[(y1*w+x0)*c+k]+a*data[(y1*w+x1)*c+k];
      rgb.writeFloatLE(((1-b)*top+b*bottom)/255,12*i+4*k);
    }
  }
  const prefix=bin.subarray(0,align4(img.byteOffset+img.byteLength));
  doc.bufferViews.length=5;doc.textures.length=1;doc.images.length=1;
  // The runtime uses either the original texture or this sRGB fallback.
  // Leave the extra texture in the file but do not multiply it by COLOR_0.
  mat.name='Timber';mat.extras={fordBaseColorTexture:0};
  mat.pbrMetallicRoughness={metallicFactor:0,roughnessFactor:1};
  delete mat.normalTexture;
  mesh.attributes.COLOR_0=doc.accessors.length;
  doc.accessors.push({bufferView:doc.bufferViews.length,componentType:5126,count:uv.count,type:'VEC3'});
  doc.bufferViews.push({buffer:0,byteOffset:prefix.length,byteLength:rgb.length,target:34962});
  const output=pack(doc,Buffer.concat([prefix,rgb]));
  fs.writeFileSync(path.join(root,name),output);
  console.log(name,uv.count,'vertices',w+'x'+h,'texture',hash(output));
}
// Combine the original 1024² tunic and four 512² cloth/face textures
// into a single atlas. Copy source pixels as-is and remap the authored UVs.
async function uniforms(name){
  const dir=path.join(__dirname,'..','tmp','recruits');
  const src=fs.readFileSync(path.join(dir,'raw-'+name+'.glb')),end=20+src.readUInt32LE(12);
  const doc=JSON.parse(src.toString('utf8',20,end)),bin=src.subarray(end+8);
  const chunks=[bin];
  let length=bin.length;
  const append=bytes=>{
    const id=doc.bufferViews.length;
    doc.bufferViews.push({buffer:0,byteOffset:length,byteLength:bytes.length});
    chunks.push(bytes,Buffer.alloc(align4(bytes.length)-bytes.length));
    length+=align4(bytes.length);return id;
  };
  const w=2048,h=1024,atlas=Buffer.alloc(3*w*h),offsets=new Map();
  let small=0;
  for(const m of doc.materials){
    if(['Main','Badge'].includes(m.name))continue;
    // The pack shares the heavy outfit textures between its two rigs.
    const base=m.name.replace(/^mat_/,'tex_').replace(/_skirt$/,'')
      .replace('human_male_heavy_','human_female_heavy_');
    if(!offsets.has(base)){
      const pathName=path.join(dir,'modular_rpg_characters','textures',base+'.png');
      const {data,info:{width:size,height,channels:c}}=await sharp(pathName).raw().toBuffer({resolveWithObject:true});
      if(![512,1024].includes(size)||size!==height||c<3)throw Error('Unsupported source tile '+pathName);
      const x=size===1024?0:1024+512*(small%2),y=size===1024?0:512*Math.floor(small++/2);
      if(y+size>h)throw Error('Atlas overflow');
      for(let j=0;j<size;j++)for(let i=0;i<size;i++){
         const a=c*(j*size+i),t=3*((y+j)*w+x+i);
         atlas[t]=data[a];atlas[t+1]=data[a+1];atlas[t+2]=data[a+2];
      }
      offsets.set(base,{x,y,size});
    }
    offsets.set(m.name,offsets.get(base));
    m.pbrMetallicRoughness={baseColorTexture:{index:0},metallicFactor:0,roughnessFactor:1};
  }
  // The accessory in the artist's second archive has UVs but no colour
  // texture. Reuse part of the same outfit's leather tile.
  for(const [key,part] of [['Main','mat_human_male_light_gloves'],['Main','mat_human_male_heavy_gloves'],['Badge','mat_human_female_heavy_helmet']]){
    if(!offsets.has(part))continue;
    const {x,y}=offsets.get(part);
    offsets.set(key,{x:x+64,y:y+64,size:384});
    doc.materials.find(m=>m.name===key).pbrMetallicRoughness=
      {baseColorTexture:{index:0},metallicFactor:0,roughnessFactor:1};
  }
  for(const mesh of doc.meshes)for(const p of mesh.primitives){
    const tile=offsets.get(doc.materials[p.material].name);
    if(!tile)continue;
    const uv=doc.accessors[p.attributes.TEXCOORD_0],v=doc.bufferViews[uv.bufferView];
    if(v.byteStride||uv.type!=='VEC2'||uv.componentType!==5126)throw Error('Unexpected UV layout');
    const rgb=Buffer.alloc(12*uv.count);
    for(let i=0;i<uv.count;i++){
      const j=(v.byteOffset||0)+(uv.byteOffset||0)+8*i;
      const x=tile.x+Math.max(.5,Math.min(tile.size-.5,bin.readFloatLE(j)*tile.size));
      const y=tile.y+Math.max(.5,Math.min(tile.size-.5,bin.readFloatLE(j+4)*tile.size));
      bin.writeFloatLE(x/w,j);bin.writeFloatLE(y/h,j+4);
      const t=3*(Math.floor(y)*w+Math.floor(x));
      for(let k=0;k<3;k++)rgb.writeFloatLE(atlas[t+k]/255,12*i+k*4);
    }
    delete uv.min;delete uv.max;
    p.attributes.COLOR_0=doc.accessors.length;
    doc.accessors.push({bufferView:append(rgb),componentType:5126,count:uv.count,type:'VEC3'});
  }
  const png=await sharp(atlas,{raw:{width:w,height:h,channels:3}}).png().toBuffer();
  doc.textures=[{source:0}];doc.images=[{bufferView:append(png),mimeType:'image/png'}];
  const output=pack(doc,Buffer.concat(chunks));
  fs.writeFileSync(path.join(root,name+'.glb'),output);
  console.log(name,output.length,'bytes',hash(output));
}
const source=process.argv[2];
if(![undefined,'worker','bowman','guard'].includes(source))throw Error('Unknown recruit');
(source?uniforms(source):convert('trebuchet.glb','ce38fcdc8dbb685e1c2433670fc198cea87372d7322d8cbb1279c79826a081e8'))
  .catch(error=>{console.error(error);process.exitCode=1});

