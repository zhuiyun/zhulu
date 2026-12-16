// 双河谷 · one deterministic simulation step = 100 ms. No canvas, timers or RNG here.
const FordRules = (() => {
  const radius = 2.5, goal = 420, limit = 12000, scoring = 1800;
  const sq = (a,b) => Math.round(((a.x-b.x)**2 + (a.y-b.y)**2)*1e9)/1e9;
  const within = (a,b,r) => sq(a,b) <= r*r;
  const home = (s,side) => s.buildings.find(b=>b.side===side && b.kind==='base');
  const industry = s => s.era==='industry';
  const moving = u => !!u.route?.length && !u.contactHold;
  const alive = u => u.hp>0;
  const round = n => Math.round(n*10000)/10000;
  const noop = () => {};
  // HP, squad output per second, interaction distance. Values from 01 and 07.
  const stats = {
    guard:[160,8,1], bow:[85,10,4], pike:[165,8,1.5], breaker:[175,11,1],
    scout:[75,5,1], guide:[78,4,1], courier:[95,5,1], cavalry:[190,14,1],
    medic:[85,3,1], drum:[95,4,1], banner:[130,5,1], porter:[105,3,1],
    builder:[90,4,1], road:[95,4,1], watch:[115,3,1], wagon:[155,4,1]
  };
  function spawn(s,side,kind,x,y){
    const data=FordEconomy.catalog(s)[kind], base=data.base||kind;
    let [hp,power,reach]=stats[base];
    if(s.mode==='lords'&&base==='builder')power=2.5;
    if(!industry(s)&&base==='breaker')reach=4.5;
    if(industry(s)){
      if(base==='bow')power=14;
      if(base==='cavalry'){ hp=230; power=12; reach=2 }
    }
    if((kind==='tide'||kind==='wind')&&!industry(s))hp=Math.round(hp*.85);
    // Formation slots follow each side's own recruitment sequence. The global
    // unit ID is shared and must not move our next squad when a rival recruits.
    if(!s.formationSequence)s.formationSequence=[0,1].map(i=>s.units.filter(u=>u.side===i).length);
    const u={
      formationSlot:++s.formationSequence[side],
      id:s.nextUnitId++,side,kind,role:data.role,base,name:data.name,x,y,hp,maxHp:hp,
      power,reach,focus:null,targetId:null,engaged:false,lastHit:-50,lastContact:-50,
      stationary:0,cycle:0,rest:0,route:[],patrol:null,waiting:'',boostUntil:0,
      guided:0,protectedUntil:0,abilityAt:0
    };
    s.units.push(u);
    return u;
  }
  function init(s){
    s.units=[];
    s.nextUnitId=1;
    s.points=['北渡','中镇钟楼','南渡'].map((name,i)=>({
      x:42,y:7+18*i,name,owner:-1,active:-1,challenger:-1,progress:0,
      contested:false,flag:-1,flagUntil:0,relayAt:0
    }));
    s.flagReady=[0,0];
    s.lastSeen=[{},{}];
    s.score=[0,0];
    s.credit=[{two:0,three:0},{two:0,three:0}];
    s.result=null;
    s.ai=[0,1].map(side=>({
      style:((Math.imul(s.seed,1664525)>>>0)+side)%3,
      assignments:{},trace:[],plan:'观察战局',next:0
    }));
    for(const side of [0,1]){
      spawn(s,side,'guard',side?74:10,24);
      spawn(s,side,'scout',side?74:10,26);
    }
  }

  function sight(s,u){
    if(u.base==='scout')return 9;
    if(u.base==='watch' && !industry(s) && u.stationary>=20)return 10;
    if(u.kind==='ranger' && industry(s))return 5;
    if(u.kind==='palace' && industry(s) && s.points.some(p=>p.owner===u.side&&within(u,p,4)))return 8;
    return 6;
  }
  function observer(s,side,v){
    for(const u of s.units){
      if(u.side===side && alive(u) && within(u,v,sight(s,u)) && FordMap.visible(u,v,s.tick))return u;
    }
    for(const b of s.buildings){
      if(b.side===side && alive(b) && b.ready && within(b,v,b.kind==='tower'?10:6) && FordMap.visible(b,v,s.tick))return b;
    }
    for(const p of s.points){
      if(p.owner===side && within(p,v,5) && FordMap.visible(p,v,s.tick))return p;
    }
    return null;
  }
  function isVisible(s,side,v){
    return v.side===side || !!observer(s,side,v);
  }
  // Current visibility is derived from observers. Only the explored bits
  // survive a save. Keep transient sight footprints outside replay state.
  const W=85,H=51,N=W*H,words=Math.ceil(N/32),fields=new WeakMap();
  const cell=v=>Math.floor(v.y+.50000001)*W+(v.x<=42?Math.floor(v.x+.50000001):84-Math.floor(84-v.x+.50000001));
  const validFog=s=>s.explored===undefined||Array.isArray(s.explored)&&s.explored.length===2&&
    s.explored.every(a=>Array.isArray(a)&&a.length===words&&a.every(n=>Number.isInteger(n)&&n>=0&&n<=0xffffffff)&&
      a[words-1]<2**(N%32));
  // Quantise only the reveal mask to the same mirrored cells as FordMap.
  // Live enemy entities still require the continuous observer ray as well.
  const footprints=new Map();
  let surface='';
  function footprint(key,tick){
    if(footprints.has(key))return footprints.get(key);
    const i=key>>4,r=key&15,u={x:i%W,y:Math.floor(i/W)},spots=[];
    for(let y=Math.max(0,u.y-r);y<=Math.min(H-1,u.y+r);y++){
      const extent=Math.floor(Math.sqrt(r*r-(y-u.y)**2));
      for(let x=Math.max(0,u.x-extent);x<=Math.min(W-1,u.x+extent);x++){
        if(FordMap.visible(u,{x,y},tick))spots.push(y*W+x);
      }
    }
    if(footprints.size>=1024)footprints.delete(footprints.keys().next().value);
    const cells=Uint16Array.from(spots);
    footprints.set(key,cells);
    return cells;
  }
  function explore(s,side){
    if(side!==0&&side!==1)throw Error('无效视野阵营');
    if(typeof FordGame!=='undefined')FordGame.activate(s);
    const terrain=[s.map,s.seed,s.era,s.era!=='industry'&&s.tick>=3600].join('/');
    if(terrain!==surface){surface=terrain;footprints.clear()}
    if(!s.explored)s.explored=[Array(words).fill(0),Array(words).fill(0)];
    const memory=s.explored[side];
    let pair=fields.get(s);
    if(!pair)fields.set(s,pair=[]);
    let f=pair[side];
    if(!f||f.terrain!==terrain||f.memory!==memory){
      const cells=new Uint8Array(N);
      for(let i=0;i<N;i++)cells[i]=(memory[i>>5]>>>(i&31))&1;
      f=pair[side]={terrain,memory,cells,counts:new Uint16Array(N),active:new Map(),stamp:0};
    }
    const stamp=++f.stamp;
    let next=null;
    function eye(v,r){
      const key=cell(v)*16+r;
      const prior=f.active.get(key);
      if(prior){prior.stamp=stamp;return}
      const spots=footprint(key,s.tick);
      f.active.set(key,{stamp,spots});
      for(const i of spots)if(!f.counts[i]++){
        memory[i>>5]=(memory[i>>5]|(1<<(i&31)))>>>0;
        (next??=f.cells.slice())[i]=2;
      }
    }
    for(const u of s.units)if(u.side===side&&alive(u))eye(u,sight(s,u));
    for(const b of s.buildings)if(b.side===side&&alive(b)&&b.ready)eye(b,b.kind==='tower'?10:6);
    for(const p of s.points)if(p.owner===side)eye(p,5);
    for(const [key,old] of f.active)if(old.stamp!==stamp){
      f.active.delete(key);
      for(const i of old.spots)if(!--f.counts[i])(next??=f.cells.slice())[i]=1;
    }
    if(next)f.cells=next;
    return f.cells;
  }
  function reveal(s){
    explore(s,0);explore(s,1);
    return s;
  }
  function remember(s,side){
    const mem=s.lastSeen[side];
    for(const v of s.units)if(v.side!==side&&alive(v)){
      const eye=observer(s,side,v);
      if(!eye)continue;
      const extended=industry(s)&&eye.base==='scout';
      mem[v.id]={id:v.id,...(s.mode==='lords'?{side:v.side,campId:v.campId}:{}),kind:v.kind,x:v.x,y:v.y,tick:s.tick,until:s.tick+(extended?230:150)};
    }
    for(const id in mem){
      const trace=mem[id];
      if(s.tick>=trace.until || trace.tick<s.tick && observer(s,side,trace))delete mem[id];
    }
  }

  function canClaim(u){return alive(u)&&!u.working&&!u.assisting}
  function flag(s,side,index){
    const p=s.points[index];
    if(s.result||!p||!Number.isInteger(index))return '请选择有效据点';
    if(industry(s))return '工业时代请使用调度';
    if(s.players[side].level<2)return '二级基地解锁立旗';
    if(s.tick<s.flagReady[side])return '军旗仍在冷却';
    if(p.flag!==-1 && p.flagUntil>s.tick)return '这里已有军旗';
    if(s.units.filter(u=>u.side===side&&canClaim(u)&&within(u,p,radius)).length<2)
      return '据点内至少需要两支己方小队';
    p.flag=side;p.flagUntil=s.tick+200;s.flagReady[side]=s.tick+750;
    return '';
  }
  function removeFlag(s,p){
    const banner=s.units.find(u=>u.side===p.flag&&u.base==='banner'&&within(u,p,radius)&&alive(u));
    if(banner)for(const u of s.units)if(u.side===p.flag&&within(u,p,radius))u.protectedUntil=s.tick+20;
    p.flag=-1;p.flagUntil=0;
  }
  function capture(s,p,emit){
    let mask=0;
    for(const u of s.units)if(canClaim(u)&&within(u,p,radius))mask|=1<<u.side;
    const single=mask===1?0:mask===2?1:-1;
    p.contested=mask===3;
    if(p.flag>=0 && (s.tick>=p.flagUntil || single>=0&&single!==p.flag))removeFlag(s,p);
    const side=single>=0?single:p.flag;
    if(!p.contested){
      if(side<0 || side===p.owner || p.challenger>=0 && p.challenger!==side){
        p.progress=Math.max(0,p.progress-(side<0?.5:1));
        if(!p.progress)p.challenger=-1;
      }else{
        p.challenger=side;
        p.progress+=p.flag===side?1.25:1;
        if(p.progress>=100){
          p.owner=p.owner>=0?-1:side;
          p.challenger=-1;p.progress=0;
          emit(s,-1,'capture',p.name+(p.owner<0?'已中立':'归属'+s.players[p.owner].faction),p.x,p.y);
        }
      }
    }
    p.active=p.contested || side>=0&&side!==p.owner ? -1 : p.owner;
  }
  function verdict(s,emit){
    const a=home(s,0),b=home(s,1);
    let winner,reason;
    const counts=[0,0];
    for(const p of s.points)if(p.active>=0)counts[p.active]++;
    const fielded=s.lease&&[0,1].map(side=>s.units.some(u=>u.hp>0&&u.side===side));
    if(fielded&&!fielded.every(Boolean)){
      winner=fielded.indexOf(true);
      reason=winner===-1?'双方均无可用部队':'一方已无可用部队';
    }else if(!a?.hp || !b?.hp || a.hp<0 || b.hp<0){
      const live0=a?.hp>0,live1=b?.hp>0;
      winner=live0?0:live1?1:-1;
      reason=winner<0?'双方主基地同时失去':'对方主基地失守';
    }else{
      // Separate partial periods, so repeatedly swapping control cannot create free score.
      if(s.mode==='trade'&&Math.max(...s.score)>=s.trade.goal){
        winner=s.score[0]===s.score[1]?-1:s.score[0]>s.score[1]?0:1;
        reason=winner<0?'双方同时完成交付':'商票达到 '+s.trade.goal;
      }
      if(s.mode==='points' && s.tick>scoring){
        for(const side of [0,1]){
          const c=s.credit[side];
          if((counts[side]===2 || (s.lease?.required===1&&counts[side]===1)) && ++c.two===10){s.score[side]++;c.two=0}
          if(counts[side]===3 && ++c.three===20){s.score[side]+=3;c.three=0}
          if(s.score[side]>=goal){winner=side;s.score[side]=goal;reason='据点积分达到 420'}
        }
      }
      if(s.tick>=(s.mode==='lords'?FordLords.limit:limit) && winner===undefined){
        const baseDiff=a.hp*b.maxHp-b.hp*a.maxHp, pointDiff=counts[0]-counts[1];
        const criteria=s.mode==='lords'?
          [[baseDiff,'主基地耐久比例'],[s.players[0].cleared-s.players[1].cleared,'野外营地数'],
           [s.units.filter(u=>u.side===0).length-s.units.filter(u=>u.side===1).length,'剩余队伍']]:s.mode==='base'?
          [[baseDiff,'主基地耐久比例'],[pointDiff,'有效据点数']]:
          [[s.score[0]-s.score[1],s.mode==='trade'?'商票':'据点积分'],[pointDiff,'有效据点数'],[baseDiff,'主基地耐久比例']];
        const tieBreak=criteria.find(([d])=>d!==0);
        winner=tieBreak?(tieBreak[0]>0?0:1):-1;
        reason=tieBreak?'时间到，'+tieBreak[1]+'领先':'时间到，各项持平';
      }
    }
    if(winner!==undefined){
      s.result={winner,reason,tick:s.tick};
      emit(s,-1,'victory',reason,42,25);
    }
  }

  // Evaluate the same pre-contact state for every squad and apply losses simultaneously.
  function target(s,u){
    let best=null, distance=Infinity,lock=false;
    for(const list of [s.units,s.buildings]){
      for(const v of list){
        if(v.side===u.side||!alive(v))continue;
        const forced=v.id===u.targetId;
        const d=sq(u,v),r=u.reach+(list===s.buildings?1.8:0);
        if(!forced && d>r*r)continue;
        if(forced && isVisible(s,u.side,v))lock=true;
        if(d>r*r || !FordMap.visible(u,v,s.tick))continue;
        if(forced)return v;
        if(d<distance || d===distance && v.id<best.id){best=v;distance=d}
      }
    }
    if(!lock)u.targetId=null;
    return best;
  }
  function contact(s,emit){
    const losses=new Map(),busy=new Set();
    const damage=(v,n)=>losses.set(v,(losses.get(v)||0)+n);
    for(const u of s.units){
      u.focus=null;
      if(!alive(u)||u.working||u.assisting||u.resting || (u.base==='bow'&&moving(u))){
        u.cycle=0;
        continue;
      }
      const v=target(s,u);
      if(!v){u.cycle=0;continue}
      busy.add(u);busy.add(v);
      u.focus=v.id;
      let value=u.power/10;
      if(u.base==='bow'){
        if(!industry(s)){
          if(u.stationary>=(u.kind==='tide'?10:30) / (u.prepared?2:1))value*=1.15;
        }else if(++u.cycle>=60){u.rest=u.kind==='tide'?15:20;u.cycle=0}
      }
      if(v.base==='guard'&& !moving(v)){
        if(industry(s))value*=.92;
        else if(v.stationary>=(v.prepared?10:20))value*=.85;
      }
      if(s.mode==='lords'){
        value=FordLords.damage(s,u,v,value);
        if(v.side===2&&value>0){
          const camp=s.camps.find(c=>c.id===v.campId);
          if(camp)camp.lastSide=u.side;
        }
      }
      if(s.tick<v.protectedUntil)value*=.6;
      if(v.coveredBy){
        const partner=s.units.find(w=>w.id===v.coveredBy);
        if(partner){damage(partner,value*.3);value*=.7}
      }
      damage(v,value);
    }
    if(s.mode==='lords')FordLords.towers(s,damage);
    for(const u of s.units){
      u.engaged=busy.has(u);
      if(u.engaged)u.lastContact=s.tick;
    }
    // Resolve which retirements were witnessed from one common pre-loss state.
    // Otherwise simultaneous removals leave a stale contact on only one side.
    for(const [v,value] of losses)if(v.base&&round(v.hp-value)<=0){
      for(const side of [0,1])if(isVisible(s,side,v))delete s.lastSeen[side][v.id];
    }
    for(const [v,value] of losses){
      v.hp=Math.max(0,round(v.hp-value));
      if(!v.base && s.tick-(v.lastAlert??-200)>=150){
        v.lastAlert=s.tick;
        emit(s,v.side,'alert',v.kind==='base'?'主基地告急':'建筑受损',v.x,v.y);
      }else if(v.base && (s.tick-v.lastHit>30 || !v.hp)){
        emit(s,v.side,'fight',v.name+(v.hp?'接战':'退场'),v.x,v.y);
      }
      v.lastHit=s.tick;
    }
    s.units=s.units.filter(alive);
  }

  // Recompute all transient support links from the current formation. A saved
  // link never lets a departed squad continue to contribute on the next tick.
  function prepare(s){
    for(const u of s.units){
      u.stationary=moving(u)?0:Math.min(1000,u.stationary+1);
      u.assisting=false;u.guided=0;u.prepared=false;u.coveredBy=null;
      const resting=u.rest>0;
      if(resting)u.rest--;
      u.resting=resting;
    }
    for(const u of s.units){
      if(!alive(u)||u.working)continue;
      const industrial=industry(s),h=home(s,u.side);
      const near=(r,ok)=>s.units.filter(w=>w.side===u.side && u!==w && alive(w)
        && within(u,w,r) && ok(w)).sort((a,b)=>sq(a,u)-sq(b,u)||a.id-b.id);
      const hurt=w=>w.hp<w.maxHp && w.lastContact<=s.tick-50;
      if(hurt(u)&&h&&within(h,u,9))u.hp=Math.min(u.maxHp,round(u.hp+.4));
      if(u.kind==='palace'&&!industrial&&s.points.some(p=>p.flag===u.side&&p.flagUntil>s.tick&&within(p,u,4)))
        u.hp=Math.min(u.maxHp,round(u.hp+.5));
      switch(u.base){
        case 'medic': {
          if(moving(u)||u.abilityAt>s.tick||u.engaged)break;
          const p=s.players[u.side];
          const ally=near(3,w=>w.role!=='cart'&&w.role!=='cavalry'&&
            (industrial?w.hp<w.maxHp*.4&&w.protectedUntil<=s.tick:hurt(w)))[0];
          if(!ally)break;
          if(industrial){ally.protectedUntil=s.tick+40;u.abilityAt=s.tick+240}
          else if(p.food>=1){p.food--;ally.hp=Math.min(ally.hp+5,ally.maxHp);u.abilityAt=s.tick+10}
          break;
        }
        case 'pike': {
          if(!industrial||moving(u))break;
          const ally=near(2,w=>!w.coveredBy&&w.base!=='pike')
            .sort((a,b)=>a.hp/a.maxHp-b.hp/b.maxHp)[0];
          if(ally)ally.coveredBy=u.id;
          break;
        }
        case 'drum': {
          if(moving(u))break;
          const friends=near(3,w=>w.base==='bow'||w.base==='guard');
          if(industrial){
            const partner=friends.find(w=>w.rest>0&&!w.prepared);
            if(partner){u.assisting=true;partner.prepared=true;if(s.tick%2===0)partner.rest--}
          }else for(const partner of friends.slice(0,u.kind==='music'?1:2)){
            partner.prepared=true;u.assisting=true;
          }
          break;
        }
        case 'guide': case 'road': {
          for(const w of near(3,w=>w.guided===0).slice(0,u.kind==='ranger'?1:3)){
            if(industrial){
              if(FordMap.terrain(w.x,w.y,s.tick)==='road')w.boostUntil=s.tick+2;
            }else w.guided=u.kind==='ranger'?1:.5;
          }
          break;
        }
        case 'courier': {
          const p=s.points.find(p=>p.active===u.side&&p.relayAt<=s.tick&&within(u,p,radius));
          if(!p)break;
          const ally=near(3,moving)[0];
          if(ally){ally.boostUntil=s.tick+80;p.relayAt=s.tick+180}
          break;
        }
        case 'wagon': {
          if(moving(u)||u.engaged)break;
          const ally=near(3,w=>hurt(w)&&(industrial?w.role==='cart':w.role!=='cart'))[0];
          if(ally){u.assisting=true;ally.hp=Math.min(ally.maxHp,round(ally.hp+(u.kind==='mason'?.5:.4)))}
          break;
        }
      }
    }
  }

  function step(s,emit=noop){
    if(s.result)return;
    prepare(s);
    contact(s,emit);
    if(s.mode==='lords')FordLords.loot(s,emit);
    else{
      for(const p of s.points)capture(s,p,emit);
      if(s.mode==='trade')FordTrade.step(s,emit);
    }
    verdict(s,emit);
    for(const side of [0,1])remember(s,side);
    reveal(s);
  }

  // The planner sees only its own ledger, public objective state and recent
  // sightings. It never pays, spawns or moves units directly.
  function economy(s,side,brain,issue,team,threat){
    const p=s.players[side],catalog=FordEconomy.catalog(s,side);
    const own=s.buildings.filter(b=>b.side===side&&alive(b));
    const ready=own.filter(b=>b.ready);
    const pop=FordEconomy.pop(s,side);
    const reserve=threat?()=>0:FordEconomy.reserve(s,side);
    const afford=k=>catalog[k] && p.food>=catalog[k].food+reserve(catalog[k]) && p.metal>=catalog[k].metal;
    const build=kind=>{
      const slot=FordEconomy.slots(s,side,kind).find(a=>!a.outer&&!a.reason);
      if(slot)issue(s,side,{type:'build',kind,slot:slot.id});
    };
    if(!own.some(b=>b.kind==='camp'))return build('camp');
    if(!threat && !own.some(b=>b.kind==='mine') && (brain.style===0||pop>=4) && pop>=2 && s.tick<7200)
      return build('mine');
    if(!threat && !p.upgrade && pop>=2+3*p.level && p.level<s.maxLevel){
      const c=p.level===1?FordEconomy.cost.upgrade:FordEconomy.cost.upgrade3;
      if(p.food>=c.food&&p.metal>=c.metal)issue(s,side,{type:'upgrade',branch:brain.style?'drill':'expand'});
      return;
    }
    const roster=team.concat(ready.flatMap(b=>b.queue||[]));
    const count=k=>roster.filter(u=>u.kind===k).length;
    const choices=[];
    if(p.level>=2&&own.some(b=>b.hp<b.maxHp*.65)&&!count('builder'))choices.push('builder');
    if(p.level>=3 && !count('cavalry') && !threat){
      if(!own.some(b=>b.kind==='workshop'))return build('workshop');
      choices.push('cavalry');
    }
    if(!count('guard'))choices.push('guard');
    if(!count('bow')||count('guard')>count('bow')+1)choices.push('bow');
    if(!count('scout')&&s.mode!=='base'&&!threat)choices.push('scout');
    if(p.level>=2 && pop>=5 && !count('pike'))choices.push('pike');
    if(count('bow')<count('guard'))choices.push('bow');
    choices.push('guard');
    for(const kind of choices){
      const b=ready.find(b=>b.kind===(catalog[kind]?.building||'camp')&&b.queue.length<2);
      if(!b)continue;
      if(!afford(kind)){
        if(!threat&&pop>=2&&catalog[kind]&&p.food<catalog[kind].food&&p.metal>=catalog[kind].metal)return;
        continue;
      }
      if(!issue(s,side,{type:'train',kind,building:b.id}))return;
    }
  }

  function think(s,side,issue){
    const brain=s.ai[side],difficulty=s.difficulty??1;
    if(s.result||brain.next>s.tick)return;
    brain.next=s.tick+[80,40,20][difficulty];
    const h=home(s,side),team=s.units.filter(u=>u.side===side&&alive(u));
    const seen=Object.values(s.lastSeen[side]).filter(v=>v.until>s.tick);
    const threats=seen.filter(v=>within(v,h,11));
    const danger=threats.length>0;
    if(s.mode==='lords'){
      FordLords.plan(s,side,issue,team);
      return FordLordsAI.think(s,side,brain,issue,team);
    }
    if(!s.lease)economy(s,side,brain,issue,team,danger);
    if(s.players[side].level>=2&&s.flagReady[side]<=s.tick){
      if(industry(s)){
        const b=s.buildings.find(b=>b.side===side&&b.kind==='camp'&&b.queue.length);
        const site=s.points.findIndex((p,i)=>p.active===side&&i!==1&&s.tick>=3600);
        if(b&&site>=0)issue(s,side,{type:'dispatch',building:b.id,order:b.queue[0].id,site});
      }else{
        const point=s.points.findIndex(p=>p.owner!==side&&p.flag<0&&team.filter(u=>canClaim(u)&&within(u,p,radius)).length>=2);
        if(point>=0)issue(s,side,{type:'flag',point});
      }
    }
    if(s.mode==='trade')return FordTradeAI.think(s,side,brain,issue,team);
    for(const id in brain.assignments)if(!team.some(u=>u.id===Number(id)))delete brain.assignments[id];
    const counts=[0,0,0,0,0];
    for(const old of Object.values(brain.assignments))counts[old.index]++;
    const lanes=s.points.map(p=>seen.filter(v=>within(v,p,6)));
    // Opposing stronghold coordinates are a public map feature, unlike its HP.
    const sites=s.points.concat([{x:side?6:78,y:25,name:'对岸主城'},h]);
    const winning=s.points.filter(p=>p.active===side).length;
    // After four minutes of scoring, compare actual points to the sustainable
    // two-site pace (one per second). If we have scored less than half of it,
    // keep one assignment on each held site before committing to a third.
    const consolidate=s.mode!=='base'&&winning>=2&&s.tick-scoring>=2400&&
      s.score[side]<(s.tick-scoring)/20;
    for(const u of team){
      if(u.working)continue;
      const a=brain.assignments[u.id],prev=a?.index;
      if(a)counts[prev]--;
      const wounded=difficulty>0 && (u.hp<u.maxHp*.22 || prev===4&&u.hp<u.maxHp*.87);
      const options=sites.map((p,i)=>{
        // Geometric estimate includes the still-closed return crossing and
        // known own-side queues. Actual paths are validated by the command layer.
        const time=Math.sqrt(sq(p,u))/FordMap.speed(u.role,'plain')+
          (i===2&&s.tick<3600&&Math.abs(u.x-42)>16?5:0)+(u.waiting&&prev===i?3:0);
        let value;
        if(i===4)value=wounded?100:danger?100-counts[i]*14:0;
        else if(i===3)value=s.mode==='base'?92:winning===3&&team.length>=5?76:0;
        else{
          const pressure=lanes[i].length;
          value=p.owner===side?46:p.owner<0?73:80;
          if(pressure)value+=p.owner===side?32:pressure>2&&winning<2?-18:9;
          if(consolidate&&p.owner===side&&!counts[i])value+=25;
          if(i===brain.style)value+=6;
          if(i===1&&u.base==='guard')value+=7;
          if(s.mode==='base')value-=32;
          value-=counts[i]*(pressure?11:21);
          if(difficulty>0 && s.tick+time*10>=limit)value-=35;
          if(difficulty===2 && p.active===side && winning===2&&!counts[i])value+=12;
        }
        const score=Math.round(Math.max(0,Math.min(100,value-(wounded&&i===4?0:time*.42))));
        return {index:i,score,seconds:Math.ceil(time)};
      });
      const choice=options.reduce((best,c)=>c.score>best.score?c:best);
      let index=choice.index;
      const delta=a?choice.score-options[prev].score:choice.score;
      if(a&&index!==prev && !danger&&!wounded && prev!==4){
        if(delta<10){index=prev;a.candidate=-1}
        else if(a.candidate!==index){a.candidate=index;index=prev}
      }else if(a)a.candidate=-1;
      const point=sites[index];
      const active=index<3?lanes[index]:index===4?threats:[];
      const close=active.find(v=>v.tick===s.tick&&within(v,point,index===4?10:radius));
      const local=close && within(u,point,6) && !within(u,close,u.reach) && !moving(u);
      const slot=u.formationSlot??team.indexOf(u)+1;
      const position={x:point.x+(u.base==='bow'?(side?1.65:-1.65):0),y:point.y+((slot%3)-1)*.4};
      const destination=local?{x:close.x,y:close.y}:position;
      if(prev===index&&!local && (moving(u)||within(u,point,2.4)||u.engaged)){counts[index]++;continue}
      const error=issue(s,side,{type:'move',ids:[u.id],points:[destination]});
      if(!error){
        brain.assignments[u.id]={index,candidate:-1};
        brain.plan=index===4?(wounded?'返回休整':'主城告急'):point.name;
      }
      if(!error||a)counts[error?prev:index]++;
      brain.trace.push({tick:s.tick,id:u.id,index,options,delta,reason:error||brain.plan,visible:seen.length});
      if(brain.trace.length>12)brain.trace.shift();
    }
  }

  return {init,spawn,flag,step,isVisible,explore,reveal,validFog,cell,think,radius,goal,limit};
})();
