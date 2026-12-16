// One authoritative clock for local play, replay and hosted matches.
const FordGame = (() => {
 'use strict';
 const maps={valley:'双河谷',ridge:'赤岩盆地',river:'河网平原',plateau:'断岭台地',oasis:'草海绿洲',islands:'湖心群岛',forest:'林海峡谷',bay:'内湾列港'};
 const eras={kingdom:'王国时代',industry:'工业时代'};
 const copy=x=>JSON.parse(JSON.stringify(x));
 const factions=['河冠','赤岩','雾港','长原'];
 const validPoint=p=>p&&Number.isFinite(p.x)&&Number.isFinite(p.y)&&p.x>=0&&p.x<=84&&p.y>=0&&p.y<=50;
 function emit(s,side,code,text,x,y){
   s.events.push({id:++s.eventId,tick:s.tick,side,code,text,x,y});
   if(s.events.length>40)s.events.shift();
 }
 let cache='';
 function activate(s){
   const key=[s.map,s.seed,s.era].join('.');
   if(key!==cache){FordMap.configure(s.map,s.seed,s.era);cache=key}
 }
 function create(o={}){
   const s={version:1,tick:0,seed:(o.seed>>>0)||2718,mode:['lords','trade','base'].includes(o.mode)?o.mode:'points',
     map:Object.hasOwn(maps,o.map)?o.map:'valley',era:o.era==='industry'?'industry':'kingdom',
     factions:[0,1].map(i=>factions.includes(o.factions?.[i])?o.factions[i]:i?'长原':'河冠'),
     difficulty:[0,1,2].includes(o.difficulty)?o.difficulty:1,
     maxLevel:3,units:[],events:[],eventId:0,groups:[[[],[],[]],[[],[],[]]],seq:[0,0],commands:[],orders:[]};
   activate(s);FordEconomy.init(s);FordRules.init(s);
   if(s.mode==='lords'){
     FordLords.init(s,FordRules.spawn);return FordRules.reveal(s);
   }
   if(s.mode==='trade')FordTrade.init(s);
   if([6,12,36].includes(o.army)){
     s.army=o.army;
     const extra=['bow','cavalry','pike','medic','builder','guard','bow','guide','pike','cavalry'];
     for(const side of [0,1]){
       s.players[side].level=s.army===6?2:3;
       for(let i=0;i<Math.min(s.army,12)-2;i++){
         // Columns 14 and 17 are on the dry bank for every river seed.
         const x=(side?74:10)+(side?-1:1)*(4+Math.floor(i/5)*3),y=17+(i%5)*4;
         FordRules.spawn(s,side,extra[i],x,y);
       }
     }
     if(s.army===36){
       // Keep the original twelve, then fill the gaps on both flanks. Every
       // position is on the guaranteed dry bank and clear of the main camp.
       const wing=[
         [10,3,'medic'],[10,8,'builder'],[10,10,'guide'],[10,12,'scout'],
         [14,2,'bow'],[14,6,'bow'],[14,10,'guard'],[14,12,'cavalry'],
         [17,2,'pike'],[17,6,'guard'],[17,10,'pike'],[17,12,'cavalry']
       ];
       for(const side of [0,1])for(const sign of [-1,1])for(const [x,dy,kind] of wing){
         FordRules.spawn(s,side,kind,side?84-x:x,25+sign*dy);
       }
     }
   }
   return FordRules.reveal(s);
 }
 function issue(s,side,c){
   if(s.result||!(side===0||side===1)||!c||typeof c.type!=='string')return '指令无效';
   const ids=c.ids;
   if(['group','move','advance','append','stop','patrol','guard','escort','return','focus','convoy','gather'].includes(c.type)){
     if(!Array.isArray(ids)||!ids.length||ids.length>s.units.length)return '请先选择己方单位';
     const membership=new Set(ids);
     if(membership.size!==ids.length)return '请先选择己方单位';
     const eligible=u=>u.hp>0&&u.side===side;
     // A single-unit AI order can stop at the first match. Large selections
     // get one lookup table instead of repeatedly scanning the entire army.
     let team;
     if(ids.length===1)team=[s.units.find(u=>u.id===ids[0]&&eligible(u))];
     else{
       const roster=new Map(s.units.filter(eligible).map(u=>[u.id,u]));
       team=ids.map(id=>roster.get(id));
     }
     if(team.some(u=>!u))return '队伍已发生变化，请重新选择';
     if(c.type==='group'){
       if(![0,1,2].includes(c.slot))return '编队不存在';
       s.groups[side]=s.groups[side].map((v,i)=>i===c.slot?[...ids]:v.filter(id=>!membership.has(id)));
       return '';
     }
     if(c.type==='gather'){
       if(s.mode!=='lords'||typeof c.target!=='string')return '无法采集';
       const r=s.resources.find(v=>v.id===c.target);
       if(!r||!FordRules.explore(s,side)[FordRules.cell(r)])return '请先探索资源点';
       return FordEconomy.gather(s,side,ids,c.target);
     }
     let dest=c.points,friend,enemy;
     if(c.type==='convoy'){
       const cart=s.mode==='trade'&&FordTrade.find(s,c.target);
       if(!cart)return '这批货物已经离开';
       dest=[{x:cart.x,y:cart.y}];
     }
     if(c.type==='append'){
       if(dest?.length!==1||!validPoint(dest[0]))return '请选择一个途经点';
       const ready=[];
       for(const u of team){
         const queue=(u.waypoints||[]).slice(u.patrolIndex||0).concat(dest);
         const clone={...u},err=FordMap.order({...s,units:[clone]},[u.id],queue);
         if(err)return err;
         ready.push(clone);
       }
       for(const [i,u] of team.entries()){
         Object.assign(u,ready[i],{escort:null,targetId:null,station:null,contactHold:false});
         delete u.convoyId;delete u.convoySlot;
       }
       if(s.mode==='lords')FordEconomy.release(s,ids);
       return '';
     }
     if(c.type==='escort'||c.type==='focus'){
       const t=[...s.units,...s.buildings].find(u=>u.hp>0&&u.id===c.target);
       if(c.type==='escort'){
         if(!t||t.side!==side||ids.includes(t.id))return '请选择本队以外的友方目标';
         friend=t;
       }else{
         if(!t||t.side===side||!FordRules.isVisible(s,side,t))return '目标不在视野内';
         enemy=t;
       }
       dest=[{x:t.x,y:t.y}];
     }
     if(c.type==='return')dest=[{x:side?74:10,y:25}];
     if(c.type==='stop')FordMap.stop(s,ids);
     else{
       if(!Array.isArray(dest)||dest.length<1||dest.length>6||!dest.every(validPoint))return '请选择有效落点';
       const line=Array.isArray(c.line)&&c.line.length===2&&c.line.every(validPoint)?c.line.map(({x,y})=>({x,y})):null;
       const err=FordMap.order(s,ids,dest.map(({x,y})=>({x,y})),c.type==='patrol',c.formation||'auto',line);
       if(err)return err;
     }
     if(s.mode==='lords')FordEconomy.release(s,ids);
     const used=c.type==='convoy'?new Set(s.units.filter(u=>u.side===side&&u.convoyId===c.target&&!ids.includes(u.id)).map(u=>u.convoySlot)):null;
     for(const u of team){
       if(used){
         let slot=0;while(used.has(slot))slot++;
         u.convoyId=c.target;u.convoySlot=slot;used.add(slot);
       }else{delete u.convoyId;delete u.convoySlot}
       u.escort=friend?.id??null;u.targetId=enemy?.id??null;
       u.station=c.type==='guard'?{...u.waypoints[0]}:null;
       if(c.type==='advance')u.advance=true;
       else delete u.advance;
       delete u.contactHold;
     }
     return '';
   }
   if(c.type==='research')return s.mode==='lords'&&typeof c.branch==='string'?FordLords.research(s,side,c.branch):'无法研究';
   if(s.mode==='lords'&&['flag','dispatch','charter'].includes(c.type))return '此战局没有据点调度';
   if(c.type==='flag'){
     if(s.era!=='kingdom'||![0,1,2].includes(c.point))return '此处无法立旗';
     return FordRules.flag(s,side,c.point);
   }
   if(!['rally','cancelTrain','cancelBuild','cancelUpgrade','dispatch','train','build','upgrade','charter'].includes(c.type))return '未知指令';
   if(c.type==='rally'&&!validPoint(c.point))return '无效集结点';
   if(['train','build'].includes(c.type)&&(!/^[a-z]+$/.test(c.kind)||c.kind==='constructor'))return '未知项目';
   if(s.lease)return '前线接管期间无法生产或建造';
   return FordEconomy.action(s,side,c);
 }
 // A received order is immutable, including membership. No index reads from live selection.
 function submit(s,side,c,seq=s.seq[side]+1){
   if(s.result||![0,1].includes(side)||!c||!Number.isSafeInteger(seq)||seq!==s.seq[side]+1)return '重复或失序的命令';
   if(s.orders.length>=40)return '命令队列已满';
   s.seq[side]=seq;
   s.orders.push({side,seq,tick:s.tick+1,cmd:copy(c)});
   return '';
 }
 // A new grid route starts at the centre of the occupied cell. When already
 // partway along that same leg, replaying the first half-cell backwards on
 // every target update can trap a slower pursuer. Keep turns and crossings.
 function follow(s,u,dest){
   if(FordMap.order(s,[u.id],[{x:dest.x,y:dest.y}]))return;
   const [a,b]=u.route;
   if(!b)return;
   const x=u.x-a.x,y=u.y-a.y,dx=b.x-a.x,dy=b.y-a.y;
   if(Math.max(Math.abs(x),Math.abs(y))>.50000001)return;
   const along=x*dx+y*dy;
   if(along>0&&along<=dx*dx+dy*dy&&Math.abs(x*dy-y*dx)<1e-7)u.route.shift();
 }
 // Only a guard or a direct target order may change its own destination.
 function adapt(s,u){
   const distance=(a,b)=>Math.hypot(a.x-b.x,a.y-b.y);
   const seen=v=>v.hp>0&&v.side!==u.side&&FordRules.isVisible(s,u.side,v);
   let target;
   if(u.targetId!=null){
     target=s.units.find(v=>v.id===u.targetId)||s.buildings.find(v=>v.id===u.targetId);
     if(!target||!seen(target)){
       u.targetId=null; // Continue to last known location without tracking through fog.
       return;
     }
   }else if(u.station){
     if(distance(u,u.station)<3.4){
       target=s.units.filter(v=>distance(v,u.station)<=3&&seen(v))
         .sort((a,b)=>distance(a,u)-distance(b,u))[0];
     }
   }else return;
   const dest=target||u.station,end=u.route?.at(-1);
   const reach=target?u.reach+(target.queue?1.8:0):.6;
   if(distance(dest,u)<=reach&&(!target||FordMap.visible(u,dest,s.tick))){
     if(end)FordMap.stop(s,[u.id]);
   }else if(!u.waiting&&(!end||distance(end,dest)>.65)){
     follow(s,u,dest);
   }
 }
 function step(s,ai=[]){
   if(s.result)return;
   activate(s);s.tick++;
   if((s.tick===3300||s.tick===3600)&&!(s.mode==='lords'&&s.era==='industry')){
     const before=s.tick===3300;
     const news=s.era==='industry'?before?'南北车站即将通车':'南北车站已恢复调度':before?'南渡即将退水':'退水 · 南渡捷径开放';
     emit(s,-1,'tide',news,42,43);
   }
   for(const entry of s.orders){
     const {side,cmd}=entry;
     const err=issue(s,side,cmd);
     if(err)emit(s,side,'reject',err);
     else if(cmd.type==='move'||cmd.type==='patrol'){
       const u=s.units.find(u=>u.id===cmd.ids[0]);
       const seconds=Math.ceil(FordMap.eta(u,u.route||[],u.marchKind||u.role,s.tick));
       emit(s,side,'order',(cmd.line?'展开阵线':cmd.type==='move'?'前往目标':'开始巡逻')+' · 首段约 '+seconds+' 秒',u.x,u.y);
     }else emit(s,side,'order',({convoy:'跟随商队 · 抵达前可改令',charter:cmd.branch==='guild'?'已签商会契约':'已签驿站契约',research:'已开始研究',gather:'已派工人往返采集',advance:'进攻移动',append:'已追加途经点',dispatch:'已调度',group:'编队已保存',stop:'已停止',escort:'开始护送',guard:'驻守',build:'已开工',train:'已加入生产',upgrade:'升级中',flag:'已立旗',return:'正在撤回',rally:'已设集结点',focus:'已指定目标'})[cmd.type]||'已执行');
     s.commands.push(entry);
   }
   s.orders.length=0;
   if(s.tick%20===1)for(const side of ai)FordRules.think(s,side,issue);
   if(s.mode==='lords')FordLords.before(s,emit,follow);
   if(s.tick%5===0)for(const u of s.units){
     if(u.targetId!=null||u.station)adapt(s,u);
     else if(u.convoyId!=null&&s.mode==='trade')FordTrade.steer(s,u,follow);
   }
   if(s.tick%10===0)for(const u of s.units){
     if(u.escort==null)continue;
     const target=[...s.units,...s.buildings].find(t=>t.hp>0&&t.id===u.escort&&t.side===u.side);
     if(!target){FordMap.stop(s,[u.id]);u.escort=null;emit(s,u.side,'alert','护送目标失效',u.x,u.y)}
     else if(Math.hypot(u.x-target.x,u.y-target.y)>2.3&&!u.waiting){
       const end=u.route?.[u.route.length-1];
       if(!end||Math.hypot(end.x-target.x,end.y-target.y)>2)follow(s,u,target);
     }
   }
   for(const u of s.units)if(u.advance||u.patrol||u.contactHold){
     u.contactHold=!!((u.advance||u.patrol)&&u.route?.length&&s.units.some(v=>
       v.side!==u.side&&v.hp>0&&Math.hypot(v.x-u.x,v.y-u.y)<=u.reach&&FordMap.visible(u,v,s.tick)));
     if(!u.route?.length)delete u.advance;
   }
   FordMap.step(s);
   if(!s.lease)FordEconomy.step(s,FordRules.spawn,emit);
   FordRules.step(s,emit);
   for(const side of [0,1]){
     const groups=s.groups[side];
     if(!groups.some(g=>g.length))continue;
     const alive=new Set(s.units.filter(u=>u.side===side&&u.hp>0).map(u=>u.id));
     for(let i=0;i<groups.length;i++)if(groups[i].length)groups[i]=groups[i].filter(id=>alive.has(id));
   }
 }
 function restore(raw){
   const s=JSON.parse(raw);
   if(s?.version!==1||!Object.hasOwn(maps,s.map)||!Object.hasOwn(eras,s.era)||!Number.isSafeInteger(s.tick)||s.tick<0||s.tick>(s.mode==='lords'?18000:12000)||
     !Array.isArray(s.units)||!s.units.every(u=>validPoint(u)&&([0,1].includes(u.side)||s.mode==='lords'&&u.side===2)&&Number.isFinite(u.hp))||
     ![s.players,s.score,s.groups,s.seq].every(a=>Array.isArray(a)&&a.length===2)||s.points?.length!==3||
     !Array.isArray(s.buildings)||!Array.isArray(s.orders)||!Array.isArray(s.commands)||!Array.isArray(s.events))throw Error('战局存档损坏或版本不兼容');
   if(!FordRules.validFog(s)||!['points','base','trade','lords'].includes(s.mode)||(s.mode==='trade'&&!FordTrade.valid(s))||
      (s.mode==='lords'&&!FordLords.valid(s)))throw Error('模式数据损坏');
   activate(s);return s.explored?s:FordRules.reveal(s);
 }
 // LAN clients receive a view of their side. Omit opponent economy, orders and memory.
 function view(s,side){
   activate(s);
   const fog=FordRules.explore(s,side),lit=v=>fog[FordRules.cell(v)]===2;
   const own=x=>x.side===side,seen=v=>own(v)||lit(v)&&FordRules.isVisible(s,side,v);
   const units=s.units.filter(seen).map(u=>own(u)?u:
     {id:u.id,side:u.side,name:u.name,campId:u.campId,kind:u.kind,role:u.role,base:u.base,x:u.x,y:u.y,hp:u.hp,maxHp:u.maxHp,engaged:u.engaged,lastHit:u.lastHit});
   const buildings=s.buildings.filter(seen).map(b=>own(b)?b:
    {id:b.id,side:b.side,x:b.x,y:b.y,kind:b.kind,hp:b.hp,maxHp:b.maxHp,ready:b.ready,queue:[]});
   const local=a=>a.map((x,i)=>i===side?x:null);
   return copy({version:s.version,map:s.map,seed:s.seed,era:s.era,mode:s.mode,tick:s.tick,factions:s.factions,points:s.points,
      fog:fog.join(''),army:s.army||2,
      ...(s.mode==='lords'?{resources:s.resources.filter(lit),camps:s.camps.filter(lit).map(({lastSide,...c})=>c)}:{}),
      ...(s.mode==='trade'?{trade:s.trade}:{}),
      score:s.score,result:s.result,units,buildings,groups:local(s.groups),players:local(s.players),maxLevel:s.maxLevel,
      seq:local(s.seq),flagReady:s.flagReady&&local(s.flagReady),events:s.events.filter(e=>e.side===side||e.side===-1),eventId:s.eventId});
 }
 return {maps,eras,factions,create,activate,submit,step,restore,view,issue};
})();
