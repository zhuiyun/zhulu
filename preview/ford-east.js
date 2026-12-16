// Kingdom buildings and terrain props. Keep the authored mesh and UVs. The
// terrain LODs come from the offline reducer in assets/east/source.
const FordKingdom=(()=>{
 'use strict';
 const styles={
   east:{
     base:['chinese-palace-hall',5.75,'#a88461'],
     camp:['chinese-courtyard-house',2.45,'#897a70'],
     mine:['chinese-garden-pavilion',4.0,'#9d6647'],
     tower:['chinese-pagoda',7.25,'#927459'],
     workshop:['ancient-chinese-house',4.15,'#918575']
   },
   west:{
     base:['medieval-stone-castle',7.65,'#a29481'],
     camp:['medieval-house',5.15,'#a68a68'],
     mine:['medieval-windmill',5.0,'#a58a67'],
     tower:['medieval-stone-watchtower',6.5,'#958777'],
     workshop:['medieval-blacksmith-forge',4.35,'#846950']
   }
 };
 const isEast=faction=>/^(长原|雾港|临川)/.test(faction);
 const cache=new Map(),textures=Object.create(null);
 // Base64 chunks start at three-byte boundaries. Read only the required
 // buffer view so a mesh can be drawn before its larger JPEGs are requested.
 function bytes(encoded,start,end){
   const first=Math.floor(start/3);
   return atob(encoded.slice(first*4,Math.ceil(end/3)*4)).slice(start-first*3,end-first*3);
 }
 function decode(key){
   if(cache.has(key))return cache.get(key);
   const source=FordEastAssets[key];
   const raw=bytes(source,0,20);
   const header=new DataView(new ArrayBuffer(20));
   for(let i=0;i<20;i++)header.setUint8(i,raw.charCodeAt(i));
   const length=source.length/4*3-(source.endsWith('==')?2:source.endsWith('=')?1:0);
   if(header.getUint32(0,true)!==0x46546c67||header.getUint32(4,true)!==2||header.getUint32(8,true)!==length)
     throw Error('Invalid building GLB '+key);
   const end=20+header.getUint32(12,true),doc=JSON.parse(bytes(source,20,end));
   const mesh=doc.meshes[0].primitives[0],attr=mesh.attributes;
   const mat=doc.materials[mesh.material],pbr=mat.pbrMetallicRoughness;
   if(doc.meshes.length!==1||doc.meshes[0].primitives.length!==1)
     throw Error('Unexpected building data '+key);
   function imageView(slot){
     if(!slot)return null;
     const image=doc.images[doc.textures[slot.index].source],v=doc.bufferViews[image.bufferView];
     if(image.mimeType!=='image/jpeg'||slot.texCoord>0)throw Error('Unsupported texture '+key);
     const start=end+8+(v.byteOffset||0);
     return [start,start+v.byteLength];
   }
   const maps={'':imageView(pbr.baseColorTexture),':normal':imageView(mat.normalTexture),':orm':imageView(pbr.metallicRoughnessTexture)};
   function floats(id,T,count){
     const acc=doc.accessors[id],view=doc.bufferViews[acc.bufferView];
     if(acc.componentType!==(T===Float32Array?5126:5125)||view.byteStride&&view.byteStride!==4*count)
       throw Error('Invalid vertex data '+key);
     const offset=end+8+(view.byteOffset||0)+(acc.byteOffset||0);
     const data=new Uint8Array(acc.count*count*4);
     const section=bytes(source,offset,offset+data.length);
     if(section.length!==data.length)throw Error('Truncated vertex stream '+key);
     for(let i=0;i<data.length;i++)data[i]=section.charCodeAt(i);
     return new T(data.buffer);
   }
   const {min,max,count}=doc.accessors[attr.POSITION],height=max[1]-min[1];
   const ox=(min[0]+max[0])/2,oz=(min[2]+max[2])/2;
   const pos=floats(attr.POSITION,Float32Array,3),uv=floats(attr.TEXCOORD_0,Float32Array,2),tri=floats(mesh.indices,Uint32Array,1);
   const normal=floats(attr.NORMAL,Float32Array,3);
   const verts=new Array(count),coords=new Array(count),normals=new Array(count);
   for(let i=0;i<count;i++){
     verts[i]=[(pos[i*3]-ox)/height,(pos[i*3+1]-min[1])/height,(pos[i*3+2]-oz)/height];
     // All three textures use the source glTF UV set and tangent orientation.
     coords[i]=[uv[i*2],uv[i*2+1]];
     normals[i]=[normal[i*3],normal[i*3+1],normal[i*3+2]];
   }
   const radius=Math.hypot(max[0]-ox,max[2]-oz)/height;
   const asset={verts,coords,normals,tri,radius,source,maps};
   cache.set(key,asset);return asset;
 }
 const ground={
   'fir-tree':'#4f6840','cypress-tree':'#36583d','japanese-black-pine-tree':'#567848',
   'mossy-boulder':'#867f72','stone-arch-bridge':'#968571',
   'snowy-mountain-peak':'#9b9d9a','granite-cliff-rock':'#827b70','basalt-column-rock':'#635d59'
 };
 for(const key of [...Object.values(styles).flatMap(style=>Object.values(style).map(v=>v[0])),...Object.keys(ground)]){
   for(const suffix of ['',':normal',':orm'])Object.defineProperty(textures,key+suffix,{
     enumerable:!suffix,get(){
       const {source,maps}=decode(key),range=maps[suffix];
       // GPU textures are cached by the renderer. Do not retain a second copy
       // of all encoded JPEGs after upload, especially on mobile.
       return range?'data:image/jpeg;base64,'+btoa(bytes(source,...range)):null;
     }
   });
 }
 function stamp(g,key,x,y,z,yaw,h,col,sx=h,sz=h,horizon=false){
   const asset=decode(key),{coords,tri,radius}=asset;
   const bridge=key==='stone-arch-bridge';
   if(bridge){sx=5.35;sz=7.8}
   const nonuniform=sx!==h||sz!==h;
   const dimensions=nonuniform?[sx,h,sz].join(','):h;
   const p=asset[dimensions]||(asset[dimensions]=asset.verts.map(([a,b,c])=>[a*sx,b*h,c*sz]));
   // Inverse transpose before the common yaw transform for stretched terrain.
   const normalKey='normals'+dimensions;
   const n=nonuniform?(asset[normalKey]||(asset[normalKey]=asset.normals.map(([a,b,c])=>unit([a/sx,b/h,c/sz])))):asset.normals;
   g.material(0);
   const draw=()=>g.group(x,y,z,yaw,()=>{
     for(let i=0;i<tri.length;i+=3){
       const a=tri[i],b=tri[i+1],c=tri[i+2];
       g.uvTri(p[a],p[b],p[c],coords[a],coords[b],coords[c],col,key,n[a],n[b],n[c]);
     }
   });
   if(bridge||horizon)draw();
   else g.scenery(x,y,z,h,Math.max(sx,sz)*radius,draw);
 }
 function place(g,b,faction,x,y,z,yaw){
   const [key,full,col]=styles[isEast(faction)?'east':'west'][b.kind];
   stamp(g,key,x,y,z,yaw,full*(b.ready?1:.6),col);
 }
 function landscape(g,key,x,y,z,h,yaw){
   // Limit the number of cached instances for repeated, seeded foliage.
   stamp(g,key,x,y,z,yaw,Math.round(h*8)/8,ground[key]||'#887754');
 }
 function highlands(g,map,tick){
   // Hand-placed ranges beyond the playable rectangle. Bury the square
   // cutaway of the imported snow tile, leaving just its authored ridges.
   const summit='snowy-mountain-peak',granite='granite-cliff-rock';
   const summits=[
     [-128,-155,33,.16],[-24,-169,26,2.93],[108,-149,37,-.29],
     [185,-12,30,1.53],[99,163,31,3.38],[-13,149,36,-.15],
     [-144,171,29,3.26],[-199,14,38,1.28]
   ];
   for(const [x,z,h,yaw] of summits)
     stamp(g,summit,x,-h*.39,z,yaw,h,ground[summit],h*4.6,h*1.64,true);
   const cliffs=[
     [-95,-108,20,.24],[-29,-123,14,2.7],[60,-107,16,-.18],
     [154,-38,18,-1.69],[143,33,15,1.33],[71,117,13,3.5],
     [10,99,17,-.06],[-103,110,16,2.8],[-155,-4,19,1.46]
   ];
   for(const [x,z,h,yaw] of cliffs)
     stamp(g,granite,x,-h*.48,z,yaw,h,ground[granite],h*5.45,h*2.33,true);
   if(map!=='ridge'&&map!=='plateau')return;
   // Both banks use the same grid check. Every foundation must be entirely
   // inside impassable cells. Nothing here adds a blocker to a live route.
   for(let y=3;y<=48;y+=6){
     const x=Math.round(FordMap.center(y));
     for(const col of [x,84-x]){
       let stable=true;
       for(let a=col-1;a<=col+1;a++)for(let b=y-1;b<=y+1;b++)
         if(FordMap.terrain(a,b,tick)!=='cliff')stable=false;
       if(!stable)continue;
       const h=3+(y%4)*.25;
       landscape(g,'basalt-column-rock',2*col-84,FordMap.height(col,y,tick)-h*.48,2*y-50,h,y*.87);
     }
   }
 }
 return {place,textures,landscape,highlands};
})();
function fordEastTextures(){return FordKingdom.textures}
function placeKingdom(...args){FordKingdom.place(...args)}
// Heights measured along the original Stone Arch Bridge deck at 0.9 m
// intervals. Movement and line-of-sight rules still use the simulation grid.
const fordDeck=[.883,.87,.831,.788,.742,.702,.658,.615,.576,.54,.50];
function fordStageHeight(x,y,t){
 const floor=FordMap.height(x,y,t);
 if(Math.abs(y-25)>1.5)return floor;
 const across=Math.abs(Math.abs(x-42)-15)*2;
 // The model's last half metre steps down below the road at both abutments.
 if(across>=8.5)return floor;
 if(across>8.4)return floor+(8.5-across)*Math.max(0,.23-floor)*10;
 const u=across/.9,i=Math.min(9,Math.floor(u));
 return Math.max(floor,-2.075+4.375*(fordDeck[i]+(u-i)*(fordDeck[i+1]-fordDeck[i])));
}
