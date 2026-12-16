const formationNames=['重卫','游锋','阵卫','骑兵','弓箭手','长枪兵','投石车','冲车'];
function modeKey(){return sim.grand?'grand':!!sim.campaign}
function unitHeight(u){return u.role===6?3.65:u.role===7?2.88:u.role===3?2.75:1.94}
function grandControls(){
 const row=el('.tr-division'),btn=el('.tr-grand'),tour=el('.tr-tour'),scale=el('.tr-scale');
 const radar=el('.tr-map'),ctx=radar.getContext('2d');
 const siege=el('.tr-siege');
 const signs=[
  'M12 2 3 5v6q0 7 9 11 9-4 9-11V5z M12 5v13 M6 9h12',
  'M3 20 18 3l3-1-1 4L5 22M3 13l8 8 M7 15l4-9',
  'M3 5h6v13l-3 2-3-2z M15 5h6v13l-3 2-3-2z M12 3v18',
  'M5 21c4-3 5-5 5-9l-5 3-3-3L8 5 7 2l4 2 4-2-1 4c6 2 7 8 7 15H5 M10 7h1M14 9l4 7',
  'M5 2Q21 12 5 22L7 12Z M3 12h19M18 9l4 3-4 3',
  'M4 21 17 7M13 7 21 2 18 10z M5 8 13 16 M7 11 3 13',
  'M3 17h18 M5 17l6-10 5 10 M6 3l10 8 M4 2l4 1-1 3z M9 20a2 2 0 1 1-4 0 2 2 0 1 1 4 0 M19 20a2 2 0 1 1-4 0 2 2 0 1 1 4 0',
  'M2 10l7-6h6l6 6H2 M4 10v7h14v-7 M1 14h22 M8 20a2 2 0 1 1-4 0 2 2 0 1 1 4 0 M18 20a2 2 0 1 1-4 0 2 2 0 1 1 4 0'
 ];
 let side=true,auto=false,lastShot=-1,assigned=null;
 const buttons=formationNames.map((name,i)=>{
  const b=document.createElement('button');b.type='button';b.dataset.formation=i;
  b.innerHTML='<svg viewBox="0 0 24 24" aria-hidden="true" stroke="currentColor" stroke-width="1.45" stroke-linecap="round" stroke-linejoin="round" fill="none"><path d="'+signs[i]+'"/></svg><b>'+name+'<span class="tr-count"></span></b>';
  row.appendChild(b);
  b.onclick=()=>{
   cancel();
   const ids=sim.ids(side,i);
   if(!ids.length)return;
   const repeat=selection.length===ids.length&&ids.every(id=>selection.includes(id));
   const hero=lead(i,side);
   choose([hero.id,...ids.filter(id=>id!==hero.id)]);
   if(repeat||following!==null)setFollow(hero);
   say((side?'临川':'河冠')+' · '+name+' × '+ids.length+(repeat?'':'　再点近看'),1250);save()
  };
  return b
 });
 function lead(role,east){
  let best=null,high=-Infinity;
  for(const u of sim.units){
   if(!u.hp||u.role!==role||east!=null&&u.east!==east)continue;
   const score=(u.swing>0?2:0)+(u.partner!==null?2:0)+u.z*.28+u.walk+(u.slot===0?1:0);
   if(score>high){high=score;best=u}
  }
  return best
 }
 function cancel(){
  if(!auto)return;
  auto=false;lastShot=-1;action=null;following=null;pressed(tour,false);setText(tour,'自动巡场')
 }
 function switchMode(){
  cancel();assigned=sim;side=true;
  pressed(btn,!!sim.grand);
  row.hidden=scale.hidden=tour.hidden=!sim.grand;
  siege.hidden=true;
  radar.hidden=true;
  stage.classList.toggle('is-grand',!!sim.grand);
  setText(el('.tr-chapter b'),sim.grand?'千川原':'双河关');
  el('.tr-history').hidden=!!sim.grand;el('.tr-grand-history').hidden=!sim.grand;
  el('[role="dialog"]').setAttribute('aria-labelledby',sim.grand?'tr-chronicle':'tr-edict');
  refresh()
 }
 btn.onclick=()=>{desk.mode('grand');save()};
 function machines(){
  return selection.map(id=>sim.units[id]).filter(u=>u?.hp&&u.role>=6)
 }
 function inspectGate(g){
  cancel();following=null;
  const sign=g.east?1:-1;
  fly({x:g.x+sign*2,y:2.53,z:g.z,span:10.2,yaw:sign*51,pitch:18});
  say((g.east?'临川':'河冠')+'木关　'+g.hp+' / '+g.maxHp,1600)
 }
 siege.onclick=()=>{
  const carts=machines(),g=sim.gates[side?1:0];
  if(!g.hp||!carts.some(u=>!u.siege)){inspectGate(g);return}
  const ready=sim.phase==='ready';
  if(!sim.siege(selection))return;
  if(ready)clockStart=sim.time;
  say((paused?'继续后攻关':'已下令攻关')+' · '+carts.length+' 辆　点关名查看',1900);save()
 };
 scale.onclick=()=>{
  if(sim.phase!=='ready')return;
  const n=sim.perSide===36?72:sim.perSide===72?108:36;
  desk.mode('grand',true,true,n);
  say('重新列阵 · 双方各 '+n+' 个单位');save()
 };
 tour.onclick=()=>{
  if(auto){cancel();fly(homeView());return}
  if(sim.phase==='finished')return;
  choose([]);start();auto=true;lastShot=-1;action=null;
  setText(tour,'结束巡场');pressed(tour,true);until=0;save()
 };
 function refresh(){
  if(!sim.grand)return;
  if(assigned!==sim){assigned=sim;side=true;cancel()}
  if(selected())side=selected().east;
  const ready=sim.phase==='ready';
  if(sim.phase==='finished')cancel();
  setText(scale,sim.perSide+' 对 '+sim.perSide);
  scale.disabled=!ready;tour.disabled=sim.phase==='finished';
  const carts=machines(),g=sim.gates[side?1:0],order=g.hp>0&&carts.some(u=>!u.siege);
  siege.hidden=sim.phase==='finished'||!carts.length&&g.hp===g.maxHp;
  if(!siege.hidden){
   const name=order?'攻关':(g.east?'临川木关':'河冠木关')+' '+Math.ceil(100*g.hp/g.maxHp)+'%';
   if(siege.textContent!==name||!siege.hasAttribute('aria-label')){
    setText(siege,name);
    siege.setAttribute('aria-label',order?'攻关，命令已选器械进攻对方木关':'查看'+name)
   }
  }
  const counts=new Int16Array(8);
  for(const u of sim.units)if(u.east===side&&u.hp)counts[u.role]++;
  for(let i=0;i<8;i++){
   const b=buttons[i],n=counts[i];
   setText(b.lastElementChild.lastElementChild,String(n));
   const active=n>0&&n===selection.length&&selection.every(id=>sim.units[id].role===i);
   pressed(b,active);b.disabled=!n||sim.phase==='finished'
  }
  for(const army of armies){
   const east=army.dataset.army==='east';
   army.classList.toggle('is-mine',side===east);
   setText(army.querySelector('small'),side===east?'◆ 指挥':east?'东方':'西方')
  }
 }
 function direct(){
  if(!auto||paused||sim.phase!=='fighting')return;
  const order=[3,5,4,6,7,-1,0,3,5,1,4,-1],i=Math.floor(elapsed/4.9);
  if(lastShot===i)return;
  lastShot=i;
  const role=order[i%order.length],east=i%2===0;
  const target=lead(role,east)||lead(role);
  if(!target){following=null;fly({...homeView(),span:33,pitch:43});return}
  setFollow(target);
  action.to.span=role>=6?7.25:role===3?6.25:role===4?5.4:4.65;
  action.to.pitch=role===3?14:role===4?16:role>=6?21:15;
  if(role===4||role===6)action.to.yaw=target.east?-44:44;
  if(role===3&&elapsed<5)action.to.yaw=-16;
  if(action.duration>1){
   action.duration=930+Math.min(470,Math.hypot(target.x-view.x,target.z-view.z)*19);
   action.to.yaw=view.yaw+((action.to.yaw-view.yaw+540)%360-180)
  }
  say((target.east?'临川军':'河冠军')+' · '+formationNames[target.role],1150)
 }
 function overview(){
  radar.hidden=!sim.grand||view.span>=31||auto||height<202;
  if(radar.hidden)return;
  ctx.clearRect(0,0,252,162);
  for(const g of sim.gates){
   ctx.fillStyle=g.hp?(g.east?'#ff9270':'#8ebeff'):'#806c53';
   ctx.fillRect(g.east?0:244,58,8,28)
  }
  for(const u of sim.units)if(u.hp){
   const r=u.role>=6?3.4:u.role===3?2.6:2;
   ctx.fillStyle=selection.includes(u.id)?'#ffe399':u.east?'#ff7653':'#77bcff';
   ctx.fillRect(126+3*u.x-r,81+3*u.z-r,2*r,2*r)
  }
  ctx.strokeStyle='#ffedbd';ctx.lineWidth=2.5;ctx.beginPath();
  const x=126+view.x*3,z=81+view.z*3;
  ctx.arc(x,z,clamp(view.span*1.45,7,42),0,TAU);ctx.stroke()
 }
 radar.onclick=e=>{
  const r=radar.getBoundingClientRect();
  following=null;cancel();fly({...view,x:84*((e.clientX-r.left)/r.width-.5),z:54*((e.clientY-r.top)/r.height-.5),
   span:Math.max(13,view.span),pitch:Math.max(34,view.pitch)})
 };
 return {refresh,switchMode,cancel,direct,overview,lead,get auto(){return auto}}
}
