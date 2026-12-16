const root=document.getElementById('crown-keep');
const el=s=>root.querySelector(s);
let canvas=el('canvas'),engine=null,hardware=false;
function createEngine(){
 try{
  const gl=canvas.getContext('webgl',{antialias:true,alpha:false,depth:true,preserveDrawingBuffer:true});
  if(gl){engine=hardwareRenderer(canvas,gl);hardware=true;return}
 }catch(error){console.warn(error);const replacement=canvas.cloneNode();canvas.replaceWith(replacement);canvas=replacement}
 hardware=false;engine=softwareRenderer(canvas);
}
createEngine();
const buttons=Array.from(root.querySelectorAll('[data-ck]'));
const views=[
 {x:0,y:1.23,z:1,span:134,yaw:18,pitch:58},
 {x:0,y:8.8,z:-3,span:53.5,yaw:21,pitch:39},
 {x:0,y:13.5,z:-14,span:31.5,yaw:-8,pitch:14},
 {x:0,y:1.15,z:-.38,span:5.54,yaw:12,pitch:18},
 {x:0,y:1.055,z:1,span:2.48,yaw:19,pitch:9.5},
 {x:-10,y:3.58,z:-6.2,span:10.4,yaw:67,pitch:12}
];
const labels=['双河谷 · 南岸石桥','城镇全景','王城门楼','王庭卫队 · 九人','近卫队长','西街市集'];
let view={...views[4]},selected=4,frame=0,transition=null,flying=false,timer=0,lastTap=null,east=true;
const styles=Array.from(root.querySelectorAll('[data-style]'));
function applyStyle(){
 engine.setStyle(east);
 root.dataset.city=east?'east':'west';
 el('h2').textContent=east?'临川城':'河冠城';
 for(const b of styles)b.setAttribute('aria-pressed',String(b.dataset.style===root.dataset.city));
}
for(const b of styles)b.onclick=()=>{
 const next=b.dataset.style==='east';if(next===east)return;
 east=next;applyStyle();save();schedule()
};
const points=new Map(),slider=el('.ck-zoom'),readout=el('.ck-value');
const minSpan=.92,maxSpan=144,maxLog=Math.log(maxSpan/minSpan);
const spanAt=v=>maxSpan*Math.exp(-v*maxLog/1000);
const positionAt=span=>Math.log(maxSpan/span)*1000/maxLog;
function limit(){
 view.span=clamp(view.span,minSpan,maxSpan);view.pitch=clamp(view.pitch,7,82);
 view.x=clamp(view.x,-61,61);view.z=clamp(view.z,-53,63);
 view.y=clamp(view.y,-1,21);view.yaw=(((view.yaw+180)%360)+360)%360-180
}
function restore(saved){
 const data=saved?.privateContent;
 if(!data?.view||!Object.keys(view).every(k=>Number.isFinite(data.view[k])))return;
 for(const k of Object.keys(view))view[k]=data.view[k];
 if(typeof data.east==='boolean')east=data.east;
 selected=Number.isInteger(data.selected)&&labels[data.selected]?data.selected:-1;limit()
}
function save(){
 window.openai?.setWidgetState?.({modelContent:{city:el('h2').textContent,camera:selected>=0?labels[selected]:'自由镜头'},privateContent:{selected,east,view:{...view}}})?.catch(()=>{})
}
function surface(){
 const rect=canvas.getBoundingClientRect();return cameraFrame(view,rect.width/Math.max(1,rect.height))
}
function render(){
 const rect=canvas.getBoundingClientRect();
 if(rect.width<2||rect.height<2)return;
 const busy=transition||points.size||flying;
 const density=Math.min(devicePixelRatio||1,2);
 const size=Math.min(hardware?(busy?940:1720):(busy?490:1000),rect.width*(hardware?(busy?1:density*1.28):(busy?.7:1.2)));
 const w=Math.round(size),h=Math.round(size*rect.height/rect.width);
 if(w!==canvas.width||h!==canvas.height){canvas.width=w;canvas.height=h}
 const c=surface(),level=view.span>65?0:view.span>14?1:2;
 engine.draw(c,level);
 el('.ck-pending').hidden=true;
 slider.value=Math.round(positionAt(view.span));readout.textContent=(maxSpan/view.span).toFixed(1)+'×';
 el('.ck-mark output').textContent=labels[selected]||'自由镜头';
 buttons.forEach(b=>b.setAttribute('aria-pressed',String(selected===Number(b.dataset.ck))));
 el('.ck-compass g').style.transform='rotate('+view.yaw+'deg)'
}
function tick(now){
 frame=0;
 if(transition){
  const {a,b,start,duration}=transition;
  const t=clamp((now-start)/duration,0,1),s=t*t*(3-2*t);
  for(const k of Object.keys(view))view[k]=k==='span'?Math.exp((1-s)*Math.log(a[k])+s*Math.log(b[k])):(1-s)*a[k]+s*b[k];
  if(t>=1){transition=null;limit();save()}
 }
 render();if(transition)schedule()
}
function schedule(){if(!frame)frame=requestAnimationFrame(tick)}
function interact(){
 transition=null;selected=-1;limit();flying=true;clearTimeout(timer);
 timer=setTimeout(()=>{flying=false;schedule();if(!transition)save()},170);schedule()
}
function fly(to,id=-1){
 clearTimeout(timer);flying=false;
 const b={...to};
 b.yaw=view.yaw+((b.yaw-view.yaw+540)%360-180);
 const duration=matchMedia('(prefers-reduced-motion: reduce)').matches||!hardware?1:clamp(315+Math.abs(Math.log(b.span/view.span))*85,260,735);
 selected=id;transition={a:{...view},b,start:performance.now(),duration};schedule()
}
function localPoint(event){
 const r=canvas.getBoundingClientRect();return {x:event.clientX-r.left,y:event.clientY-r.top}
}
// Intersect the cursor ray with the horizontal focus plane for anchor-preserving zoom and pan.
function anchor(p){
 const c=surface(),w=canvas.clientWidth,h=canvas.clientHeight;
 const x=(p.x-w*.5)/h/c.focal,y=(h*.5-p.y)/h/c.focal;
 const den=Math.min(-.11,c.forward[1]+y*c.up[1]);
 const d=clamp((view.y-c.eye[1])/den,c.dist*.25,c.dist*2);
 return [0,2].map(j=>c.eye[j]+(c.forward[j]+x*c.right[j]+y*c.up[j])*d)
}
function track(a,b){const t=anchor(b);view.x+=a[0]-t[0];view.z+=a[1]-t[1]}
function changeScale(span){
 const old=view.span;
 view.span=clamp(span,minSpan,maxSpan);
 const lg=Math.log(view.span/old);
 view.pitch=clamp(view.pitch+9.1*lg,9,78);
 if(lg>0)view.y+=(Math.min(1.25,view.y)-view.y)*(1-Math.exp(-1.2*lg));
 if(lg<0&&view.span<3&&view.y<1.73)view.y+=(1.73-view.y)*(1-Math.exp(1.87*lg));
 // Follow the guards when dollying down the main street, keeping the roofline
 // as the point of interest when the cursor is over the gate instead.
 if(lg<0&&Math.abs(view.x)<4&&Math.abs(view.z)<6&&view.y>1.68&&old>5){
  const delta=1-Math.pow(Math.max(5,view.span)/old,1.86);
  view.y+=(1.2-view.y)*delta;
  view.z+=(1-view.z)*delta
 }
}
function zoom(span,p){
 const keep=p?anchor(p):null;
 changeScale(span);
 if(keep)track(keep,p);interact()
}
function turn(angle){fly({...view,yaw:view.yaw+angle})}
buttons.forEach(b=>b.addEventListener('click',()=>fly(views[+b.dataset.ck],+b.dataset.ck)));
el('.ck-minus').onclick=()=>zoom(view.span*1.32);
el('.ck-plus').onclick=()=>zoom(view.span/1.32);
el('.ck-left').onclick=()=>turn(-25);
el('.ck-right').onclick=()=>turn(25);
el('.ck-reset').onclick=()=>fly(views[4],4);
el('.ck-compass').onclick=()=>fly({...view,yaw:0});
slider.oninput=()=>zoom(spanAt(+slider.value));
canvas.addEventListener('contextmenu',e=>e.preventDefault());
canvas.addEventListener('wheel',e=>{
 e.preventDefault();
 const amount=e.deltaY*(e.deltaMode===1?15:e.deltaMode===2?300:1);
 zoom(view.span*Math.exp(clamp(amount*(e.ctrlKey?.009:.0019),-.48,.48)),localPoint(e))
},{passive:false});
canvas.addEventListener('pointerdown',e=>{
 if(points.size>=2)return;
 transition=null;canvas.setPointerCapture(e.pointerId);
 const p=localPoint(e);points.set(e.pointerId,{...p,origin:p,at:performance.now(),turn:e.button===2||e.shiftKey});
 if(points.size>1)points.forEach(v=>v.multiple=true)
});
function gesture(){
 const [a,b]=points.values();return {x:(a.x+b.x)*.5,y:(a.y+b.y)*.5,len:Math.max(6,Math.hypot(a.x-b.x,a.y-b.y)),angle:Math.atan2(b.y-a.y,b.x-a.x)}
}
canvas.addEventListener('pointermove',e=>{
 const last=points.get(e.pointerId);if(!last)return;
 const p=localPoint(e);
 if(points.size===2){
  const a=gesture(),pin=anchor(a);Object.assign(last,p);const b=gesture();
  view.yaw+=(b.angle-a.angle)*180/Math.PI;
  changeScale(view.span*a.len/b.len);
  track(pin,b)
 }else{
  if(last.turn){view.yaw-=(p.x-last.x)*.36;view.pitch+=(p.y-last.y)*.23}
  else track(anchor(last),p);
  Object.assign(last,p)
 }
 interact()
});
function end(e){
 const p=points.get(e.pointerId);if(!p)return;
 points.delete(e.pointerId);
 const now=performance.now();
 if(e.type==='pointerup'&&!p.turn&&!p.multiple&&now-p.at<340&&Math.hypot(p.x-p.origin.x,p.y-p.origin.y)<6){
  if(lastTap&&now-lastTap.time<360&&Math.hypot(p.x-lastTap.x,p.y-lastTap.y)<24){
   const aim=anchor(p);
   fly({...view,x:aim[0],z:aim[1],span:Math.max(minSpan,view.span*.53),pitch:Math.max(11,view.pitch-5)});
   lastTap=null
  }else lastTap={x:p.x,y:p.y,time:now}
 }
 if(points.size===0)schedule()
}
for(const type of ['pointerup','pointercancel','lostpointercapture'])canvas.addEventListener(type,end);
const stage=el('.ck-window'),fs=el('.ck-fit');
if(window.self===window.top&&document.fullscreenEnabled&&stage.requestFullscreen){
 fs.hidden=false;
 fs.onclick=async()=>{try{if(document.fullscreenElement)await document.exitFullscreen();else await stage.requestFullscreen()}catch{fs.hidden=true}};
 document.addEventListener('fullscreenchange',()=>{fs.textContent=document.fullscreenElement?'退出全屏':'全屏';schedule()})
}
if(typeof ResizeObserver!=='undefined')new ResizeObserver(schedule).observe(el('.ck-scene'));
window.addEventListener('resize',schedule);
window.addEventListener('openai:set_globals',e=>{if(e.detail?.globals?.widgetState){restore(e.detail.globals.widgetState);applyStyle();schedule()}});
canvas.addEventListener('webglcontextlost',e=>{e.preventDefault();el('.ck-pending').hidden=false;el('.ck-pending').textContent='正在恢复三维场景…'});
canvas.addEventListener('webglcontextrestored',()=>{createEngine();applyStyle();schedule()});
restore(window.openai?.widgetState);
applyStyle();
render();
if(hardware){
 const preload=window.requestIdleCallback||((fn)=>setTimeout(fn,120));
 preload(()=>{engine.prepare(1);preload(()=>engine.prepare(0))})
}
