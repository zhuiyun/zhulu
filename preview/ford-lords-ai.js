// Development, neutral camps and strongholds. The planner has no private
// opponent state: only the map, own economy and lastSeen[side] are inputs.
const FordLordsAI=(()=>{
  'use strict';
  const pos=(x,y)=>({x,y});
  const distance=(a,b)=>Math.hypot(a.x-b.x,a.y-b.y);
  const worker=u=>u.base==='builder'||u.kind==='builder'||u.kind==='mason';
  const ratio=u=>u.hp/u.maxHp;
  const laneY=[7,25,43];

  function harvest(s,side,workers,base,sites,player,send){
    const sources=(s.resources||[]).filter(r=>r.left>0);
    const depots=sites.filter(b=>b.ready&&(b.kind==='mine'||b.kind==='base'));
    const cost=r=>Math.min(...depots.map(b=>distance(b,r)),distance(base,r));
    const byId=new Map(sources.map(r=>[r.id,r]));
    const assigned=new Map();
    let miners=0;
    for(const u of workers){
      const r=byId.get(u.harvest?.target);
      if(!r)continue;
      assigned.set(r.id,(assigned.get(r.id)||0)+1);
      if(r.kind==='ore')miners++;
    }
    const shortage=player.metal<(player.level>=2?65:30);
    const wantOre=workers.length<2||player.metal>225&&player.food<200?0:Math.min(workers.length-1,
      player.metal>135?1:
      shortage&&workers.length>=4?2:workers.length>=6?2:1);
    for(const u of workers){
      if(u.buildSite||u.working||u.harvest&&(u.load?.amount||u.harvest.phase==='return'))continue;
      const current=byId.get(u.harvest?.target);
      if(current){
        // Rebalance only on a fresh outward journey. Never erase a gathering
        // timer, interrupt construction or abandon a carried load.
        if(u.harvest.phase!=='out'||!depots.some(b=>distance(u,b)<=5))continue;
        if(current.kind==='ore'?miners<=wantOre:miners>=wantOre)continue;
      }
      const ore=miners<wantOre;
      let pick=null,best=Infinity;
      for(const r of sources){
        const score=(ore===(r.kind==='ore')?0:80)+cost(r)+distance(r,u)*.25+
          (assigned.get(r.id)||0)*1.3;
        if(score<best){pick=r;best=score}
      }
      if(!pick||current?.id===pick.id)continue;
      if(send({type:'gather',ids:[u.id],target:pick.id},'调配采集')){
        if(current){
          assigned.set(current.id,assigned.get(current.id)-1);
          if(current.kind==='ore')miners--;
        }
        assigned.set(pick.id,(assigned.get(pick.id)||0)+1);
        if(pick.kind==='ore')miners++;
      }
    }
  }

  function develop(s,side,brain,sites,base,workers,army,danger,send){
    const E=FordEconomy,p=s.players[side],cards=E.catalog(s,side),d=s.difficulty??1;
    const ready=sites.filter(b=>b.ready),queue=sites.flatMap(b=>b.queue);
    const has=k=>sites.some(b=>b.kind===k);
    const troops=army.concat(queue.filter(o=>!worker(o)));
    const hasUnit=k=>troops.some(u=>u.kind===k||u.base===k);
    const staff=workers.length+queue.filter(worker).length;
    const can=c=>c&&p.food>=c.food&&p.metal>=c.metal&&p.level>=c.level;
    const build=k=>{
      if(!workers.some(u=>!u.buildSite)||!can(E.cost[k]))return false;
      const slot=E.slots(s,side,k).find(a=>!a.reason&&!a.outer);
      return slot&&send({type:'build',kind:k,slot:slot.id},'建造'+E.cost[k].name);
    };
    const reserve=danger?()=>0:E.reserve(s,side);
    const train=k=>{
      const c=cards[k];
      if(!can(c)||(c.upkeep&&p.food<c.food+reserve(c)))return false;
      const b=ready.filter(b=>b.kind===c.building&&b.queue.length<2)
        .sort((a,b)=>a.queue.length-b.queue.length)[0];
      return b&&send({type:'train',kind:k,building:b.id},'招募'+c.name);
    };
    // If a raid wipes out all workers, reserve the base's trickle income
    // for a replacement first, even if the military could still train.
    if(staff<2){train('builder');return}
    if(!has('camp')){build('camp');return}
    if(!danger&&staff<4&&train('builder'))return;
    if(danger&&troops.length<4&&(train('guard')||train('bow')))return;
    const targetWorkers=d===0?4:p.level===1?5:6;
    if(!danger&&staff<targetWorkers&&troops.length>=2&&train('builder'))return;
    const expand=p.level===1?troops.length>=3:troops.length>=6;
    if(!p.upgrade&&p.level<(s.maxLevel||3)&&expand&&!danger){
      const c=E.cost[p.level===1?'upgrade':'upgrade3'];
      if(can(c)){
        if(send({type:'upgrade',branch:p.branch||(brain.style===0?'expand':'drill')},'升级基地'))return;
      }else if(p.metal>=c.metal&&workers.length>=2)return;
    }
    if(p.level>=2&&troops.length>=4&&!danger&&!has('mine')&&build('mine'))return;
    if(p.level>=2&&troops.length>=4&&!danger&&!has('workshop')&&build('workshop'))return;
    if(troops.length>=3&&(danger||p.level>=2&&d>0)&&!has('tower')&&build('tower'))return;
    if(!danger&&p.level===3&&sites.filter(b=>b.kind==='camp').length<2&&
       queue.length>=2&&p.food>E.upkeep(s,side)+E.cost.camp.food&&build('camp'))return;
    const wanted=[];
    if(!hasUnit('guard'))wanted.push('guard');
    if(!hasUnit('bow'))wanted.push('bow');
    if(p.level>=3){
      if(!hasUnit('cavalry'))wanted.push('cavalry');
      if(!hasUnit('breaker'))wanted.push('breaker');
    }
    if(p.level>=2){
      if(!hasUnit('pike'))wanted.push('pike');
      if(!hasUnit('medic')&&troops.length>=4)wanted.push('medic');
    }
    if(!danger&&!hasUnit('scout')&&troops.length>=3)wanted.push('scout');
    const ranged=troops.filter(u=>u.base==='bow'||cards[u.kind]?.base==='bow').length;
    if(ranged*3<troops.length)wanted.push(p.level>=2&&cards.tide?'tide':'bow');
    if(p.level>=2&&cards.palace&&!hasUnit('palace'))wanted.push('palace');
    wanted.push('guard','bow');
    for(const k of wanted){
      if(train(k))return;
      // Don't spend the last timber on another cheap recruit every time
      // an expensive missing role is one or two deliveries away.
      const c=cards[k];
      if(!danger&&troops.length>=2&&c&&p.level>=c.level&&p.metal>=c.metal&&
         c.food>p.food&&c.food-p.food<=60&&ready.some(b=>b.kind===c.building&&b.queue.length<2))return;
    }
  }

  function think(s,side,brain,issue,team){
    if(s.mode!=='lords'||s.result||s.lease)return;
    const sites=s.buildings.filter(b=>b.side===side&&b.hp>0);
    const home=sites.find(b=>b.kind==='base');
    if(!home)return;
    const d=s.difficulty??1,tick=s.tick,dir=side?-1:1;
    const enemyBase=pos(side?6:78,25);
    const friends=team.filter(u=>u.side===side&&u.hp>0);
    const workers=friends.filter(worker),army=friends.filter(u=>!worker(u));
    const old=brain.assignments;
    for(const id in old)if(!army.some(u=>u.id===+id))delete old[id];
    const memo=brain.lords??(brain.lords={scouted:{},wave:null,regroup:0,sortie:0});
    const seen=Object.values(s.lastSeen[side]).filter(v=>v.until>tick&&v.tick<=tick);
    const guards=seen.filter(v=>v.side===2);
    const rivals=seen.filter(v=>v.side!==2&&v.side!==side);
    const threats=rivals.filter(v=>distance(v,home)<[10,13,16][d]||
      sites.some(b=>distance(b,v)<6)).sort((a,b)=>distance(a,home)-distance(b,home));
    const hit=sites.find(b=>b.lastHit>=0&&tick-b.lastHit<60);
    const danger=!!(hit||threats.length),critical=danger&&
      (hit===home||ratio(home)<.55||threats.length>=army.length);
    let action='';
    function send(cmd,label){
      const err=issue(s,side,cmd);
      brain.trace.push({tick,id:cmd.ids?.[0]??0,reason:err||label,visible:seen.length});
      if(brain.trace.length>12)brain.trace.shift();
      if(!err)action=label;
      return !err;
    }
    harvest(s,side,workers,home,sites,s.players[side],send);
    develop(s,side,brain,sites,home,workers,army,danger,send);
    const free=army.filter(u=>!u.working&&!u.assisting);
    let plan='';
    function order(u,key,label,dest,via=null){
      const a=old[u.id];
      const busy=u.route?.length||u.engaged||distance(u,dest)<1.7||tick-a?.at<40;
      if(!(a?.key===key&&distance(a,dest)<1.6&&busy)){
        const cmd=key==='rest'?{type:'return',ids:[u.id]}:
          {type:'advance',ids:[u.id],points:via?[via,dest]:[dest]};
        if(!send(cmd,label))return false;
        old[u.id]={key,at:tick,...dest};
      }
      if(!plan||plan==='撤回整补'||key==='home')plan=label;
      free.splice(free.indexOf(u),1);
      return true;
    }
    if(!critical)for(const u of [...free]){
      if(ratio(u)<[.13,.23,.31][d]||old[u.id]?.key==='rest'&&ratio(u)<.79)
        order(u,'rest','撤回整补',pos(home.x+dir*4,25));
    }
    if(danger){
      const defend=critical?free.length:Math.max(2,threats.length+1);
      const aim=threats[0]||hit;
      const closest=[...free].sort((u,v)=>distance(u,aim)-distance(v,aim));
      for(const u of closest.slice(0,defend))
        order(u,'home','回防基地',pos(aim.x,aim.y));
    }
    // The map publishes camp locations, not whether an unseen camp survived.
    // A visit is confirmed only by our own nearby sight or a recent sighting.
    const camps=s.camps||[];
    for(const camp of camps){
      if(guards.some(v=>v.campId===camp.id)){delete memo.scouted[camp.id];continue}
      if(army.some(u=>distance(u,camp)<3.4&&FordMap.visible(u,camp,tick)))memo.scouted[camp.id]=tick;
    }
    const seenCamp=c=>memo.scouted[c.id]!=null;
    const centerDone=camps.some(c=>c.x===42&&seenCamp(c));
    const final=tick>=10800;
    if(memo.wave&&!final&&(critical||free.length<2)){
      memo.wave=null;memo.regroup=tick+250;
    }
    const forceReady=free.length>=[7,6,5][d]&&(centerDone||tick>=[2200,1700,1400][d]);
    if(!memo.wave&&free.length&&(final||!danger&&tick>=memo.regroup&&
       (forceReady||tick>=3800&&free.length>=3))){
      const lanes=laneY.map((y,i)=>({i,score:Math.abs(i-1)*2+(i===brain.style?-4:0)+
        rivals.filter(v=>distance(v,pos(42,y))<9).length*(d+1)+
        (memo.lastLane===i?4:0)})).sort((a,b)=>a.score-b.score);
      memo.wave={id:++memo.sortie,main:lanes[0].i,second:lanes[1].i};
      memo.lastLane=memo.wave.main;
    }
    if(memo.wave){
      const {id,main,second}=memo.wave;
      for(const [i,u] of [...free].entries()){
        const a=old[u.id],last=a?.key===('wave-'+id)?a.lane:null;
        const lane=last??(d>0&&i%3===2?second:main);
        const via=(42-u.x)*dir>2?pos(42,laneY[lane]):null;
        if(order(u,'wave-'+id,final?'决胜推进':'分路进攻主城',enemyBase,via))old[u.id].lane=lane;
      }
    }else if(free.length){
      const choices=camps.filter(c=>!seenCamp(c)&&(c.x-home.x)*dir<=36&&
        free.length>=(c.x!==42?2:c.y===25?5:3));
      const rank=c=>distance(c,home)+(free.length>=4&&c.x===42?-25:0)+
        (c.y===laneY[brain.style]?-3:0)+(memo.camp===c.id?-40:0)+
        rivals.filter(v=>distance(v,c)<7).length*5;
      choices.sort((a,b)=>rank(a)-rank(b));
      const camp=choices[0];
      memo.camp=camp?.id??null;
      if(camp){
        const v=guards.find(g=>g.campId===camp.id);
        const at=v||camp;
        for(const u of [...free])order(u,'camp-'+camp.id,
          camp.x===42?'争夺中央营地':'清理附近营地',pos(at.x,at.y));
      }
    }
    for(const u of [...free]){
      const dest=pos(home.x+dir*(u.base==='bow'?6:8),25+((u.formationSlot??u.id)%3-1)*.6);
      order(u,'rally','集结增援',dest);
    }
    brain.plan=plan||action||'发展领地';
  }
  return {think};
})();
