// A large encounter is independent of the two nine-person modes. The spatial
// buckets are a scratch index, rebuilt each step and never written to a save.
function restoreGrandBattle(snapshot){
  if(snapshot?.version!==1)throw new TypeError('对局存档版本不兼容');
  if(snapshot.mode!=='grand')throw new TypeError('对局存档模式不匹配');
  const {checksum,...fields}=snapshot,text=JSON.stringify(fields);
  checkBattleState(checksum===battleChecksum(text));
  const data=JSON.parse(text,(_,v)=>v==='~0'?-0:v);
  checkBattleState([36,72,108].includes(data.perSide)&&
    data.initialSeed===(data.initialSeed>>>0)&&data.rng===(data.rng>>>0));
  return createGrandBattle(data.initialSeed,data.perSide,data)
}
function createGrandBattle(seed=Math.random()*4294967296,perSide=72,saved=null){
  if(![36,72,108].includes(perSide))throw new RangeError('请选择每方 36、72 或 108 人');
  const initialSeed=seed>>>0,units=[],arrows=[],events=[];
  const gates=[true,false].map((east,i)=>({east,id:-1-i,x:east?-42:42,z:-3,
    hp:310,maxHp:310,hurt:0,fall:0}));
  let rng=initialSeed,started=0,lastLoss=null;
  const sim={grand:true,campaign:false,perSide,units,arrows,events,gates,siege,time:0,
    phase:'ready',winner:null,bounds:{x:42,z:27},start,step,attack,move,ids,snapshot};
  const tau=Math.PI*2,clamp=(x,a,b)=>Math.max(a,Math.min(b,x));
  const rand=()=>((rng=(Math.imul(rng,1664525)+1013904223)>>>0)/4294967296);
  const edgeX=(u,z)=>42-Math.max(0,u.radius+.72-Math.max(0,Math.abs(z+3)-7));
  const dist2=(a,b)=>(a.x-b.x)**2+(a.z-b.z)**2;
  // Movement speed, footprint radius, health, action time and base recovery.
  const pace=[1.91,2.44,2.08,5.94,2.04,1.97,1.18,1.43];
  const radius=[.56,.52,.56,1.17,.52,.57,2.035,2.14];
  const life=[142,115,134,212,88,122,224,277];
  const wind=[.96,.81,.89,.85,1.27,1.08,2.55,1.52];
  const rest=[.42,.32,.37,.52,1.62,.52,4.35,1.11];
  const reach=[.742,.735,.753,1.42,.71,1.66,2.21,2.61];
  const slots=[[1,2],[3,4,5],[6,8],[1],[4],[6],[8],[8]];
  const size=perSide/36,counts=[6,6,5,5,5,6,2,1];
  if(size===2)counts.splice(0,8,12,11,11,11,11,11,3,2);
  if(size===3)counts.splice(0,8,17,17,17,17,16,17,4,3);
  for(const east of [true,false]){
    const sign=east?1:-1;
    for(let role=0;role<8;role++)for(let i=0;i<counts[role];i++){
      const n=counts[role],column=[17.8,19.63,21.42,0,23.42,15.97,27,12.67][role];
      let slot=slots[role][i%slots[role].length];
      if(role===0&&i===0)slot=0;
      if(role===2&&i===0)slot=7;
      // Alternate around the centreline, leaving room for larger silhouettes.
      let x=column,z=(i%2?-1:1)*Math.ceil(i/2)*(size===1?2.52:size===2?1.84:1.31);
      if(role===3){
        const rank=Math.floor(i/6),lane=Math.floor(i/2)%3;
        x=15.77+rank*3.76+(lane===1?.69:0);z=(i%2?-1:1)*(13.03+2.55*lane)
      }
      if(role===6||role===7)z=(i-(n-1)/2)*(role===7?(n===2?10:7):7.15);
      x=-sign*(x+(role<6&&role!==3?Math.min(.48,Math.abs(z)*.044):0));
      z*=sign;
      const maxHp=life[role]+(slot===0?20:0);
      units.push({id:units.length,east,role,slot,x,z,oldX:x,oldZ:z,yaw:sign*Math.PI/2,
        goal:null,siege:false,port:-3,anchor:null,way:null,turn:null,until:0,focus:null,partner:null,target:null,hp:maxHp,maxHp,
        pace:pace[role]*(.954+.092*rand()),speed:0,radius:radius[role],
        vx:0,vz:0,dx:0,dz:0,walk:0,roll:0,stride:tau*rand(),swing:0,ready:0,style:0,
        hurt:0,fall:0,block:0,dodge:0,incoming:0,hitSide:sign,gap:1.5,parry:false,
        evade:false,windup:wind[role],cooldown:0,delay:0,rethink:0,
        bestDistance:1e5,lastProgress:0,hold:0})
    }
  }
  function ids(east,role){
    return units.filter(u=>u.hp>0&&u.east===east&&(role==null||role===u.role)).map(u=>u.id)
  }
  function snapshot(){
    const text=JSON.stringify({version:1,mode:'grand',initialSeed,perSide,rng,started,lastLoss,
      time:sim.time,phase:sim.phase,winner:sim.winner,units,events,arrows,gates},
      (_,v)=>Object.is(v,-0)?'~0':v);
    return {...JSON.parse(text),checksum:battleChecksum(text)}
  }
  if(saved){
    const valid=checkBattleState;
    valid(['ready','fighting','finished'].includes(saved.phase)&&
      (saved.winner===null||typeof saved.winner==='boolean')&&
      Number.isFinite(saved.time)&&Number.isFinite(saved.started)&&saved.started>=0&&
      saved.started<=saved.time&&(saved.lastLoss===null||Number.isFinite(saved.lastLoss)&&saved.lastLoss<=saved.time)&&
      Array.isArray(saved.units)&&saved.units.length===units.length&&
      Array.isArray(saved.events)&&Array.isArray(saved.arrows));
    valid(Array.isArray(saved.gates)&&saved.gates.length===2);
    for(const g of gates){
      const v=saved.gates[-1-g.id];
      valid(v?.id===g.id&&v.east===g.east&&v.x===g.x&&v.z===g.z&&v.maxHp===g.maxHp&&
        Number.isInteger(v.hp)&&v.hp>=0&&v.hp<=g.maxHp&&
        [v.hurt,v.fall].every(w=>Number.isFinite(w)&&w>=0&&w<=1)&&
        (v.hp? v.fall===0 : saved.lastLoss!==null));
      g.hp=v.hp;g.hurt=v.hurt;g.fall=v.fall
    }
    valid(gates.some(g=>g.hp));
    const keys=Object.keys(units[0]);
    const point=p=>Number.isFinite(p?.x)&&Number.isFinite(p.z)&&Math.abs(p.x)<=42&&Math.abs(p.z)<=27;
    for(const u of units){
      const v=saved.units[u.id];
      valid(v?.id===u.id&&v.role===u.role&&v.east===u.east&&v.slot===u.slot&&
        v.maxHp===u.maxHp&&v.hp>=0&&v.hp<=v.maxHp&&v.radius===u.radius&&v.pace===u.pace&&
        point(v)&&(v.goal===null||point(v.goal))&&v.windup>0&&
        (!v.siege||u.role>=6&&v.hp>0&&v.goal===null&&v.target===null&&v.port>=-6&&v.port<=0)&&
        [v.anchor,v.way,v.turn].every(p=>p===null||point(p))&&
        [v.target,v.partner,v.focus].every(id=>id===null||Number.isInteger(id)&&units[id]?.east===!v.east)&&
        (v.partner===null||saved.units[v.partner]?.partner===u.id));
      for(const key of keys){
        if(typeof u[key]==='number')valid(Number.isFinite(v[key]));
        if(typeof u[key]==='boolean')valid(typeof v[key]==='boolean');
        u[key]=v[key]
      }
    }
    const references=p=>{
      if(!Number.isInteger(p?.from)||!Number.isInteger(p.to))return false;
      const u=units[p.from],v=p.gate===true?gates[-1-p.to]:units[p.to];
      return u&&v&&u.role===p.role&&u.east!==v.east&&(!p.gate||u.role>=6)
    };
    for(const a of saved.arrows){
      valid(references(a)&&(a.role===4||a.role===6)&&a.start<=saved.time&&a.duration>0&&
        [a.x0,a.z0,a.x1,a.z1,a.start,a.duration,a.arc].every(Number.isFinite));
      arrows.push(a)
    }
    for(const e of saved.events){
      valid(references(e)&&[e.x,e.y,e.z,e.time].every(Number.isFinite)&&e.time<=saved.time);
      events.push(e)
    }
    sim.phase=saved.phase;sim.time=saved.time;sim.winner=saved.winner;
    rng=saved.rng;started=saved.started;lastLoss=saved.lastLoss
  }
  // The first few seconds have a different silhouette in every match. Both
  // sides share a bend direction in local space, so their outward arcs pass
  // opposite sides of the field. A manual placement always overrides a route.
  function deploy(u,bend,spread,beat){
    const side=u.east?1:-1,z=u.z,edge=Math.sign(z)||side;
    const outward=edge===side*bend;
    const lane=Math.abs(z);
    u.delay=started+rand()*(u.role===3?.39:.76);
    u.cooldown=rand()*(u.role===6?3:u.role===4?1.54:.6);
    u.hold=0;
    if(u.goal||u.anchor){u.anchor=null;return}
    function point(x,z){
      return {x:side*x,z:clamp(z,-25,25)}
    }
    if(u.role===3){
      const outer=outward&&lane>13.5;
      const rank=(Math.abs(u.x)-15.77)/3.76;
      const laneZ=outer?lane+4.75+spread:lane-4.5-.8*spread;
      const later=outward&&lane<13.5||rank>.78&&rand()>.46;
      if(later)u.delay+=4.25+rand()*5.4;
      u.way=point(-4.1+rand()*2,edge*laneZ);
      u.turn=point(outer?13.6+rand()*4.25:2.9+rand()*2.2,
        edge*(laneZ-(outer?4.4:2.6)-rand()*2.4));
      u.until=u.delay+8.9
    }else if(u.role===7){
      u.way=point(-1.4,z+side*bend*(2.54+rand()*.95));
      u.until=u.delay+9.3
    }else if(u.role===1||u.role===2||u.role===0||u.role===5){
      const wave=Math.sin(z*.37+beat);
      if(u.role===2)u.delay+=5.18+1.86*wave+rand()*2.84;
      if(u.role===1&&wave>0)u.delay+=2.84+rand()*3.3;
      if(u.role===5&&wave<-.2)u.delay+=2.3+rand()*2;
      const widen=u.role===1?.53:u.role===2?.34:.19;
      const end=z*(1+widen)+side*bend*wave*(u.role===1?3.24:1.58);
      u.way=point(-6.15+1.85*wave,end);
      u.until=u.delay+7.86
    }
  }
  function start(){
    if(sim.phase!=='ready')return false;
    sim.phase='fighting';started=sim.time;
    const bend=(Math.floor(rand()*65536)&1)?1:-1;
    for(const east of [true,false]){
      const spread=rand()*2,beat=rand()*tau;
      for(const u of units)if(u.east===east)deploy(u,bend,spread,beat)
    }
    return true
  }
  function cancel(u){
    const v=units[u.partner];
    if(v&&v.partner===u.id){
      v.partner=null;v.swing=0;v.parry=false;v.evade=false;v.cooldown=Math.max(v.cooldown,.18)
    }
    u.swing=0;u.partner=null;u.target=null;u.focus=null;u.goal=null;u.siege=false;u.anchor=null;u.way=u.turn=null;
    u.parry=false;u.evade=false;u.rethink=0;u.delay=0;u.hold=0;u.bestDistance=1e5
  }
  function selected(list){
    return Array.from(new Set(list),i=>Number.isInteger(i)?units[i]:null).filter(u=>u?.hp>0)
  }
  function move(list,x,z){
    if(!Number.isFinite(x)||!Number.isFinite(z)||sim.phase==='finished'||lastLoss!==null)return false;
    const actors=selected(list);
    if(!actors.length)return false;
    // Form rows by body width so devices and horses get larger spaces. Each
    // destination keeps its place in the grid even at the edge of the map.
    const cols=Math.ceil(Math.sqrt(actors.length*1.25)),rows=[];
    actors.sort((a,b)=>a.z-b.z);
    let total=0;
    for(let i=0;i<actors.length;i+=cols){
      const row=actors.slice(i,i+cols).sort((a,b)=>a.x-b.x);
      const height=Math.max(...row.map(a=>a.radius))*2+.8;
      const width=row.reduce((sum,a)=>sum+2*a.radius+.8,0);
      rows.push({row,height,width});total+=height
    }
    let front=clamp(z,-27+total/2,27-total/2)-total/2;
    for(const {row,height,width} of rows){
      let left=clamp(x,-42+width/2,42-width/2)-width/2;
      for(const u of row){
        const half=u.radius+.4;
        cancel(u);
        const rowZ=clamp(front+height/2,-27,27),limit=edgeX(u,rowZ);
        u.goal={x:clamp(left+half,-limit,limit),z:rowZ};
        u.lastProgress=sim.time;if(sim.phase==='ready')u.anchor=u.goal;left+=half*2
      }
      front+=height
    }
    return true
  }
  function attack(list,id){
    const v=units[id];
    if(!Number.isInteger(id)||!v?.hp||sim.phase==='finished'||lastLoss!==null)return false;
    const group=selected(list).filter(u=>u.east!==v.east);
    if(!group.length)return false;
    start();
    for(const u of group){
      if(u.swing&&u.target===id)continue;
      cancel(u);u.focus=id;u.target=id
    }
    return true
  }
  // A breach is a manual alternative objective. Negative ids belong to the
  // two gates only, and never appear in the selectable units array.
  function siege(list){
    if(sim.phase==='finished'||lastLoss!==null)return false;
    const group=selected(list).filter(u=>u.role>=6);
    if(!group.length)return false;
    start();
    for(const u of group){
      if(u.siege)continue;
      cancel(u);u.siege=true;
      u.port=clamp(u.z,-5.6,-.4)
    }
    for(const east of [true,false]){
      const row=units.filter(u=>u.east===east&&u.role===7&&u.siege).sort((a,b)=>a.z-b.z);
      row.forEach((u,i)=>{
        u.port=-3+(i-(row.length-1)/2)*(row.length===2?4.42:2.8);
        const side=east?1:-1;
        if(u.x*side<-4&&!u.way){
          const wing=u.z>0?1:-1;
          const lane=wing*(Math.abs(u.z)<2?19.2:23.6);
          u.way={x:side*-7,z:lane};u.turn={x:side*28,z:lane};
          u.until=sim.time+57
        }
      })
    }
    return true
  }
  function gateHit(u,g,z){
    if(!g.hp||gates.some(v=>v.hp===0))return;
    effect(u,g,g.x+(g.east?.58:-.58),u.role===7?1.35:.36,z,false);
    g.hurt=1;g.hp=Math.max(0,g.hp-(u.role===7?112:41));
    if(!g.hp){
      lastLoss=sim.time;
      for(const v of units)if(v.hp)cancel(v)
    }
  }
  function advanceSiege(u,dt){
    if(u.way){
      if(sim.time>u.until)u.way=u.turn=null;
      else if(dist2(u,u.way)<2.89){u.way=u.turn;u.turn=null}
      if(u.way){approach(u,u.way,Math.sqrt(dist2(u,u.way)),0,dt);return}
    }
    const g=gates[u.east?1:0],stone=u.role===6;
    const port={x:g.x,z:u.port},dx=port.x-u.x,dz=port.z-u.z;
    const d=Math.sqrt(dx*dx+dz*dz);
    u.gap=d;
    const front=g.x-(u.east?3:-3);
    const room=stone?d-49:Math.sqrt((front-u.x)**2+dz*dz);
    if(!u.swing&&room>(stone?.15:.13)){
      if(stone)approach(u,port,d,49,dt);
      else approach(u,{x:front,z:u.port},room,0,dt);
      u.ready=Math.max(0,u.ready-dt*3);
      return
    }
    const diff=face(u,dx,dz,dt);
    u.ready=Math.min(1,u.ready+dt*3.55);
    if(!u.swing){
      if(u.cooldown>0||u.ready<.68||Math.abs(diff)>.15)return;
      u.swing=.00001;u.style=2;u.windup=wind[u.role]*(.925+.15*rand())
    }
    const prev=u.swing;
    u.swing+=dt/u.windup;
    if(prev<.5&&u.swing>=.5){
      if(stone)release(u,g,d);
      else if(room<.58)gateHit(u,g,u.port)
    }
    if(u.swing>=1){
      u.swing=0;u.cooldown=rest[u.role]*(.84+.32*rand())
    }
  }
  // Spread target queries across frames. Claims balance the load locally,
  // without an all-versus-all assignment pass at display rate.
  const claims=new Uint16Array(units.length),alive=[];
  const ranged=u=>u.role===4||u.role===6;
  function choose(u){
    const forced=units[u.focus];
    if(forced?.hp)return forced;
    u.focus=null;
    const old=units[u.target];
    if(old?.hp&&sim.time<u.rethink)return old;
    u.rethink=sim.time+.28+.32*rand();
    let best=null,score=Infinity;
    const far=ranged(u);
    for(const v of alive){
      if(!v.hp||v.east===u.east)continue;
      const dx=v.x-u.x,dz=v.z-u.z,d=dx*dx+dz*dz;
      if(d>score*1.65)continue;
      const attention=Math.max(0,claims[v.id]-(v===old?1:0));
      let cost=d+attention*(far?23:Math.min(44,4+d*.31));
      if(!far){
        if(v.partner!==null)cost+=19;
        if(u.role===3&&v.role===3)cost*=2.3;
        if(u.role===7&&v.role===7)cost*=5.5;
        if(v===old)cost*=.86;
        if(v.target===u.id)cost*=.87;
        if(u.role===5&&v.role===3)cost*=.81;
      }else{
        if(v===old)cost*=.94;
        if(v.role===3)cost*=u.role===6?2.55:1.82
      }
      if(cost<score){best=v;score=cost}
    }
    return best
  }
  function face(u,dx,dz,dt,lean=0){
    const raw=Math.atan2(dx,dz)-u.yaw+lean;
    const diff=raw-tau*Math.round(raw/tau);
    const rate=(u.role>=6?1.34:u.role===3?2.91:5.78)*dt;
    u.yaw+=clamp(diff,-rate,rate);
    return diff
  }
  function approach(u,p,d,stop,dt){
    const lean=u.role===3&&stop?.55*clamp((stop+2.62-d)/2.55,0,1):0;
    const diff=face(u,p.x-u.x,p.z-u.z,dt,lean);
    const accel=u.role===3?6.45:u.role>=6?2.45:4.38;
    const speed=Math.min(u.siege&&u.role===7?u.pace*1.66:u.pace,Math.sqrt(2*accel*Math.max(0,d-stop)))*
      clamp(1-Math.abs(diff)*.6,0,1);
    u.dx=Math.sin(u.yaw)*speed;u.dz=Math.cos(u.yaw)*speed
  }
  function begin(u,v){
    u.swing=.00001;
    u.windup=wind[u.role]*(.925+.15*rand());
    u.style=u.slot===7||u.role===7?2:(u.style+1+Math.floor(rand()*2))%3;
    u.parry=u.evade=false;
    if(ranged(u))return;
    const chance=rand();
    u.parry=chance<[.28,.12,.19,.17,0,.15,0,.02][v.role];
    u.evade=!u.parry&&v.role===1&&chance<.22;
    if(v.goal||v.siege||v.swing||v.partner!==null||ranged(v))return;
    v.partner=u.id;u.partner=v.id;v.incoming=u.style;v.delay=0;
    v.hitSide=u.hitSide=rand()>.5?1:-1
  }
  function strike(u,v,damage,block){
    if(!v.hp)return;
    const dx=v.x-u.x,dz=v.z-u.z,d=Math.sqrt(dx*dx+dz*dz)||1;
    v.hp=Math.max(0,v.hp-Math.round(damage*(block?.27:1)));
    if(!block)v.hurt=1;
    if(v.hp<=0){
      cancel(v);v.walk=v.speed=v.vx=v.vz=0;
    }else if(v.role<6&&u.role!==4){
      const push=(block?.38:u.role===7?1.52:.67)/d;
      v.vx+=dx*push;v.vz+=dz*push
    }
  }
  function effect(u,v,x,y,z,block){
    events.push({from:u.id,to:v.id,gate:v.id<0,east:u.east,role:u.role,style:u.style,blocked:block,time:sim.time,x,y,z})
  }
  function release(u,v,d){
    const stone=u.role===6,duration=stone?.96+d*.024:.22+d*.024;
    // Record the destination at launch, not a continuously tracking endpoint.
    const lead=Math.min(duration,stone?.55:.68);
    const ox=stone?0:.13,oz=stone?.45:.67,c=Math.cos(u.yaw),s=Math.sin(u.yaw);
    arrows.push({from:u.id,to:v.id,gate:v.id<0,role:u.role,x0:u.x+ox*c+oz*s,z0:u.z-ox*s+oz*c,
      x1:v.id<0?v.x:clamp(v.x+v.vx*lead,-42,42),z1:v.id<0?u.port:clamp(v.z+v.vz*lead,-27,27),
      start:sim.time,duration,arc:stone?4.8+.108*d:.47+.113*d})
  }
  function land(){
    let count=0;
    for(const a of arrows){
      if(sim.time-a.start<a.duration){arrows[count++]=a;continue}
      const u=units[a.from],v=units[a.to],x=a.x1,z=a.z1;
      if(a.gate){gateHit(u,gates[-1-a.to],z);continue}
      if(a.role===6){
        effect(u,v,x,.22,z,false);
        for(const b of alive)if(b.east!==u.east&&b.hp){
          const dx=b.x-x,dz=b.z-z,q=dx*dx+dz*dz;
          if(q<10.9)strike(u,b,(b.role===6?62+rand()*25:36)-2.46*q,false)
        }
      }else{
        const dx=v.x-x,dz=v.z-z;
        if(v.hp&&dx*dx+dz*dz<(v.radius+.54)**2){
          const block=rand()<(v.role===0?.29:.089);
          effect(u,v,x,v.role===3?1.84:1.15,z,block);
          strike(u,v,15+rand()*6,block)
        }
      }
    }
    arrows.length=count
  }
  function contact(u,v){
    return reach[u.role]+(v.role===5?.77:v.role===7?2.37:reach[v.role])
  }
  function perform(u,v,d,dt){
    const prev=u.swing;
    u.swing+=dt/u.windup;
    const rel=(u.swing-.5)*u.windup;
    if(u.partner!==null&&v.hp){
      if(u.parry)v.block=clamp((rel+.31)*3.97,0,1)*clamp((.38-rel)*4.7,0,1);
      if(u.evade)v.dodge=clamp(1-Math.abs(rel)*3.43,0,1)
    }
    if(prev<.5&&u.swing>=.5&&v.hp){
      if(ranged(u))release(u,v,d);
      else if(!u.evade&&d<contact(u,v)+.275){
        const affinity=(u.role===5&&v.role===3)||(u.role<3&&v.role<3&&(v.role-u.role+3)%3===1);
        const damage=[25,26,26,32,0,26,0,41][u.role]*(.84+.33*rand())*(affinity?1.22:1);
        effect(u,v,(u.x+v.x)*.5,u.role===3&&v.role===3?1.97:1.24,(u.z+v.z)*.5,u.parry);
        strike(u,v,damage,u.parry)
      }
    }
    if(u.swing>=1||!v.hp){
      if(v.partner===u.id)v.partner=null;
      u.partner=null;u.swing=0;u.evade=u.parry=false;
      u.cooldown=rest[u.role]*(.77+.54*rand());
      u.rethink=0;
      if(u.role===3&&u.focus===null&&sim.time-started<35&&rand()<.34){
        const turn=u.yaw+.7+rand()*.74;
        u.way={x:clamp(u.x+Math.sin(turn)*5,-39,39),z:clamp(u.z+Math.cos(turn)*5,-24,24)};
        u.until=sim.time+2.01;u.target=null
      }
    }
  }
  function update(u,dt){
    u.oldX=u.x;u.oldZ=u.z;u.dx=u.dz=0;
    u.hurt=Math.max(0,u.hurt-2*dt);u.block=Math.max(0,u.block-dt*4.1);
    u.dodge=Math.max(0,u.dodge-dt*4.7);u.cooldown=Math.max(0,u.cooldown-dt);
    if(!u.goal&&u.anchor&&sim.phase==='ready'&&sim.time>u.hold&&dist2(u,u.anchor)>.065){
      u.goal=u.anchor;u.lastProgress=sim.time;u.bestDistance=1e5
    }
    if(u.goal){
      u.ready=Math.max(0,u.ready-3*dt);
      const d=Math.sqrt(dist2(u,u.goal));
      if(d<u.bestDistance-.095){u.bestDistance=d;u.lastProgress=sim.time}
      if(d<.068||sim.time-u.lastProgress>6.5){
        if(d<.068){u.x=u.goal.x;u.z=u.goal.z;u.vx=u.vz=0}
        if(d>=.068)u.anchor=null;
        u.goal=null;u.hold=sim.time+.45
      }else approach(u,u.goal,d,0,dt);
      return
    }
    if(sim.phase!=='fighting'||lastLoss!==null||sim.time<Math.max(u.hold,u.delay)){
      u.ready=Math.max(0,u.ready-3*dt);return
    }
    if(u.siege){advanceSiege(u,dt);return}
    if(u.way){
      if(sim.time>u.until||u.partner!==null){u.way=u.turn=null}
      else if(dist2(u,u.way)<(u.role===3?6.75:1.65)){u.way=u.turn;u.turn=null}
      if(u.way){
        approach(u,u.way,Math.sqrt(dist2(u,u.way)),0,dt);return
      }
    }
    const v=units[u.partner]||(u.swing?units[u.target]:choose(u));
    if(!v?.hp){
      if(u.partner!==null||u.swing)cancel(u);
      u.target=null;return
    }
    if(u.partner===null&&u.target!==v.id){
      if(u.target!==null&&claims[u.target])claims[u.target]--;
      u.target=v.id;claims[v.id]++
    }
    const dx=v.x-u.x,dz=v.z-u.z,d=Math.sqrt(dx*dx+dz*dz);
    const far=ranged(u),range=far?(u.role===6?35:18.4):contact(u,v);
    const lean=u.role===3?.55:0;
    u.gap=d;
    u.ready=clamp(u.ready+dt*(d<range+1.78?3.55:-3),0,1);
    if(u.swing){
      face(u,dx,dz,dt,lean);
      perform(u,v,d,dt);
      return
    }
    if(u.partner!==null){face(u,dx,dz,dt,lean);return}
    if(d>range+.073){
      approach(u,v,d,range,dt);return
    }
    const diff=face(u,dx,dz,dt,lean);
    // A short reposition during recovery leaves a window to act again.
    if(u.role===4&&u.focus===null&&d<10.7&&d>.01&&u.cooldown>.34){
      const side=(u.id%2?1:-1)*.22;
      u.dx=(-dx+side*dz)*1.42/d;u.dz=(-dz-side*dx)*1.42/d;return
    }
    if(u.cooldown<=0&&u.ready>.68&&Math.abs(diff)<.31&&
       (far||v.partner===null&&(ranged(v)||!v.swing)))begin(u,v)
  }

  // Bins are padded with an empty ring. Traversal order alternates to avoid
  // resolving either army's movement or action first on every single frame.
  const bins=new Int16Array(22*16),next=new Int16Array(units.length);
  function separate(u,v){
    // The last few metres align the three vehicles parallel to the gate.
    const aligned=u.role===7&&v.role===7&&u.east===v.east&&
      ((u.siege&&v.siege)||!gates[u.east?1:0].hp)&&
      Math.abs(u.x)>36&&Math.abs(v.x)>36&&Math.abs(u.x-v.x)<2;
    const limit=aligned?2.67:u.radius+v.radius+(u.east===v.east?.047:.16);
    let x=u.x-v.x,z=u.z-v.z;
    // A second, smaller disc on each head keeps long silhouettes clear
    // even when two mounted models turn close together.
    if(u.role===3&&v.role===3&&x*x+z*z<14.5){
      const nx=x+1.33*(Math.sin(u.yaw)-Math.sin(v.yaw));
      const nz=z+1.33*(Math.cos(u.yaw)-Math.cos(v.yaw));
      const q=nx*nx+nz*nz;
      if(q<.49){
        const move=.48*(.7/Math.sqrt(q||1)-1);
        u.x+=nx*move;u.z+=nz*move;
        v.x-=nx*move;v.z-=nz*move;
        x=u.x-v.x;z=u.z-v.z
      }
    }
    const sq=x*x+z*z;
    if(sq>=limit*limit)return;
    const d=Math.sqrt(sq);
    if(d>0){x/=d;z/=d}else{z=u.id>v.id?1:-1;x=0}
    const pressure=(limit-d)*.87;
    const a=(u.goal?5:u.partner!==null?2.3:1)*u.radius;
    const b=(v.goal?5:v.partner!==null?2.3:1)*v.radius;
    const du=pressure*b/(a+b),dv=pressure-du;
    u.x+=x*du;u.z+=z*du;
    v.x-=x*dv;v.z-=z*dv
    // A direct order should slide around traffic instead of getting stuck
    // face-on. Units already paired in an exchange hold their ground.
    if(u.goal&&u.dx*x+u.dz*z<-.05){
      const slip=du*(u.dx*z-u.dz*x>0?1:-1);u.x+=z*slip;u.z-=x*slip
    }
    if(v.goal&&v.dx*x+v.dz*z>.05){
      const slip=dv*(v.dx*z-v.dz*x>0?1:-1);v.x+=z*slip;v.z-=x*slip
    }
  }
  function collide(reverse){
    bins.fill(-1);
    for(let i=0;i<alive.length;i++){
      const u=alive[reverse?alive.length-i-1:i];
      if(!u.hp)continue;
      const bin=Math.floor((u.x+42)/5.1)+23+Math.floor((u.z+27)/5.1)*22;
      for(let j=bin-23;j<=bin+21;j+=22){
        for(let k=j;k<=j+2;k++){
          for(let id=bins[k];id>=0;id=next[id])separate(u,units[id])
        }
      }
      next[u.id]=bins[bin];bins[bin]=u.id
    }
  }
  function frame(dt){
    sim.time+=dt;
    for(const g of gates){
      g.hurt=Math.max(0,g.hurt-1.68*dt);
      if(g.hp===0)g.fall=Math.min(1,g.fall+dt/1.8)
    }
    let n=0;
    for(const e of events)if(sim.time-e.time<.77)events[n++]=e;
    events.length=n;
    alive.length=0;claims.fill(0);
    for(const u of units){
      if(!u.hp){
        u.fall=Math.min(1,u.fall+dt*.91);
        u.hurt=Math.max(0,u.hurt-dt*2);continue
      }
      alive.push(u);
      if(u.target!==null)claims[u.target]++
    }
    land();
    const reverse=!!(Math.round(sim.time/dt)%2);
    for(let i=0;i<alive.length;i++){
      const u=alive[reverse?alive.length-1-i:i];
      if(u.hp)update(u,dt)
    }
    for(const u of alive)if(u.hp){
      const x=u.dx-u.vx,z=u.dz-u.vz,d=Math.sqrt(x*x+z*z);
      const max=dt*(u.role===3?7.65:u.role>=6?2.95:5.88);
      const t=d>max?max/d:1;
      u.vx+=t*x;u.vz+=t*z;
      u.x+=u.vx*dt;u.z+=u.vz*dt
    }
    collide(reverse);
    collide(!reverse);
    let east=0,west=0;
    for(const u of alive)if(u.hp){
      if(u.east)east++;else west++;
      u.z=clamp(u.z,-27,27);
      const limit=edgeX(u,u.z);u.x=clamp(u.x,-limit,limit);
      const d=Math.sqrt((u.x-u.oldX)**2+(u.z-u.oldZ)**2);
      u.speed=d/dt;
      const walking=Math.min(1,u.speed/(u.role>=6?.92:u.role===3?3.38:1.37));
      u.walk+=clamp(walking-u.walk,-dt*6,dt*6);
      const back=u.role===4&&u.dx*Math.sin(u.yaw)+u.dz*Math.cos(u.yaw)<0;
      u.stride=(u.stride+d*tau/(u.role===3?4.4:back?-1.36:1.36))%tau;
      if(u.stride<0)u.stride+=tau;
      if(u.role>=6)u.roll+=d/.56
    }
    const fallen=gates[0].hp===0?gates[0]:gates[1].hp===0?gates[1]:null;
    if(fallen){
      if(fallen.fall>=1&&!arrows.length){sim.phase='finished';sim.winner=!fallen.east}
    }else if(sim.phase==='fighting'&&(!east||!west)){
      if(lastLoss===null||arrows.length)lastLoss=sim.time;
      if(sim.time-lastLoss>1.24){
        sim.phase='finished';sim.winner=east?true:west?false:null
      }
    }
  }
  function step(dt){
    if(!Number.isFinite(dt)||dt<=0)return;
    const n=Math.ceil(dt*30);
    for(let i=0;i<n&&sim.phase!=='finished';i++)frame(dt/n)
  }
  return sim
}
