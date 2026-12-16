// Merchant-road decisions use the public timetable, public carts and the same
// expiring sightings as the player. All changes to play go through issue().
const FordTradeAI=(()=>{
  'use strict';
  const distance=(a,b)=>Math.hypot(a.x-b.x,a.y-b.y);
  const pace=u=>FordMap.speed(u.role,'plain')||1;
  const fast=u=>u.role==='scout'||u.role==='cavalry';
  const point=(x,y)=>({x,y});
  const health=u=>u.hp/u.maxHp;
  // Project a moving delivery only as far as its public finish line. Search
  // the first second at which a squad can reach the 3.5-tile contest radius.
  function intercept(cart,unit,side,tick){
    const end=side?14:70,rate=cart.speed||.68;
    const available=Math.min((cart.expires-tick)/10,Math.abs(end-cart.x)/rate);
    const speed=pace(unit),dir=side?-1:1;
    for(let t=0;t<available;t++){
      const x=cart.x+dir*rate*t;
      if(Math.hypot(unit.x-x,unit.y-cart.y)<=3.35+t*speed)
        return {t,x,y:cart.y};
    }
    return null;
  }

  function think(s,side,brain,issue,team){
    if(s.mode!=='trade'||!s.trade||s.result)return;
    const {tick,trade}=s,d=s.difficulty??1,player=s.players[side];
    const home=s.buildings.find(b=>b.side===side&&b.kind==='base');
    if(!home||home.hp<=0)return;
    const seen=Object.values(s.lastSeen[side]).filter(v=>v.until>tick&&tick>=v.tick);
    const near=(p,r)=>seen.filter(v=>distance(p,v)<=r);
    const friends=team.filter(u=>u.side===side&&u.hp>0);
    const free=friends.filter(u=>!u.working&&!u.assisting);
    const old=brain.assignments;
    for(const id in old)if(!friends.some(u=>u.id===+id))delete old[id];
    const threats=near(home,[8,11,14][d]).sort((a,b)=>distance(a,home)-distance(b,home));
    const critical=threats.length&&(health(home)<.48||distance(threats[0],home)<4);
    const next=trade.next;
    const announced=next&&next.at>=tick&&(next.at-tick)<=[160,450,650][d];
    const carts=trade.carts.filter(c=>c.expires>tick);
    const deciding=c=>Math.max(...s.score)+c.value>=trade.goal;
    const friendly=carts.some(c=>c.owner===side);
    const owned=s.points.filter(p=>p.active===side).length;
    // An early guild pays for reinforcements. Prefer the faster delivery when
    // supplies are sufficient, a valuable cart is secured, or victory is near.
    const relay=d>0&&(
      carts.some(c=>c.owner===side&&(deciding(c)||c.value>1))||
      friendly&&friends.length>=4||friends.length>=6&&owned>=1||
      announced&&deciding(next)&&s.points[next.lane].active===side);
    brain.tradeCharter=relay?'relay':'guild';
    if(!s.lease&&player.charter!==brain.tradeCharter&&tick>=player.charterReady)
      issue(s,side,{type:'charter',branch:brain.tradeCharter});

    let plan='';
    function send(u,key,index,cmd,reason){
      const a=old[u.id],dest=cmd.points?.[0];
      const unchanged=a?.key===key&&(!dest||distance(a,dest)<1.4);
      const following=cmd.type==='convoy'&&u.convoyId===cmd.target;
      const holding=cmd.type!=='convoy'&&(u.route?.length||u.engaged||
        (dest?distance(u,dest)<1.65:distance(u,home)<7));
      if(!following&&!(unchanged&&(holding||tick-a.at<36))){
        const err=issue(s,side,{...cmd,ids:[u.id]});
        brain.trace.push({tick,id:u.id,index,reason:err||reason,visible:seen.length});
        if(brain.trace.length>12)brain.trace.shift();
        if(err)return false;
        old[u.id]={key,index,at:tick,...dest};
      }
      if(!plan)plan=reason;
      free.splice(free.indexOf(u),1);
      return true;
    }
    // Prefer retaining an existing assignment over re-routing every two
    // seconds. A fast squad matters most for an imminent departure or theft.
    function choose(dest,key,rapid=false,eligible=()=>true){
      let pick=null,best=Infinity;
      for(const u of free){
        if(!eligible(u))continue;
        const score=distance(u,dest)/pace(u)+(u.waiting?3:0)+
          (1-health(u))*5+(u.engaged?3:0)-
          (old[u.id]?.key===key?9:0)-(fast(u)&&rapid?10:0);
        if(score<best){pick=u;best=score}
      }
      return pick;
    }
    const advance=(u,key,index,dest,reason)=>send(u,key,index,
      {type:'advance',points:[point(dest.x,dest.y)]},reason);

    if(d&&!critical)for(const u of [...free]){
      if(health(u)<.2||old[u.id]?.key==='rest'&&health(u)<.78)
        send(u,'rest',4,{type:'return'},'回营休整');
    }
    if(threats.length){
      const defenders=Math.min(free.length,critical?threats.length+2:threats.length);
      for(let i=0;i<defenders;i++){
        const v=threats[i%threats.length],dest=tick-v.tick<50?v:home;
        const u=choose(dest,'home');
        if(u)advance(u,'home',4,dest,'保护主城');
      }
    }

    const tasks=carts.map(c=>{
      const ally=c.owner===side,enemy=c.owner===1-side;
      const pressure=near(c,6).length;
      const atRisk=deciding(c)&&c.owner>=0&&s.score[c.owner]+c.value>=trade.goal;
      const priority=(atRisk?120:0)+c.value*19+(enemy?12:ally?10:0)+
        (c.contested?9:0)+Math.min(3,pressure)*3;
      return {c,ally,enemy,pressure,priority,atRisk,assigned:0};
    }).sort((a,b)=>b.priority-a.priority||a.c.id-b.c.id);
    function assignCart(task){
      const {c,ally,enemy}=task,key='cart-'+c.id;
      const racing=enemy&&c.moving&&!c.contested;
      const feasible=u=>!racing||!d||!!intercept(c,u,side,tick);
      const u=choose(c,key,!ally&&!task.assigned,feasible);
      if(!u)return false;
      // A second squad on hard can move ahead of a moving enemy cart. Hand
      // it over to automatic following as soon as it reaches the route.
      if(d===2&&racing&&task.assigned===1&&distance(c,u)>5){
        const lead=intercept(c,u,side,tick);
        if(lead&&lead.t>=4&&distance(lead,u)>2&&
           advance(u,'lead-'+c.id,c.lane,lead,'前往交割线截车')){
          task.assigned++;return true;
        }
      }
      const reason=(ally?'护送':enemy?'截回':'争取')+s.points[c.lane].name+'商队';
      if(!send(u,key,c.lane,{type:'convoy',target:c.id},reason))return false;
      task.assigned++;return true;
    }
    let waiting=0;
    function reserve(){
      if(!announced)return false;
      const p=s.points[next.lane],key='cart-'+next.id;
      const u=choose(p,key,!waiting);
      if(!u)return false;
      const ok=send(u,key,next.lane,{type:'convoy',target:next.id},'预接'+p.name+'商队');
      if(ok)waiting++;
      return ok;
    }
    // Keep the current cargo moving before sending reinforcements elsewhere.
    for(const task of tasks)if(free.length)assignCart(task);
    if(tasks[0]?.atRisk&&free.length)assignCart(tasks[0]);
    if(announced&&free.length&&(!tasks.length||d===2||next.at-tick<250))reserve();
    for(const task of tasks){
      const quota=task.atRisk?friends.length:
        1+Math.min(4,task.pressure)+(task.c.contested||!task.ally?1:0);
      while(free.length&&task.assigned<quota&&assignCart(task)){}
    }
    if(announced){
      const quota=Math.min(4,2+near(s.points[next.lane],6).length);
      while(free.length&&waiting<quota&&reserve()){}
    }

    // Only commit surplus squads to the publicly known opposing stronghold
    // when the trade routes are secure. No enemy building stats are read.
    if(d===2&&owned>=2&&!threats.length&&friends.length>=6&&free.length>=2){
      const dest=point(side?6:78,25);
      for(let i=0;i<2;i++){
        const u=choose(dest,'pressure');
        if(u)advance(u,'pressure',3,dest,'牵制对岸主城');
      }
    }
    const count=[0,0,0];
    for(const u of [...free]){
      let lane=0,best=-Infinity;
      for(const [i,p] of s.points.entries()){
        const key='lane-'+i;
        const score=(p.active===side?0:14)+(i===brain.style?3:0)+
          (announced&&next.lane===i?16:0)+(old[u.id]?.key===key?8:0)-
          distance(u,p)/pace(u)*.35-count[i]*18;
        if(score>best){lane=i;best=score}
      }
      const p=s.points[lane],offset=u.base==='bow'?(side?1.4:-1.4):0;
      const dest=point(p.x+offset,p.y+((u.formationSlot||u.id)%3-1)*.35);
      if(advance(u,'lane-'+lane,lane,dest,'控制'+p.name))count[lane]++;
    }
    brain.plan=plan||'观察商路';
  }
  return {think};
})();
