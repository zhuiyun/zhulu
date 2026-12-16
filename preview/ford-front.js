// A region lends existing squads to a single tactical battle. The lease is part of
// the realm save so a manual rewind always restores both sides of the transfer.
const FordFront=(()=>{
 const roster=['guard','bow','scout','pike','cavalry','guard','bow','guide','guard','medic','pike','cavalry'];
 function init(front) {
   const battle=FordGame.create({era:front.era,seed:front.seed,map:front.map,factions:front.factions});
   battle.units=[];battle.nextUnitId=1;delete battle.explored;
   battle.lease={token:front.token,region:front.region,origin:[[],[]]};
   const ranks=[0,-2,2,-4,4,-6,6,-8,8,-10,10,12];
   // Keep the first rank stable for older campaigns. Further ranks use the
   // dry part of the same bank. Large levies tighten spacing, never lose IDs.
   const positions=ranks.map(dy=>[11,25+dy]);
   const needed=Math.max(front.attack,front.defense);
   for(const step of [2,1,.5,.25]){
     if(positions.length>=needed)break;
     const taken=new Set(positions.map(p=>p.join()));
     for(let x=17;x>=1&&positions.length<needed;x-=step)for(let j=0;j<=48/step&&positions.length<needed;j++){
       const y=25+(j%2?1:-1)*Math.ceil(j/2)*step;
       if(taken.has([x,y].join())||battle.buildings.some(b=>b.side===0&&Math.hypot(x-b.x,y-b.y)<2.5))continue;
       if(FordMap.canWalk(x,y,'guard',0)&&FordMap.canWalk(84-x,y,'guard',0))positions.push([x,y]);
     }
   }
   for(const [side,n] of [front.attack,front.defense].entries()){
     const p=battle.players[side];
     p.food=0;p.metal=0;p.level=n>9?3:2;p.faction=front.factions[side];
     battle.factions[side]=p.faction;
     for(let i=0;i<n;i++){
       const [x,y]=positions[i%positions.length];
       const u=FordRules.spawn(battle,side,roster[i%roster.length],side?84-x:x,y);
       battle.lease.origin[side].push(u.id);
     }
   }
   // A settlement with a single garrison still needs an attainable objective.
   battle.lease.required=Math.min(front.attack,front.defense)===1?1:2;
   if(!front.defense)battle.result={winner:0,reason:'守军已撤离',tick:0};
   return FordRules.reveal(battle);
 }
 function remaining(b){
   return b.lease.origin.map((ids,i)=>b.units.filter(u=>u.side===i&&u.hp>0&&ids.includes(u.id)).length);
 }
 function check(front,b){
   if(!b||b.lease?.token!==front.token||b.era!==front.era||b.map!==front.map||
      b.seed!==front.seed||b.lease.origin[0].length!==front.attack||b.lease.origin[1].length!==front.defense||
      new Set(b.units.map(u=>u.id)).size!==b.units.length||remaining(b).reduce((a,n)=>a+n,0)!==b.units.length)
     throw Error('前线队伍和地区记录不匹配');
 }
 function open(context,now=Date.now()){
   const {s:world,front}=context;
   if(world.front!==front||!front?.token)throw Error('没有可接管的前线');
   const prev=front.resume;
   const battle=prev?FordGame.restore(JSON.stringify(prev.state)):init(front);
   check(front,battle);
   const live=!!prev?.running&&!world.paused;
   const pause=!!prev&&!live;
   const run={world,front,battle,returnToWorld:context.onReturn,wall:now,paused:pause,closed:false};
   front.resume={state:battle,at:now,running:!pause};
   if(live)catchUp(run,now-Math.max(prev.at,context.wall||0));
   return run;
 }
 function step(run){
   const b=run.battle;
   if(b.result||run.closed)return;
   FordGame.step(b,[1]);
   if(b.tick%10===0)Realm.advance(run.world,1);
   if(b.commands.length>200)b.commands.splice(0,100);
 }
 function catchUp(run,elapsedMs){
   if(run.closed||elapsedMs<=0||!Number.isFinite(elapsedMs))return 0;
   const b=run.battle,from=b.tick;
   const count=Math.min(12000-from,Math.floor(elapsedMs/100));
   for(let i=0;i<count&&!b.result;i++)step(run);
   return (b.tick-from)/10;
 }
 function save(run,storage,running,now=Date.now()){
   if(run.closed||run.front!==run.world.front)return false;
   run.front.resume={state:run.battle,at:now,running:!!running&&!run.battle.result};
   run.wall=now;
   return Realm.save(storage,run.world,'auto',now);
 }
 function leave(run,mode,storage,now=Date.now()){
   if(run.closed||run.world.front!==run.front)return '此地已结算';
   const b=run.battle;check(run.front,b);
   if(mode==='result'&&!b.result)return '战斗仍在进行中';
   const result=b.result||mode==='withdraw'?{token:run.front.token,winner:b.result?.winner??-1,remaining:remaining(b)}:null;
   if(!save(run,storage,false,now))return '全境存档失败，已保留现场';
   const error=run.returnToWorld(result,now);
   if(typeof error==='string'&&error)return error;
   run.closed=true;return '';
 }
 return {open,remaining,step,catchUp,save,leave};
})();
