// The trade calendar is public. Every change is tied to the 10 Hz game clock.
const FordTrade=(()=>{
 'use strict';
 const goal=8,interval=650,first=400,lifetime=1200,radius=3.5;
 const names=['粮车','城契','矿车'],goods=['grain','deed','ore'];
 const rewards=[[60,0],[25,8],[0,20]];
 const distance=(a,b)=>Math.hypot(a.x-b.x,a.y-b.y);
 const present=(u,o)=>u.hp>0&&!u.working&&!u.assisting&&distance(u,o)<=radius;
 function departure(seed,id){
   const at=first+(id-1)*interval;
   if(at>12000)return null;
   // Each block visits all three towns. Its end and the next start never coincide.
   const block=Math.floor((id-1)/3),slot=(id-1)%3;
   const high=(Math.imul(seed^Math.imul(block+1,0x9e3779b9),0x85ebca6b)>>>23)&1;
   const lane=slot===0?1:slot===1?high*2:(1-high)*2;
   return {id,at,lane,x:42,y:7+18*lane,kind:goods[lane],value:lane===1&&at>=3600?2:1};
 }
 function init(s){
   s.trade={goal,next:departure(s.seed,1),carts:[],log:[]};
   const town=s.era==='industry'?['北仓站','中枢交易所','南矿站']:['北仓渡','中镇商会','南矿渡'];
   s.points.forEach((p,i)=>p.name=town[i]);
 }
 function find(s,id){
   if(!s.trade||!Number.isSafeInteger(id)||id<=0)return null;
   return s.trade.next?.id===id?s.trade.next:s.trade.carts.find(c=>c.id===id);
 }
 function release(s,cart){
   for(const u of s.units)if(u.convoyId===cart.id){
     delete u.convoyId;delete u.convoySlot;FordMap.stop(s,[u.id]);
   }
 }
 // A dedicated escort order survives capture changes. It can always be replaced
 // by any direct order. It never grants sight of hidden defenders.
 function steer(s,u,follow){
   const c=find(s,u.convoyId);
   if(!c){delete u.convoyId;delete u.convoySlot;return}
   if(u.waiting)return;
   const d=distance(u,c);
   const enemy=d<=radius+1?s.units.filter(v=>v.side!==u.side&&present(v,c)&&FordRules.isVisible(s,u.side,v))
     .sort((a,b)=>distance(a,u)-distance(b,u)||a.id-b.id)[0]:null;
   const end=u.route?.at(-1);
   if(enemy){
     if(distance(u,enemy)<=u.reach&&FordMap.visible(u,enemy,s.tick)){
       if(end)FordMap.stop(s,[u.id]);
     }else if(!end||distance(end,enemy)>.7)follow(s,u,enemy);
     return;
   }
   const sign=u.side?1:-1,slot=u.convoySlot||0;
   const offset=slot%3===0?0:slot%3===1?-.85:.85;
   // Keep entire squads on the traversable bridge even when following a moving cart.
   const dest={x:c.x+sign*(c.moving?.9:0)-sign*Math.floor(slot/3)*.52,y:c.y+offset};
   if(distance(dest,u)<.55){
     if(end)FordMap.stop(s,[u.id]);return;
   }
   if(!end||distance(end,dest)>.8)follow(s,u,dest);
 }
 function note(s,cart,side,emit,code,body){
   emit(s,side,code,names[cart.lane]+' · '+body,cart.x,cart.y);
 }
 function spawn(s,next,emit){
   const {at,...spec}=next;
   const cart={...spec,owner:s.points[next.lane].active,expires:at+lifetime,
     moving:false,contested:false,challenger:-1,progress:0,speed:0,changes:0};
   s.trade.carts.push(cart);
   s.trade.next=departure(s.seed,cart.id+1);
   note(s,cart,-1,emit,'trade',cart.owner<0?'等待接应':s.factions[cart.owner]+'接货',cart.x,cart.y);
 }
 function claim(s,c,emit){
   let mask=0;
   for(const u of s.units)if(present(u,c))mask|=1<<u.side;
   c.contested=mask===3;
   const side=mask===1?0:mask===2?1:-1;
   if(side<0||side===c.owner){
     c.progress=0;c.challenger=-1;
   }else{
     if(c.challenger!==side){c.challenger=side;c.progress=0}
     c.progress+=c.owner<0?10/3:2;
     if(c.progress>=99.99999){
       const stolen=c.owner>=0;
       if(stolen)c.changes++;
       c.owner=side;c.progress=0;c.challenger=-1;
       note(s,c,-1,emit,'trade',s.factions[side]+(stolen?'夺回货物':'接货'));
     }
   }
   c.moving=side>=0&&c.owner===side;
   c.speed=c.moving?(s.players[side].charter==='relay'?.85:.68):0;
   if(c.moving)c.x=Math.round((c.x+(side?1:-1)*c.speed*.1)*10000)/10000;
   return c.x<=14||c.x>=70;
 }
 function step(s,emit){
   const t=s.trade;
   if(t.next&&t.next.at===s.tick)spawn(s,t.next,emit);
   else if(t.next&&t.next.at-s.tick===150)note(s,t.next,-1,emit,'trade',s.points[t.next.lane].name+' 15 秒后发车');
   const remain=[];
   for(const c of t.carts){
     const expired=c.expires<=s.tick;
     if(!expired&&!claim(s,c,emit)){remain.push(c);continue}
     release(s,c);
     const side=expired?-1:c.owner;
     t.log.push({id:c.id,lane:c.lane,side,value:c.value,tick:s.tick,changes:c.changes});
     if(expired){note(s,c,-1,emit,'trade','超时撤离');continue}
     const [food,metal]=rewards[c.lane],p=s.players[side];
     p.food+=food;p.metal+=metal;
     s.score[side]+=c.value;
     note(s,c,-1,emit,'trade',s.factions[side]+'交付 +'+c.value+' 票');
   }
   t.carts=remain;
 }
 // Validate the schedule and outcome ledger for local saves and received LAN state.
 function valid(s){
   if(s.mode!=='trade')return s.trade==null;
   const t=s.trade,seat=v=>[-1,0,1].includes(v),num=Number.isSafeInteger;
   if(!t||s.lease||t.goal!==goal||!Array.isArray(t.carts)||t.carts.length>2||
      !Array.isArray(t.log)||t.log.length>18||!Array.isArray(s.players)||!Array.isArray(s.score))return false;
   const sent=Math.max(0,Math.floor((s.tick-first)/interval)+1);
   const next=departure(s.seed,sent+1);
   const same=(o,w)=>w&&o&&Object.keys(w).every(k=>o[k]===w[k]);
   if(next?!same(t.next,next):t.next!==null)return false;
   const done=[0,0],ids=new Set();
   for(const item of t.log.concat(t.carts)){
     if(!num(item?.id)||item.id<1||item.id>sent||ids.has(item.id)||!num(item.changes)||item.changes<0)return false;
     ids.add(item.id);
     const spec=departure(s.seed,item.id);
     if(!spec||item.value!==spec.value||item.lane!==spec.lane)return false;
   }
   if(ids.size!==sent)return false;
   for(const l of t.log){
     if(!seat(l.side)||!num(l.tick)||l.tick>s.tick||l.tick<first+(l.id-1)*interval)return false;
     if(l.side>=0)done[l.side]+=l.value;
   }
   for(const c of t.carts){
     const r=departure(s.seed,c.id);
     if(c.kind!==r.kind||c.y!==r.y||!Number.isFinite(c.x)||c.x<=14||c.x>=70||
       !seat(c.owner)||!seat(c.challenger)||!Number.isFinite(c.progress)||c.progress<0||c.progress>=100||
       typeof c.moving!=='boolean'||typeof c.contested!=='boolean'||![0,.68,.85].includes(c.speed)||
       c.expires!==r.at+lifetime||c.expires<=s.tick)return false;
   }
   for(const p of s.players)if(p&&(![null,'guild','relay'].includes(p.charter)||!num(p.charterReady)||!num(p.guildNext)))return false;
   return done.every((n,i)=>n===s.score[i])&&s.units.every(u=>u.convoyId==null||
     (find(s,u.convoyId)&&num(u.convoySlot)&&u.convoySlot>=0&&u.convoySlot<(s.nextUnitId||Number.MAX_SAFE_INTEGER)));
 }
 return {init,find,step,steer,valid,names,rewards,goal};
})();
