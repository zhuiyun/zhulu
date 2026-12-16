// 双河谷 · 北为 y=0。规则、镜头、寻路共用同一张格网，地表以整数为格心。
const FordMap = (() => {
  'use strict';
  const W=85,H=51,N=W*H,LOW_TIDE=3600,EPS=1e-8;
  const valid=p=>p&&Number.isFinite(p.x)&&Number.isFinite(p.y)&&p.x>=0&&p.y>=0&&p.x<W-1+EPS&&p.y<H-1+EPS;
  // Mirrored spawns often lie exactly between cells (13.5 / 70.5). Resolve the
  // boundary toward the central axis on both banks, including tiny FP drift.
  const column=x=>x<=42?Math.floor(x+.5+EPS):84-Math.floor(84-x+.5+EPS);
  const row=y=>Math.floor(y+.5+EPS);
  const index=(x,y)=>row(y)*W+column(x);
  const mirror=i=>i+84-2*(i%W);
  const point=i=>({x:i%W,y:Math.floor(i/W)});
  const pos=p=>({x:p.x,y:p.y});
  const dist=(a,b)=>Math.hypot(a.x-b.x,a.y-b.y);
  const rows=[7,25,43];

  const names={valley:'双河谷',ridge:'赤岩盆地',river:'河网平原',plateau:'断岭台地',oasis:'草海绿洲',
    islands:'湖心群岛',forest:'林海峡谷',bay:'内湾列港'};
  const levels=[[],[]],elev=new Float32Array(N),bridgeId=new Uint8Array(N);
  const corners=[new Float32Array((W+1)*(H+1)),new Float32Array((W+1)*(H+1))];
  let era,signature,bend=1.7,shift=0;
  // 弯道在桥头汇回固定轴线。两岸镜像，桥面优先于河床。
  function center(y,side=0){
    const offset=Math.sin((y-7)*Math.PI/18)*(bend+.4*Math.cos(y*.69+shift))+.42*Math.sin((y-7)*Math.PI/6);
    return side?57-offset:27+offset;
  }
  // 每种地貌先保留六座桥、三条横路、中洲纵路及两岸建设区，再按种子放置地貌。
  function configure(id='valley',seed=0,period='kingdom'){
    if(!Object.prototype.hasOwnProperty.call(names,id))id='valley';
    const fixed=id==='valley'||id==='ridge',rock=id==='ridge'||id==='plateau';
    let rng=fixed?0:Number(seed)>>>0;
    const key=id+'/'+rng+'/'+period;
    if(key===signature)return;
    signature=key;era=period;
    routes.clear();weights.clear();elev.fill(0);bridgeId.fill(0);
    const random=()=>((rng=(Math.imul(rng,1664525)+1013904223)>>>0)/4294967296);
    shift=fixed?0:random()*6;
    bend=fixed?1.7:1+random()*1.35;
    const dx=fixed?0:random()*4-2,dy=fixed?0:random()*4-2;
    for(let i=0;i<N;i++){
      const {x,y}=point(i),u=Math.min(x,84-x);
      const cross=rows.findIndex(v=>Math.abs(y-v)<=1);
      const gap=Math.abs(u-center(y));
      let width=3;
      if(cross<0){
        if(id==='islands')width+=2.6+1.6*Math.sin(y*.46+shift);
        if(id==='bay')width+=Math.max(0,y-20)*.19;
        if(id==='oasis')width=1.2+1.1*Math.cos(y*.35+shift)**2;
        if(id==='plateau'||id==='ridge')width+=1.5*Math.sin(y*.47+shift);
      }
      const channel=gap<width&&u>17&&u<41;
      const ramp=cross>=0&&Math.abs(u-27)<=4;
      const shoal=channel&&Math.abs(y-35-.45*(u-27))<2;
      const hill=Math.max(0,1-((u-35-dx)/6)**2-((y-16-dy)/7)**2,
                          1-((u-20+dx*.5)/3)**2-((y-38-dy)/6)**2);
      const patch=Math.sin(.6*u+shift)+Math.sin(.56*y+dx)+.5*Math.cos((y+u)*.95+dy);
      let type='plain';
      if(ramp){
        type='bridge';
        bridgeId[i]=1+cross+(x>42?3:0);
        elev[i]=Math.abs(u-27)===4?.19:.38;
      }else if(channel){
        type=rock?'cliff':'water';
        elev[i]=rock?3.5+.64*patch:-.42;
      }else if((cross>=0&&u>=6)||(u>=41&&y>=7&&y<=43)){
        type='road';
      }else if(u>=18){
        if(hill>0){
          type='slope';
          elev[i]=2.4*hill*hill;
        }else if(id==='oasis'&&patch>1.15){
          type='slope';elev[i]=.5*patch;
        }else if(id==='forest'&&patch>-.35 || id!=='oasis'&&(
              (u-20)**2+(y-13-dy)**2*.8<9 || (u-36-dx)**2+(y-32)**2*.6<18 ||
              (u-41)**2+(y-20+dx)**2<11)){
          type='forest';
        }else if(y>=30&&y<=40&&gap<=width+2.5 || id==='river'&&patch>.98){
          type='mud';
        }
      }
      levels[0][i]=type;
      levels[1][i]=shoal?'ford':type;
    }
    // 与 fordScene 的四片三角面共享格心和角点，脚底跨格时连续贴地。
    for(let layer=0;layer<2;layer++){
      const at=(x,y)=>altitude(index(Math.max(0,Math.min(W-1,x)),Math.max(0,Math.min(H-1,y))),layer);
      for(let y=0;y<=H;y++)for(let x=0;x<=W;x++){
        corners[layer][y*(W+1)+x]=(at(x,y)+at(x-1,y)+at(x,y-1)+at(x-1,y-1))*.25;
      }
    }
  }
  const phase=tick=>tick>=LOW_TIDE&&era!=='industry'?1:0;
  const terrain=(x,y,tick)=>valid({x,y})?levels[phase(tick)][index(x,y)]:'water';
  const altitude=(i,layer)=>levels[layer][i]==='ford'?-.17:elev[i];
  function height(x,y,tick){
    if(!valid({x,y}))return -.42;
    const layer=phase(tick),a=column(x),b=row(y),h=altitude(b*W+a,layer);
    const dx=x-a,dy=y-b,ax=Math.abs(dx),ay=Math.abs(dy);
    if(!ax&&!ay)return h;
    const v=corners[layer],c=b*(W+1)+a;
    if(ax>=ay){
      const k=c+(dx>0?1:0);
      return h*(1-2*ax)+v[k]*(ax-dy)+v[k+W+1]*(ax+dy);
    }
    const k=c+(dy>0?W+1:0);
    return h*(1-2*ay)+v[k]*(ay-dx)+v[k+1]*(ay+dx);
  }
  const speeds={guard:1,bow:.95,scout:1.5,builder:1,cavalry:1.4,cart:.8};
  const terrainSpeed={plain:[1,1,1],road:[1,1,1],bridge:[1,1,1],water:[0,0,0],cliff:[0,0,0],
    slope:[.90,.80,.65],forest:[.85,.70,.55],mud:[.80,.65,.50],ford:[.75,.60,0]};
  function speed(kind,surface){
    const mode=kind==='cart'?2:kind==='cavalry'?1:0;
    return (speeds[kind]||1)*(terrainSpeed[surface]?.[mode]||0);
  }
  const canWalk=(x,y,kind,tick)=>speed(kind,terrain(x,y,tick))>0;
  const role=u=>u.role||u.kind;
  function marchingSpeed(u,tick){
    const kind=u.marchKind||role(u),surface=terrain(u.x,u.y,tick);
    let pace=speed(kind,surface);
    if(!pace)return 0;
    if(u.guided)pace+=(speed(kind,'plain')-pace)*Math.min(1,u.guided);
    if(u.kind==='palace')pace*=.9;
    if(u.kind==='wind'&&era!=='industry'){
      pace*=.85;
      if(surface==='road'||surface==='plain')pace*=1.2;
    }
    const sprint=era!=='industry'&&kind==='scout'&&u.kind==='scout'&&tick-u.lastContact>=50;
    return sprint||tick<u.boostUntil?pace*1.15:pace;
  }

  // 此函数只判断地形遮挡，调用者处理视距、所属与战场迷雾。
  function visible(a,b,tick){
    if(!valid(a)||!valid(b))return false;
    const n=Math.ceil(dist(a,b)*2),low=height(a.x,a.y,tick)+1.5,high=height(b.x,b.y,tick)+1.5;
    let last=-1,trees=0;
    for(let j=1;j<n;j++){
      const f=j/n,x=a.x+(b.x-a.x)*f,y=a.y+(b.y-a.y)*f,i=index(x,y);
      if(height(x,y,tick)>low+(high-low)*f)return false;
      if(i===last)continue;
      last=i;
      trees=levels[phase(tick)][i]==='forest'?trees+1:0;
      if(trees>2)return false;
    }
    return true;
  }

  // A* 的工作区按调用清空。图边耗时取两端半格各自的耗时，对角不可穿水角。
  const cost=new Float64Array(N),rank=new Float64Array(N),prev=new Int16Array(N);
  const heap=new Int16Array(N+1),slot=new Int16Array(N);
  let count=0;
  const earlier=(a,b)=>rank[a]<rank[b]||rank[a]===rank[b]&&a<b;
  function put(i){
    let n=slot[i]||++count;
    while(n>1&&earlier(i,heap[n>>1])){
      heap[n]=heap[n>>1];
      slot[heap[n]]=n;
      n>>=1;
    }
    heap[n]=i;slot[i]=n;
  }
  function pull(){
    const top=heap[1],tail=heap[count--];
    slot[top]=-1;
    if(count){
      let n=1;
      while(n*2<=count){
        let k=n*2;
        if(k<count&&earlier(heap[k+1],heap[k]))k++;
        if(!earlier(heap[k],tail))break;
        heap[n]=heap[k];slot[heap[n]]=n;n=k;
      }
      heap[n]=tail;slot[tail]=n;
    }
    return top;
  }
  const weights=new Map();
  function graph(kind,tick){
    const layer=phase(tick);
    const mode=kind==='cart'?'cart':kind==='cavalry'?'cavalry':'guard';
    const key=mode+layer;
    if(!weights.has(key))weights.set(key,Float64Array.from(levels[layer],v=>speeds[mode]/speed(mode,v)));
    return weights.get(key);
  }
  // 只缓存不可变的格心路线。连续点两端留在各自所在格内，避免贴岸斜切。
  const routes=new Map();
  function cells(start,end,kind,tick){
    const weight=graph(kind,tick);
    const key=(kind==='cart'?'c':kind==='cavalry'?'h':'f')+phase(tick)+'/'+start+'/'+end;
    if(routes.has(key))return routes.get(key);
    cost.fill(Infinity);slot.fill(0);count=0;
    const goal=point(end);
    cost[start]=0;rank[start]=0;put(start);
    while(count){
      const i=pull();
      if(i===end){
        const result=[end];
        let dir=0;
        for(let at=end;at!==start;at=prev[at]){
          const d=at-prev[at];
          if(dir&&dir!==d)result.push(at);
          dir=d;
        }
        result.reverse();
        if(routes.size>=512)routes.delete(routes.keys().next().value);
        routes.set(key,result);
        return result;
      }
      const x=i%W,y=Math.floor(i/W);
      for(let dy=-1;dy<=1;dy++)for(let dx=-1;dx<=1;dx++){
        const xx=x+dx,yy=y+dy,j=i+dx+dy*W;
        if(xx<0||xx>=W||yy<0||yy>=H||slot[j]<0||!isFinite(weight[j]))continue;
        if(dy&&bridgeId[i]!==bridgeId[j])continue; // 禁止从桥侧穿过栏杆。
        if(dx&&dy&&(!isFinite(weight[i+dx])||!isFinite(weight[i+dy*W])))continue;
        const total=cost[i]+(weight[i]+weight[j])*(dx&&dy?Math.SQRT1_2:.5);
        if(total>=cost[j])continue;
        const ax=Math.abs(goal.x-xx),ay=Math.abs(goal.y-yy);
        cost[j]=total;prev[j]=i;
        rank[j]=total+Math.max(ax,ay)+.41421356237*Math.min(ax,ay);
        put(j);
      }
    }
    return null;
  }
  function path(from,to,kind,tick){
    if(!valid(from)||!valid(to)||!canWalk(from.x,from.y,kind,tick)||!canWalk(to.x,to.y,kind,tick))return null;
    const start=index(from.x,from.y),end=index(to.x,to.y);
    if(start===end)return dist(from,to)<EPS?[]:[pos(to)];
    // Both banks are generated from the same half-grid. Orient equal-cost
    // choices toward the origin bank so tie-breaking by index also mirrors.
    const flip=start%W>42||start%W===42&&end%W>42;
    const raw=flip?cells(mirror(start),mirror(end),kind,tick):cells(start,end,kind,tick);
    if(!raw)return null;
    const list=raw.map(i=>point(flip?mirror(i):i));
    if(dist(from,point(start))>EPS)list.unshift(point(start));
    if(dist(to,point(end))>EPS)list.push(pos(to));
    return list;
  }
  function eta(from,route,kind,tick){
    if(!route||!valid(from))return Infinity;
    let seconds=0;
    for(const target of route){
      if(!valid(target))return Infinity;
      const length=dist(from,target);
      const n=Math.max(1,2*Math.round(Math.max(Math.abs(target.x-from.x),Math.abs(target.y-from.y))));
      for(let j=0;j<n;j++){
        const f=(j+.5)/n,x=from.x+(target.x-from.x)*f,y=from.y+(target.y-from.y)*f;
        seconds+=length/n/speed(kind,terrain(x,y,tick));
      }
      from=target;
    }
    return seconds;
  }

  // 目标点及其近邻分配给具体编号，编队变更不会改变已下达的指令。
  const offsets=[{x:0,y:0}];
  for(let ring=1;ring<=3;ring++){
    for(let j=0;j<6*ring;j++){
      const angle=j*Math.PI/(3*ring);
      offsets.push({x:Math.sin(angle)*ring*1.35,y:Math.cos(angle)*ring*1.35});
    }
  }
  function party(state,ids){
    const set=new Set(ids);
    return state.units.filter(u=>u.hp>0&&set.has(u.id)).sort((a,b)=>a.id-b.id);
  }
  function stop(state,ids){
    for(const u of party(state,ids)){
      u.route=[];u.patrol=null;u.waypoints=null;u.waiting='';u.arrival=null;
      u.patrolIndex=0;u.patrolDir=1;u.marchKind=role(u);
    }
  }
  // 按战术职责分层：前排近战/斥候 -> 机动骑兵 -> 远程弓手 -> 后排支援/攻城。
  // 同梯队保持 id 顺序，确保换边与双端重放完全确定。
  function tacticalTier(u){
    const r=role(u);
    if(r==='guard'||r==='scout')return 0;
    if(r==='cavalry')return 1;
    if(r==='bow')return 2;
    return 3;
  }
  // A fixed shape is a set of destinations, never an override of the route or
  // bridge queue. Resolve every waypoint independently so a narrow intermediate
  // crossing can fold the formation without losing its final deployment.
  function deployment(state,members,points,kind,formation,line=null){
    const n=members.length,side=members[0].side,dir=side===1?-1:1;
    const origin={x:0,y:0},reserved=[];
    for(const u of members){origin.x+=u.x/n;origin.y+=u.y/n}
    // Do not expose unseen enemies through a displaced slot. Only reserve the
    // known resting positions of our other squads and our own building plots.
    for(const u of state.units){
      if(u.side!==side||u.hp<=0||members.includes(u))continue;
      const target=u.waypoints?.[u.waypoints.length-1];
      if(target||!u.route?.length)reserved.push(target||u);
    }
    for(const b of state.buildings||[])if(b.side===side&&b.hp>0)reserved.push(b);
    const layout=members.map(()=>[]);
    const orderIdx=members.map((_,i)=>i).sort((a,b)=>tacticalTier(members[a])-tacticalTier(members[b])||a-b);
    const drawn=Array.isArray(line)&&line.length===2&&dist(line[0],line[1])>=1.2;
    const lineLen=drawn?dist(line[0],line[1]):0;
    // Fold long files into ranks so a large formation fits around its target.
    const widthLimit=n>16?12:n;
    const space=drawn?Math.max(1.2,Math.min(1.9,lineLen/Math.max(1,Math.min(n,18)-1))):formation==='compact'?1.2:1.45;
    const across=drawn?Math.max(2,Math.min(n,Math.min(18,Math.round(lineLen/space)+1))):
      formation==='line'?widthLimit:formation==='column'?Math.ceil(n/widthLimit):Math.ceil(Math.sqrt(n));
    let centerRow=0;
    for(let j=0;j<n;j++)centerRow+=Math.floor(j/across)/n;
    for(let k=0;k<points.length;k++){
      const goal=points[k];
      // Work in the local bank frame, including fallback tie breaks. A patrol
      // keeps each member on the same side of a straight route on the way back.
      let fx,fy;
      if(drawn&&k===points.length-1){
        const lx=(line[1].x-line[0].x)/lineLen,ly=(line[1].y-line[0].y)/lineLen;
        let nx=-ly,ny=lx;
        if(nx*(goal.x-origin.x)+ny*(goal.y-origin.y)<0){nx=-nx;ny=-ny}
        fx=dir*nx;fy=ny;
      }else{
        const a=k?points[k-1]:points.length>1?goal:origin;
        const b=k?goal:points[1]||goal;
        const len=dist(a,b);
        fx=len>EPS?dir*(b.x-a.x)/len:1;fy=len>EPS?(b.y-a.y)/len:0;
      }
      const places=[],vacant=[],bridge=bridgeId[index(goal.x,goal.y)];
      function legal(p){
        if(!canWalk(p.x,p.y,kind,state.tick)||reserved.some(r=>dist(p,r)<1.18))return false;
        if(places.some(r=>dist(p,r)<1.05))return false;
        // A free cell on the opposite bank is not a nearby alternative. Keep
        // the deployment connected to the selected land or bridge surface.
        const steps=Math.ceil(dist(goal,p)*2);
        for(let i=1;i<=steps;i++){
          const x=goal.x+(p.x-goal.x)*i/steps,y=goal.y+(p.y-goal.y)*i/steps;
          if(!canWalk(x,y,kind,state.tick))return false;
          if(!bridge&&bridgeId[index(x,y)])return false;
        }
        return true;
      }
      for(let slotIdx=0;slotIdx<n;slotIdx++){
        const j=orderIdx[slotIdx];
        const rowIndex=Math.floor(slotIdx/across),width=Math.min(across,n-rowIndex*across);
        const lateral=(slotIdx%across-(width-1)/2)*space,forward=(centerRow-rowIndex)*space;
        const p={x:goal.x+dir*(forward*fx-lateral*fy),y:goal.y+forward*fy+lateral*fx};
        if(legal(p))places[j]=p;
        else vacant.push({j,p});
      }
      // Reserve good slots before repairing clipped rows. Search around the
      // anchor in a deterministic order, preserving clearances on both banks.
      for(const {j,p} of vacant){
        let best=null,cost=Infinity;
        const reach=n>16?Math.min(70,Math.max(9,Math.ceil(Math.sqrt(n)*1.25))):6;
        for(let y=-reach;y<=reach;y++)for(let x=-reach;x<=reach;x++){
          const q={x:goal.x+dir*x*1.2,y:goal.y+y*1.2};
          const value=dist(q,p)+.2*dist(q,goal);
          if(value>=cost-EPS||!legal(q))continue;
          best=q;cost=value;
        }
        if(!best)return null;
        places[j]=best;
      }
      for(let j=0;j<n;j++)layout[j].push(places[j]);
    }
    return layout;
  }
  function order(state,ids,points,patrol=false,formation='auto',line=null){
    const members=party(state,ids);
    if(!members.length)return '请先选队';
    const tick=state.tick;
    const drawn=Array.isArray(line)&&line.length===2&&line.every(valid)&&dist(line[0],line[1])>=1.2;
    if(!Array.isArray(points)||!points.length||points.some(p=>!valid(p)))return '请选择地图内的目标';
    if(points.length>(patrol?6:4))return patrol?'巡逻最多六个点':'最多追加四段';
    const slow=role(members.reduce((a,b)=>speed(role(a),'plain')<=speed(role(b),'plain')?a:b));
    if(points.some(p=>!canWalk(p.x,p.y,slow,tick))){
      if(slow==='cart'&&points.some(p=>terrain(p.x,p.y,tick)==='ford'))return '车队不能涉水，请改走桥面';
      if(points.some(p=>terrain(p.x,p.y,tick)==='cliff'))return '断崖无法通行，请点隘口或山路';
      return '深水无法通行，请点桥面或河岸';
    }
    if(patrol&&points.length>1&&points.every(p=>dist(p,points[0])<.25))return '请拉开巡逻点的距离';
    if(!['auto','line','column','compact'].includes(formation))return '未知队形';
    // Near bridges the old automatic offset ring may run out of legal places
    // and stack the tail on one cell. Use the checked layout for large groups.
    if(drawn)formation='line';
    else if(formation==='auto'&&members.length>16)formation='compact';
    const fixed=formation!=='auto'&&members.length>1;
    const layout=fixed&&deployment(state,members,points,slow,formation,drawn?line:null);
    if(fixed&&!layout)return '附近空间不足，请换一处开阔地';
    const staged=[],used=new Set();
    for(const u of members){
      let list;
      if(fixed)list=layout[staged.length];
      else{
        // 自动队形沿用原有的同偏移规则及岸边回退，保持旧指令和 AI 回放一致。
        const dir=u.side===1?-1:1;
        const offset=offsets.find(o=>!used.has(o)&&points.every(p=>canWalk(p.x+dir*o.x,p.y+o.y,slow,tick)))||offsets[0];
        used.add(offset);
        list=points.map(p=>({x:p.x+dir*offset.x,y:p.y+offset.y}));
      }
      if(patrol&&points.length===1)list.unshift(pos(u));
      if(patrol&&list.every(p=>dist(p,list[0])<.25))return '请拉开巡逻点的距离';
      let i=0;
      while(i<list.length-1&&dist(u,list[i])<EPS)i++;
      const route=path(u,list[i],slow,tick);
      if(!route)return '没有全队可通行的路线';
      staged.push({u,route,list,i});
    }
    for(const {u,route,list,i} of staged){
      u.route=route;u.patrol=patrol?list:null;u.waypoints=patrol?null:list;
      u.patrolIndex=i;u.patrolDir=1;u.marchKind=slow;
      u.waiting='';u.arrival=null;u.routePhase=phase(tick);
    }
    return '';
  }
  function nextLeg(u,tick){
    const list=u.patrol||u.waypoints;
    if(!list)return;
    if(u.patrol){
      if(u.patrolIndex===list.length-1)u.patrolDir=-1;
      if(!u.patrolIndex)u.patrolDir=1;
    }else if(u.patrolIndex===list.length-1){
      u.waypoints=null;u.waiting='';u.arrival=null;
      return;
    }
    u.patrolIndex+=u.patrolDir;
    u.route=path(u,list[u.patrolIndex],u.marchKind,tick)||[];
  }

  // 入口令牌按到达时刻、编号发放。同向每隔 0.9 秒一队，有反向等待时每批至多三队。
  // 队列记录存在单位上而非闭包里，撤回、阵亡或读档不会遗留无主的占位。
  function admit(state){
    const requests=[],inside=new Set();
    for(const u of state.units){
      if(u.hp<=0||u.contactHold||!u.route?.length)continue;
      const id=bridgeId[index(u.x,u.y)];
      if(id)inside.add(id);
      if(!u.arrival)continue;
      if(!requests[u.arrival.id])requests[u.arrival.id]=[];
      requests[u.arrival.id].push(u);
    }
    for(let id=1;id<requests.length;id++){
      const queue=requests[id];
      if(!queue)continue;
      if(!state.bridgeTraffic)state.bridgeTraffic={};
      const priority=id<=3?1:-1;
      queue.sort((a,b)=>a.arrival.since-b.arrival.since||
        priority*(b.arrival.dir-a.arrival.dir)||a.id-b.id);
      let gate=state.bridgeTraffic[id];
      if(!gate)gate=state.bridgeTraffic[id]={dir:queue[0].arrival.dir,next:0,sent:0};
      if(gate.next>state.tick)continue;
      let lead=queue.find(u=>u.arrival.dir===gate.dir);
      const other=queue.find(u=>u.arrival.dir!==gate.dir);
      if(other&&(gate.sent>=3||!lead)){
        if(inside.has(id))continue;
        gate.dir=other.arrival.dir;gate.sent=0;lead=other;
      }
      gate.next=state.tick+9;
      gate.sent++;
      lead.arrival.go=true;
    }
  }
  function advance(u,tick){
    let remain=.1;
    while(remain>EPS&&u.route.length){
      const target=u.route[0],length=dist(u,target);
      if(length<EPS){u.route.shift();continue;}
      const v=marchingSpeed(u,tick);
      if(!v){u.waiting='原路中断，等待通行';return;}
      const delta=Math.min(length,remain*v),f=delta/length;
      const x=u.x+(target.x-u.x)*f,y=u.y+(target.y-u.y)*f;
      const entrance=bridgeId[index(x,y)];
      if(!bridgeId[index(u.x,u.y)]&&entrance){
        if(!u.arrival?.go){
          if(!u.arrival)u.arrival={id:entrance,dir:x>=u.x?1:-1,since:tick};
          u.waiting='桥头排队';
          return;
        }
        u.arrival=null;u.waiting='';
      }
      // Quantization keeps opposite directions on the same simulation step
      // at exact contact thresholds after hundreds of fractional strides.
      u.x=Math.round(x*1e9)/1e9;u.y=Math.round(y*1e9)/1e9;remain-=delta/v;
      if(delta===length){u.x=target.x;u.y=target.y;u.route.shift();}
    }
    if(!u.route.length)nextLeg(u,tick);
  }
  function step(state){
    const tick=state.tick;
    admit(state);
    for(const u of state.units){
      if(u.hp<=0||u.contactHold)continue;
      const list=u.patrol||u.waypoints;
      if(list&&u.routePhase!==phase(tick)){
        u.routePhase=phase(tick);
        const alt=path(u,list[u.patrolIndex],u.marchKind,tick);
        if(alt&&eta(u,alt,u.marchKind,tick)+.1<eta(u,u.route,u.marchKind,tick)){
          u.route=alt;u.arrival=null;u.waiting='';
        }
      }
      if(u.route?.length)advance(u,tick);
      else if(list)nextLeg(u,tick);
    }
  }
  configure();
  return {names,configure,terrain,center,height,canWalk,speed,visible,path,eta,order,stop,step};
})();
