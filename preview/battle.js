const root=document.getElementById('tworivers'),el=s=>root.querySelector(s);
const stage=el('.tr-board'),field=el('.tr-field'),ui=el('.tr-ui'),floor=el('.tr-floor');
const marks=ui.getContext('2d'),paths=floor.getContext('2d'),slider=el('.tr-zoom');
const play=el('.tr-play'),slowBtn=el('.tr-slow'),followBtn=el('.tr-close'),badge=el('.tr-note');
const armies=Array.from(root.querySelectorAll('[data-army]'));
const startView={x:0,y:2.08,z:-.2,yaw:0,pitch:19,span:11.4};
const wideView={x:0,y:.35,z:0,yaw:0,pitch:57,span:23};
const objectiveView={x:0,y:.55,z:0,yaw:0,pitch:53,span:19.4};
const plainView={x:0,y:1.5,z:1.8,yaw:0,pitch:31,span:44};
const surveyView={x:0,y:.35,z:1,yaw:0,pitch:58,span:77};
function homeView(){return sim.grand?plainView:sim.campaign?objectiveView:startView}
const minSpan=1.75;
function maxZoomOut(){return sim.grand?91:30}
function atWide(){return view.span>(sim.grand?61:22)}
let view={...startView},sim=createSkirmish(),selection=[],following=null;
let clockStart=0,paused=false,slow=false,elapsed=0,acc=0,last=0,rendered=0,quality=1,archive=null;
let width=0,height=0,camera=null,oldScene='',notice='',until=0,beacon=null,action=null;
const poses=[];
const shown=new Set();
let land=el('.tr-land'),actors=el('.tr-people'),scene,squad,glOn=false;
function initRenderers(){
 try{
  const bg=land.getContext('webgl',{antialias:true,preserveDrawingBuffer:true,alpha:false});
  const fg=actors.getContext('webgl',{antialias:true,preserveDrawingBuffer:true,premultipliedAlpha:false,alpha:true});
  if(bg&&fg){
   scene=hardwareRenderer(land,bg,fieldModel);
   squad=squadGL(actors,fg);glOn=true;return
  }
 }catch(e){console.warn(e)}
 for(const canvas of [land,actors])canvas.replaceWith(canvas.cloneNode(false));
 land=el('.tr-land');actors=el('.tr-people');glOn=false;
 scene=softwareRenderer(land,fieldModel);
 squad=squadCPU(actors)
}
function label(u){return (u.east?'临川':'河冠')+formationNames[u.role]+(u.slot===0?'队长':u.slot===7?'旗手':'')}
function say(msg,ms=1500){notice=msg;until=performance.now()+ms}
function setText(node,value){if(node.textContent!==value)node.textContent=value}
function pressed(node,value){if(node.getAttribute('aria-pressed')!==String(value))node.setAttribute('aria-pressed',String(value))}
function alive(id){return sim.units[id]?.hp>0}
function selected(){return sim.units[selection[0]]}
function within(){
 const b=sim.bounds;
 view.x=clamp(view.x,-b.x,b.x);view.z=clamp(view.z,-b.z,b.z);view.y=clamp(view.y,.1,2.5);
 view.span=clamp(view.span,minSpan,maxZoomOut());view.pitch=clamp(view.pitch,9,75);
 view.yaw=(view.yaw%360+540)%360-180
}
function frame(){
 const ratio=width/Math.max(1,height);
 const pad=sim.grand?clamp((view.span-31)/13,0,1)*clamp((1.6-ratio)*.48,0,.115):0;
 return cameraFrame(pad?{...view,span:view.span*(1+pad)}:view,ratio)
}
function point(x,y,z,c=camera){
 const X=x-c.eye[0],Y=y-c.eye[1],Z=z-c.eye[2],d=X*c.forward[0]+Y*c.forward[1]+Z*c.forward[2];
 const scale=height*c.focal/Math.max(.06,d);
 return {x:width*.5+(X*c.right[0]+Z*c.right[2])*scale,y:height*.5-(X*c.up[0]+Y*c.up[1]+Z*c.up[2])*scale,d,scale}
}
function ground(p,y=0,c=frame()){
 const dx=(p.x-width*.5)/(height*c.focal),dy=(height*.5-p.y)/(height*c.focal);
 const drop=-(c.forward[1]+dy*c.up[1]);
 if(drop<.018)return null;
 const t=(c.eye[1]-y)/drop;
 return {x:c.eye[0]+t*(c.forward[0]+c.right[0]*dx+c.up[0]*dy),z:c.eye[2]+t*(c.forward[2]+c.right[2]*dx+c.up[2]*dy)}
}
function hitAt(p,coarse){
 let score=Infinity,best=null;
 for(const u of sim.units)if(u.hp>0&&shown.has(u.id)){
  const feet=point(u.x,.04,u.z),head=point(u.x,unitHeight(u),u.z);
  if(head.d<.46||feet.d<.46)continue;
  const pad=coarse?16:9,r=Math.max(pad,(u.role>=6?1.43:u.role===3?.88:.38)*feet.scale);
  const y=clamp(p.y,head.y,feet.y),f=clamp((y-head.y)/Math.max(1,feet.y-head.y),0,1);
  const dx=p.x-(head.x*(1-f)+feet.x*f),dy=p.y-y;
  const risk=Math.hypot(dx/r,dy/(pad+.1*feet.scale));
  if(risk>1)continue;
  const rank=risk+.001*head.d+.12*Math.abs(f-.6);
  if(rank<score){best=u;score=rank}
 }
 return best
}
function focusPoint(u){
 const v=sim.units[u.partner??u.target];
 if(!v?.hp||sim.phase!=='fighting')return u;
 const dx=v.x-u.x,dz=v.z-u.z;
 const k=clamp(((u.role===3||u.role>=5?4.65:3.4)-Math.hypot(dx,dz))/2.1,0,.5);
 return {x:u.x+k*dx,z:u.z+k*dz}
}
function setFollow(u){
 following=u.id;
 const other=sim.units[u.partner??u.target],focus=focusPoint(u);
 const lens={...view,x:focus.x,y:1.05,z:focus.z,span:3.36,pitch:other?14:17,yaw:view.yaw};
 if(u.role===3)Object.assign(lens,{span:4.65,y:1.4,pitch:13});
 if(u.role===5)lens.span=4.15;
 if(u.role>=6)Object.assign(lens,{span:u.role===6?6.55:5.55,y:u.role===6?1.97:1.46,pitch:19});
 if(!other&&sim.phase==='ready')lens.yaw=u.east?36:-36;
 else if(other){
  const line=Math.atan2(u.z-other.z,other.x-u.x)*180/Math.PI;
  lens.yaw=line+180*Math.round((view.yaw-line)/180)+(u.east?12:-12)
 }
 fly(lens)
}
function pickFollow(){
 const live=sim.units.filter(u=>u.hp>0&&(!sim.campaign||u.east===sim.playerEast));
 return selected()||(sim.grand&&parade.lead(3,true))||live.sort((a,b)=>(a.slot!==0)-(b.slot!==0)||Math.hypot(a.x,a.z)-Math.hypot(b.x,b.z))[0]
}
function choose(ids){
 parade.cancel();
 selection=ids.filter(alive);
 if(selection.length&&following!==null)setFollow(selected());
 if(selection.length===0)following=null;
 until=0
}
// The embedded host echoes locally published state. Restoring that echo
// would interrupt a camera flight or lose the current unit lock.
let localView='';
function save(){
 if(!window.openai?.setWidgetState)return;
 const privateContent={revision:2,view:{...view},slow,mode:modeKey(),size:sim.perSide||9,east:sim.playerEast!==false};
 localView=JSON.stringify(privateContent);
 const modelContent={view:sim.phase,mode:sim.grand?'大会战':sim.campaign?'争夺战':'演武场',size:sim.units.length,army:selected()?(selected().east?'临川':'河冠'):null};
 window.openai.setWidgetState({modelContent,privateContent})?.catch(()=>{})
}
function restore(data){
 const st=data?.privateContent;
 if(!st||st.revision!==2||!st.view||!Object.keys(startView).every(k=>Number.isFinite(st.view[k])))return;
 const want=st.mode==='grand'?'grand':!!st.mode;
 const size=[36,72,108].includes(st.size)?st.size:72;
 desk.mode(want,st.east!==false,want==='grand'&&sim.grand&&sim.phase==='ready'&&size!==sim.perSide,size);
 for(const k of Object.keys(startView))view[k]=st.view[k];
 slow=st.slow===true;within()
}
function start(){
 if(sim.phase==='ready'){
  clockStart=sim.time;sim.start();
  if(sim.grand&&following===null&&!action&&!selection.length&&view.span===plainView.span&&
    !matchMedia('(prefers-reduced-motion: reduce)').matches){
   fly({...plainView,z:2,span:34,yaw:-7,pitch:28});action.duration=8200
  }
  if(!sim.grand&&!sim.campaign&&following===null&&!action&&selection.length===0&&view.span===startView.span&&view.x===0&&view.yaw===0&&
    sim.units.every(u=>Math.abs(u.x)<6.35&&Math.abs(u.z)<2.4&&!u.goal)&&!matchMedia('(prefers-reduced-motion: reduce)').matches){
   fly({x:0,y:.94,z:0,span:7.3,yaw:-17,pitch:35});
   action.duration=3050
  }
 }
 paused=false
}
function restart(){
 desk.mode(modeKey(),sim.playerEast,true,sim.perSide);save()
}
function tap(p,coarse,extend){
 parade.cancel();
 if(sim.phase==='finished'){say('本场已结束，点「重开」重新布阵');return}
 const unit=hitAt(p,coarse);
 if(unit){
  if(sim.campaign&&!selection.length&&unit.east!==sim.playerEast){say('敌军 · '+label(unit)+'　'+unit.hp+' / '+unit.maxHp);return}
  if(!selection.length||unit.east===selected()?.east){
   const had=selection.includes(unit.id);
   if(extend&&selection.length)choose(had?selection.filter(i=>i!==unit.id):selection.concat(unit.id));
   else choose(had&&selection.length===1?[]:[unit.id]);
  }else{
   const wasReady=sim.phase==='ready';
   if(sim.attack(selection,unit.id)){
    if(wasReady)clockStart=sim.time;
    beacon={x:unit.x,z:unit.z,id:unit.id,time:sim.time};
    say((paused?'已下令，继续后交战':'交战目标 · '+label(unit)),1200)
   }
  }
 }else if(selection.length){
  const q=ground(p),b=sim.bounds;
  if(!q||Math.abs(q.x)>b.x+.4||Math.abs(q.z)>b.z+.4){say('目的地超出场地，请点场内空地');return}
  if(sim.move(selection,q.x,q.z)){
   beacon={x:clamp(q.x,-b.x,b.x),z:clamp(q.z,-b.z,b.z),id:null,time:sim.time};
   say(paused?'已下令，继续后移动':selection.length+' 个单位前往指定位置',950)
  }
 }else say('先点士兵，或点上方军徽全选')
 save()
}
function fly(target){
 const to={...target};
 to.yaw=view.yaw+((to.yaw-view.yaw+540)%360-180);
 action={a:{...view},to,start:performance.now(),duration:matchMedia('(prefers-reduced-motion: reduce)').matches?1:365}
}
function shift(from,to,plane){
 const dest=ground(to,plane);
 if(from&&dest){view.x+=from.x-dest.x;view.z+=from.z-dest.z}
}
function zoom(factor,from=null,to=from,turn=0){
 parade.cancel();
 action=null;
 const old=view.span,plane=view.y,pin=from&&ground(from,plane);
 view.span=clamp(old*factor,minSpan,maxZoomOut());
 view.pitch=clamp(view.pitch+Math.log(view.span/old)*10.5,10,72);
 view.yaw+=turn;
 if(following===null&&from)shift(pin,to,plane);
 if(factor<1&&view.span<10&&view.y>1.11){
  view.y=1.11+(view.y-1.11)*(view.span/Math.min(10,old))**2
 }
 if(view.span>12)following=null;
 within()
}
play.onclick=()=>{
 if(sim.phase==='finished'){restart();return}
 if(sim.phase==='ready')start();else paused=!paused;
 until=0;save()
};
armies.forEach(b=>b.onclick=()=>{
 const east=b.dataset.army==='east';
 if(sim.campaign&&east!==sim.playerEast){say('敌方 · '+(east?'临川':'河冠')+'军　'+Math.floor(sim.sides[east?0:1].score)+' 分');return}
 const ids=sim.units.filter(u=>u.hp&&u.east===east).map(u=>u.id);
 choose(ids);if(ids.length)say('已选 '+(east?'临川军':'河冠军')+' · '+ids.length+' 个单位');save()
});
el('.tr-restart').onclick=restart;
el('.tr-clear').onclick=()=>{choose([]);save()};
slowBtn.onclick=()=>{slow=!slow;say(slow?'慢放 · 0.4 倍速':'恢复正常速度');save()};
followBtn.onclick=()=>{
 if(following!==null||parade.auto){parade.cancel();following=null;fly(homeView());return}
 const u=pickFollow();if(u){setFollow(u);say('跟随 · '+label(u))}
};
el('.tr-wide').onclick=()=>{parade.cancel();following=null;fly(atWide()?homeView():sim.grand?surveyView:wideView)};
el('.tr-left').onclick=()=>{parade.cancel();fly({...view,yaw:view.yaw-32})};
el('.tr-right').onclick=()=>{parade.cancel();fly({...view,yaw:view.yaw+32})};
el('.tr-less').onclick=()=>zoom(1.32);
el('.tr-more').onclick=()=>zoom(1/1.32);
slider.oninput=()=>zoom(maxZoomOut()*Math.exp(-slider.value*Math.log(maxZoomOut()/minSpan)/1000)/view.span);
slider.onchange=save;
const fingers=new Map();
function local(e){const r=ui.getBoundingClientRect();return {x:e.clientX-r.left,y:e.clientY-r.top}}
function gesture(){
 const [a,b]=fingers.values();
 return {x:(a.x+b.x)/2,y:(a.y+b.y)/2,len:Math.max(6,Math.hypot(a.x-b.x,a.y-b.y)),angle:Math.atan2(b.y-a.y,b.x-a.x)}
}
ui.addEventListener('contextmenu',e=>e.preventDefault());
ui.addEventListener('wheel',e=>{
 e.preventDefault();zoom(Math.exp(clamp(e.deltaY*(e.deltaMode===1?.032:e.ctrlKey?.008:.0019),-.45,.45)),local(e))
},{passive:false});
ui.addEventListener('pointerdown',e=>{
 if(fingers.size>=2)return;
 ui.setPointerCapture(e.pointerId);
 const p=local(e);fingers.set(e.pointerId,{...p,start:p,time:performance.now(),turn:e.button===2,drag:false});
 if(fingers.size===2)fingers.forEach(f=>f.drag=true)
});
ui.addEventListener('pointermove',e=>{
 const f=fingers.get(e.pointerId);if(!f)return;
 const p=local(e);
 if(fingers.size===2){
  const a=gesture();Object.assign(f,p);const b=gesture();
  zoom(a.len/b.len,a,b,(b.angle-a.angle)*180/Math.PI);
  return
 }
 if(!f.drag&&Math.hypot(p.x-f.start.x,p.y-f.start.y)<(e.pointerType==='touch'?8:4))return;
 f.drag=true;parade.cancel();action=null;
 if(f.turn){view.yaw-=(p.x-f.x)*.39;view.pitch+=(p.y-f.y)*.27}
 else {following=null;shift(ground(f,view.y),p,view.y)}
 Object.assign(f,p);within()
});
function release(e){
 const f=fingers.get(e.pointerId);if(!f)return;
 fingers.delete(e.pointerId);
 if(e.type==='pointerup'&&!f.drag&&!f.turn)tap(local(e),e.pointerType!=='mouse',e.shiftKey||performance.now()-f.time>440);
 else if(f.drag&&!fingers.size)save()
}
for(const name of ['pointerup','pointercancel','lostpointercapture'])ui.addEventListener(name,release);
const fs=el('.tr-fit');
if(self===top&&document.fullscreenEnabled&&stage.requestFullscreen){
 fs.hidden=false;
 fs.onclick=async()=>{try{if(document.fullscreenElement)await document.exitFullscreen();else await stage.requestFullscreen()}catch{fs.hidden=true}}
}
function ring(ctx,x,z,r,color,thickness,fill=false){
 ctx.beginPath();
 for(let k=0;k<=40;k++){
  const angle=k*TAU/40,p=point(x+r*Math.cos(angle),.028,z+r*Math.sin(angle));
  if(p.d<.08)return;
  if(!k)ctx.moveTo(p.x,p.y);else ctx.lineTo(p.x,p.y)
 }
 ctx.closePath();ctx.lineWidth=thickness;
 if(fill){ctx.fillStyle=color;ctx.fill()}
 else{ctx.strokeStyle=color;ctx.stroke()}
}
function trail(u){
 const to=u.goal;
 if(!to)return;
 const a=point(u.x,.026,u.z),b=point(to.x,.026,to.z);
 if(a.d<.08||b.d<.08)return;
 paths.save();paths.strokeStyle='#fff1b3';paths.lineWidth=1.75;paths.setLineDash([5,5]);paths.lineDashOffset=-sim.time*18;
 paths.beginPath();paths.moveTo(a.x,a.y);paths.lineTo(b.x,b.y);paths.stroke();paths.restore();
 ring(paths,to.x,to.z,.32,'#ffe5a2',1.6);
 ring(paths,to.x,to.z,.1,'#ffe5a2',1,true)
}
function onGround(list){
 paths.clearRect(0,0,width,height);
 desk.map();
 if(selection.length){
  paths.strokeStyle='#f9da8599';paths.lineWidth=1.5;paths.setLineDash([6,7]);paths.beginPath();
  const {x:w,z:h}=sim.bounds;
  for(const [x,z] of [[-w,-h],[w,-h],[w,h],[-w,h],[-w,-h]]){
   const p=point(x,0,z);if(p.d<.1)break;paths.lineTo(p.x,p.y)
  }
  paths.stroke();paths.setLineDash([])
 }
 for(const {u} of list){
  const feet=point(u.x,0,u.z);
  if(feet.d<.18)continue;
  const selected=selection.includes(u.id)&&(!sim.grand||following===null||u.id===following);
  if(selected)trail(u);
  if(!glOn){
   paths.save();paths.globalAlpha=.15;
   for(let k=0;k<4;k++)ring(paths,u.x+k*.29,u.z-k*.26,.34,'#161914',0,true);
   paths.restore()
  }
  const radius=Math.max(3,feet.scale*(u.radius||.56));
  const shadow=paths.createRadialGradient(0,0,0,0,0,radius);
  shadow.addColorStop(0,'#19140fd4');shadow.addColorStop(1,'#16140f00');
  paths.save();paths.translate(feet.x,feet.y);paths.scale(1,clamp(Math.sin(view.pitch*Math.PI/180),.28,1));
  paths.fillStyle=shadow;paths.fillRect(-radius,-radius,2*radius,2*radius);paths.restore();
  if(selected){
   const r=u.radius||.54;
   ring(paths,u.x,u.z,r,'#332913bf',3);
   ring(paths,u.x,u.z,r,'#ffe798',1.6);
   ring(paths,u.x,u.z,r*.93,'#ffe59633',0,true)
  }
 }
 if(beacon){
  const age=sim.time-beacon.time;
  if(age<1.05){
   const dest=beacon.id===null?beacon:sim.units[beacon.id];
   paths.globalAlpha=Math.max(0,1-age);
   ring(paths,dest.x,dest.z,.28+age*.85,beacon.id===null?'#fff5b4':'#ff6651',2.8);
   paths.globalAlpha=1
  }else beacon=null
 }
}
function impact(v){
 const t=sim.time-v.time;
 if(v.role===6||v.role===7){
  if(t<0||t>.76)return;
  const force=v.role===6?1:.52;
  for(let j=0;j<10;j++){
   const theta=v.from*1.1+j*2.4,d=force*(.3+Math.sqrt(t)*(1+j%4*.47));
   const h=v.gate?(v.role===6?2.89:1.35):.11;
   const p=point(v.x+d*Math.sin(theta),h+t*(j%3+1)*.72*force,v.z+d*Math.cos(theta));
   if(p.d<.9)continue;
   const r=p.scale*(.48+t*.84)*force;
   marks.save();marks.globalAlpha=.49*(1-t/.76);
   const shade=marks.createRadialGradient(p.x,p.y,0,p.x,p.y,r);
   shade.addColorStop(0,j%2?'#d0b992':'#9b8368');shade.addColorStop(1,'#a7885f00');
   marks.fillStyle=shade;marks.fillRect(p.x-r,p.y-r,r*2,r*2);marks.restore()
  }
  return
 }
 if(!v.blocked||t<0||t>.155)return;
 const p=point(v.x,v.y,v.z);
 if(p.d<.4||p.scale<25)return;
 marks.save();marks.translate(p.x,p.y);marks.globalAlpha=(1-t/.155)*.9;
 marks.lineWidth=clamp(p.scale*.006,.65,1.3);
 for(let j=0;j<4;j++){
  const dx=1.56*Math.sin(v.from*9.2+j*7.43),dy=-.36-.87*Math.cos(v.to*3+j*2.9);
  marks.strokeStyle=j%2?'#fff3c1':'#f2c683';marks.beginPath();
  for(const a of [t,t+.024])marks.lineTo(p.scale*dx*a,p.scale*(dy*a+4.9*a*a));
  marks.stroke()
 }
 marks.restore()
}
function overlay(list){
 marks.clearRect(0,0,width,height);
 if(sim.grand)for(const g of sim.gates){
  if(g.fall>.22&&g.fall<1){
   const t=(g.fall-.22)/.78;
   for(let j=0;j<23;j++){
    const z=g.z+Math.cos(j*7.4)*3.7;
    const p=point(g.x+Math.sin(j*5.7)*t*1.8,.18+t*(1+j%3*.61),z);
    if(p.d<1)continue;
    const r=p.scale*(.58+1.31*t);
    const shade=marks.createRadialGradient(p.x,p.y,0,p.x,p.y,r);
    shade.addColorStop(0,j%2?'#d9c09c':'#a79479');shade.addColorStop(1,'#a38c6100');
    marks.save();marks.globalAlpha=Math.sin(t*Math.PI)*.55;marks.fillStyle=shade;
    marks.fillRect(p.x-r,p.y-r,2*r,2*r);marks.restore()
   }
  }
  if(g.hp===g.maxHp||!g.hp)continue;
  const p=point(g.x,6.9,g.z);
  if(p.d<.9||p.d<camera.dist-1.65&&view.span<26)continue;
  const w=clamp(7.2*p.scale,34,126),x=p.x-w/2;
  marks.fillStyle='#15211eed';marks.fillRect(x-1,p.y-1,w+2,6);
  marks.fillStyle=g.east?'#ff8054':'#80c4ff';marks.fillRect(x,p.y,w*g.hp/g.maxHp,4)
 }
 if(sim.arrows&&view.span>11)for(const f of sim.arrows){
  const s=(sim.time-f.start)/f.duration;
  if(s<=0||s>=1)continue;
  const stone=f.role===6;
  const pos=t=>point(f.x0+(f.x1-f.x0)*t,flightHeight(f,t),f.z0+(f.z1-f.z0)*t);
  const a=pos(Math.max(0,s-.056/f.duration)),b=pos(s);
  if(a.d<.9||b.d<.9)continue;
  const fade=marks.createLinearGradient(a.x,a.y,b.x,b.y);
  fade.addColorStop(0,'#ffeab000');fade.addColorStop(1,stone?'#fff3d87a':'#fff0c9cc');
  marks.beginPath();marks.strokeStyle=fade;marks.lineWidth=stone?2.1:1.05;
  marks.moveTo(a.x,a.y);marks.lineTo(b.x,b.y);marks.stroke()
 }
 for(const {u} of list){
  if(!u.hp)continue;
  const p=point(u.x,unitHeight(u)+.10,u.z);
  if(p.d<.1)continue;
  const on=selection.includes(u.id)&&(!sim.grand||following===null||u.id===following);
  const x=Math.round(p.x),y=Math.round(p.y),w=clamp(.58*p.scale,14,42);
  if(sim.grand?view.span<18&&(on||view.span>6&&u.hurt>.2):on||view.span>=16||view.span>5.5&&u.hurt>.15){
   const left=Math.round(x-w/2);
   marks.fillStyle='#101c19c9';marks.fillRect(left-1,y-3,w+2,5);
   marks.fillStyle=u.east?'#f87550':'#74bcff';marks.fillRect(left,y-2,Math.max(1,w*u.hp/u.maxHp),3);
  }
  if(on&&(!sim.grand||view.span<18||selection.length===1)){
   marks.fillStyle='#ffe58d';marks.strokeStyle='#44311b';marks.lineWidth=1.25;
   marks.beginPath();marks.moveTo(x,y-5);marks.lineTo(x-5,y-12);marks.lineTo(x+5,y-12);marks.closePath();marks.fill();marks.stroke()
  }
  if(u.walk>.18&&u.fall===0){
   const a=u.stride/Math.PI,ph=a-Math.floor(a);
   const f=point(u.x-.257*Math.sin(u.yaw),.07+ph*.13,u.z-.257*Math.cos(u.yaw));
   const size=f.scale*(.1+ph*.24)*(u.role===3?2.33:u.role>=6?2.04:1);
   if(f.d>.4){
    marks.save();marks.translate(f.x,f.y);marks.scale(1,.59);
    const dust=marks.createRadialGradient(0,0,0,0,0,size);dust.addColorStop(0,'#dfcfa2');dust.addColorStop(1,'#d8bd8e00');
    marks.globalAlpha=(1-ph)*.57;marks.fillStyle=dust;marks.fillRect(-size,-size,size*2,size*2);marks.restore()
   }
  }
 }
 for(const v of sim.events)impact(v)
}
function updatePanel(now){
 const ready=sim.phase==='ready',end=sim.phase==='finished';
 const text=ready?'开始交战':end?'再来一局':paused?'继续':'暂停';
 setText(play,text);
 pressed(slowBtn,slow);pressed(followBtn,following!==null);
 setText(followBtn,following!==null?'返回':'近看');
 setText(el('.tr-wide'),atWide()?'战场':'全景');
 setText(el('.tr-phase'),end?'结束':ready?'布阵':paused?'暂停':'交战');
 setText(el('.tr-clock'),String(Math.floor(elapsed/60)).padStart(2,'0')+':'+String(Math.floor(elapsed)%60).padStart(2,'0'));
 slider.value=String(Math.round(1000*Math.log(maxZoomOut()/view.span)/Math.log(maxZoomOut()/minSpan)));
 for(const b of armies){
  const east=b.dataset.army==='east',count=sim.units.filter(u=>u.east===east&&u.hp>0).length;
  setText(b.querySelector('strong'),String(count));
  pressed(b,!!count&&selection.length===count&&selected()?.east===east)
 }
 const result=el('.tr-result');
 result.hidden=!end;
 if(end&&!sim.campaign){
  const win=sim.gates?.some(g=>!g.hp)?'破关获胜':'获胜';
  setText(result,sim.winner===null?'势均力敌':(sim.winner?'临川军':'河冠军')+win)
 }
 desk.refresh();
 let message='';
 if(selection.length===1){const u=selected();message=label(u)+'　'+u.hp+' / '+u.maxHp+(u.goal?'　移动中':'')}
 else if(selection.length)message=(selected().east?'临川军':'河冠军')+'　已选 '+selection.length+' 个单位';
 if(paused&&!end)message='已暂停'+(message?'　'+message:'');
 if(end)message='';
 if(!end&&now<until)message=notice;
 setText(badge,message);
 el('.tr-clear').disabled=!selection.length;
 slowBtn.disabled=end
}
function resize(){
 const w=field.clientWidth,h=field.clientHeight;
 if(w<=1||h<=1||w===width&&h===height)return;
 width=w;height=h;oldScene='';
 const dpr=Math.min(2,devicePixelRatio||1);
 for(const node of [ui,floor,actors,land]){
  const scale=node===land?Math.min(1580/w,glOn?Math.max(1.18,dpr):.92):node===actors?Math.min((glOn?1420:780)/w,glOn?Math.max(1.15,dpr):1):dpr;
  node.width=Math.round(w*scale);node.height=Math.round(h*scale)
 }
 for(const pen of [marks,paths])pen.setTransform(ui.width/width,0,0,ui.height/height,0,0)
}
function loop(now){
 requestAnimationFrame(loop);
 if(!width||document.hidden||!onScreen||desk.reading||archive?.busy){last=0;return}
 const moving=!!action||fingers.size||(!paused&&sim.units.some(u=>u.goal));
 const active=!paused&&sim.phase!=='finished';
 const busy=moving||active&&sim.phase==='fighting';
 if(now-rendered<(busy?(glOn?15:28):active?47:65))return;
 const delta=last?clamp((now-last)/1000,0,.22):0;
 rendered=now;last=now;
 if(active){
  acc+=delta*(slow?.4:1);
  while(acc>=1/60){sim.step(1/60);acc-=1/60}
 }
 if(sim.phase!=='ready')elapsed=sim.time-clockStart;
 archive?.tick();
 if(selection.some(id=>!alive(id)))selection=selection.filter(alive);
 parade.direct();
 if(following!==null&&!alive(following)){
  const prev=sim.units[following];
  const next=sim.units.filter(u=>u.hp>0&&(!sim.campaign||u.east===sim.playerEast)).sort((a,b)=>Math.hypot(a.x-prev.x,a.z-prev.z)-Math.hypot(b.x-prev.x,b.z-prev.z))[0];
  following=next?.id??null
 }
 if(action){
  const {a,to,start,duration}=action;
  const x=clamp((now-start)/duration,0,1),s=x*x*(3-2*x);
  if(following!==null){const u=focusPoint(sim.units[following]);to.x=u.x;to.z=u.z}
  for(const k of Object.keys(view))view[k]=k==='span'?a[k]*Math.pow(to[k]/a[k],s):a[k]*(1-s)+to[k]*s;
  if(parade.auto&&Math.max(a.span,to.span)<10){
   const lift=4*s*(1-s)*Math.min(16,.48*Math.hypot(to.x-a.x,to.z-a.z));
   view.span+=lift;view.pitch+=lift*1.52
  }
  if(x>=1){action=null;within();save()}
 }else if(following!==null){
  const u=focusPoint(sim.units[following]),k=1-Math.exp(-delta*9);
  view.x+=(u.x-view.x)*k;view.z+=(u.z-view.z)*k
 }
 camera=frame();
 const key=[view.x,view.y,view.z,view.pitch,view.yaw,view.span].map(v=>v.toFixed(3)).join(',');
 if(key!==oldScene){
  scene.setStyle(!!sim.grand);
  scene.draw(camera,glOn?1:0);oldScene=key
 }
 // Only in inspection mode, clear the narrow line of sight to the tracked
 // fighter. A visible shoulder outside that line should still be selectable.
 const list=actorFrame(camera,sim,sim.time,poses).filter(({u,a,b,d})=>{
  if(following===null||view.span>8||following===u.id||sim.units[following].target===u.id)return true;
  const ahead=camera.dist-d;
  return ahead<.68||Math.abs(a)>(sim.grand?(u.role>=6?3.2:2.15):1.43)||b>2.1||b< -2.68
 });
 shown.clear();for(const item of list)shown.add(item.u.id);
 onGround(list);squad.render(camera,sceneParts(list,sim,camera),quality);overlay(list);updatePanel(now);parade.overview();
 el('.tr-load').hidden=true
}
let onScreen=true;
if(typeof IntersectionObserver==='function')new IntersectionObserver(records=>{onScreen=records[0].isIntersecting}).observe(stage);
if(typeof ResizeObserver==='function')new ResizeObserver(resize).observe(field);
window.addEventListener('resize',resize);
window.addEventListener('openai:set_globals',event=>{
 const st=event.detail?.globals?.widgetState;
 if(st?.privateContent&&JSON.stringify(st.privateContent)!==localView){
  localView=JSON.stringify(st.privateContent);
  parade.cancel();restore(st);action=null;following=null
 }
});
for(const c of [land,actors]){
 c.addEventListener('webglcontextlost',e=>{e.preventDefault();el('.tr-load').hidden=false;el('.tr-load').textContent='恢复战场中…'});
 c.addEventListener('webglcontextrestored',()=>{initRenderers();oldScene=''})
}
const parade=grandControls(),desk=commandDesk();
desk.mode('grand');
restore(window.openai?.widgetState);
initRenderers();resize();requestAnimationFrame(loop);
