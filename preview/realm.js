// 千川全境 · 事件按整数秒到期。镜头、离线间隔和绘制帧数不参与判定。
const Realm=(()=>{
  'use strict';
  const hour=3600,slot=6*hour,day=24*hour,week=7*day,sizes=[6,36,144,324,576];
  const homes=['河冠','赤岩','雾港','长原','千桥会','白塔院'];
  const biomes=['河网平原','断岭台地','草海绿洲','湖心群岛','林海峡谷','内湾列港'];
  const goods=['粮邑','铜矿','集市','港埠','林场','海关'];
  const news=['旧桥开闸','矿城修路','白塔公证','粮市换约','外港复航','履约公示','千川议席'];
  const traditional=('风帐城 青牧地 白塔岭 雪门 炉山 赤岩城 盐湖 古井原 藏书谷 望星台 西井 东井 草市 牧道口 石阶城 雾松林 北隘 铁谷 '+
    '王家林 粮仓 北渡 双河谷 盐栈 远帆湾 石渠 西堤 中镇 钟楼洲 海关 东堤 河冠城 南田 南渡 苇滩 星灯岛 潮城').split(' ');
  const clamp=(x,a,b)=>Math.min(b,Math.max(a,x));
  const copy=x=>JSON.parse(JSON.stringify(x));
  function hash(seed,i,k=0){
    let n=seed^Math.imul(i+1,0x9e3779b1)^Math.imul(k+5,0x846ca68b);
    n=Math.imul(n^n>>>16,0x7feb352d);
    n=Math.imul(n^n>>>15,0x846ca68b);
    return (n^n>>>16)>>>0;
  }
  function nearby(s,i){
    const list=[],w=s.w;
    if(i%w)list.push(i-1);
    if(i%w<w-1)list.push(i+1);
    if(i>=w)list.push(i-w);
    if(i+w<s.cells.length)list.push(i+w);
    return list;
  }
  // Local knowledge is distinct from the authoritative simulation. Record
  // loss of sight at the simulation event, never at a render or wall clock.
  function observe(s){
    const n=s.cells.length;
    if(s.recon?.player!==s.player||!Array.isArray(s.recon.cells)||s.recon.cells.length!==n){
      s.recon={player:s.player,cells:Array(n).fill(null),revision:0};
    }
    const memory=s.recon.cells,lit=new Uint8Array(n);
    function reveal(id){
      lit[id]=1;
      for(const i of nearby(s,id))lit[i]=1;
    }
    for(const c of s.cells)if(c.owner===s.player)reveal(c.id);
    for(const j of s.jobs)if(j.a===s.player&&j.type==='move')reveal(j.from);
    if(s.front?.attacker===s.player)reveal(s.front.to);
    let changed=false;
    for(let i=0;i<n;i++){
      const old=memory[i];
      if(!lit[i]){
        if(old?.sight==='live'){
          // A defeated garrison reports the loss, even when no neighbour
          // remains to provide a continuous view of the captured district.
          if(old.owner===s.player){
            old.owner=s.cells[i].owner;old.ownerName=s.factions[old.owner]?.name||'';
            old.n=s.cells[i].n;
          }
          old.sight='memory';old.seenAt=s.time;changed=true;
        }
        continue;
      }
      const c=s.cells[i],ownerName=s.factions[c.owner]?.name||'';
      if(old?.sight==='live'&&old.owner===c.owner&&old.n===c.n&&old.cap===c.cap&&
        old.road===c.road&&old.level===c.level&&old.b===c.b&&old.richness===c.richness&&
        old.name===c.name&&old.ownerName===ownerName)continue;
      memory[i]={id:i,sight:'live',name:c.name,b:c.b,richness:c.richness,owner:c.owner,
        ownerName,n:c.n,cap:c.cap,road:c.road,level:c.level};
      changed=true;
    }
    if(changed)s.recon.revision++;
    return memory;
  }
  // Both map renderers get this projection. No live world references, jobs,
  // diplomacy, dynamic labels or names on unexplored tiles.
  function view(s){
    const cells=observe(s).map((c,id)=>c?{...c}:{id,sight:'unknown'});
    return {w:s.w,h:s.h,cells};
  }
  function note(s,text,at=-1){
    if(at>=0&&s.recon?.cells[at]?.sight!=='live')return;
    s.logs.unshift({t:s.time,text,at});
    if(s.logs.length>36)s.logs.pop();
  }
  function add(s,p,name,city,joint=false){
    const id=s.factions.length,r=s.cells[city];
    const f={id,name,city,joint,grain:260,metal:110,rations:0,score:0,done:0,project:false,trade:false,
      active:true,policy:hash(s.alignment,id)%3,history:0};
    s.factions.push(f);
    r.owner=id;r.cap=true;r.n=p;
    return f;
  }
  function issue(s){
    const spots=s.cells.filter(c=>!c.cap);
    const candidates=spots.length?spots:s.cells;
    const old=s.topic;
    let i=hash(s.seed,s.round,77)%candidates.length;
    if(candidates[i].id===old)i=(i+1)%candidates.length;
    s.topic=candidates[i].id;
    s.held={};
    s.agenda=news[Math.floor(s.time/day)%7];
  }
  function create(o={}){
    const size=sizes.includes(+o.size)?+o.size:36,w=size===6?3:Math.sqrt(size),h=size/w;
    const seed=(o.seed??2718)>>>0,alignment=(o.alignment??seed)>>>0;
    const count=clamp(Math.floor(+o.count|| (size===6?3:6)),2,size===6?4:size-1);
    const player=clamp(+o.player|0,0,Math.min(count,4)-1);
    const s={version:1,time:0,seed,alignment,w,h,era:o.era==='industry'?'industry':'kingdom',
      player,round:0,biome:biomes[+o.biome]?+o.biome:-1,history:[],factions:[],cells:[],treaties:[],
      jobs:[],logs:[],pending:[],serial:0,paused:false,delegation:null,front:null};
    const off=(w-6)/2,core=(x,y)=>(off+y)*w+x+off;
    const prefix='碧桂安苍鹿丰云青松星石霜丹黄银铜海静白月枫赤紫明';
    const suffix='溪浦峡冈庄砦岭山邑城关港湾滩谷洲津林村湖泉渠河原';
    for(let i=0;i<size;i++){
      const x=i%w,y=Math.floor(i/w),cx=x-off,cy=y-off;
      const story=w>=6&&cx>=0&&cx<=5&&cy>=0&&cy<=5;
      const name=story?traditional[cx+cy*6]:prefix[x]+suffix[y];
      const band=hash(seed,Math.floor(x/2)+Math.floor(y/2)*w,4)%6;
      const b=s.biome>=0&&hash(seed,i,6)%4?s.biome:band;
      const richness=hash(seed,i,11)%3+1;
      s.cells.push({id:i,name,b,richness,owner:-1,n:hash(seed,i,31)%3+1,cap:false,road:0,level:0});
    }
    const seats=w===3?[3,2,5,0]:[core(0,5),core(5,0),core(5,5),core(0,0),core(3,3),core(2,0)];
    const spare=s.cells.filter(r=>!seats.includes(r.id)).sort((a,b)=>hash(alignment,a.id)-hash(alignment,b.id)).map(r=>r.id);
    const custom=alignment!==seed;
    if(custom){
      for(let i=seats.length-1;i>=1;i--){
        const j=hash(alignment,i,1)%(i+1);
        [seats[j],seats[i]]=[seats[i],seats[j]];
      }
    }
    for(let j=0;j<count;j++){
      const site=seats[j]??spare[j-seats.length];
      add(s,j<4?8:5,homes[j]||s.cells[site].name+'社',site,j===4||j===5);
    }
    issue(s);
    observe(s);
    note(s,'旧约重启，议会已标出本时段目标');
    return s;
  }
  const has=(s,a,b,type)=>s.treaties.some(t=>t.type===type&&t.until>s.time&&
    ((t.a===a&&t.b===b)||(t.a===b&&t.b===a)));
  const locked=(s,i)=>!!s.front&&s.front.to===i;
  const maps=['river','plateau','oasis','islands','forest','bay'];
  const frontMap=r=>r.name==='双河谷'?'valley':r.name==='北隘'?'ridge':maps[r.b];
  function frontError(s,from,to,n){
    if(s.front)return '已有前线正在接管，请先完成该场';
    if(s.paused)return '请先继续全境计时，再接管前线';
    if(!Number.isInteger(from)||!Number.isInteger(to))return '地区编号无效';
    const a=s.cells[from],b=s.cells[to];
    if(!a||!b||a.owner!==s.player||b.owner===s.player)return '请从我方地区前往其他地区';
    if(!nearby(s,from).includes(to))return '只能从与目标接壤的地区出发';
    if(b.cap)return '首府受旧约保护';
    if(has(s,s.player,b.owner,'peace'))return '停战生效中，暂不可接管';
    if(!b.n)return '此地暂无驻军，可直接调动队伍';
    if(!Number.isSafeInteger(n)||n<1||n>=a.n)return '至少投入一队，出发地须留守一队';
    return '';
  }
  // A front owns its participating squads until its token settles. The map
  // retains only the local reserve and any construction not yet completed.
  function startFront(s,from,to,n){
    const err=frontError(s,from,to,n);
    if(err)return err;
    const a=s.cells[from],r=s.cells[to],attacker=s.player,defender=r.owner;
    const defense=r.n,revision=++s.serial;
    const token=['front',s.seed,s.alignment,s.w,s.era,s.time,revision,attacker,defender,from,to].join('.');
    const works=s.jobs.filter(j=>j.to===to&&j.type!=='move');
    s.jobs=s.jobs.filter(j=>j.to!==to||j.type==='move');
    s.front={token,revision,started:s.time,from,to,region:r.name,biome:r.b,map:frontMap(r),
      attacker,defender,attack:n,defense,era:s.era,seed:hash(s.seed,to,revision)||1,
      factions:[s.factions[attacker].name,s.factions[defender]?.name||'地方守备'],works,resume:null};
    a.n-=n;r.n-=defense;
    observe(s);
    note(s,r.name+'接管 · '+n+' 队从'+a.name+'出发',to);
    return '';
  }
  function resolveFront(s,result){
    const f=s.front;
    if(!f||!result||result.token!==f.token)return '这场前线已结算或口令不符';
    const {winner,remaining}=result;
    if(![-1,0,1].includes(winner)||!Array.isArray(remaining)||remaining.length!==2||
      !Number.isInteger(remaining[0])||!Number.isInteger(remaining[1])||
      remaining[0]<0||remaining[0]>f.attack||remaining[1]<0||remaining[1]>f.defense)
      return '前线结果无效，请核对投入及剩余队数';
    const r=s.cells[f.to],source=s.cells[f.from],a=s.factions[f.attacker];
    if(r.owner!==f.defender||!a?.active)return '地区归属与接管记录不符';
    const [attack,defense]=remaining,claim=winner===0&&attack>0;
    const retreat=source.owner===f.attacker?source:s.cells[a.city];
    const reserve=r.n;
    if(claim){
      r.owner=f.attacker;r.n=attack;
      const guard=s.factions[f.defender];
      if(guard)s.cells[guard.city].n+=reserve+defense;
      else{
        // Independent garrisons regroup locally. Keep a count even if the last
        // neutral region was just lost instead of creating a new party.
        const host=nearby(s,f.to).map(i=>s.cells[i]).find(c=>c.owner===-1)||
          s.cells.find(c=>c.owner===-1);
        if(host)host.n+=reserve+defense;
        else s.displaced=(s.displaced||0)+reserve+defense;
      }
    }else{
      retreat.n+=attack;
      r.n+=defense;
      if(!r.n)r.owner=-1;
      if(r.owner===f.defender)for(const job of f.works){
        job.due+=s.time-f.started;
        enqueue(s,job);
      }
    }
    const summary=claim?'转归'+a.name:!r.n?'守备撤空':winner===-1?'双方撤回':'守方留驻';
    s.lastFront={token:f.token,from:f.from,to:f.to,winner,claim,remaining:[attack,defense],
      losses:[f.attack-attack,f.defense-defense],retreat:claim?null:retreat.id,time:s.time};
    s.front=null;
    note(s,r.name+' · '+summary+'，我方余 '+attack+' 队，守方余 '+defense+' 队',f.to);
    observe(s);
    return '';
  }
  function pact(s,a,b,type,hours){
    const left=s.factions[a],right=s.factions[b];
    if(!left?.active||!right?.active||a===b||!['pass','trade','peace'].includes(type)||![2,6,12].includes(hours))return '条约对象或期限无效';
    if(has(s,a,b,type))return '该协议仍在有效期内';
    if(type==='peace'&&s.front&&[a,b].includes(s.front.attacker)&&[a,b].includes(s.front.defender))
      return '请先完成接管中的前线，再签停战约';
    const cost=type==='trade'?40:hours*3;
    if(left.grain<cost)return '物资不足';
    if(type==='trade'&&right.metal<18)return '对方金属库存不足';
    left.grain-=cost;
    if(type==='trade')right.metal-=18;
    else right.grain+=cost;
    s.treaties.push({a,b,type,until:s.time+hours*hour});
    if(a===s.player||b===s.player)note(s,left.name+'与'+right.name+'签订'+hours+'小时'+({pass:'通行',trade:'贸易',peace:'停战'})[type]+'约');
    return '';
  }
  function expire(s){
    s.treaties=s.treaties.filter(t=>{
      if(t.until>s.time)return true;
      const a=s.factions[t.a],b=s.factions[t.b];
      if(t.type==='trade'){
        a.metal+=18;b.grain+=40;
        for(const f of [a,b]){f.done++;f.trade=true;}
      }
      if([t.a,t.b].includes(s.player))note(s,a.name+'与'+b.name+(t.type==='trade'?'完成交货':'合约到期'));
      return false;
    });
  }
  // 每区都有公共路。沿已建工程和签约伙伴的领地可走捷径，钟楼旧路对所有人开放。
  function leg(s,a,r){
    if(r.sight==='unknown')return 150;
    let seconds=[128,164,115,174,152,142][r.b];
    if(r.road)seconds*=s.era==='industry'?.45:.68;
    if(r.owner>=0&&has(s,a,r.owner,'pass'))seconds*=.7;
    return Math.round(seconds);
  }
  function road(s,a,from,to){
    if(!s.cells[from]||!s.cells[to]||from===to)return null;
    // Path and ETA must not become an oracle for roads, borders or terrain.
    // Travel costs are settled one leg at a time, in sight of the column.
    const terrain=a===s.player?view(s).cells:s.cells;
    const n=s.cells.length,dist=new Float64Array(n).fill(Infinity),prev=new Int16Array(n);
    const seen=new Uint8Array(n),open=[from];
    function offer(i,cost,parent){
      if(cost>=dist[i])return;
      if(!isFinite(dist[i]))open.push(i);
      dist[i]=cost;prev[i]=parent;
    }
    dist[from]=0;
    while(open.length){
      let n=0;
      for(let j=1;j<open.length;j++)if(dist[open[j]]<dist[open[n]])n=j;
      const i=open.splice(n,1)[0];
      if(i===to)break;
      seen[i]=1;
      for(const k of nearby(s,i))if(!seen[k])offer(k,dist[i]+leg(s,a,terrain[k]),i);
    }
    const route=[];
    for(let k=to;k!==from;k=prev[k])route.push(k);
    return {route:route.reverse(),seconds:dist[to],estimate:a===s.player&&route.some(i=>terrain[i].sight!=='live')};
  }
  function enqueue(s,job){
    job.id=++s.serial;
    let p=s.jobs.length;
    while(p&&s.jobs[p-1].due>job.due)p--;
    s.jobs.splice(p,0,job);
  }
  function march(s,a,from,to,n,explore=false){
    const origin=s.cells[from],target=s.cells[to];
    if(!origin||origin.owner!==a||!target||to===from)return '请选择己方出发地与另一目的地';
    if(locked(s,from)||locked(s,to))return '前线接管中，暂不可调动此地驻军';
    if(!Number.isSafeInteger(n)||n<=0||n>=origin.n)return '出发地至少留守一队';
    // User input cannot use hidden capitals / treaties as a free probe.
    // The direct simulation order retains its normal destination checks.
    const blind=explore&&a===s.player&&observe(s)[to]?.sight!=='live';
    if(!blind&&target.owner!==a&&target.cap)return '首府受旧约保护';
    if(!blind&&target.owner!==a&&has(s,a,target.owner,'peace'))return '双方仍处于停战期';
    const plan=road(s,a,from,to);
    if(!plan)return '公共路不通';
    origin.n-=n;
    enqueue(s,{type:'move',a,from,to,n,route:plan.route,due:s.time+leg(s,a,s.cells[plan.route[0]])});
    if(a===s.player)observe(s);
    return '';
  }
  const costs={road:[60,20,60],mine:[80,30,90],raise:[30,5,45],project:[60,15,120]};
  // Keep the save unit unchanged: 25 standard squads consume one supply
  // every five minutes. A live front can accrue exact quarter-squad shares.
  const serving=25,standardRation=4,reinforcements=2;
  function strength(s){
    const totals=s.factions.map(()=>({stationed:0,travel:0,front:0,frontWeight:0}));
    for(const r of s.cells)if(r.owner>=0)totals[r.owner].stationed+=r.n;
    for(const j of s.jobs)if(j.type==='move')totals[j.a].travel+=j.n;
    const f=s.front;
    if(f){
      const battle=f.resume?.state,sides=[totals[f.attacker],totals[f.defender]];
      if(f.token&&battle?.lease?.token===f.token&&Array.isArray(battle.units)){
        // A leased battle skips local upkeep. Charge its survivors here once.
        const ration=typeof FordEconomy!=='undefined'&&FordEconomy.ration;
        for(const u of battle.units){
          if(!(u.hp>0)||(u.side!==0&&u.side!==1))continue;
          const c=sides[u.side]; // Neutral guards have no faction ledger.
          if(!c)continue;
          c.front++;
          c.frontWeight+=ration&&u.kind?ration(battle,u)/standardRation:1;
        }
      }else{
        sides[0].front=sides[0].frontWeight=f.attack;
        if(sides[1])sides[1].front=sides[1].frontWeight=f.defense;
      }
    }
    return totals;
  }
  function supply(s,a=s.player,counts=strength(s)){
    const c=counts[a],total=c.stationed+c.travel+c.front;
    const weight=c.stationed+c.travel+c.frontWeight;
    const prior=s.factions[a].rations||0,accrued=prior+weight;
    return {...c,total,weight,accrued,arrears:Math.floor(prior/serving),due:Math.floor(accrued/serving)};
  }
  function build(s,a,to,type){
    const r=s.cells[to],f=s.factions[a],price=costs[type];
    if(!f?.active||r?.owner!==a||!Array.isArray(price))return '请选本方地区';
    if(locked(s,to))return '接管期间暂停当地工程';
    if(s.jobs.some(j=>j.to===to&&j.type!=='move'))return '此地已有工程或征募项目';
    if(type==='road'&&r.road||type==='mine'&&r.level>=2)return '已升至最高级';
    if(type==='project'&&f.project)return '本时段已出资共建';
    if(type==='raise'&&(f.rations||0)>=serving)return '军粮未结清，暂缓征募';
    if(f.grain<price[0]||f.metal<price[1])return '库存不足，稍后再试';
    f.grain-=price[0];f.metal-=price[1];
    enqueue(s,{type,a,to,due:s.time+price[2]});
    return '';
  }
  function finish(s,j){
    const f=s.factions[j.a],r=s.cells[j.to],player=s.player;
    if(j.type!=='move'){
      if(r.owner!==j.a){
        if(j.a===player)note(s,r.name+'易主，工程中止',j.to);
        return;
      }
      if(j.type==='road')r.road=1;
      if(j.type==='mine')r.level++;
      if(j.type==='raise')r.n+=reinforcements;
      if(j.type==='project')f.project=true;
      if(j.a===player)note(s,r.name+({mine:'采集升级',road:'新路通行',raise:'两队报到',project:'完成共建'})[j.type],r.id);
      return;
    }
    j.from=j.route.shift();
    if(j.route.length){
      j.due=s.time+leg(s,j.a,s.cells[j.route[0]]);
      enqueue(s,j);return;
    }
    if(locked(s,r.id)){
      s.cells[f.city].n+=j.n;
      if(j.a===player)note(s,r.name+'接管中，在途队伍已改回首府',f.city);
      return;
    }
    if(r.owner===j.a)r.n+=j.n;
    else if(r.cap||has(s,j.a,r.owner,'peace')){
      s.cells[f.city].n+=j.n;
      if(j.a===player)note(s,'受条约保护，队伍已返回',r.id);
      return;
    }else{
      const old=r.owner;
      if(j.n>r.n){r.owner=j.a;r.n=j.n-r.n;}
      else r.n=Math.max(1,r.n-j.n);
      if([j.a,old].includes(player)){
        note(s,r.name+(r.owner===old?'守方留驻':'改由'+f.name+'管理'),r.id);
      }
      return;
    }
    if(j.a===player)note(s,r.name+'收到增援',r.id);
  }

  function connected(s,f){
    const visited=new Set([f.city]);
    for(const i of visited)for(const j of nearby(s,i))if(s.cells[j].owner===f.id&&!locked(s,j))visited.add(j);
    return visited.size;
  }
  function rank(s){
    return s.factions.filter(f=>f.active&&!f.joint).map(f=>({id:f.id,name:f.name,score:f.score,
      connected:connected(s,f),done:f.done})).sort((a,b)=>b.score-a.score||b.connected-a.connected||b.done-a.done||a.id-b.id);
  }
  // 分家只转移已有资产。合并时已锁定的货单和在途队伍随继承者履约。
  function split(s,id){
    const r=s.cells[id],old=s.factions[r?.owner];
    if(!old||old.joint||r.cap||locked(s,id))return false;
    const f=add(s,r.n,r.name+'自由市',r.id);
    for(const k of ['grain','metal']){f[k]=Math.floor(old[k]/4);old[k]-=f[k];}
    for(const j of s.jobs)if(j.to===id&&j.type!=='move'&&j.a===old.id)j.a=f.id;
    note(s,f.name+'与'+old.name+'分治',id);
    observe(s);
    return true;
  }
  function merge(s,a,b){
    const f=s.factions[a],g=s.factions[b];
    if(!f?.active||!g?.active||f.joint||g.joint||a===b||b===s.player||b===s.front?.defender)return false;
    s.cells[g.city].cap=false;
    for(const r of s.cells)if(r.owner===b)r.owner=a;
    for(const j of s.jobs)if(j.a===b)j.a=a;
    for(const t of s.treaties){if(t.a===b)t.a=a;if(t.b===b)t.b=a;}
    for(const k of ['grain','metal']){f[k]+=g[k];g[k]=0;}
    f.rations=(f.rations||0)+(g.rations||0);g.rations=0;
    g.active=false;
    note(s,g.name+'并入'+f.name,g.city);
    observe(s);
    return true;
  }
  function politics(s){
    if(s.cells.length<=6)return;
    const epoch=Math.floor(s.time/day);
    const land=owned(s);
    const locals=s.factions.filter(f=>f.active&&f.id>=6&&land[f.id].length===1);
    if(locals.length&&epoch%2===0){
      const f=locals[hash(s.alignment,epoch)%locals.length];
      const owner=nearby(s,f.city).map(i=>s.cells[i].owner).find(id=>id>=0&&id!==s.player&&!s.factions[id].joint);
      if(owner!==undefined)merge(s,owner,f.id);
    }else{
      const towns=s.cells.filter(r=>r.owner>=0&&!r.cap&&r.owner!==s.player&&!r.road&&!locked(s,r.id)&&land[r.owner].length>4);
      if(towns.length)split(s,towns[hash(s.alignment,epoch)%towns.length].id);
    }
  }
  function settle(s){
    const most=Math.max(0,...Object.values(s.held));
    let earned=0;
    for(const f of s.factions)if(f.active){
      if(!f.joint){
        const points=Number(most>0&&s.held[f.id]===most)+Number(f.project)+Number(f.trade);
        f.score+=points;
        if(f.id===s.player)earned=points;
      }
      f.project=false;f.trade=false;
    }
    s.round++;
    note(s,'时段 '+s.round+' · 声望 +'+earned);
    if(s.time%week===0){
      const results=rank(s),first=results[0];
      const winners=results.filter(f=>f.score===first.score&&f.connected===first.connected&&f.done===first.done);
      for(const f of winners)s.factions[f.id].history++;
      const names=winners.map(f=>f.name).join('、');
      s.history.unshift({t:s.time,names,score:first.score,player:s.factions[s.player].score});
      note(s,'千川议会 · '+names+'执政');
      for(const f of s.factions){f.score=0;f.done=0;}
    }
    if(s.time%day===0)politics(s);
    issue(s);
  }
  function owned(s){
    const land=s.factions.map(()=>[]);
    for(const r of s.cells)if(r.owner>=0&&!locked(s,r.id))land[r.owner].push(r);
    return land;
  }
  function economy(s){
    for(const r of s.cells)if(r.owner>=0&&!locked(s,r.id)){
      const f=s.factions[r.owner];
      f.grain+=r.cap?18:2+r.level*2+r.richness;
      f.metal+=r.cap?8:1+r.level+r.richness;
    }
    const counts=strength(s);
    for(const f of s.factions)if(f.active){
      const cost=supply(s,f.id,counts),paid=Math.min(f.grain,cost.due);
      f.grain-=paid;
      f.rations=cost.accrued-paid*serving;
      if(f.id===s.player&&(cost.arrears>0)!==(f.rations>=serving)){
        note(s,cost.arrears?'军粮已结清，恢复征募':'物资不足，现有队伍保留，暂停新征募');
      }
    }
  }
  function strategy(s){
    const land=owned(s),counts=strength(s),turn=Math.floor(s.time/900);
    if(s.delegation&&s.delegation.until<=s.time){
      s.delegation=null;note(s,'委托期满，对外行动已停止');
    }
    for(const f of s.factions){
      if(!f.active)continue;
      const a=f.id,roll=hash(s.seed,turn,a),home=s.cells[f.city];
      if(a===s.player){
        const d=s.delegation;
        if(d&&f.grain>=d.reserve+30&&d.budget>=30){
          const r=s.cells[d.at];
          if(r.owner!==a){s.delegation=null;note(s,'委托地区已转手',r.id);continue;}
          const act=d.mode==='develop'?(r.level<2?'mine':'road'):d.mode==='project'?'project':'raise';
          const charge=costs[act][0];
          if(d.budget>=charge&&f.grain>=charge+d.reserve&&!build(s,a,r.id,act))d.budget-=charge;
        }
        continue;
      }
      const towns=land[a];
      if(!f.project&&(turn+f.id)%6===0)build(s,a,home.id,'project');
      if(!f.trade&&(turn+f.policy)%8===0){
        const others=s.factions.filter(g=>g.active&&g.id!==a&&g.id!==s.player);
        if(others.length)pact(s,a,others[roll%others.length].id,'trade',2);
      }
      if(f.joint)continue;
      // 只依据公开归属与自己的余队选邻区。偏好由人物性格与本时段目标共同决定。
      let best=null,min=Infinity;
      for(const origin of towns){
        if(origin.n<3)continue;
        for(const id of nearby(s,origin.id)){
          const target=s.cells[id];
          if(target.cap||locked(s,id)||target.owner===a||has(s,a,target.owner,'peace'))continue;
          const weight=hash(roll,id)%8-(id===s.topic?10:0)-(target.owner<0?5:0)
            -(f.policy===1?target.richness:0)-(f.policy===2&&target.road?4:0);
          if(weight<min){best=[origin,target];min=weight;}
        }
      }
      if(best){
        const [origin,target]=best;
        // Scale the reserve with the garrison instead of capping expeditions.
        march(s,a,origin.id,target.id,origin.n-Math.max(1,Math.floor(origin.n/4)));
      }
      const weak=towns[roll%towns.length];
      if(home.n<5)build(s,a,home.id,'raise');
      else if(weak.n<7)build(s,a,weak.id,'raise');
      else if(weak.level<2)build(s,a,weak.id,'mine');
      else if(!weak.road)build(s,a,weak.id,'road');
      else {
        // After development, keep a project and three supply payments in
        // reserve until the next decision. Surplus can always fund recruits.
        const troops=supply(s,a,counts);
        const supplyUntilNextTurn=(f.rations||0)+3*(troops.weight+reinforcements);
        const reserve=costs.project[0]+Math.floor(supplyUntilNextTurn/serving);
        if(f.grain>=reserve+costs.raise[0]&&f.metal>=costs.project[1]+costs.raise[1]){
          build(s,a,weak.id,'raise');
        }
      }
    }
  }
  // 每次只跳到最近的确定事件。先交付再结算，刚好到期的贸易计入结束的时段。
  function advance(s,seconds,boundary){
    if(s.paused||!Number.isSafeInteger(seconds)||seconds<=0)return;
    const until=s.time+seconds;
    while(s.time<until){
      let next=Math.min(until,s.jobs[0]?.due??Infinity,(Math.floor(s.time/300)+1)*300);
      if(s.time<90)next=Math.min(next,90);
      for(const t of s.treaties)next=Math.min(next,t.until);
      if(next<=s.time)throw Error('全境记录含过期事件');
      const manager=s.cells[s.topic].owner;
      if(manager>=0&&!s.factions[manager].joint&&!locked(s,s.topic))s.held[manager]=(s.held[manager]||0)+next-s.time;
      s.time=next;
      expire(s);
      while(s.jobs.length&&s.jobs[0].due<=next){
        const job=s.jobs.shift();
        finish(s,job);
        // Advancing several days in one call must still survey each stop,
        // including the last report before a unit exits a district.
        if(job.a===s.player||s.recon?.cells[job.to]?.sight==='live')observe(s);
      }
      if(!(next%300))economy(s);
      if(!(next%slot))settle(s);
      if(next===90||!(next%900)){strategy(s);observe(s);}
      if(!(next%day)&&boundary)boundary(s);
    }
  }
  function delegate(s,at,mode){
    if(!mode){s.delegation=null;return '';}
    if(s.cells[at]?.owner!==s.player||!['develop','project','defend'].includes(mode))return '请选择本方地区';
    s.delegation={mode,at,until:s.time+slot,budget:180,reserve:80};
    return '';
  }
  // 手动暂停时仅冻结意图。继续时按原顺序重验归属和预算，不先占库存。
  function submit(s,kind,args){
    if(!['build','march','pact','delegate'].includes(kind)||!Array.isArray(args))return '指令无效';
    if(s.paused){
      if(!s.pending)s.pending=[];
      if(s.pending.length>=12)return '待执行指令已满，请先撤回或继续';
      s.pending.push({kind,args:copy(args)});
      return '';
    }
    if(kind==='march')return march(s,s.player,args[0],args[1],args[2],true);
    return kind==='delegate'?delegate(s,...args):({build,pact})[kind](s,s.player,...args);
  }
  function pause(s,on){
    s.paused=!!on;
    if(s.paused)return 0;
    const commands=s.pending||[];
    s.pending=[];
    let failed=0;
    for(const j of commands){
      const err=submit(s,j.kind,j.args);
      if(err){failed++;note(s,'指令未执行 · '+err);}
    }
    return failed;
  }
  // 三份轮换自动档、五份手动档、七个日界档。临时键写入后按校验和复读。
  const key='zhulu.realm.v1.';
  function checksum(data){
    let h=2166136261;
    for(let i=0;i<data.length;i++)h=Math.imul(h^data.charCodeAt(i),16777619);
    return h>>>0;
  }
  function load(storage,id){
    try{
      const raw=storage.getItem(key+id);
      if(!raw)return null;
      const i=raw.indexOf('|'),data=raw.slice(i+1);
      if(String(checksum(data))!==raw.slice(0,i))return null;
      const frame=JSON.parse(data);
      if(frame.s.version!==1||!sizes.includes(frame.s.cells.length)||!Number.isFinite(frame.wall))return null;
      // Version 1 saves predate exploration. Never infer the whole map or
      // expose their remote political logs when restoring local knowledge.
      const prior=frame.s.recon?.player===frame.s.player&&frame.s.recon?.cells?.length===frame.s.cells.length;
      const known=observe(frame.s);
      if(!prior)frame.s.logs=frame.s.logs.filter(l=>l.at<0||known[l.at]?.sight==='live');
      return frame;
    }catch{return null;}
  }
  function save(storage,s,id='auto',now=Date.now()){
    const temp=key+'incoming';
    try{
      const auto=id==='auto';
      observe(s);
      const no=auto?(Number(storage.getItem(key+'seq'))||0)+1:0;
      const data=JSON.stringify({wall:now,no,s}),raw=checksum(data)+'|'+data;
      storage.setItem(temp,raw);
      if(!load(storage,'incoming'))throw Error('校验失败');
      storage.setItem(key+(auto?'auto'+no%3:id),raw);
      if(auto)storage.setItem(key+'seq',String(no));
      storage.removeItem(temp);
      return true;
    }catch{
      try{storage.removeItem(temp);}catch{}
      return false;
    }
  }
  function latest(storage){
    return [0,1,2].map(i=>load(storage,'auto'+i)).filter(Boolean).sort((a,b)=>b.no-a.no)[0]||null;
  }
  function resume(frame,now,manual=false,boundary){
    const s=copy(frame.s),elapsed=Math.floor((now-frame.wall)/1000);
    observe(s);
    if(manual||elapsed<0)s.paused=true;
    else if(!s.paused)advance(s,elapsed,boundary);
    return s;
  }
  return {sizes,homes,biomes,goods,costs,create,nearby,view,supply,advance,has,pact,march,build,road,
    connected,rank,delegate,split,merge,load,save,latest,resume,submit,pause,frontMap,frontError,startFront,resolveFront};
})();
