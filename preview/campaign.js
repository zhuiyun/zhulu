// The outpost mode shares actors, collision resolution and combat with the arena.
function restoreCampaign(snapshot){
  const state=readBattleState(snapshot,'campaign');
  checkBattleState(typeof state.playerEast==='boolean'&&typeof state.paused==='boolean'&&
    Number.isFinite(state.played)&&state.played>=0&&state.played<=state.time&&
    typeof state.reason==='string'&&Number.isFinite(state.nextPlan)&&state.nextPlan>=0&&
    Array.isArray(state.sites)&&state.sites.length===3&&
    Array.isArray(state.sides)&&state.sides.length===2&&
    Array.isArray(state.posts)&&state.posts.length===state.units.length);
  return createCampaign(state.initialSeed,state.playerEast,state)
}
function createCampaign(seed=Math.random()*4294967296,playerEast=true,saved=null){
  const sim=createSkirmish(seed,saved,()=>({
    playerEast,played:sim.played,paused:sim.paused,reason:sim.reason,
    sides,sites,nextPlan,posts:posts.map(p=>p===null?null:sites.indexOf(p))
  }));
  const {units,step:tick,start:begin,move:march,attack:engage,revive}=sim;
  const sites=[
    {x:0,z:0,name:'旧渡口',points:1.5,income:1,speed:1},
    {x:0,z:-5.8,name:'白塔驿',points:1,income:1,speed:1.25},
    {x:0,z:5.8,name:'雾港仓',points:1,income:3,speed:1}
  ].map(site=>({...site,owner:null,progress:0}));
  const sides=[true,false].map(east=>({east,stock:120,score:0,queue:[],level:1}));
  const side=east=>sides[east?0:1], human=side(playerEast),bot=side(!playerEast);
  const distance=(a,b)=>Math.hypot(a.x-b.x,a.z-b.z);
  const posts=units.map(()=>null);
  const preferred=(Math.imul(seed,1664525)>>>0)%3;
  const radius=2.45;
  const cost=40,upgradeCost=80,goal=180;
  let nextPlan=0;
  Object.assign(sim,{campaign:true,freeplay:true,paused:false,played:0,playerEast,
    sites,sides,radius,cost,upgradeCost,goal,reason:'',step,start,move,attack,
    order:role=>order(human,role),improve:()=>improve(human)});

  if(!saved){
    for(const u of units)u.oldX=u.x+=u.east?-3.1:3.1
  }else{
    sim.played=saved.played;sim.paused=saved.paused;sim.reason=saved.reason;
    sim.freeplay=saved.freeplay;nextPlan=saved.nextPlan;
    for(const [index,site] of sites.entries()){
      const entry=saved.sites[index];
      checkBattleState(entry?.name===site.name&&Number.isFinite(entry.progress)&&
        Math.abs(entry.progress)<=1&&(entry.owner===null||typeof entry.owner==='boolean'));
      site.owner=entry.owner;site.progress=entry.progress
    }
    for(const [index,team] of sides.entries()){
      const entry=saved.sides[index];
      checkBattleState(entry?.east===team.east&&Number.isFinite(entry.stock)&&entry.stock>=0&&
        Number.isFinite(entry.score)&&entry.score>=0&&entry.score<=goal&&
        (entry.level===1||entry.level===2)&&Array.isArray(entry.queue)&&entry.queue.length<=3&&
        entry.queue.every(job=>[0,1,2].includes(job?.role)&&job.duration===(entry.level===1?7:4.6)&&
          Number.isFinite(job.left)&&job.left>=0&&job.left<=job.duration));
      team.stock=entry.stock;team.score=entry.score;team.level=entry.level;team.queue=entry.queue
    }
    // Guard duty and the planner compare site references by identity.
    for(const [id,index] of saved.posts.entries()){
      checkBattleState(index===null||Number.isInteger(index)&&sites[index]);
      posts[id]=index===null?null:sites[index]
    }
  }
  function order(team,role){
    if(sim.phase==='finished'||team.stock+1e-8<cost||team.queue.length>=3||
       !Number.isInteger(role)||role<0||role>2)return false;
    const duration=team.level===1?7:4.6;
    team.stock=Math.max(0,team.stock-cost);
    team.queue.push({role,duration,left:duration});
    return true
  }
  function improve(team){
    if(sim.phase==='finished'||team.level>=2||team.stock+1e-8<upgradeCost)return false;
    team.stock=Math.max(0,team.stock-upgradeCost);team.level=2;
    for(const job of team.queue){
      job.left*=4.6/job.duration;
      job.duration=4.6
    }
    return true
  }
  function produce(team,dt){
    let income=2,speed=1;
    for(const site of sites)if(site.owner===team.east){
      income+=site.income;speed*=site.speed;team.score+=dt*site.points
    }
    team.stock+=dt*income;
    const job=team.queue[0];
    if(!job)return;
    job.left=Math.max(0,job.left-dt*speed);
    if(job.left>1e-8)return;
    job.left=0;
    // A full roster may keep one trained replacement ready. The other jobs
    // wait in line. Model indices are reused only after the fall has ended.
    const slot=units.find(u=>u.east===team.east&&!u.hp&&u.fall===1);
    if(!slot)return;
    const x=team.east?-10.5:10.5;
    let best=-1,z=0;
    for(const lane of [0,-2,2,-4,4]){
      let room=3;
      for(const u of units)if(u.hp)room=Math.min(room,distance(u,{x,z:lane}));
      if(room>best){z=lane;best=room}
    }
    if(revive(slot.id,x,z,job.role)){
      team.queue.shift();posts[slot.id]=null;
      if(team===bot)nextPlan=sim.played
    }
  }
  function capture(dt){
    for(const site of sites){
      let net=0;
      for(const u of units)if(u.hp&&distance(u,site)<=radius)net+=u.east?1:-1;
      if(!net)continue;
      const rate=Math.sign(net)*(.14+.025*Math.min(2,Math.abs(net)-1));
      site.progress=Math.max(-1,Math.min(1,site.progress+dt*rate));
      if(site.progress>=1-1e-8){site.owner=true;site.progress=1}
      else if(site.progress<=-1+1e-8){site.owner=false;site.progress=-1}
      else if((site.owner===true&&site.progress<=0)||(site.owner===false&&site.progress>=0))site.owner=null
    }
  }

  function postAt(x,z){
    return sites.find(p=>distance(p,{x,z})<=radius)||null
  }
  function send(ids,x,z,post){
    if(!march(ids,x,z))return false;
    for(const id of ids)posts[id]=post;
    return true
  }
  const own=ids=>Array.from(new Set(ids)).filter(id=>units[id]?.east===playerEast&&units[id].hp);
  function move(ids,x,z){
    if(sim.phase==='finished'||!Number.isFinite(x)||!Number.isFinite(z))return false;
    return send(own(ids),x,z,postAt(x,z))
  }
  function attack(ids,targetId){
    const group=own(ids),target=units[targetId];
    if(sim.phase==='finished'||!group.length||!target?.hp||target.east===playerEast)return false;
    if(sim.phase==='ready')start();
    if(!engage(group,targetId))return false;
    for(const id of group)posts[id]=null;
    return true
  }
  function guard(){
    // A post persists until a new player order or redeployment by the AI.
    // Let nearby opponents engage, then return instead of chasing across lanes.
    for(const u of units){
      const site=posts[u.id];
      if(!site||!u.hp||u.goal||u.partner!==null)continue;
      if(distance(u,site)>radius+.45){
        send([u.id],u.east?-.62:.62,site.z,site);
        continue
      }
      if(u.mate!==null){
        const other=units[u.mate];
        if(other.hp&&distance(other,site)>radius+1.75&&distance(u,other)>3.8)
          send([u.id],u.east?-.62:.62,site.z,site);
        continue
      }
      if(!units.some(v=>v.hp&&v.east!==u.east&&distance(v,u)<3.8&&distance(v,site)<radius+1.75))
        u.hold=Math.max(u.hold,sim.time+.12)
    }
  }

  // Plan from the current local balance, not scripted event times. The same
  // roster, prices and production queue apply to the human and the rival.
  function plan(){
    const team=units.filter(u=>u.hp&&u.east===bot.east);
    const foes=units.filter(u=>u.hp&&u.east!==bot.east);
    const threats=[0,0,0];
    for(const u of foes)threats[(u.role+2)%3]+=1;
    for(const u of team)threats[u.role]-=.58;
    for(const job of bot.queue)threats[job.role]-=1;
    if(!bot.queue.length||bot.queue.length<2&&team.length<8)
      order(bot,threats.indexOf(Math.max(...threats)));
    if(bot.queue.length||team.length>=8)improve(bot);
    const groups=sites.map(()=>[]);
    const pressure=sites.map(p=>foes.filter(u=>distance(u,p)<3.65).length);
    const counts=sites.map(p=>team.filter(u=>posts[u.id]===p).length);
    const options=team.filter(u=>!u.goal&&u.partner===null&&u.mate===null)
      .sort((a,b)=>Math.abs(b.z)-Math.abs(a.z));
    for(const u of options){
      const old=sites.indexOf(posts[u.id]);
      if(old>=0)counts[old]--;
      let best=-Infinity,choice=-1;
      for(let k=0;k<sites.length;k++){
        const p=sites[k];
        const value=(p.owner===bot.east?0:p.owner===null?.75:1.45)+
          (k===0?.62:k===preferred?.45:0)+Math.min(pressure[k],3)*.83-
          counts[k]*1.54-distance(u,p)*.14+(old===k?1.34:0);
        if(value>best){best=value;choice=k}
      }
      counts[choice]++;
      if(choice!==old)groups[choice].push(u.id)
    }
    groups.forEach((ids,k)=>{
      if(ids.length)send(ids,bot.east?-.64:.64,sites[k].z,sites[k])
    });
    nextPlan=sim.played+1.35
  }
  function start(){
    if(!begin())return false;
    plan();
    return true
  }
  function frame(dt){
    if(sim.phase==='ready'){tick(dt);return}
    if(sim.played>=nextPlan)plan();
    guard();tick(dt);sim.played+=dt;
    capture(dt);
    for(const team of sides)produce(team,dt);
    if(Math.max(sides[0].score,sides[1].score)>=goal-1e-8){
      const diff=sides[0].score-sides[1].score;
      sim.winner=Math.abs(diff)<1e-8?null:diff>0;
      for(const team of sides)if(team.score>=goal-1e-8)team.score=goal;
      sim.reason=sim.winner===null?'双方同分':'据点积分达标';
      sim.phase='finished'
    }
  }
  function step(dt){
    if(sim.paused||sim.phase==='finished'||!Number.isFinite(dt)||dt<=0)return;
    while(dt>1e-9&&sim.phase!=='finished'){
      const slice=Math.min(dt,1/30);
      frame(slice);dt-=slice
    }
  }
  return sim
}
