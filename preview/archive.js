// Persistence is included only in the standalone page and the Android build.
// Each mode has a separate manual checkpoint and an independent active slot.
archive=(()=>{
 const panel=el('.tr-archive'),status=el('.tr-fileinfo'),load=el('.tr-load');
 const write=el('.tr-write'),read=el('.tr-read'),resume=el('.tr-resume');
 const slot=manual=>'com.zhuiyun.zhulu.v1.'+(sim.grand?'grand.':sim.campaign?'war.':'arena.')+(manual?'manual':'auto');
 const get=manual=>JSON.parse(localStorage.getItem(slot(manual)));
 let due=0,prior=null,away=null,busy=false;
 panel.hidden=false;
 function persist(manual,advance=false){
  try{
   const data={at:Date.now(),advance,clockStart,slow,view,sim:sim.snapshot()};
   localStorage.setItem(slot(manual),JSON.stringify(data));return true
  }catch{
   setText(status,'保存失败，请检查本地存储空间或浏览器设置。');return false
  }
 }
 function inspect(){
  try{
   const summary=manual=>{
    const data=get(manual);
    if(!data)return '无';
    const seconds=Math.floor(Math.max(0,data.sim.time-data.clockStart));
    return data.sim.phase==='ready'?'布阵':Math.floor(seconds/60)+'分'+seconds%60+'秒'
   };
   const a=summary(true),b=summary(false);
   read.disabled=a==='无';resume.disabled=b==='无';
   setText(status,(sim.grand?'大会战':sim.campaign?'争夺战':'演武场')+'　手动 '+a+'　自动 '+b)
  }catch{setText(status,'无法读取本地存档，仍可继续游玩。')}
  write.disabled=sim.phase==='finished'
 }
 function tick(){
  if(prior!==sim){prior=sim;due=sim.time+5}
  if(sim.phase==='fighting'&&!paused&&sim.time>=due){
   persist(false);due=sim.time+5
  }
 }
 function catchUp(at,stop){
  // Replay regular simulation steps, without rendering past frames. Batch work
  // for long absences so the phone can still service input and lifecycle events.
  const start=sim.time;
  let remaining=Math.max(0,Math.floor((Date.now()-at)*.060*(slow?.4:1)));
  if(!remaining||sim.phase!=='fighting')return;
  busy=true;stage.inert=true;
  const before=load.textContent;
  setText(load,'同步战局…');load.hidden=false;
  function batch(){
   const count=Math.min(remaining,sim.grand?120:600);
   for(let i=0;i<count&&sim.phase==='fighting';i++)sim.step(1/60);
   remaining-=count;
   if(remaining>0&&sim.phase==='fighting'){requestAnimationFrame(batch);return}
   elapsed=sim.time-clockStart;last=0;acc=0;busy=false;stage.inert=false;
   paused=stop&&sim.phase==='fighting';
   selection=[];following=null;action=null;beacon=null;
   load.hidden=true;setText(load,before);
   say('离开期间推进 '+Math.floor(sim.time-start+.001)+' 秒'+(paused?' · 已暂停':''),2500);
   if(sim.phase==='fighting')persist(false)
  }
  batch()
 }
 function restoreFile(manual){
  try{
   const file=get(manual);
   if(!file||!Number.isFinite(file.at)||file.at<=0||!Number.isFinite(file.clockStart)||
     file.clockStart<0||file.clockStart>file.sim.time||
     !Object.keys(startView).every(k=>Number.isFinite(file.view[k])))throw Error('invalid save');
   const recovered=sim.grand?restoreGrandBattle(file.sim):sim.campaign?restoreCampaign(file.sim):restoreSkirmish(file.sim);
   desk.mode(recovered.grand?'grand':!!recovered.campaign,recovered.playerEast,true,recovered.perSide);
   sim=recovered;paused=sim.phase==='fighting';slow=file.slow===true;
   clockStart=file.clockStart;elapsed=sim.phase==='ready'?0:sim.time-clockStart;
   for(const k of Object.keys(startView))view[k]=file.view[k];
   within();desk.reveal(false);resize();
   say(paused?'已读取存档 · 点继续开战':'已恢复布阵',2200);
   if(!manual&&file.advance)catchUp(file.at,true)
  }catch{setText(status,'存档损坏或版本不兼容，当前战局已保留。')}
 }
 write.onclick=()=>{
  if(!persist(true))return;
  paused=sim.phase==='fighting';persist(false);desk.reveal(false);
  say(paused?'已存档并暂停 · 点继续开战':'已保存布阵',2400)
 };
 read.onclick=()=>restoreFile(true);resume.onclick=()=>restoreFile(false);
 document.addEventListener('visibilitychange',()=>{
  if(busy)return;
  if(document.hidden){
   // Some hosts announce hidden both at suspension and immediately before
   // unloading. The second event must not replace the original timestamp.
   if(away!==null)return;
   const running=sim.phase==='fighting'&&!paused&&!desk.reading;
   away=running?Date.now():null;
   if(sim.phase==='fighting')persist(false,running);
   last=0
  }else{
   const at=away;away=null;last=0;
   if(at!==null&&sim.phase==='fighting'&&!paused)catchUp(at,false)
  }
 });
 return {tick,inspect,get busy(){return busy}}
})();
