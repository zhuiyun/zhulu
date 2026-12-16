// Village materials and faces are imported from the original OBJ/MTL files.
function placeVillage(g,name,x,y,z,height,yaw=0){
 const mesh=FordVillage[name];
 if(!mesh)throw Error('Missing village asset '+name);
 const {verts,faces}=mesh;
 if(!mesh.origin){
   const min=[Infinity,Infinity,Infinity],max=[-Infinity,-Infinity,-Infinity];
   for(const v of verts)for(let i=0;i<3;i++){min[i]=Math.min(min[i],v[i]);max[i]=Math.max(max[i],v[i])}
   mesh.origin=[(max[0]+min[0])/2,min[1],(max[2]+min[2])/2];mesh.height=max[1]-min[1];
 }
 const size=height/mesh.height;
 const world=verts.map(v=>v.map((n,i)=>(n-mesh.origin[i])*size));
 g.material(0);
 g.scenery(x,y,z,height,height*.56,()=>{
   g.group(x,y,z,yaw,()=>{for(const [a,b,c,color] of faces)g.tri(world[a],world[b],world[c],color)});
 });
}
// Depleted nodes disappear without respawning or changing unrelated scenery.
function fordDeposits(g,resources,sample){
 for(const r of resources){
   if(!(r.left>0))continue;
   const wood=r.kind==='wood',dir=r.x<42?1:-1;
   const parts=wood?
     [['fir-tree',0,0,4.6],['cypress-tree',.85,-.42,3.95],['japanese-black-pine-tree',-.85,.4,2.9]]:
     [['mossy-boulder',0,0,1.65],['mossy-boulder',.66,.29,.95],['mossy-boulder',-.66,-.18,1.15]];
   for(const [name,dx,dy,height] of parts){
     const a=r.x+dx*dir,b=r.y+dy,x=a*2-84,z=b*2-50,y=sample(a,b)-(wood?.09:height*.19);
     FordKingdom.landscape(g,name,x,y,z,height,dx*3.8);
   }
 }
}
// Coordinates map the walkable grid to a continuous height field, 2 m per tile.
function fordScene(s,packed=false,land=fordLand(s)) {
 const estimate=(s.map==='forest'?610000:440000)+s.buildings.length*20000;
 const g=modelBuilder(estimate,packed), t=s.tick, industrial=s.era==='industry';
 const dry=['oasis','ridge','plateau'].includes(s.map);
 let seed=s.seed;const rand=()=>((seed=Math.imul(1664525,seed)+1013904223>>>0)/4294967296);
 const paint={plain:dry?'#bda369':'#92a263',road:'#cdb587',forest:'#637b45',water:'#338f9e',
  slope:dry?'#b08663':'#91975b',bridge:'#aa9878',mud:'#99815d',ford:'#80b5a5',cliff:'#966750'};
 function sample(x,y){return FordMap.height(clamp(x,0,84),clamp(y,0,50),t)}
 // The original Kenney ground tile follows the height field used by movement
 // and picking. Rotate alternate tiles to match the centre-to-corner diagonal.
 function ground(x,z,size,rotate,elevation,color){
   const {verts,indices}=FordGround;
   const placed=verts.map(([u,v,w])=>{
     const X=x+size*(rotate?w:u),Z=z+size*(rotate?-u:w);
     return [X,v+elevation(X,Z),Z];
   });
   for(let i=0;i<indices.length;i+=3)g.tri(placed[indices[i]],placed[indices[i+1]],placed[indices[i+2]],color);
 }
 // The simulation height field describes the walkable path. Under each
 // imported arch, lower only the visual ground to the bed of the channel.
 const ravine=s.map==='plateau'||s.map==='ridge';
 const surface=(x,z)=>{
   const terrain=sample(x*.5+42,z*.5+25);
   const span=Math.abs(Math.abs(x)-30);
   if(Math.abs(z)>=4||span>=8)return terrain;
   const blend=Math.min(1,(8-span)*.5,4-Math.abs(z));
   return terrain+(-.42-terrain)*blend;
 };
 // Batch repeated trees by skin to avoid splitting a draw call per tile.
 const grove={'fir-tree':[],'cypress-tree':[],'japanese-black-pine-tree':[],'mossy-boulder':[]};
 g.material(7);
 for(let y=0;y<=50;y++)for(let x=0;x<=84;x++){
   const type=FordMap.terrain(x,y,t),X=x*2-84,Z=y*2-50,h=sample(x,y);
   const bed=type==='bridge'&&Math.abs(Z)<3&&Math.abs(Math.abs(X)-30)<=6;
   const base=bed?(ravine?'cliff':'water'):type;
   const c=diffuse(paint[base],.965+.07*rand()+.046*Math.sin(x*.4+y*.5)+.025*Math.sin(y*.78));
   if(base==='water')g.material(6);
   if(!land.stamp(g,x,y,c)){
     for(const dx of [-.5,.5])for(const dz of [-.5,.5])ground(X+dx,Z+dz,1,dx!==dz,surface,c);
   }
   if(base==='water')g.material(7);
   if(type==='forest'&&rand()<.51||type==='plain'&&rand()<.028&&(x<5||x>79||y<4||y>46||x>17&&x<67)){
      const shape=rand(),key=shape<.5?'fir-tree':shape<.86?'cypress-tree':'japanese-black-pine-tree';
      const height=(key==='japanese-black-pine-tree'?2.2:3.3)+rand()*(key==='japanese-black-pine-tree'?1.0:2.5);
      grove[key].push([X,h-.11,Z,height,rand()*6.28]);
   }else if((type==='cliff'||type==='slope')&&rand()<.079){
      const buried=.24+rand()*.14;
      grove['mossy-boulder'].push([X,h-buried,Z,.72+rand()*1.13,rand()*6.28]);
   }
 }
 // An apron of the imported ground tile covers the gaps at the map edge.
 // Silhouettes and relief come from the actual mountain and cliff GLBs.
 const apron=()=>-.5;
 for(let z=-221;z<=221;z+=13){
   for(let x=-273;x<=273;x+=13){
     if(Math.abs(x)<78&&Math.abs(z)<45)continue;
     ground(x,z,13,false,apron,dry?'#ad7e55':'#748351');
   }
 }
 FordKingdom.highlands(g,s.map,t);
 fordShore(grove,t,s.seed);
 for(const [key,items] of Object.entries(grove))for(const args of items)FordKingdom.landscape(g,key,...args);
 for(const x of [-30,30])FordKingdom.landscape(g,'stone-arch-bridge',x,-2.075,0,4.375,0);
 for(const x of [-30,30])for(const z of [-36,36]){
   for(const offset of [-4.6,0,4.6])FordProps.place(g,industrial?'bridge_stone':'bridge_wood',x+offset,-.76,z,2.3);
 }
 if(s.mode==='lords')fordDeposits(g,s.resources||[],sample);
 const specs={base:6.8,camp:4.5,tower:6.2,mine:3.8,workshop:4.2};
 for(const b of s.buildings)if(b.hp>0){
   const x=b.x*2-84,z=b.y*2-50,y=sample(b.x,b.y)-.05,a=b.side?-.35:.35;
   if(industrial){
     const height=specs[b.kind];
     const name=({base:'factory_a',camp:'factory_h',tower:'chimney',workshop:'factory_a',mine:'factory_h'})[b.kind];
     g.scenery(x,y,z,height,height*.75,()=>FordProps.place(g,name,x,y,z,b.ready?height:height*.6,a));
   }else{
     placeKingdom(g,b,s.factions[b.side],x,y,z,a);
   }
 }
 if(industrial){
   for(const z of [-36,0,36])FordProps.place(g,'factory_a',4,0,z-4,4.2);
 }else{
   placeVillage(g,'Bell_Tower',3.9,0,-3.9,6.6);
   placeVillage(g,'House_3',8,0,-3,3.8,.15);
   placeVillage(g,'Mill',4,0,32,4.8,-.65);
   placeVillage(g,'House_1',4,0,-40,4.5);
 }
 const data=g.finish();
 data.surface=fordSurfaceWeights(t,dry);
 // Extend river or ravine material beneath the deck; leave both road ends.
 for(const centre of [27,57])for(let y=24;y<=26;y++)for(let dx=-3;dx<=3;dx++){
   const i=4*(y*128+centre+dx);
   data.surface[i]=0;
   data.surface[i+(ravine?2:3)]=Math.abs(dx)===3?144:255;
 }
 return data;
}

// Local simulation steps are 100 ms. Render between the last two known points
// rather than predicting the next one, especially on bridges and in LAN fog.
function fordMarchFrame(s,o,previous,fraction,now){
 const previousStep=previous&&s.tick-previous.tick;
 let track=previous;
 if(!previous||previousStep!==0){
   const dx=previous?(o.x-previous.x)*2:0,dz=previous?(o.y-previous.y)*2:0;
   const ds=Math.hypot(dx,dz);
   const near=previousStep>0&&previousStep<=4&&ds<=previousStep*.5;
   const moving=near&&ds>.004;
   const target=o.focus==null?null:s.units.find(q=>q.id===o.focus)||s.buildings.find(q=>q.id===o.focus);
   let closest=target;
   if(!closest&&o.engaged){
     let best=36;
     // s.units is the local visible set, never the host's hidden army.
     for(const v of s.units){
       if(v.side===o.side||v.hp<=0)continue;
       const d=(v.x-o.x)**2+(v.y-o.y)**2;
       if(d>1e-6&&d<=best){closest=v;best=d}
     }
   }
   if(!closest)closest=o.route?.[0]||(o.harvest?.phase==='gather'&&s.resources?.find(r=>r.id===o.harvest.target));
   const yaw=closest?Math.atan2(closest.x-o.x,closest.y-o.y):moving?Math.atan2(dx,dz):previous?.yaw??(o.side?-Math.PI/2:Math.PI/2);
   const angular=near?yaw-previous.yaw:0;
   const step=moving?ds/previousStep:0;
   track={tick:s.tick,x:o.x,y:o.y,yaw,turn:Math.atan2(Math.sin(angular),Math.cos(angular)),
     dx:moving?dx/previousStep:0,dz:moving?dz/previousStep:0,
     stride:(previous?.stride||0)+(moving?ds:0),step,now};
 }
 const lag=s.result?0:1-clamp(fraction==null?(now-track.now)/100:fraction,0,1);
 const walk=track.step>0||!!(o.route?.length&&!o.waiting&&!o.contactHold);
 return {track,x:o.x*2-84-track.dx*lag,z:o.y*2-50-track.dz*lag,
   yaw:track.yaw-track.turn*lag,walk,speed:track.step*10,stride:track.stride-track.step*lag};
}

// Resolve only visual overlap between long mounts at contact. The game state
// never moves here. Input uses the same displaced locations as the renderer.
function fordSeparateMounts(units){
 const riders=units.filter(u=>u.role===3&&!u.convoy);
 if(riders.length<2)return;
 const shapes=riders.map(u=>({u,x:u.x,z:u.z,fx:Math.sin(u.yaw),fz:Math.cos(u.yaw)}));
 for(let step=0;step<3;step++)for(let i=0;i<shapes.length-1;i++)for(let j=i+1;j<shapes.length;j++){
   const a=shapes[i],b=shapes[j];
   let dx=a.u.x-b.u.x,dz=a.u.z-b.u.z;
   if(Math.abs(dx)>3.1||Math.abs(dz)>3.1)continue;
   const d=Math.hypot(dx,dz);
   if(d<.0001){dx=a.fz;dz=-a.fx}else{dx/=d;dz/=d}
   const extent=q=>.53+.98*(dx*q.fx+dz*q.fz)**2;
   const overlap=extent(a)+extent(b)-d;
   if(overlap<=0)continue;
   const push=Math.min(.4,.49*overlap);
   a.u.x+=dx*push;a.u.z+=dz*push;b.u.x-=dx*push;b.u.z-=dz*push;
 }
 for(const q of shapes){
   const dx=q.u.x-q.x,dz=q.u.z-q.z,l=Math.hypot(dx,dz);
   if(l>1.1){q.u.x=q.x+1.1*dx/l;q.u.z=q.z+1.1*dz/l}
 }
}
function fordView(root){
 let field=root.querySelector('.fv-land'),actors=root.querySelector('.fv-actors'),scene,squad,fast=false,state=null;
 const ink=root.querySelector('.fv-ink'),ctx=ink.getContext('2d'),poses=[],face=new Map(),drawn=new Map();
 let cam,frameKey='',modelKey='',w,h,frameTime=0;
 let land=null;
 const at=(x,y,t=state.tick)=>(typeof fordStageHeight==='function'?fordStageHeight(x,y,t):FordMap.height(x,y,t))+(land?.offset(x,y)||0);
 const terrainModel=()=>{land=fordLand(state);return fordScene(state,fast,land)};
 try{
   const bg=field.getContext('webgl',{alpha:false,preserveDrawingBuffer:true,antialias:true});
   const fg=actors.getContext('webgl',{alpha:true,premultipliedAlpha:false,preserveDrawingBuffer:true,antialias:true});
   if(!bg||!fg)throw Error('Software rendering');
   const depth=fg.createShader?fordActorDepth(fg):null;
   scene=hardwareRenderer(field,bg,terrainModel,depth);squad=squadGL(actors,fg);fast=true;
 }catch(e){
   for(const el of [field,actors])el.replaceWith(el.cloneNode(false));
   field=root.querySelector('.fv-land');actors=root.querySelector('.fv-actors');
   scene=softwareRenderer(field,terrainModel);squad=squadCPU(actors);
 }
 function project(o,lift=0){
   // Waypoints, buildings and trade carts can share a numeric ID with a unit.
   const actor=o.role&&drawn.get(o.id);
   const x=(actor?actor.x:o.x*2-84)-cam.eye[0],y=(actor?actor.floor:at(o.x,o.y))+lift-cam.eye[1],
         z=(actor?actor.z:o.y*2-50)-cam.eye[2];
   const dot=v=>v[0]*x+v[1]*y+v[2]*z,d=dot(cam.forward),k=h*cam.focal/d;
   return {x:w*.5+dot(cam.right)*k,y:h*.5-dot(cam.up)*k,d,k};
 }
 function pick(x,y,atCamera){
   const camera=atCamera?cameraFrame(atCamera,w/h):cam;
   return pickSurface(x,y,camera);
 }
 function pickSurface(x,y,cam){
   if(!cam)return null;
   const a=(x-w/2)/(h*cam.focal),b=(h/2-y)/(h*cam.focal);
   const r=cam.forward.map((v,i)=>v+cam.right[i]*a+cam.up[i]*b);
   if(r[1]>-.01)return null;
   // Traverse the actual terrain in front-to-back order, including sloping banks.
   const first=Math.max(0,(cam.eye[1]-6)/-r[1]),last=(cam.eye[1]+1)/-r[1];
   for(let t=first;t<last;t+=.18){
     const u=(cam.eye[0]+t*r[0])/2+42,v=(cam.eye[2]+t*r[2])/2+25;
     if(u>=0&&v>=0&&u<=84&&v<=50&&cam.eye[1]+t*r[1]<=at(u,v)+.06)return {x:u,y:v};
   }
   return null;
 }
 let session,unitTime,previousTick=-1;
 function draw(s,camera,now,fraction=0,identity=null){
   if(session!==identity||s.tick<previousTick){
     session=identity;face.clear();poses.length=0;frameTime=-Infinity;
     unitTime=typeof FordImported!=='undefined'?FordImported.animationClock():null;
   }
   previousTick=s.tick;
   state=s;
   w=ink.clientWidth;h=ink.clientHeight;if(!w||!h)return;
   const ratio=w/h,dpr=Math.min(window.devicePixelRatio||1,2);
   const lords=s.mode==='lords';
   const nodes=lords?(s.resources||[]).filter(r=>r.left>0).map(r=>[r.kind,r.x,r.y].join(',')).join('.'):'';
   const key=[s.map,s.era,s.seed,s.tick>=3600,nodes,s.factions?.join(','),s.buildings.filter(b=>b.hp>0).map(b=>[b.id,b.side,b.kind,b.ready,b.x,b.y].join(',')).join('.')].join('/');
   if(key!==modelKey){modelKey=key;frameKey='';scene.setStyle(key)}
   cam=cameraFrame(camera,ratio);
   const fk=[w,h,dpr,scene.revision||0,...Object.values(camera)].join(',');
   const fogChanged=scene.setFog?.(s.visibility||null);
   const cameraMoved=frameKey!==fk||fogChanged;
   if(cameraMoved){
     for(const canvas of [ink,field,actors]){
       const scale=canvas===ink?dpr:Math.min(dpr,(fast?1550:720)/w);
       if(canvas.width!==Math.round(w*scale)||canvas.height!==Math.round(h*scale)){
         canvas.width=Math.round(w*scale);canvas.height=Math.round(h*scale);
       }
     }
     ctx.setTransform(dpr,0,0,dpr,0,0);scene.draw(cam,0);frameKey=fk;
   }
   if(cameraMoved||now-frameTime>(fast?30:125)){
     const units=[],clock=unitTime?unitTime(s.tick,s.result?0:fraction,now):s.tick*.1;
     for(const o of s.units){
       const asset=typeof FordImported!=='undefined'?FordImported.pick(s,o,fast&&cam.span<25):null;
       if(!asset)continue;
       const motion=fordMarchFrame(s,o,face.get(o.id),fraction,now);
       const {yaw,walk,speed,stride}=motion;
       face.set(o.id,motion.track);
       const role=o.role==='cavalry'?3:o.role==='bow'?4:o.role==='cart'?7:o.base==='pike'?5:o.role==='scout'?1:0;
       const livery=!lords?'':o.side===2?'wild':o.base==='builder'?'worker':
         o.role==='scout'||o.role==='bow'?o.role:'';
       // Every controllable figure owns its own path, health and command ID at
       // every zoom level. A rider and mount together form a single figure.
       units.push({asset,id:o.id,x:motion.x,z:motion.z,east:o.side===1,role,livery,
          eastern:/^(长原|雾港|临川)/.test(s.factions?.[o.side]||''),
          working:!!(o.harvest?.phase==='gather'||o.buildSite&&!o.route?.length),
          yaw,fall:0,walk,era:s.era,speed,stride,ready:o.engaged?1:.1,hurt:clamp(1-(s.tick-o.lastHit)/4,0,1)||0});
     }
     // The caravan uses the original horse rig in both eras. Its animation
     // palettes never share a unit's slot, even when their game IDs coincide.
     if(s.mode==='trade'&&s.trade?.carts.length&&typeof FordImported!=='undefined'&&
        FordImported.pick(s,{role:'cavalry'})==='horse'){
       const pair=cam.span<(fast?84:36);
       for(const cart of s.trade.carts){
         const east=cart.owner===1,dir=east?1:-1;
         for(let i=0;i<(pair?2:1);i++){
           const offset=pair?(i?1:-1):0;
           const x=cart.x+offset*.19*dir,y=cart.y+offset*.36;
           units.push({asset:'horse',convoy:true,id:10000+cart.id*2+i,role:3,east,
             x:x*2-84,z:y*2-50,floor:at(x,y),yaw:dir*Math.PI/2,fall:0,
             walk:!!cart.moving,ready:0,hurt:0});
         }
       }
     }
     fordSeparateMounts(units);
     drawn.clear();
     for(const u of units)if(!u.convoy){
       u.floor=at(clamp(42+u.x/2,0,84),clamp(25+u.z/2,0,50));
       drawn.set(u.id,u);
     }
     const parts=actorFrame(cam,{units},clock,poses,fast);
     squad.render(cam,parts,scene.drawDepth&&parts.length?()=>scene.drawDepth(cam):null);frameTime=now;
   }
   ctx.clearRect(0,0,w,h);
   return {ctx,w,h,project};
 }
 return {draw,pick,ink,fast,get revision(){return scene.revision||0}};
}

