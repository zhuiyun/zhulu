// Territory, neutral camps and shared research for the base-building ruleset.
const FordLords=(()=>{
 'use strict';
 const limit=18000,late=10800,branches={
   craft:{name:'军械',bonus:'部队伤害 +12%'},
   march:{name:'驿道',bonus:'全军行军速度 +15%'},
   care:{name:'医馆',bonus:'脱战 8 秒后每秒恢复 1.5'}
 };
 const dist=(a,b)=>Math.hypot(a.x-b.x,a.y-b.y);
 const duration=300,price={food:120,metal:45};
 const sites=[[17,12,1,'西岭寨'],[67,12,1,'东岭寨'],[17,39,1,'落石寨'],[67,39,1,'白沙寨'],
   [42,7,2,'雪门古驿'],[42,25,3,'千川旧府'],[42,43,2,'南岸书楼']];
 function init(s,spawn){
   s.units=[];s.nextUnitId=1;s.formationSequence=[0,0,0];s.camps=[];
   for(const side of [0,1]){
     const p=s.players[side];
     Object.assign(p,{plans:0,tech:[],study:null,cleared:0});
     const crew=[];
     for(const [x,y] of [[5,23],[6,22],[7,23],[5,27]]){
       const u=spawn(s,side,'builder',side?84-x:x,y);crew.push(u.id);
     }
     FordEconomy.gather(s,side,crew.slice(0,3),side?'r7':'r1');
     FordEconomy.gather(s,side,crew.slice(3),side?'r8':'r2');
   }
   sites.forEach(([x,y,tier,name],i)=>{
     const c={id:'n'+i,x,y,name,tier,cleared:false,winner:-1};
     s.camps.push(c);
     for(const dy of tier===3?[-1,1]:[0]){
       const u=spawn(s,2,tier===3?'pike':'guard',x,y+dy);
       const hp=[0,95,160,180][tier];
       Object.assign(u,{name:tier===3?'旧府守卫':'山寨守卫',campId:c.id,post:{x,y:y+dy},
         hp,maxHp:hp,power:[0,5,7,9][tier]});
     }
   });
 }
 function research(s,side,key){
   const p=s.players[side];
   if(!Object.hasOwn(branches,key)||p.tech.includes(key))return '这项科技已完成或不可用';
   if(p.study)return '已有研究正在进行';
   if(p.tech.length>=p.level)return '升级主基地以开放下一项研究';
   if(!p.plans){
     if(p.food<price.food||p.metal<price.metal)return '资源不足，也可夺取河心营地的图纸';
     p.food-=price.food;p.metal-=price.metal;
   }else p.plans--;
   p.study={key,until:s.tick+duration};return '';
 }
 function plan(s,side,issue,team){
   const p=s.players[side];
   if(p.study||p.tech.length>=p.level||!p.plans&&(p.food<380||p.metal<95||team.length<7))return;
   const keys=['craft','march','care'],first=s.ai[side].style;
   for(let n=0;n<3;n++){
     const branch=keys[(first+n)%3];
     if(!p.tech.includes(branch)){issue(s,side,{type:'research',branch});break}
   }
 }
 function before(s,emit,follow){
   for(const p of s.players){
     if(p.study&&s.tick>=p.study.until){
       const key=p.study.key;p.study=null;p.tech.push(key);
       emit(s,p.side,'upgraded',branches[key].name+'研究完成 · '+branches[key].bonus);
     }
   }
   if(s.tick===late)emit(s,-1,'warning','决战期 · 双方建筑所受伤害提高 50%',42,25);
   for(const u of s.units){
     if(u.side!==2){
       const {tech}=s.players[u.side];
       if(tech.includes('march'))u.boostUntil=Math.max(u.boostUntil,s.tick+2);
       if(tech.includes('care')&&s.tick-u.lastContact>=80&&u.hp>0&&u.hp<u.maxHp)
         u.hp=Math.min(u.maxHp,Math.round((u.hp+.15)*10000)/10000);
       continue;
     }
     if(s.tick%5)continue;
     const target=s.units.filter(v=>v.side!==2&&v.hp>0&&dist(v,u.post)<=4.75&&
       FordMap.visible(u,v,s.tick)).sort((a,b)=>dist(a,u)-dist(b,u)||a.id-b.id)[0];
     const dest=target||u.post,close=dist(u,dest)<=(target?u.reach:.25);
     if(close){
       if(u.route?.length)FordMap.stop(s,[u.id]);
       if(!target&&s.tick-u.lastContact>=100)u.hp=Math.min(u.maxHp,u.hp+2);
     }else if(!u.route?.length||dist(dest,u.route.at(-1))>.7)follow(s,u,dest);
   }
 }
 function damage(s,u,v,amount){
   if(u.side===2)return v.base?amount:0;
   if(s.players[u.side].tech.includes('craft'))amount*=1.12;
   if(!v.base){
     if(u.base==='breaker')amount*=2.4;
     if(s.tick>=late)amount*=1.5;
   }else{
     if(u.base==='pike'&&['cavalry','courier'].includes(v.base))amount*=1.55;
     if(u.base==='cavalry'&&v.base==='bow')amount*=1.35;
     if(u.base==='bow'&&v.base==='pike')amount*=1.28;
     if(u.base==='bow'&&FordMap.terrain(v.x,v.y,s.tick)==='forest')amount*=.8;
     if(FordMap.height(u.x,u.y,s.tick)-FordMap.height(v.x,v.y,s.tick)>.7)amount*=1.12;
   }
   return amount;
 }
 function towers(s,hit){
   for(const b of s.buildings){
     if(!b.ready||b.hp<=0||!['tower','base'].includes(b.kind))continue;
     const enemy=s.units.filter(v=>v.hp>0&&v.side===1-b.side&&dist(b,v)<=(b.kind==='tower'?5:4)&&
       FordMap.visible(b,v,s.tick)).sort((a,c)=>dist(b,a)-dist(b,c)||a.id-c.id)[0];
     if(enemy)hit(enemy,b.kind==='tower'?.85:.6);
   }
 }
 function loot(s,emit){
   for(const c of s.camps){
     if(c.cleared||s.units.some(u=>u.campId===c.id&&u.hp>0))continue;
     c.cleared=true;
     const side=c.lastSide;delete c.lastSide;
     if(!(side===0||side===1))continue;
     c.winner=side;
     const p=s.players[side],food=c.tier===1?65:90,metal=c.tier===1?15:30;
     p.cleared++;p.food+=food;p.metal+=metal;
     if(c.tier>=2)p.plans+=c.tier-1;
     emit(s,side,'cargo',c.name+' · 物资 +'+food+' 金属 +'+metal+(c.tier>1?' 图纸 +'+(c.tier-1):''),c.x,c.y);
   }
 }
 function valid(s){
   const uint=n=>Number.isSafeInteger(n)&&n>=0;
   const inside=o=>o&&Number.isFinite(o.x)&&o.x>=0&&o.x<=84&&Number.isFinite(o.y)&&o.y>=0&&o.y<=50;
   if(!Array.isArray(s.resources)||s.resources.length!==12||
      !s.resources.every((r,i)=>inside(r)&&r.id==='r'+(i+1)&&['wood','ore'].includes(r.kind)&&uint(r.left))||
      !Array.isArray(s.camps)||s.camps.length!==sites.length||!s.camps.every((c,i)=>
        c&&c.id==='n'+i&&c.x===sites[i][0]&&c.y===sites[i][1]&&c.tier===sites[i][2]&&c.name===sites[i][3]&&
        typeof c.cleared==='boolean'&&[-1,0,1].includes(c.winner)))return false;
   if(!s.units.every(u=>u&&(u.side!==2||s.camps.some(c=>c.id===u.campId&&!c.cleared)&&
     (s.players.includes(null)||inside(u.post)))&&(!u.harvest||s.resources.some(r=>r.id===u.harvest.target))))return false;
   return s.players.every(p=>!p||uint(p.plans)&&uint(p.cleared)&&Array.isArray(p.tech)&&p.tech.length<=3&&
     new Set(p.tech).size===p.tech.length&&p.tech.every(k=>Object.hasOwn(branches,k))&&
     (!p.study||Object.hasOwn(branches,p.study.key)&&uint(p.study.until)));
 }
 return {limit,late,branches,duration,price,init,research,plan,before,damage,towers,loot,valid};
})();
