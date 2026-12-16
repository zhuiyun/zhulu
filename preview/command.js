// Each mode retains its own encounter until the page is closed.
function commandDesk(){
 const roleNames=['重卫','游锋','阵卫'],memo=new Map(),slots=[...root.querySelectorAll('[data-role]')];
 const menu=el('.tr-dispatch'),report=el('.tr-lore'),supply=el('.tr-supply');
 const enlist=el('.tr-enlist'),camp=el('.tr-camp'),change=el('.tr-swap');
 const demo=el('.tr-demo'),war=el('.tr-war'),row=el('.tr-command'),hint=el('.tr-help');
 const basicHelp=hint.textContent,feedback=el('.tr-result');
 const sideLabel=east=>east?'临川':'河冠';
 const side=east=>sim.sides[east?0:1],human=()=>side(sim.playerEast);
 const finalText=()=>sim.winner===null?'白塔院延后裁决，旧桥仍由六家共管。':
  sim.winner?'临川取得桥契，千桥会免去雾港粮船一季桥税。':'河冠收回桥税，赤岩的商队改走长原。';
 let recruiting=false;
 const tags=[0,1,2].map(i=>{
  const b=document.createElement('button');
  b.type='button';b.className='tr-site';b.hidden=true;
  b.onclick=()=>{
   const site=sim.sites[i];
   if(!selection.length){say('先选分队，再点「'+site.name+'」驻守');return}
   if(sim.move(selection,sim.playerEast?-.62:.62,site.z)){
    beacon={x:site.x,z:site.z,id:null,time:sim.time};
    say(selection.length+' 人驻守 · '+site.name,1050)
   }
  };
  field.appendChild(b);return b
 });
 function button(b,title,caption){
  if(!b.firstElementChild){
   b.replaceChildren(document.createElement('span'),document.createElement('small'))
  }
  setText(b.firstElementChild,title);setText(b.lastElementChild,caption)
 }
 function mode(want,east=true,reset=false,n=72){
  if(!reset&&want===modeKey())return;
  parade.cancel();
  if(!reset)memo.set(modeKey(),{sim,clockStart,paused,slow,elapsed,acc,selection,following,view:{...view}});
  const prior=reset?null:memo.get(want);
  if(prior){
   ({sim,clockStart,paused,slow,elapsed,acc,selection,following,view}=prior)
  }else{
   sim=want==='grand'?createGrandBattle(undefined,n):want?createCampaign(undefined,east):createSkirmish();clockStart=0;acc=0;elapsed=0;
   selection=[];following=null;paused=false;slow=false;view={...homeView()}
  }
  recruiting=false;last=0;beacon=null;action=null;until=0;
  oldScene='';
  pressed(demo,want===false);pressed(war,want===true);
  row.hidden=!sim.campaign;stage.classList.toggle('is-war',!!sim.campaign);
  parade.switchMode();
  for(const t of tags)t.hidden=true;
  for(const b of armies){
   const east=b.dataset.army==='east',enemy=sim.campaign&&sim.playerEast!==east;
   b.classList.toggle('is-mine',!!sim.campaign&&!enemy);
   b.setAttribute('aria-label',(enemy?'查看敌方':'全选')+sideLabel(east)+'军')
  }
  setText(hint,sim.grand?'点军徽换边，点兵种选整队，再点一次近看。点地面移动。':want?'选分队，点据点名驻守。先得 180 分的一方夺得桥契。':basicHelp);
  if(sim.campaign&&!prior)say('指挥'+sideLabel(sim.playerEast)+'军 · 选分队后点据点名驻守',2600);
  refresh();resize()
 }
 function reveal(open){
  menu.hidden=!open;report.setAttribute('aria-expanded',String(open));
  for(const box of stage.children)if(box!==menu)box.inert=open;
  if(open){
   setText(el('.tr-fate'),sim.campaign&&sim.phase==='finished'?finalText():
    '明日白塔院裁决桥契。今夜雾港粮船靠岸，赤岩商队滞留北岸。谁先控制这三处渡运要地，谁就能让自己的旧约作数。');
   archive?.inspect();
   el('.tr-return').focus()
  }else{last=0;report.focus()}
 }
 report.onclick=()=>reveal(true);
 menu.onclick=e=>{if(e.target===menu)reveal(false)};
 el('.tr-return').onclick=()=>reveal(false);
 menu.onkeydown=e=>{if(e.key==='Escape')reveal(false)};
 demo.onclick=()=>{mode(false);save()};
 war.onclick=()=>{mode(true);save()};
 change.onclick=()=>{mode(true,!sim.playerEast,true);save()};
 enlist.onclick=()=>{
  recruiting=!recruiting;refresh();
  say(recruiting?'选择要征募的兵种 · 每人 40 军需':'点兵种选择整队',1350)
 };
 camp.onclick=()=>{
  if(sim.improve())say('营地升至二级 · 训练用时 4.6 秒');
  else say('升级需要 80 军需');
  refresh()
 };
 slots.forEach((b,i)=>b.onclick=()=>{
  if(recruiting){
   const ok=sim.order(i);
   if(ok){recruiting=false;say(roleNames[i]+'已入队 · 训练队列 '+human().queue.length+'/3')}
   else say(human().queue.length===3?'训练队列已满':'军需不足 · 每人 40');
   refresh();return
  }
  const ids=sim.units.filter(u=>u.east===sim.playerEast&&u.role===i&&u.hp>0).map(u=>u.id);
  if(ids.length){choose(ids);say(roleNames[i]+' '+ids.length+' 人 · 克制'+roleNames[(i+1)%3],1050);save()}
  else say('当前没有'+roleNames[i]+'，点「募兵」补充');
 });
 function refresh(){
  const end=sim.phase==='finished',war=!!sim.campaign;
  change.hidden=!war||sim.phase!=='ready'||human().stock<120;
  if(sim.grand){parade.refresh();return}
  for(const b of armies){
   const east=b.dataset.army==='east';
   setText(b.querySelector('small'),war?Math.floor(side(east).score+1e-8)+' / '+sim.goal:east?'东方':'西方')
  }
  if(!war)return;
  const state=human(),job=state.queue[0];
  const speed=sim.sites[1].owner===state.east?1.25:1;
  setText(supply.firstElementChild,'军需 '+Math.floor(state.stock+1e-8));
  setText(supply.lastElementChild,job?roleNames[job.role]+(job.left<=0?'候补':' '+Math.ceil(job.left/speed)+'s')+(state.queue.length>1?' +'+(state.queue.length-1):''):sideLabel(state.east)+'军 · 我方');
  slots.forEach((b,i)=>{
   const own=sim.units.filter(u=>u.east===sim.playerEast&&u.role===i&&u.hp>0);
   button(b,roleNames[i],recruiting?'募 '+sim.cost:own.length+' 人');
   pressed(b,!recruiting&&!!own.length&&own.length===selection.length&&own.every(u=>selection.includes(u.id)));
   b.disabled=end
  });
  pressed(enlist,recruiting);button(enlist,recruiting?'返回':'募兵',recruiting?'分队':state.queue.length+'/3');
  button(camp,state.level===2?'已升级':'升营',state.level===2?'二级':String(sim.upgradeCost));
  camp.disabled=end||state.level===2;enlist.disabled=end;
  if(end){
   if(!feedback.firstElementChild)feedback.replaceChildren(document.createElement('div'),document.createElement('small'));
   setText(feedback.firstElementChild,sim.winner===null?'双方同分':sideLabel(sim.winner)+'夺得桥契');
   setText(feedback.lastElementChild,sim.winner===null?'白塔院延后裁决':sim.winner?'雾港粮船免税一季':'赤岩商队转道长原')
  }
 }
 function map(){
  if(!sim.campaign)return;
  sim.sites.forEach((site,i)=>{
   const {x,z,progress:p,owner}=site,tag=tags[i];
   const color=owner===null?'#ffdf9f':owner?'#ff8661':'#7fc9ff';
   ring(paths,x,z,sim.radius,color+'20',0,true);
   ring(paths,x,z,sim.radius,'#211e168c',3.5);
   ring(paths,x,z,sim.radius,color,1.7);
   const at=point(x-3.65,.04,z);
   // Keep the capture area available for precise taps, including on narrow screens.
   const mid=point(x,0,z);
   if(view.yaw===0&&view.span>17){
    at.x=mid.x-Math.max(mid.scale*2.5+39,mid.scale*3.65);
    if(height<345&&width>height*1.53)at.x=mid.x-Math.min(width*.37,mid.scale*11+32);
    if(i===0&&width<height*1.53&&height<345)at.x=mid.x;
    if(i===1)at.y=Math.min(at.y,height/2-45);
    if(i===2)at.y=Math.max(at.y,height/2+46)
   }
   tag.hidden=view.span<13.5||at.d<.8||at.x<30||at.x>width-30||at.y<14||at.y>height-14;
   if(tag.hidden)return;
   tag.style.left=Math.round(at.x)+'px';tag.style.top=Math.round(at.y)+'px';
   tag.style.color=color;tag.style.setProperty('--occupation',Math.abs(p)*100+'%');
   tag.style.setProperty('--faction',p>0?'#ff8164':'#81c4ff');
   tag.disabled=sim.phase==='finished';
   setText(tag,(owner===null?'':owner?'临 · ':'河 · ')+site.name)
   if(at.x<mid.x-100&&height<345){
    paths.beginPath();paths.moveTo(at.x+26,at.y);
    paths.lineTo(mid.x-mid.scale*sim.radius,mid.y);
    paths.strokeStyle=color+'a0';paths.lineWidth=1.2;paths.stroke()
   }
  })
 }
 return {mode,refresh,map,reveal,get reading(){return !menu.hidden}}
}
