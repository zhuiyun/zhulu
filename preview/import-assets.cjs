// Package author-supplied meshes as offline data. No procedural substitute.
'use strict';
const fs=require('node:fs'),path=require('node:path');
const root=path.join(__dirname,'assets');
function glbs(...folders){
 const out={};
 for(const dir of folders)for(const file of fs.readdirSync(path.join(root,dir)).sort()){
   if(file.endsWith('.glb')&&file!=='ground_grass.glb'){
     const bytes=fs.readFileSync(path.join(root,dir,file));
     if(bytes.toString('ascii',0,4)!=='glTF'||bytes.readUInt32LE(8)!==bytes.length)throw Error(file);
     const name=path.basename(file,'.glb');
     if(Object.hasOwn(out,name))throw Error('Duplicate mesh '+file);
     out[name]=bytes.toString('base64');
   }
 }
 return out;
}
// Quaternius OBJ files contain only triangle and convex quad faces.
// Preserve authored vertex positions, face winding and material assignments.
function obj(name){
 const src=ext=>fs.readFileSync(path.join(root,'buildings',name+'.'+ext),'utf8').split(/\r?\n/);
 let key,colour;
 const colors={},verts=[],faces=[];
 for(const line of src('mtl')){
   const [tag,...args]=line.trim().split(/\s+/);
   if(tag==='newmtl')key=args.join(' ');
   if(tag==='Kd')colors[key]='#'+args.map(n=>Math.min(255,Math.round(255*Math.pow(+n,1/2.2))).toString(16).padStart(2,'0')).join('');
 }
 for(const line of src('obj')){
   const [tag,...args]=line.trim().split(/\s+/);
   if(tag==='v')verts.push(args.map(Number));
   if(tag==='usemtl')colour=colors[args.join(' ')];
   if(tag==='f'){
     const f=args.map(t=>parseInt(t,10)-1);
     if(!colour||f.length<3||f.some(i=>!verts[i]))throw Error(name+' invalid OBJ '+line);
     for(let i=1;i+1<f.length;i++)faces.push([f[0],f[i],f[i+1],colour]);
   }
 }
 if(!faces.length)throw Error(name+' is empty');
 return {verts,faces};
}
const buildings=['Inn','House_1','House_3','Bell_Tower','Blacksmith','Sawmill','Stable','Mill'];
function ground(){
 const raw=fs.readFileSync(path.join(root,'nature','ground_grass.glb'));
 const end=20+raw.readUInt32LE(12),doc=JSON.parse(raw.toString('utf8',20,end));
 const primitive=doc.meshes[0].primitives[0];
 const offset=a=>end+8+doc.bufferViews[a.bufferView].byteOffset+(a.byteOffset||0);
 const pos=doc.accessors[primitive.attributes.POSITION],idx=doc.accessors[primitive.indices];
 if(pos.type!=='VEC3'||pos.componentType!==5126||idx.componentType!==5125||idx.count!==6)
   throw Error('Unexpected source ground tile');
 const verts=Array.from({length:pos.count},(_,i)=>[0,1,2].map(k=>raw.readFloatLE(offset(pos)+i*12+k*4)));
 const indices=Array.from({length:idx.count},(_,i)=>raw.readUInt32LE(offset(idx)+i*4));
 return {verts,indices};
}
const assets={FordUnitAssets:glbs('units','recruits'),FordPropAssets:glbs('nature','buildings'),FordGround:ground(),
 FordEastAssets:glbs('east'),
 FordRelief:JSON.parse(fs.readFileSync(path.join(root,'terrain','tiles.json'),'utf8')),
 FordGuardAtlas:Object.fromEntries(['imperial','griffin'].map(k=>[k,'data:image/png;base64,'+fs.readFileSync(path.join(root,'surfaces',k+'.png')).toString('base64')])),
 FordSurfaceAtlas:'data:image/png;base64,'+fs.readFileSync(path.join(root,'surfaces','riverlands.png')).toString('base64'),
 FordVillage:Object.fromEntries(buildings.map(name=>[name,obj(name)]))};
for(const key of ['knight','helmet','industrial','horse','warhorse','trebuchet','pikeman','worker','bowman','guard','plate','lamellar'])
 if(!assets.FordUnitAssets[key])throw Error('Missing unit '+key);
for(const key of ['snowy-mountain-peak','granite-cliff-rock','basalt-column-rock',
                   'fir-tree','cypress-tree','japanese-black-pine-tree','mossy-boulder','stone-arch-bridge',
                   'chinese-palace-hall','chinese-courtyard-house','chinese-pagoda','chinese-garden-pavilion','ancient-chinese-house',
                   'medieval-stone-castle','medieval-house','medieval-stone-watchtower','medieval-windmill','medieval-blacksmith-forge'])
 if(!assets.FordEastAssets[key])throw Error('Missing kingdom building '+key);
for(const key of ['tree_oak','tree_pine','rock_large','rock_medium','bridge_stone','bridge_wood','factory_a','factory_h','chimney'])
 if(!assets.FordPropAssets[key])throw Error('Missing scenery '+key);
for(const [name,contents] of Object.entries(assets)){
 process.stdout.write('const '+name+'='+JSON.stringify(contents)+';\n');
}

