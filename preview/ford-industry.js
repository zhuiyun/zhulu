// Use the meshes, weights and motion tracks authored in the GLBs. The cavalry
// seat constraint and upper-body masks only adjust the imported joint palettes.
const FordImported=(()=>{
 const files=typeof FordUnitAssets==='undefined'?{}:FordUnitAssets;
 const rigs=new Map();
 const identity=[0,0,0,1],zero=[0,0,0],one=[1,1,1];
 function multiply(out,a,b){
   for(let i=0;i<16;i+=4){
     const x=b[i],y=b[i+1],z=b[i+2],w=b[i+3];
     for(let j=0;j<4;j++)out[i+j]=a[j]*x+a[j+4]*y+a[j+8]*z+a[j+12]*w;
   }
 }
 function local(out,t,q,s){
   const [x,y,z,w]=q,k=2/(x*x+y*y+z*z+w*w||1);
   out[0]=s[0]*(1-k*(y*y+z*z)); out[1]=s[0]*k*(x*y+w*z);     out[2]=s[0]*k*(x*z-w*y);
   out[4]=s[1]*k*(x*y-w*z);     out[5]=s[1]*(1-k*(x*x+z*z)); out[6]=s[1]*k*(y*z+w*x);
   out[8]=s[2]*k*(x*z+w*y);     out[9]=s[2]*k*(y*z-w*x);     out[10]=s[2]*(1-k*(x*x+y*y));
   out[12]=t[0];out[13]=t[1];out[14]=t[2];out[15]=1;
 }
 function open(data){
   const bytes=Uint8Array.from(atob(data),c=>c.charCodeAt(0)),dv=new DataView(bytes.buffer);
   const length=dv.getUint32(12,true),offset=length+28;
   if(dv.getUint32(0,true)!==0x46546c67||dv.getUint32(4,true)!==2||
      dv.getUint32(8,true)!==bytes.length||dv.getUint32(16,true)!==0x4e4f534a||
      dv.getUint32(offset-4,true)!==0x004e4942)throw Error('角色 GLB 文件头异常');
   const doc=JSON.parse(new TextDecoder().decode(bytes.subarray(20,20+length)));
   const arrays=new Map();
   function accessor(id){
     if(arrays.has(id))return arrays.get(id);
     const a=doc.accessors[id],v=doc.bufferViews[a.bufferView];
     const type=({5121:Uint8Array,5123:Uint16Array,5125:Uint32Array,5126:Float32Array})[a.componentType];
     const width=({VEC2:2,VEC3:3,VEC4:4,MAT4:16,SCALAR:1})[a.type];
     if(!type||!width||a.sparse||a.normalized)throw Error('暂不支持此角色数据格式');
     if(a.bufferView==null)return new type(width*a.count);
     if(v.buffer!==0)throw Error('角色依赖外部文件');
     const stride=v.byteStride?v.byteStride/type.BYTES_PER_ELEMENT:width;
     const size=(a.count-1)*stride+width;
     if(stride<width||size*type.BYTES_PER_ELEMENT+(a.byteOffset||0)>v.byteLength)throw Error('角色数据越界');
     const src=new type(bytes.buffer,offset+(v.byteOffset||0)+(a.byteOffset||0),size);
     const result=stride===width?src:new type(width*a.count);
     if(src!==result)for(let i=0;i<a.count;i++)for(let j=0;j<width;j++)result[i*width+j]=src[i*stride+j];
     arrays.set(id,result);
     return result;
   }
   // Prepared recruits each use one offline colour atlas. Never resolve a
   // URI from the document. An absent atlas leaves the vertex colours intact.
   function texture(index){
     const image=doc.images?.[index],view=doc.bufferViews[image?.bufferView];
     const start=offset+(view?.byteOffset||0);
     return view&&['image/jpeg','image/png'].includes(image.mimeType)?
       {mime:image.mimeType,bytes:bytes.subarray(start,start+view.byteLength)}:null;
   }
   return {doc,accessor,atlas:texture(0),normalAtlas:texture(1)};
 }
 // The whole hierarchy participates, including non-deforming parent bones.
 // Only joints with a positive source weight occupy a GPU uniform slot.
 function readRig(data,key){
   const {doc,accessor,atlas,normalAtlas}=open(data),skin=doc.skins[0],bind=accessor(skin.inverseBindMatrices);
   const slots=new Map(),parts=[];
   let size=0;
   for(const node of doc.nodes){
     if(node.skin==null||node.mesh==null)continue;
     // The four original industrial outfit skins share exactly one bind pose.
     const other=doc.skins[node.skin];
     if(other.joints.some((id,i)=>skin.joints[i]!==id)||
        accessor(other.inverseBindMatrices).some((v,i)=>v!==bind[i]))throw Error('不兼容的角色绑定');
     for(const p of doc.meshes[node.mesh].primitives){
       if(p.mode!=null&&p.mode!==4)throw Error('角色不是三角网格');
       const a=p.attributes,ids=accessor(p.indices),joints=accessor(a.JOINTS_0),weights=accessor(a.WEIGHTS_0);
       for(let i=0;i<joints.length;i++)if(weights[i]>0&&!slots.has(joints[i]))slots.set(joints[i],slots.size);
       const material=doc.materials?.[p.material]?.name,positions=accessor(a.POSITION);
       const normals=accessor(a.NORMAL);
       const soften=key==='horse'||key==='industrial'||(key!=='warhorse'&&['Main','Badge'].includes(material));
       parts.push({ids,joints,weights,positions,normals:soften?softenSeams(positions,normals):normals,
         colors:a.COLOR_0==null?null:accessor(a.COLOR_0),
         coat:key==='warhorse'&&a.COLOR_1!=null?accessor(a.COLOR_1):null,
         uv:atlas&&a.TEXCOORD_0!=null?accessor(a.TEXCOORD_0):null,
         pbr:doc.materials?.[p.material]?.pbrMetallicRoughness,material});
       size+=ids.length;
     }
   }
   if(!size||!slots.size||slots.size>64)throw Error('角色骨架与渲染器不兼容');
   const palette=[...slots.keys()].map(j=>({node:skin.joints[j],bind:bind.subarray(j*16,j*16+16)}));
   const nodes=doc.nodes.map(n=>({
     t:[...(n.translation||zero)],q:[...(n.rotation||identity)],s:[...(n.scale||one)],
     local:new Float32Array(16),world:new Float32Array(16)
   }));
   const order=[];
   function visit(id,parent){
     const n=nodes[id];n.parent=parent;order.push(n);
     for(const child of doc.nodes[id].children||[])visit(child,n);
   }
   for(const root of doc.scenes[doc.scene||0].nodes)visit(root,null);
   const clips=new Map();
   for(const anim of doc.animations){
     const name=anim.name.split('|').pop();
     if(!['Idle','Run','Walking','Run_swordAttack','Walk','Trot','Gallop','Idle_HitReact_Left','Idle_Gun_Shoot','Gather','Alert'].includes(name)||clips.has(name))continue;
     let start=Infinity,end=-Infinity;
     const tracks=anim.channels.map(ch=>{
       const s=anim.samplers[ch.sampler],times=accessor(s.input),values=accessor(s.output);
       const dest=nodes[ch.target.node][{translation:'t',rotation:'q',scale:'s'}[ch.target.path]];
       if(!dest||s.interpolation&&!['LINEAR','STEP'].includes(s.interpolation))throw Error('暂不支持此动画轨道');
       start=Math.min(start,times[0]);end=Math.max(end,times[times.length-1]);
       return {times,values,dest,step:s.interpolation==='STEP'};
     });
     clips.set(name,{start,duration:end-start,tracks,frames:[]});
   }
   if(!clips.has('Idle'))throw Error('角色缺少待机动作');
   function evaluate(clip,time){
     for(const {times,values,dest,step} of clip.tracks){
       let a=0,b=times.length-1;
       while(a+1<b){const mid=(a+b)>>1;if(time<times[mid])b=mid;else a=mid}
       const t=step?Number(time>=times[b]):Math.min(1,Math.max(0,(time-times[a])/(times[b]-times[a]||1)));
       const n=dest.length;
       a*=n;b*=n;
       let left=1-t,right=t;
       if(n===4){
         let dot=0;for(let i=0;i<4;i++)dot+=values[a+i]*values[b+i];
         if(Math.abs(dot)<.9995){
           const angle=Math.acos(Math.abs(dot)),den=Math.sin(angle);
           left=Math.sin(left*angle)/den;right=Math.sin(t*angle)/den;
         }
         if(dot<0)right=-right;
       }
       for(let i=0;i<n;i++)dest[i]=values[a+i]*left+values[b+i]*right;
     }
     for(const n of order){
       local(n.local,n.t,n.q,n.s);
       if(n.parent)multiply(n.world,n.parent.world,n.local);
       else n.world.set(n.local);
     }
     const matrices=new Float32Array(palette.length*16);
     palette.forEach(({node,bind},i)=>multiply(matrices.subarray(i*16,i*16+16),nodes[node].world,bind));
     return matrices;
   }
   function sample(name,time){
     const clip=clips.get(name)||clips.get('Idle'),total=Math.max(1,Math.round(clip.duration*24));
     const frame=Math.floor(time*24)%total;
     return clip.frames[frame]??(clip.frames[frame]=evaluate(clip,clip.start+clip.duration*frame/total));
   }
   const joints=Object.create(null);
   palette.forEach((p,i)=>joints[doc.nodes[p.node].name]=i);
   // Keep the author's bone ancestry, including thumb chains parented to
   // the opposite-named forearm. Some source joints carry no skin weights.
   function branch(name){
     const joint=palette[joints[name]],indices=[];
     if(!joint)return indices;
     const root=nodes[joint.node];
     palette.forEach(({node},i)=>{
       for(let n=nodes[node];n;n=n.parent)if(n===root){indices.push(i);break}
     });
     return indices;
   }
   function pivot(name){
     const m=palette[joints[name]].bind;
     // Invert the scaled orthogonal columns of the inverse bind matrix.
     return [0,4,8].map(k=>-(m[k]*m[12]+m[k+1]*m[13]+m[k+2]*m[14])/
       (m[k]*m[k]+m[k+1]*m[k+1]+m[k+2]*m[k+2]));
   }
   return {size,parts,slots,sample,head:joints.Head??-1,joints,branch,pivot,atlas,normalAtlas};
 }
 // Reconcile split normals on the low-detail figures only. Vertices must
 // share a position, material and a narrow cone of normal directions. Do
 // not weld the mesh or alter UVs, skin weights, or the artist's hard edges.
 function softenSeams(positions,normals){
   const groups=new Map(),result=normals.slice();
   for(let i=0;i<positions.length;i+=3){
     const key=positions[i]+','+positions[i+1]+','+positions[i+2];
     if(!groups.has(key))groups.set(key,[]);
     groups.get(key).push(i);
   }
   for(const group of groups.values()){
     if(group.length<2)continue;
     for(const i of group){
       let x=0,y=0,z=0;
       for(const j of group){
         const dot=normals[i]*normals[j]+normals[i+1]*normals[j+1]+normals[i+2]*normals[j+2];
         if(dot<.53)continue;
         x+=normals[j]*dot;y+=normals[j+1]*dot;z+=normals[j+2]*dot;
       }
       const length=Math.hypot(x,y,z);
       if(length>0){result[i]=x/length;result[i+1]=y/length;result[i+2]=z/length}
     }
   }
   return result;
 }
 function helmet(data){
   const {doc,accessor}=open(data),p=doc.meshes[0].primitives[0],ids=accessor(p.indices);
   return {size:ids.length,slots:new Map([[0,0]]),parts:[{
     ids,positions:accessor(p.attributes.POSITION),normals:accessor(p.attributes.NORMAL),material:'Grey'
   }]};
 }
 function carriage(data){
   const {doc,accessor,atlas}=open(data),parts=[];
   let size=0,low=Infinity;
   for(const p of doc.meshes[0].primitives){
     const a=p.attributes,ids=accessor(p.indices),positions=accessor(a.POSITION);
     const colors=a.COLOR_0==null?null:accessor(a.COLOR_0);
     if(colors&&colors.length!==positions.length)throw Error('器械顶点色通道格式不匹配');
     for(let j=1;j<positions.length;j+=3)low=Math.min(low,positions[j]);
     const uv=atlas&&a.TEXCOORD_0!=null?accessor(a.TEXCOORD_0):null;
     parts.push({ids,positions,colors,uv,normals:accessor(a.NORMAL),material:'Main'});
     size+=ids.length;
   }
   return {size,slots:new Map([[0,0]]),parts,low,atlas};
 }
 const rigid=key=>key==='trebuchet';
 function get(key){
   if(!rigs.has(key)){
     try{rigs.set(key,files[key]?(key==='helmet'?helmet:rigid(key)?carriage:readRig)(files[key],key):null)}
     catch(error){console.warn('无法读取角色',key,error.message);rigs.set(key,null)}
   }
   return rigs.get(key);
 }
 const armoured=key=>key==='plate'||key==='lamellar';
 function armour(eastern){
   const key=eastern?'lamellar':'plate';
   return get(key)?key:null;
 }
 function pick(s,o,close=false){
   if(close&&s?.era==='kingdom'&&o?.base==='guard'&&o.side!==2){
     const key=armour(/^(长原|雾港|临川)/.test(s.factions?.[o.side]||''));
     if(key)return key;
   }
   if(s?.era==='kingdom'&&o?.base==='breaker'&&get('trebuchet'))return 'trebuchet';
   if(s?.era==='kingdom'&&o?.base==='pike'&&get('pikeman'))return 'pikeman';
   if(s?.era==='kingdom'&&o?.base==='bow'&&get('bowman'))return 'bowman';
   if(o?.role==='cavalry'&&get('horse'))return 'horse';
   if(s?.mode==='lords'&&o?.base==='builder'){
     if(get('worker'))return 'worker';
     if(get('knight'))return 'knight';
   }
   if(s?.era==='industry'&&get('industrial'))return 'industrial';
   if(o?.role==='builder'&&get('worker'))return 'worker';
   if(s&&get('guard'))return 'guard';
   return get('knight')?'knight':null;
 }
 const bare=u=>u.livery==='worker';
 // The variants are material substitutions. Meshes and skin weights are shared
 // with the original actors, including the separately authored helmet.
 const liveries={
   worker:{Armor:[[.47,.49,.38],[.58,.45,.31]],Boots:[.32,.21,.14]},
   wild:{Armor:[[.65,.39,.15],[.65,.39,.15]],Grey:[.47,.31,.18]},
   scout:{Armor:[[.28,.44,.47],[.55,.26,.2]],Grey:[.54,.46,.34]},
   bow:{Armor:[[.15,.44,.47],[.53,.29,.38]],Boots:[.42,.27,.17]}
 };
 function mesh(u,hardware=false){
   const {parts,size,slots,atlas,normalAtlas}=get(u.asset),data=new Float32Array(size*9);
   if(atlas&&parts.every(p=>p.uv)){
     data.atlas=atlas;
     data.uv=new Float32Array(size*2);
     data.dye=new Float32Array(size);
     if(u.asset==='warhorse'||armoured(u.asset)){
       data.normalAtlas=normalAtlas;
       data.pbr=new Float32Array(size*2);
     }
   }
   const visor=u.asset==='knight'&&!bare(u)&&!!get('helmet');
   data.skin=new Float32Array(size*8);
   const colors={Armor:u.east?[.56,.25,.17]:[.24,.39,.56],Skin:[.77,.565,.426],Boots:[.27,.18,.13],
     Grey:u.east?[.43,.427,.492]:[.36,.421,.498],
     Main:u.east?[.49,.274,.162]:[.313,.251,.213],Main_Dark:[.267,.146,.094],Main_Light:[.587,.359,.204],
     Hair:[.134,.106,.096],Muzzle:[.209,.153,.125],Hooves:[.269,.252,.209],
     Eye_Black:[.038,.035,.031],Eye_White:[.673,.646,.61],
     Swat:u.east?[.462,.343,.216]:[.245,.322,.348],Swat_Black:[.123,.145,.162],Visor:[.255,.323,.437]};
   // Match the dapple-grey close-up coat when zooming back to the light rig.
   if(u.asset==='horse'&&files.warhorse)Object.assign(colors,{
     Main:[.667,.639,.619],Main_Dark:[.494,.474,.457],Main_Light:[.775,.741,.715],
     Hair:[.156,.143,.131],Muzzle:[.182,.165,.158],Hooves:[.225,.218,.207]
   });
   const livery=liveries[u.livery];
   if(livery){
     Object.assign(colors,livery);
     colors.Armor=colors.Swat=livery.Armor[Number(!!u.east)];
   }
   let vertex=0;
   for(const p of parts){
     const tint=colors[p.material]||[.45,.45,.45];
     // Apply team colour only to the outfit, leaving face, hair, boots and
     // all supplied props untouched. Same multipliers in the GPU shader.
     const coat=hardware&&data.uv&&p.coat;
     const dye=data.uv&&/_armor/.test(p.material)?(u.livery==='wild'?2:u.east?1:-1):0;
     const heavy=u.asset==='guard';
     const team=dye===2?[1.44,1.12,.56]:dye>0?(heavy?[.95,.63,.58]:[1.18,.76,.72]):
       dye<0?(heavy?[.54,.72,.94]:[.65,1.03,1.5]):one;
     for(const idx of p.ids){
       const off=vertex*9;
       // Local occlusion under the imported visor, in the original bind space.
       // Hands share the face material but sit below the visor in the bind pose.
       const shade=visor&&p.material==='Skin'?
         1-.81*Math.min(1,Math.max(0,(p.positions[idx*3+1]-4.12)*1.88)):1;
       for(let j=0;j<3;j++){
         data[off+j]=p.positions[idx*3+j];data[off+3+j]=p.normals[idx*3+j];
         data[off+6+j]=coat?coat[idx*3+j]:p.colors?p.colors[idx*3+j]*team[j]:tint[j]*shade;
       }
       if(data.uv){
         data.uv[vertex*2]=p.uv[idx*2];data.uv[vertex*2+1]=p.uv[idx*2+1];
         if(data.pbr){
           data.pbr[vertex*2]=p.pbr?.metallicFactor??1;
           data.pbr[vertex*2+1]=p.pbr?.roughnessFactor??1;
         }
         const cloth=u.asset==='warhorse'&&['Caparison','Cloth_Red'].includes(p.material)||
            armoured(u.asset)&&['Plume_Red','Lamellar_Red','Lacquer_Red'].includes(p.material);
         data.dye[vertex]=cloth?(u.east?5:6):coat?4:heavy&&Math.abs(dye)===1?dye*3:dye;
       }
       if(!p.joints)data.skin[vertex*8+4]=1;
       else for(let j=0;j<4;j++){
         data.skin[vertex*8+j]=slots.get(p.joints[idx*4+j])||0;
         data.skin[vertex*8+j+4]=p.weights[idx*4+j];
       }
       vertex++;
     }
   }
   return data;
 }
 function place(u,bones,m,scale,lift=0){
   const heading=u.asset==='pikeman'?u.yaw+Math.PI:u.yaw;
   const s=Math.sin(heading)*scale,c=Math.cos(heading)*scale;
   for(let i=0;i<m.length;i+=4){
     const w=m[i+3];
     bones[i]=c*m[i]+s*m[i+2]+w*u.x;bones[i+1]=scale*m[i+1]+w*lift;
     bones[i+2]=c*m[i+2]-s*m[i]+w*u.z;bones[i+3]=w;
   }
 }
 const point=(m,i,p)=>[0,1,2].map(j=>m[16*i+j]*p[0]+m[16*i+4+j]*p[1]+m[16*i+8+j]*p[2]+m[16*i+12+j]);
 const scales={horse:.466,warhorse:1,plate:1,lamellar:1,industrial:1,pikeman:1.55,worker:.43,bowman:.43,guard:.43,knight:1.82/5.597057};
 const scaleOf=key=>scales[key];
 const staticFrame=[1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1];
 // The old guard's rig has a large helmet and short legs. Adjust the joint
 // proportions on the existing skin, with the feet and total height fixed.
 function fitGuard(rig,m){
   if(!rig.fit){
     const lower=new Set(['UpperLeg','LowerLeg','Foot'].flatMap(key=>['.L','.R'].map(s=>rig.joints[key+s])));
     const parts=['Head','LowerArm.L','LowerArm.R','Palm.L','Palm.R'].map(name=>({
       indices:rig.branch(name),pivot:rig.pivot(name),joint:rig.joints[name],
       factor:name==='Head'?.596:name.startsWith('Palm')?.74:.83
     }));
     rig.fit={lower,parts};
   }
   const {lower,parts}=rig.fit;
   for(let i=0;i<m.length;i+=16){
     if(lower.has(i/16)){
       for(let j=1;j<16;j+=4)m[i+j]*=1.334;
     }else m[i+13]+=.194;
   }
   for(const {indices,pivot,joint,factor} of parts){
     const p=point(m,joint,pivot);
     for(const id of indices){
       const k=id*16;
       for(let j=0;j<3;j++){
         m[k+j]*=factor;m[k+4+j]*=factor;m[k+8+j]*=factor;
         m[k+12+j]=p[j]+(m[k+12+j]-p[j])*factor;
       }
     }
   }
 }
 function pose(u,clock,bones){
   const rig=get(u.asset);
   if(rigid(u.asset))return place(u,bones,staticFrame,1.75,-1.75*rig.low);
   const horse=u.asset==='horse',industrial=u.asset==='industrial',pike=u.asset==='pikeman';
   const attack=u.ready>.5;
   if(armoured(u.asset)){
     const run=u.speed>2.9,clip=u.walk?(run?'Run':'Walk'):'Idle';
     const phase=u.walk&&Number.isFinite(u.stride)?u.stride/(run?3.9:1.48):clock;
     const frame=rig.sample(clip,phase+u.id*.137);
     if(!attack)return place(u,bones,frame,1);
     const m=rig.action??(rig.action=new Float32Array(frame.length));
     m.set(frame);
     transferArms(rig,m,clock+u.id*.137);
     return place(u,bones,m,1);
   }
   if(u.asset==='warhorse'){
     // Measured contact speeds of the original heel tracks. Trot is the
     // standard marching gait, with a slower walk in difficult terrain.
     const speed=u.speed??2.8;
     const clip=!u.walk?'Idle':speed<1.86?'Walk':speed>4.6?'Gallop':'Trot';
     const rate=clip==='Trot'?2.84:clip==='Walk'?1.09:7.97;
     const t=u.walk&&Number.isFinite(u.stride)?u.stride/rate:clock;
     return place(u,bones,rig.sample(clip,t+u.id*.137),scaleOf(u.asset));
   }
   if(u.asset==='worker'||u.asset==='bowman'||u.asset==='guard'){
     const clip=u.walk?'Run':attack?'Run_swordAttack':u.working?'Gather':u.asset==='worker'?'Idle':'Alert';
     const t=u.walk?(Number.isFinite(u.stride)?u.stride/3.1:clock*.65):clock*(attack?.41:1);
     return place(u,bones,rig.sample(clip,t+u.id*.137),scaleOf(u.asset));
   }
   const run=u.speed!=null?u.speed>2.32:u.role===1||u.role===3;
   const clip=horse?(u.walk?(u.convoy||!run?'Walk':'Gallop'):u.hurt>.45?'Idle_HitReact_Left':'Idle'):
     u.walk?(run?'Run':industrial?'Walk':'Walking'):industrial&&attack?'Idle_Gun_Shoot':'Idle';
   // Metres per second during the contact segment of each source motion.
   // Sample by actual path length so slowdown on a slope also slows the feet.
   const rate=horse?(clip==='Gallop'?5.55:1.24):industrial?(run?3.15:1.39):pike?2.15:run?4.15:1.03;
   const phase=u.walk&&Number.isFinite(u.stride)?u.stride/rate:clock;
   const time=clock+u.id*.137;
   const m=rig.sample(clip,phase+u.id*.137);
   place(u,bones,m,scaleOf(u.asset));
   if((u.asset==='knight'||pike)&&attack){
     // Keep foot contacts from Idle/Walking. The source combat action also
     // contains a full sprint, which must not play while holding position.
     const waist=pike?'lower_chest':'Abdomen';
     const ids=rig.upper??(rig.upper=rig.branch(waist));
     const pivot=rig.waist??(rig.waist=rig.pivot(waist));
     const anchor=point(bones,rig.joints[waist],pivot);
     const action=rig.action??(rig.action=new Float32Array(bones.length));
     place(u,action,rig.sample('Run_swordAttack',time*(.76+.03*(u.id%5))),scaleOf(u.asset));
     const from=point(action,rig.joints[waist],pivot);
     for(const slot of ids){
       const i=slot*16;
       for(let j=0;j<16;j++)bones[i+j]=action[i+j];
       for(let j=0;j<3;j++)bones[i+12+j]+=anchor[j]-from[j];
     }
   }
   if(u.asset==='knight')fitGuard(rig,bones);
 }
 // Retarget limb directions without scaling the bones or changing their weights.
 function chains(rig,m){
   const anchor=name=>point(m,rig.joints[name],rig.pivot(name));
   const sub=(a,b)=>a.map((v,i)=>v-b[i]);
   const unit=v=>v.map(k=>k/Math.hypot(...v));
   function turn(indices,original,target,from,to){
     const p=unit(original),q=unit(target);
     const rotation=[p[1]*q[2]-p[2]*q[1],p[2]*q[0]-p[0]*q[2],p[0]*q[1]-p[1]*q[0],
       1+p[0]*q[0]+p[1]*q[1]+p[2]*q[2]];
     const r=new Float32Array(16),temp=new Float32Array(16);
     if(rotation[3]<1e-6)rotation.splice(0,4,...(Math.abs(p[0])<.8?[0,p[2],-p[1]]:[-p[2],0,p[0]]),0);
     local(r,zero,rotation,one);
     for(let k=0;k<3;k++)r[k+12]=to[k]-r[k]*from[0]-r[k+4]*from[1]-r[k+8]*from[2];
     for(const i of indices){
       multiply(temp,r,m.subarray(i*16,i*16+16));
       m.set(temp,i*16);
     }
   }
   function limb(top,mid,end,a,b,leg){
     const root=anchor(top),elbow=anchor(mid);
     const tip=end?anchor(end):point(m,rig.joints[mid],[rig.pivot(mid)[0],0,0]);
     const upper=sub(elbow,root),lower=sub(tip,elbow);
     const next=root.map((v,i)=>v+unit(a)[i]*Math.hypot(...upper));
     turn([rig.joints[top]],upper,a,root,root);
     turn(rig.branch(mid),lower,b,elbow,next);
     if(leg&&end&&!rig.branch(mid).includes(rig.joints[end])){
       // Older rigs place Foot on an independent IK chain.
       const i=rig.joints[end]*16;
       for(let j=0;j<3;j++)m[i+12+j]+=next[j]+unit(b)[j]*Math.hypot(...lower)-tip[j];
     }
   }
   return {anchor,sub,turn,limb};
 }
 // The new rigs ship with locomotion only. Reuse the existing authored
 // upper-body clip, keeping each rig's own arm lengths and foot contacts.
 function transferArms(rig,m,time){
   const source=get('guard');if(!source)return;
   const clip=source.sample('Run_swordAttack',time*.41);
   const {anchor,sub}=chains(source,clip),{limb}=chains(rig,m);
   for(const suffix of ['L','R']){
     const shoulder=anchor('arm_upper_'+suffix),elbow=anchor('arm_lower_'+suffix);
     limb('UpperArm_'+suffix,'LowerArm_'+suffix,'Hand_'+suffix,
       sub(elbow,shoulder),sub(anchor('palm_'+suffix),elbow),false);
   }
 }
 function seat(rig,key,saddled){
   const pike=key==='pikeman';
   const frame=rig.sample(pike?'Run':'Idle',0),m=new Float32Array(frame.length);
   place({x:0,z:0,yaw:0,asset:key},m,frame,scaleOf(key));
   if(key==='knight')fitGuard(rig,m);
   const {anchor,turn,limb}=chains(rig,m);
   const industrial=key==='industrial',guard=key==='guard',detailed=armoured(key);
   const thigh=guard?'leg_upper_':pike?'thigh.':detailed?'UpperLeg_':'UpperLeg.';
   const left=anchor(thigh+'L'),right=anchor(thigh+'R'),seat=left.map((v,i)=>(v+right[i])*.5);
   for(const s of [-1,1]){
     const suffix=s===1?'L':'R',side='.'+suffix;
     limb(thigh+suffix,(guard?'leg_lower_':pike?'lowerleg.':detailed?'LowerLeg_':'LowerLeg.')+suffix,
        pike?null:(guard?'foot_':detailed?'Foot_':'Foot.')+suffix,
        saddled?[s*.284,-.342,.15]:[s*.215,-.16,.216],
        saddled?[s*.021,-.439,-.14]:[s*.02,-.31,-.074],true);
     if(saddled&&guard){
       // Align the boot's ball with the silver stirrup. The guard's default
       // stance has the toes turned out, so rotate the entire foot at the ankle.
       const foot='foot_'+suffix,origin=anchor(foot),angle=-s*.39;
       turn(rig.branch(foot),[0,0,1],[Math.sin(angle),0,Math.cos(angle)],origin,origin);
     }
     if(detailed)limb('UpperArm_'+suffix,'LowerArm_'+suffix,'Hand_'+suffix,
        [s*.068,-.27,.135],[-s*.145,-.044,.23],false);
     else if(!pike&&!guard)limb('UpperArm'+side,'LowerArm'+side,(industrial?'Wrist':'Palm')+side,
        [s*.035,-.28,industrial?.125:.055],[-s*.13,.012,.334],false);
   }
   for(let i=0;i<m.length;i+=16)for(let j=0;j<3;j++)m[i+12+j]-=seat[j];
   return m;
 }
 // Clear the mounted guard's knees without bending rigid accessories.
 // Rotate each complete arm chain around its animated shoulder joint.
 function ridingArms(rig,m,attack){
   const arms=rig.arms??(rig.arms=['arm_upper_L','arm_upper_R'].map(name=>({
     index:rig.joints[name],pivot:rig.pivot(name),ids:rig.branch(name)
   })));
   for(const arm of arms){
     const angle=arm===arms[0]?.58:attack?-.10:-.34;
     const c=Math.cos(angle),s=Math.sin(angle),[cx,cy]=point(m,arm.index,arm.pivot);
     for(const id of arm.ids)for(let k=id*16;k<id*16+16;k+=4){
       const x=m[k]-cx*m[k+3],y=m[k+1]-cy*m[k+3];
       m[k]=cx*m[k+3]+x*c-y*s;m[k+1]=cy*m[k+3]+x*s+y*c;
     }
   }
 }
 function warhorse(){
   const rig=get('warhorse');
   return !!rig&&['Spine','Chest','Hips'].every(name=>Number.isInteger(rig.joints[name]));
 }
 function mounted(u,bones,clock){
   const saddled=u.asset==='warhorse';
   if((!saddled&&u.asset!=='horse')||u.role!==3||u.convoy)return null;
   const detailed=saddled&&u.era==='kingdom'&&armour(u.eastern);
   const asset=detailed||(u.era==='industry'&&get('industrial')?'industrial':get('guard')?'guard':get('pikeman')?'pikeman':'knight');
   const rig=get(asset);if(!rig)return null;
   const profile=saddled?'saddled':'seated';
   const seated=rig[profile]??(rig[profile]=seat(rig,asset,saddled));
   const rider=bones.rider?.length===seated.length?bones.rider:(bones.rider=new Float32Array(seated.length));
   const j=get(u.asset).joints;
   const spine=rig.spine??(rig.spine=new Float32Array(16));
   // Each source rig has a distinct up-axis and skin binding. Follow the
   // skinned seat, including its vertical motion, with no independent clock.
   const lean=u.walk?Math.min(.19,(u.speed||2.8)*.045):.035;
   // In the saddle the upper body leans from the waist, leaving the feet
   // in the stirrups throughout the trot. Bareback riders use the hip pivot.
   const ca=saddled?1:Math.cos(lean),sa=saddled?0:Math.sin(lean);
   const scale=detailed?(asset==='plate'?1.01:1.04):saddled?1.075:.93/(100*scaleOf('horse'));
   const a=(saddled?j.Spine:j.Torso)*16,b=(saddled?j.Chest:j.Torso2)*16;
   for(let k=0;k<3;k++){
     let y,z;
     if(saddled){
       // Vinish's saddle centre is between the pommel and cantle. Match
       // the three weights of the leather surface under the pelvis.
       const h=j.Hips*16;
       y=.53*bones[a+4+k]+.36*bones[b+4+k]+.11*bones[h+4+k];
       z=.53*bones[a+8+k]+.36*bones[b+8+k]+.11*bones[h+8+k];
       spine[k]=scale*(.53*bones[a+k]+.36*bones[b+k]+.11*bones[h+k]);
       spine[12+k]=.53*bones[a+12+k]+.36*bones[b+12+k]+.11*bones[h+12+k]+1.734*y-.069*z;
     }else{
       y=.7*bones[a+8+k]+.3*bones[b+8+k];z=-.7*bones[a+4+k]-.3*bones[b+4+k];
       spine[k]=scale*(.7*bones[a+k]+.3*bones[b+k]);
       spine[12+k]=.7*bones[a+12+k]+.3*bones[b+12+k]+y*.03555-z*.0018;
     }
     spine[4+k]=scale*(ca*y+sa*z);spine[8+k]=scale*(ca*z-sa*y);
   }
   spine[15]=1;
   const tmp=rig.tmp??(rig.tmp=new Float32Array(16));
   for(let i=0;i<rider.length;i+=16){
     multiply(tmp,spine,seated.subarray(i,i+16));rider.set(tmp,i);
   }
   if(detailed){
     const action=rig.riding??(rig.riding=new Float32Array(rider.length));
     action.set(seated);
     if(u.ready>.5)transferArms(rig,action,clock+u.id*.137);
     const pivot=point(seated,rig.joints.Spine,rig.pivot('Spine'));
     const tilt=new Float32Array(16);
     const pitch=lean+.014*Math.sin(clock*3+u.id);
     local(tilt,zero,[Math.sin(pitch*.5),0,0,Math.cos(pitch*.5)],one);
     for(let j=0;j<3;j++)tilt[12+j]=pivot[j]-tilt[j]*pivot[0]-tilt[j+4]*pivot[1]-tilt[j+8]*pivot[2];
     const tilted=new Float32Array(16);
     multiply(tilted,spine,tilt);
     for(const id of rig.upper??(rig.upper=rig.branch('Spine'))){
       multiply(tmp,tilted,action.subarray(id*16,id*16+16));rider.set(tmp,id*16);
     }
   }else if(asset==='pikeman'||asset==='guard'){
     const action=rig.action??(rig.action=new Float32Array(rider.length));
     const guard=asset==='guard',chest=guard?'torso':'lower_chest';
     const clip=u.ready>.5?'Run_swordAttack':guard||u.walk?'Alert':'Idle';
     const time=(clock+u.id*.137)*(guard&&u.ready>.5?.41:.87);
     place({asset,x:0,z:0,yaw:0},action,rig.sample(clip,time),scaleOf(asset));
     if(guard)ridingArms(rig,action,u.ready>.5);
     const pivot=rig.waist??(rig.waist=rig.pivot(chest));
     const to=point(seated,rig.joints[chest],pivot),from=point(action,rig.joints[chest],pivot);
     const ids=rig.upper??(rig.upper=rig.branch(chest));
     const pitch=Math.cos(lean),tilt=Math.sin(lean);
     for(const id of ids){
       const i=id*16;
       for(let j=0;j<3;j++)action[i+12+j]+=to[j]-from[j];
       if(saddled)for(let k=i;k<i+16;k+=4){
         const w=action[k+3],y=action[k+1]-w*to[1],z=action[k+2]-w*to[2];
         action[k+1]=y*pitch-z*tilt+w*to[1];
         action[k+2]=y*tilt+z*pitch+w*to[2];
       }
       multiply(tmp,spine,action.subarray(i,i+16));rider.set(tmp,i);
     }
   }
   return {u:{...u,asset,mounted:true},bones:rider};
 }
 function headwear(u,bones){
   if(u.asset!=='knight'||bare(u)||!get('helmet'))return null;
   const i=get('knight').head*16;if(i<0)return null;
   const m=bones.helmet??(bones.helmet=new Float32Array(16));
   m.set(bones.subarray(i,i+16));
   // The original pack's separate helmet uses its own centre as the pivot.
   for(let j=0;j<3;j++)m[12+j]+=4.888*m[4+j]-.068*m[8+j];
   return m;
 }
 function jointCount(u){return get(u.asset).slots.size}
 // Offline views pass the fixed-step accumulator (constant while paused).
 // A LAN view may interpolate a maximum of one step before the next snapshot.
 function animationClock(){
   let last=-1,received=0;
   return (tick,fraction,now)=>{
     if(last!==tick){last=tick;received=now}
     const sub=fraction===null?(now-received)/100:fraction;
     return (tick+Math.min(1,Math.max(0,sub||0)))*.1;
   }
 }
 return {pick,mesh,pose,headwear,jointCount,animationClock,mounted,rigid,warhorse};
})();
