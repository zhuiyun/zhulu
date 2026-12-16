// Saves are detached JSON objects. A version change is required when initial
// unit templates, RNG, or the simulation's interpretation of state changes.
function battleChecksum(text){
  let hash=2166136261;
  for(let i=0;i<text.length;i++)hash=Math.imul(hash^text.charCodeAt(i),16777619);
  return hash>>>0
}
function checkBattleState(ok){
  if(!ok)throw new TypeError('对局存档损坏')
}
function readBattleState(snapshot,mode){
  if(snapshot?.version!==1)throw new TypeError('对局存档版本不兼容');
  if(snapshot.mode!==mode)throw new TypeError('对局存档模式不匹配');
  const {checksum,...fields}=snapshot;
  const text=JSON.stringify(fields);
  checkBattleState(checksum===battleChecksum(text));
  // JSON.stringify would normally turn Infinity into null and lose signed zero.
  const data=JSON.parse(text,(key,v)=>v==='~0'?-0:key==='bestDistance'&&v==='~inf'?Infinity:v);
  checkBattleState([data.initialSeed,data.rng].every(n=>n===(n>>>0))&&
    ['ready','fighting','finished'].includes(data.phase)&&
    (data.winner===null||typeof data.winner==='boolean')&&
    Number.isFinite(data.time)&&data.time>=0&&Number.isFinite(data.started)&&
    data.started>=0&&data.started<=data.time&&typeof data.rearranged==='boolean'&&
    (data.lastLoss===null||Number.isFinite(data.lastLoss)&&data.lastLoss<=data.time)&&
    typeof data.freeplay==='boolean'&&Number.isFinite(data.bounds?.x)&&data.bounds.x>0&&
    Number.isFinite(data.bounds.z)&&data.bounds.z>0&&
    Array.isArray(data.units)&&data.units.length===18&&Array.isArray(data.events));
  return data
}
function restoreSkirmish(snapshot){
  const state=readBattleState(snapshot,'skirmish');
  return createSkirmish(state.initialSeed,state)
}

// One arena, in metres. An optional seed makes a match reproducible for testing.
function createSkirmish(seed=Math.random()*4294967296,saved=null,extraState=null){
  const initialSeed=seed>>>0;
  const units=[],events=[],pi=Math.PI;
  const sim={units,events,time:0,phase:'ready',winner:null,start,move,attack,step,setRole,revive,snapshot,bounds:{x:12,z:9},freeplay:false};
  const bound=(v,max)=>Math.max(-max,Math.min(max,v));
  const length=(x,z)=>Math.sqrt(x*x+z*z);
  const distance=(a,b)=>length(a.x-b.x,a.z-b.z);
  const smooth=x=>{x=Math.max(0,Math.min(1,x));return x*x*(3-2*x)};
  function random(){
    seed=(Math.imul(seed,1664525)+1013904223)>>>0;
    return seed/4294967296
  }
  const between=(a,b)=>a+random()*(b-a);
  // Separate the silhouettes of the captain, the standard and each rank.
  const positions=[[3.2,0],[3.36,-1.62],[3.36,1.62],
    [4.76,-1.12],[4.76,.44],[4.76,2.03],
    [6.2,-2.04],[6.2,-.42],[6.2,1.16]];
  for(const east of [true,false])positions.forEach(([x,z],slot)=>{
    const id=units.length,sign=east?1:-1,maxHp=slot===0?156:126;
    units.push({id,slot,east,x:-sign*x,z:sign*z||0,yaw:sign*pi/2,
      walk:0,stride:random()*2*pi,swing:0,hurt:0,fall:0,hp:maxHp,maxHp,
      goal:null,anchor:null,target:null,focus:null,hold:0,delay:0,cooldown:0,
      pace:between(1.62,1.98),side:0,turnUntil:0,windup:.88,
      bestDistance:Infinity,lastProgress:0,corrections:0,oldX:-sign*x,oldZ:sign*z,
      vx:0,vz:0,dx:0,dz:0,recoilX:0,recoilZ:0,ready:0,block:0,dodge:0,
      style:0,hitSide:sign,incoming:0,partner:null,gap:1.5,parry:false,
      mate:null,lane:null,initiator:false,evade:false,release:0,
      nextFoot:0,shift:0,lastContact:0,waitUntil:0})
  });
  const roles=[
    {hp:136,pace:1.66,guard:.29,pause:1.12,poise:.82},
    {hp:121,pace:2.08,guard:.17,pause:.87,poise:1.12},
    {hp:132,pace:1.83,guard:.22,pause:1,poise:1}
  ];
  function setRole(u,role){
    if(!u||!Number.isInteger(role)||!roles[role])return false;
    const fraction=u.hp/u.maxHp,p=roles[role];
    u.role=role;u.maxHp=p.hp+(u.slot===0?20:0);
    u.hp=fraction>0?Math.max(1,Math.round(fraction*u.maxHp)):0;
    u.pace=p.pace*(.95+u.variation*.10);u.guard=p.guard;
    u.pause=p.pause;u.poise=p.poise;
    return true
  }
  for(const u of units){u.variation=random();setRole(u,Math.floor(u.slot/3))}
  const defaults=units.map(u=>({...u}));
  function revive(id,x,z,role){
    const u=units[id];
    if(!u||u.hp||!Number.isFinite(x)||!Number.isFinite(z))return false;
    if(role===undefined)role=u.role;
    if(!Number.isInteger(role)||!roles[role])return false;
    unlink(u);
    Object.assign(u,defaults[id]);setRole(u,role);
    u.oldX=u.x=bound(x,sim.bounds.x);u.oldZ=u.z=bound(z,sim.bounds.z);
    lastLoss=null;
    if(sim.phase==='finished'){sim.phase='fighting';sim.winner=null}
    return true
  }
  let lastLoss=null,started=0,rearranged=false;
  function snapshot(){
    const text=JSON.stringify({
      version:1,mode:extraState?'campaign':'skirmish',initialSeed,rng:seed,
      started,lastLoss,rearranged,time:sim.time,phase:sim.phase,winner:sim.winner,
      bounds:sim.bounds,freeplay:sim.freeplay,units,events,...extraState?.()
    },(key,v)=>Object.is(v,-0)?'~0':key==='bestDistance'&&v===Infinity?'~inf':v);
    return {...JSON.parse(text),checksum:battleChecksum(text)}
  }
  if(saved){
    // Constructing with the original seed has already rebuilt the exact
    // per-slot defaults used by revive(). Now resume the live RNG stream.
    seed=saved.rng;lastLoss=saved.lastLoss;started=saved.started;rearranged=saved.rearranged;
    sim.time=saved.time;sim.phase=saved.phase;sim.winner=saved.winner;
    sim.bounds=saved.bounds;sim.freeplay=saved.freeplay;
    const fields=Object.keys(units[0]);
    const location=p=>p===null||Number.isFinite(p?.x)&&Number.isFinite(p.z);
    for(const u of units){
      const v=saved.units[u.id];
      checkBattleState(v?.id===u.id&&v.slot===u.slot&&v.east===u.east&&
        Number.isInteger(v.role)&&roles[v.role]&&v.maxHp>0&&v.hp>=0&&v.hp<=v.maxHp&&
        location(v.goal)&&location(v.anchor)&&(v.lane===null||Number.isFinite(v.lane))&&
        [v.target,v.focus,v.partner,v.mate].every(id=>id===null||
          Number.isInteger(id)&&units[id]?.east===!u.east)&&
        (v.mate===null||saved.units[v.mate]?.mate===u.id)&&
        (v.partner===null||v.partner===v.mate&&saved.units[v.partner]?.partner===u.id));
      for(const k of fields){
        if(typeof u[k]==='number')checkBattleState(Number.isFinite(v[k])||k==='bestDistance'&&v[k]===Infinity);
        if(typeof u[k]==='boolean')checkBattleState(typeof v[k]==='boolean');
        u[k]=v[k]
      }
      if('met' in v){checkBattleState(typeof v.met==='boolean');u.met=v.met}
      if(u.goal&&u.anchor)u.anchor=u.goal
    }
    for(const event of saved.events){
      checkBattleState(units[event?.from]&&units[event.to]&&
        [event.time,event.x,event.y,event.z].every(Number.isFinite));
      events.push(event)
    }
  }
  function start(){
    if(sim.phase!=='ready')return false;
    sim.phase='fighting';started=sim.time;
    for(const u of units){
      u.anchor=null;u.hold=0;
      u.delay=started+between(0,.34)+Math.floor(u.slot/3)*between(.16,.44)
    }
    if(!rearranged&&!sim.freeplay){
      // Gentle offsets open up the rear ranks. A command always cancels the lane.
      for(const [i,j,z] of [[0,9,0],[1,11,-1.65],[2,10,1.65],[3,14,-3.35],
        [5,12,3.35],[6,17,-5.1],[8,15,5.1]]){
        link(units[i],units[j],z+between(-.17,.17))
      }
    }
    return true
  }
  function selected(ids){
    return Array.from(new Set(ids),i=>units[i]).filter(u=>u&&u.hp>0)
  }
  function link(u,v,lane=null){
    const first=random()<.5;
    for(const a of [u,v]){
      const b=a===u?v:u;
      a.mate=b.id;a.target=b.id;a.lane=lane;a.initiator=(a===u)===first;
      a.met=false;a.nextFoot=sim.time+between(.12,.52);a.lastContact=sim.time;
      a.waitUntil=sim.time+between(.16,.42);a.shift=0
    }
  }
  function unlink(u){
    const v=units[u.mate];
    for(const a of v?[u,v]:[u]){
      a.mate=null;a.target=null;a.partner=null;a.swing=0;a.lane=null;
      a.parry=false;a.evade=false;a.release=0;a.shift=0
    }
  }
  function cancel(u){
    unlink(u);u.goal=null;u.anchor=null;u.focus=null;u.delay=0;
    u.hold=0;u.turnUntil=0;u.bestDistance=Infinity;u.corrections=0
  }
  function move(ids,x,z){
    if(sim.phase==='finished'||lastLoss!==null||!Number.isFinite(x)||!Number.isFinite(z))return false;
    const remaining=selected(ids),n=remaining.length;
    if(!n)return false;
    rearranged=true;
    // Keep the grid inside the plaza, then assign nearest vacant slots first.
    const cols=Math.ceil(Math.sqrt(n)),rows=Math.ceil(n/cols),gap=1.4;
    const cx=bound(x,sim.bounds.x-(rows-1)*gap/2),cz=bound(z,sim.bounds.z-(cols-1)*gap/2);
    const places=remaining.map((_,i)=>{
      const row=Math.floor(i/cols),count=Math.min(cols,n-row*cols);
      return {x:cx+(row-(rows-1)/2)*gap,z:cz+(i%cols-(count-1)/2)*gap}
    });
    // A new destination supersedes any earlier reservation of the same space.
    for(const u of units)if(u.anchor&&places.some(p=>distance(u.anchor,p)<1.08))u.anchor=null;
    while(places.length){
      let ai=0,bi=0,cost=Infinity;
      remaining.forEach((u,i)=>places.forEach((p,j)=>{
        const d=distance(u,p);
        if(d<cost){ai=i;bi=j;cost=d}
      }));
      const u=remaining.splice(ai,1)[0];
      cancel(u);u.goal=places.splice(bi,1)[0];
      if(sim.phase==='ready')u.anchor=u.goal
    }
    return true
  }
  function attack(ids,targetId){
    const target=units[targetId];
    if(!target||!target.hp||sim.phase==='finished')return false;
    const group=selected(ids).filter(u=>u.east!==target.east);
    if(!group.length)return false;
    start();
    for(const u of group){
      if(u.swing&&u.target===targetId)continue;
      cancel(u);u.focus=target.id;u.target=target.id
    }
    if(target.mate!==null&&target.partner===null)unlink(target);
    return true
  }
  function assign(){
    const e=[],w=[];
    for(const u of units){
      if(!u.hp)continue;
      if(u.mate!==null&&u.partner===null&&u.focus===null&&u.mate>u.id){
        const v=units[u.mate];
        if(v.focus===null&&u.gap>1.58){
          for(const q of units){
            if(q.east===u.east||q===v||!q.hp||q.mate===null||q.partner!==null||q.focus!==null)continue;
            const p=units[q.mate];
            if(!p.hp||p.focus!==null||distance(u,q)+distance(v,p)+.27>=distance(u,v)+distance(p,q))continue;
            unlink(u);unlink(p);link(u,q);link(p,v);break
          }
        }
      }
      if(u.mate!==null&&u.partner===null){
        const v=units[u.mate];
        if(!v.hp||sim.time-u.lastContact>5){
          if(u.gap<5){u.focus=null;v.focus=null}
          unlink(u)
        }
      }
      if(u.focus!==null&&!units[u.focus].hp)u.focus=null;
      if(u.mate===null&&!u.goal&&sim.time>=u.hold)(u.east?e:w).push(u)
    }
    const available=(u,list)=>u.focus!==null||u.slot!==7||list.length===1&&
      (sim.time-started>14||units.filter(v=>v.hp&&v.east===u.east).length<=3);
    // Pair nearby free actors, reserving space for an ongoing interaction.
    const pairs=[];
    for(const u of e)for(const v of w){
      const ordered=u.focus===v.id||v.focus===u.id;
      if(!ordered&&(!available(u,e)||!available(v,w))&&(!sim.freeplay||distance(u,v)>3.2))continue;
      // Extra members of an ordered group still respond to nearby rivals
      // while their chosen opponent is already engaged.
      if(!ordered&&(u.focus!==null||v.focus!==null)&&distance(u,v)>3.45)continue;
      if(!sim.freeplay&&!rearranged&&!ordered&&u.slot===4&&v.slot===4&&units.every(a=>a.hp))continue;
      const d=distance(u,v);
      if(sim.freeplay&&!ordered&&d>8)continue;
      pairs.push({u,v,cost:d-(ordered?200:0)})
    }
    pairs.sort((a,b)=>a.cost-b.cost);
    for(const {u,v} of pairs)if(u.mate===null&&v.mate===null){
      if(u.focus!==null&&u.focus!==v.id)u.focus=null;
      if(v.focus!==null&&v.focus!==u.id)v.focus=null;
      link(u,v)
    }
  }
  function face(u,dx,dz,dt,rate=6.6){
    const angle=Math.atan2(dx,dz)-u.yaw;
    const diff=Math.atan2(Math.sin(angle),Math.cos(angle));
    u.yaw+=bound(diff,dt*rate);
    return diff
  }
  function walkTo(u,p,dt,stop=0,pace=u.pace){
    const dx=p.x-u.x,dz=p.z-u.z,d=length(dx,dz);
    if(d<.001)return;
    let nx=dx/d,nz=dz/d;
    if(d>1.15&&(!u.goal||sim.time-u.lastProgress<.7)){
      let nearest=1.8,lateral=0,blocker=null;
      for(const v of units){
        if(u===v||v===p||!v.hp||v.id===u.mate)continue;
        const x=v.x-u.x,z=v.z-u.z,a=x*nx+z*nz,b=z*nx-x*nz;
        if(a>.02&&a<nearest&&a<d-.27&&Math.abs(b)<1.14){
          nearest=a;lateral=b;blocker=v
        }
      }
      if(blocker){
        if(sim.time>=u.turnUntil){
          u.side=Math.abs(lateral)>.09?-Math.sign(lateral):1;
          if(Math.abs(u.x-nz*u.side)>sim.bounds.x||Math.abs(u.z+nx*u.side)>sim.bounds.z)u.side*=-1;
          u.turnUntil=sim.time+.68
        }
        const amount=u.side*Math.min(1.6,(1.8-nearest)*2.25)*Math.min(1,(1.14-Math.abs(lateral))*2.1);
        const scale=1/Math.sqrt(1+amount*amount);
        [nx,nz]=[(nx-nz*amount)*scale,(nz+nx*amount)*scale]
      }
    }
    const diff=face(u,nx,nz,dt);
    const speed=Math.min(pace,Math.sqrt(8*Math.max(0,d-stop)))*Math.max(.055,Math.cos(diff));
    u.dx=nx*speed;u.dz=nz*speed
  }
  function manual(u,dt){
    walkTo(u,u.goal,dt);
    const remaining=distance(u,u.goal);
    if(remaining<u.bestDistance-.085){u.bestDistance=remaining;u.lastProgress=sim.time}
    if(remaining<.055){
      u.x=u.goal.x;u.z=u.goal.z;u.goal=null;u.hold=sim.time+.58;u.bestDistance=Infinity;
      u.dx=u.dz=u.vx=u.vz=0
    }else if(sim.time-u.lastProgress>2.4){
      u.goal=null;u.anchor=null
    }
  }
  function reserve(u,dt){
    const banner=u.slot===7;
    let near=units[u.focus],best=Infinity;
    if(!near)for(const v of units)if(v.hp&&v.east!==u.east){
      const d=distance(u,v);
      if(d<best){best=d;near=v}
    }
    if(!near||(sim.freeplay&&u.focus===null&&distance(u,near)>8)){u.target=null;return}
    u.target=near.id;
    const d=distance(u,near),range=banner?4.1:u.focus!==null?2.2:2.85;
    if(d>range+.35)walkTo(u,near,dt,range,Math.min(u.pace,1.55));
    else{
      face(u,near.x-u.x,near.z-u.z,dt,4.8);
      if(d<range-.21&&d>.01){
        u.dx=(u.x-near.x)*.82/d;u.dz=(u.z-near.z)*.82/d
      }
    }
  }
  // During an action only one participant drives its clock. The response is
  // keyed to the same contact frame and has a separate recovery envelope.
  function begin(u,v){
    u.partner=v.id;v.partner=u.id;
    const previous=u.style;
    u.style=u.slot===7?2:(previous+1+Math.floor(random()*2))%3;
    u.windup=between(.83,1.046)*(.69+.31*u.pause)+(u.style===2?.04:0);
    u.swing=.0001;v.incoming=u.style;
    const chance=random();
    u.parry=chance<v.guard;u.evade=!u.parry&&chance<v.guard+(v.role===1?.145:.068);
    v.hitSide=u.hitSide=random()<.5?-1:1;
    u.lastContact=v.lastContact=sim.time
  }
  function contact(u,v,d){
    if(!v.hp||u.evade||d<1.25||d>1.63)return;
    const x=(v.x-u.x)/d,z=(v.z-u.z)/d;
    if(x*Math.sin(u.yaw)+z*Math.cos(u.yaw)<.88)return;
    const block=u.parry;
    events.push({from:u.id,to:v.id,east:u.east,style:u.style,blocked:block,time:sim.time,
      x:u.x+x*d*.54,y:[1.27,1.19,1.25][u.style],z:u.z+z*d*.54});
    const advantage=(v.role-u.role+3)%3;
    const affinity=advantage===1?1.105:advantage===2?.916:1;
    const damage=Math.round(between(23,32)*affinity*(u.role===0?.971:u.role===1?1.031:1)*(block?.24:1));
    v.hp=Math.max(0,v.hp-damage);
    if(!block)v.hurt=1;
    const impulse=(block?.45:between(.74,1.24))*v.poise;
    v.recoilX=x*impulse;v.recoilZ=z*impulse;
    u.recoilX=-x*(block?.46:.12);u.recoilZ=-z*(block?.46:.12);
    if(!v.hp){v.walk=0;v.goal=null;v.vx=v.vz=0}
  }
  function perform(u,v,d,dt){
    const before=u.swing;
    u.swing+=dt/u.windup;
    const rel=(u.swing-.5)*u.windup;
    if(u.parry)v.block=smooth((rel+.32)/.28)*(1-smooth((rel-.17)/.24));
    if(u.evade){
      v.dodge=smooth((rel+.28)/.29)*(1-smooth((rel-.08)/.33));
      if(rel<.055){
        v.dx=-Math.sin(v.yaw)*.86*v.dodge;v.dz=-Math.cos(v.yaw)*.86*v.dodge
      }
    }
    if(before<.5&&u.swing>=.5)contact(u,v,d);
    if(u.swing>=1){
      u.swing=0;u.parry=false;u.evade=false;
      u.partner=v.partner=null;
      if(!v.hp){unlink(u);return}
      const same=random()<.235+(v.pause-u.pause)*.164;
      u.initiator=same;v.initiator=!same;
      const pause=between(.24,.64)*(same?u.pause:v.pause)+(same?.16:0);
      u.waitUntil=v.waitUntil=sim.time+pause;
      u.nextFoot=v.nextFoot=sim.time
    }
  }
  function pair(u,v,dt){
    const dx=v.x-u.x,dz=v.z-u.z,d=length(dx,dz)||.001;
    u.gap=v.gap=d;
    if(u.swing||v.swing){
      if(u.hp)face(u,dx,dz,dt,2.3);
      if(v.hp)face(v,-dx,-dz,dt,2.3);
      if(u.swing)perform(u,v,d,dt);else perform(v,u,d,dt);
      return
    }
    if(!u.met&&d<1.87){
      u.met=v.met=true;
      u.waitUntil=v.waitUntil=sim.time+between(.14,.74)
    }
    if(d<2.56||sim.time-started>6.2)u.lane=v.lane=null;
    const nx=dx/d,nz=dz/d;
    for(const a of [u,v]){
      if(a.delay>sim.time)continue;
      const b=a===u?v:u,sign=a===u?1:-1;
      if(d>2.15){
        let point=b;
        if(a.lane!==null){
          const k=Math.max(.05,Math.min(1,1-(d-2.1)/2));
          point={x:a.x+(b.x-a.x)*.45,z:b.z*k+a.lane*(1-k)}
        }
        const shift=[0,-.18,.18,.21,.18,-.21,-.22,0,.22][a.slot];
        const tempo=a.lane===null?1:.934+shift;
        walkTo(a,point,dt,point===b?1.63:0,a.pace*tempo)
      }else{
        face(a,b.x-a.x,b.z-a.z,dt,4.35);
        if(a.nextFoot<=sim.time){
          a.shift=between(-.29,.29);a.nextFoot=sim.time+between(.29,.82)
        }
        const approach=bound((d-1.491)*3,.9);
        const side=a.shift*Math.min(1,Math.max(0,(a.waitUntil-sim.time)*4));
        a.dx=sign*(nx*approach-nz*side);a.dz=sign*(nz*approach+nx*side)
      }
    }
    const a=u.initiator?u:v,b=u.initiator?v:u;
    const facing=(q,s)=>(Math.sin(q.yaw)*nx+Math.cos(q.yaw)*nz)*s;
    if(d>=1.38&&d<1.575&&sim.time>=a.waitUntil&&a.ready>.70&&b.ready>.70&&
      facing(u,1)>.965&&facing(v,-1)>.965)begin(a,b)
  }
  function integrate(u,dt){
    if(!u.hp)return;
    if(sim.phase==='fighting'&&!u.goal&&u.partner===null){
      // A soft personal space radius prevents rigid shoulder-to-shoulder stacks.
      for(const v of units){
        if(v===u||!v.hp||v.id===u.mate)continue;
        const x=u.x-v.x,z=u.z-v.z,d=length(x,z);
        if(d<.001||d>1.88)continue;
        const f=(1.88-d)*(u.mate===null?1.65:u.gap<2.15?.26:.64)/d;
        u.dx+=x*f;u.dz+=z*f
      }
    }
    const dx=u.dx-u.vx,dz=u.dz-u.vz;
    const blend=Math.min(1,dt*(u.partner!==null?8.2:5.7)/(length(dx,dz)||1));
    u.vx+=dx*blend;u.vz+=dz*blend;
    u.x+=(u.vx+u.recoilX)*dt;u.z+=(u.vz+u.recoilZ)*dt;
    const decel=Math.exp(-dt*6.2);
    u.recoilX*=decel;u.recoilZ*=decel
  }
  function resolveContacts(){
    for(let pass=0;pass<3;pass++){
      for(let i=0;i<units.length;i++){
        const u=units[i];if(!u.hp)continue;
        for(let j=i+1;j<units.length;j++){
          const v=units[j];if(!v.hp)continue;
          const min=u.east===v.east?1.11:1.405;
          let dx=v.x-u.x,dz=v.z-u.z,d2=dx*dx+dz*dz;
          if(d2>=min*min)continue;
          if(d2<1e-10){dx=.0001;dz=0;d2=1e-8}
          const scale=min/Math.sqrt(d2)-1;
          const weight=a=>a.goal?6:a.partner!==null?3:1;
          const share=weight(v)/(weight(u)+weight(v));
          u.x-=dx*scale*share;u.z-=dz*scale*share;
          v.x+=dx*scale*(1-share);v.z+=dz*scale*(1-share)
        }
      }
      for(const u of units){u.x=bound(u.x,sim.bounds.x);u.z=bound(u.z,sim.bounds.z)}
    }
  }
  function step(dt){
    if(!(dt>0)||!Number.isFinite(dt))return;
    sim.time+=dt;
    while(events.length&&events[0].time<sim.time-1)events.shift();
    if(sim.phase==='finished')return;
    if(sim.phase==='fighting'&&lastLoss===null)assign();
    for(const u of units){
      u.oldX=u.x;u.oldZ=u.z;u.dx=u.dz=0;
      u.hurt=Math.max(0,u.hurt-dt*2);
      u.dodge=Math.max(0,u.dodge-dt*4.8);u.block=Math.max(0,u.block-dt*4.6);
      if(!u.hp){u.fall=Math.min(1,u.fall+dt/1.02);continue}
      if(u.anchor&&!u.goal&&u.hold<=sim.time&&distance(u,u.anchor)>.28){
        u.goal=u.anchor;if(++u.corrections>=3)u.anchor=null
      }
      if(u.goal)manual(u,dt);
      else if(sim.phase==='fighting'&&lastLoss===null&&u.mate===null&&sim.time>=Math.max(u.hold,u.delay))reserve(u,dt);
      const target=units[u.mate];
      const guard=target&&target.hp?smooth((3.45-distance(u,target))/1.42):0;
      u.ready+=bound(guard-u.ready,dt*3.25);
    }
    for(const u of units)if(u.mate!==null&&u.id<u.mate)pair(u,units[u.mate],dt);
    for(const u of units)integrate(u,dt);
    resolveContacts();
    for(const u of units){
      if(!u.hp)continue;
      const dx=u.x-u.oldX,dz=u.z-u.oldZ,dist=length(dx,dz);
      const sign=(dx*Math.sin(u.yaw)+dz*Math.cos(u.yaw))<-.0001?-1:1;
      u.stride=(u.stride+sign*dist*2*pi/1.36+2*pi)%(2*pi);
      const weight=Math.min(1,dist/(1.25*dt));
      u.walk+=bound(weight-u.walk,dt*6.85)
    }
    if(!sim.freeplay&&sim.phase==='fighting'&&lastLoss===null){
      if(!units.some(u=>u.hp&&u.east)||!units.some(u=>u.hp&&!u.east))lastLoss=sim.time
    }
    if(lastLoss!==null&&sim.time-lastLoss>=1.06){
      sim.phase='finished';
      const survivor=units.find(u=>u.hp);
      sim.winner=survivor?survivor.east:null
    }
  }
  return sim
}
