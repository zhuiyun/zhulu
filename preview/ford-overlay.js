// Project markers, command routes and the overview from the same camera and view.
function fordSightAt(grid,p){
 if(!grid)return 2;
 return p&&p.x>=0&&p.y>=0&&p.x<=84&&p.y<=50?grid[FordRules.cell(p)]:0;
}
// One view for the 3D scene, mini-map, labels and input. Always retain the
// original point indices because the public timetable refers to lane numbers.
function fordSightView(s,side,visibility,network=false){
 const visible=p=>!p.hidden&&fordSightAt(visibility,p)===2;
 const known=o=>o.side===side||(visible(o)&&(network||FordRules.isVisible(s,side,o)));
 const view={...s,visibility,units:s.units.filter(known),buildings:s.buildings.filter(known),
   points:s.points.map(p=>visible(p)?p:{hidden:true})};
 if(s.mode==='lords'){
   view.resources=(s.resources||[]).filter(visible);
   view.camps=(s.camps||[]).filter(visible);
 }
 if(s.trade){
   const next=s.trade.next;
   view.trade={...s.trade,carts:s.trade.carts.filter(visible),next:next&&visible(next)?next:null};
 }
 return view;
}
// Only the body and feet count for a rectangle. A displaced nameplate is
// still tappable, but must never pull an extra soldier into a formation.
function fordBoxIds(hits,side,{a,b,append},ids){
 const inside=p=>p&&p.d>0&&(p.x-a.x)*(p.x-b.x)<=0&&(p.y-a.y)*(p.y-b.y)<=0;
 const result=new Set(append?ids:[]);
 for(const h of hits)if(h.kind==='unit'&&h.obj.side===side&&h.obj.hp>0&&
   (inside(h.body)||inside(h.foot)))result.add(h.obj.id);
 return [...result];
}
function fordHit(hits,p){
 const ordered=hits.slice().reverse();
 const label=ordered.find(h=>!h.unlabelled&&Math.abs(p.x-h.x)<h.sw/2+3&&Math.abs(p.y-h.y)<Math.max(13,h.sh/2));
 if(label&&['convoy','slot','pin'].includes(label.kind))return label;
 const distance=h=>Math.hypot(h.foot.x-p.x,h.foot.y-p.y);
 const bodies=[];
 for(const h of ordered){
   const b=h.body;
   if(!b)continue;
   const score=Math.hypot((b.x-p.x)/b.rx,(b.y-p.y)/b.ry);
   if(score<=1)bodies.push({h,score});
 }
 const unit=bodies.filter(v=>v.h.kind==='unit').sort((a,b)=>a.score-b.score||a.h.body.d-b.h.body.d)[0];
 if(unit&&unit.score<.42&&(!label||Math.hypot(label.x-p.x,label.y-p.y)>5))return unit.h;
 if(label)return label;
 if(unit)return unit.h;
 return bodies.sort((a,b)=>a.h.foot.d-b.h.foot.d)[0]?.h||
   ordered.filter(h=>h.foot.d>.1&&distance(h)<(h.kind==='slot'?13:18)).sort((a,b)=>distance(a)-distance(b))[0];
}
function fordOverlays(mini){
 const sideColor=i=>i===1?'#ff9b78':i===0?'#8fd8ff':i===2?'#ffb45d':'#f5d88a';
 const resourceColor=o=>o.kind==='wood'?'#99edac':'#ffe3a0';
 const cargoNames={grain:'北粮',deed:'城契',ore:'南矿'};
 const destination=o=>({x:o.owner===0?14:70,y:o.y});
 function diamond(c,x,y,r,fill,edge){
   c.beginPath();c.moveTo(x,y-r);c.lineTo(x+r,y);c.lineTo(x,y+r);c.lineTo(x-r,y);c.closePath();
   c.fillStyle=fill;c.fill();c.strokeStyle=edge;c.lineWidth=1.6;c.stroke();
 }
 function arrow(c,x,y,angle,color,size=5){
   const a=Math.cos(angle)*size,b=Math.sin(angle)*size;
   c.beginPath();c.moveTo(x-a-b,y-b+a);c.lineTo(x+a*.5,y+b*.5);c.lineTo(x-a+b,y-b-a);
   c.strokeStyle=color;c.lineWidth=2.25;c.stroke();
 }
 function tradeMini(c,trade,visibility){
   c.save();
   for(const o of trade.carts)if(o.owner>=0&&fordSightAt(visibility,destination(o))){
     const to=destination(o),color=sideColor(o.owner),x=to.x*3,y=to.y*3;
     c.beginPath();c.moveTo(o.x*3,o.y*3);c.lineTo(x,y);
     c.strokeStyle='#152a26';c.lineWidth=5;c.stroke();
     c.strokeStyle=color;c.lineWidth=2.7;c.stroke();
     diamond(c,x,y,5,color,'#182723');
   }
   const next=trade.next;
   if(next){
     const x=next.x*3,y=next.y*3;
     c.beginPath();c.arc(x,y,11,0,TAU);
     c.strokeStyle='#172624';c.lineWidth=4;c.stroke();
     c.setLineDash([5,3]);c.strokeStyle='#fff0b3';c.lineWidth=2.5;c.stroke();c.setLineDash([]);
   }
   for(const o of trade.carts){
     const x=o.x*3,y=o.y*3;
     diamond(c,x,y,14,'#10211f',o.contested?'#ffaf73':'#ffe798');
     diamond(c,x,y,8,sideColor(o.owner),'#fff4d4');
   }
   c.restore();
 }
 const base=document.createElement('canvas');base.width=252;base.height=153;
 let signature='';
 function minimap(s,cam,ids,side){
   const key=[s.map,s.seed,s.era,s.tick>=3600].join();
   if(key!==signature){
     signature=key;const c=base.getContext('2d');
     const fill={plain:'#89905b',slope:'#666845',road:'#c4a978',forest:'#405633',bridge:'#e9d39e',water:'#285e70',ford:'#84aca8',mud:'#867449',cliff:'#603f2e'};
     for(let y=0;y<=50;y++)for(let x=0;x<=84;x++){
       c.fillStyle=fill[FordMap.terrain(x,y,s.tick)];c.fillRect(x*3,y*3,3,3);
     }
   }
   const ctx=mini.getContext('2d');
   ctx.drawImage(base,0,0);
   ctx.fillStyle='#0d60654f';ctx.fillRect(0,0,252,152);
   if(s.visibility)for(let y=0;y<51;y++){
     for(let x=0;x<85;){
       const level=s.visibility[y*85+x],start=x++;
       while(x<85&&s.visibility[y*85+x]===level)x++;
       if(level===2)continue;
       ctx.fillStyle=level?'#0d2027a1':'#122027';
       ctx.fillRect(start*3,y*3,(x-start)*3,3);
     }
   }
   const lords=s.mode==='lords';
   if(lords){
     for(const o of s.camps||[])if(!o.cleared){
       diamond(ctx,o.x*3,o.y*3,9,'#492d1a',sideColor(2));
     }
     for(const r of s.resources||[])if(r.left>0){
       const x=r.x*3,y=r.y*3,color=resourceColor(r);
       if(r.kind==='wood'){
         ctx.beginPath();ctx.arc(x,y,5,0,TAU);ctx.fillStyle=color;ctx.fill();
         ctx.strokeStyle='#1f3527';ctx.lineWidth=1.5;ctx.stroke();
       }else diamond(ctx,x,y,6,color,'#33281f');
     }
   }
   for(const p of [...(lords?[]:s.points),...s.buildings,...s.units]){
     if(p.hidden)continue;
     const size=p.owner!=null?11:p.queue?7:7;
     ctx.fillStyle=ids.includes(p.id)?'#fff9d1':sideColor(p.side??p.owner);ctx.strokeStyle='#132a23';ctx.lineWidth=1.4;
     ctx.fillRect(p.x*3-size/2,p.y*3-size/2,size,size);ctx.strokeRect(p.x*3-size/2,p.y*3-size/2,size,size);
   }
   ctx.strokeStyle='#fffbed';ctx.lineWidth=2;
   const r=cam.span*.68;
   ctx.strokeRect(126+cam.x*1.5-r*1.65,75+cam.z*1.5-r,3.3*r,2*r);
   if(s.mode==='trade'&&s.trade)tradeMini(ctx,s.trade,s.visibility);
 }
 return function drawOverlay({ctx:c,w,h,project},s,side,cam,ids,slots,pins,drag,preview){
   const hits=[],zones=[],compact=h<510,px=compact?12:14;
   function line(path,color){
     if(!path.length)return;
     c.beginPath();let done=false;
     for(const o of path){
       if(!fordSightAt(s.visibility,o))break;
       const p=project(o,.13);if(p.d<.3)continue;
       if(done)c.lineTo(p.x,p.y);else c.moveTo(p.x,p.y);done=true;
     }
     c.strokeStyle=color;c.lineWidth=2;c.setLineDash([7,4]);c.stroke();c.setLineDash([]);
   }
   function ring(o,color,radius=1.35){
     const p=project(o,.05);if(p.d<1)return;
     c.beginPath();c.ellipse(p.x,p.y,Math.max(9,p.k*radius),Math.max(5,p.k*radius*.58),0,0,TAU);
     c.strokeStyle=color;c.lineWidth=2;c.stroke();
   }
   const trade=s.mode==='trade'?s.trade:null,marks=[],lords=s.mode==='lords';
   const buildingMode=lords&&s.units.some(u=>u.side===side&&u.base==='builder'&&ids.includes(u.id));
   if(buildingMode)for(const o of slots){
     if(o.reason==='此处已有建筑')continue;
     const p=project(o,.04);
     if(p.d>.3)zones.push({x:p.x,y:p.y,sw:26,slot:true});
   }
   // Draw the actual escort radius on the ground. A flat screen ellipse
   // overstates the depth when the camera is close to a passing caravan.
   function tradeRoute(o,color){
     c.save();
     const circle=[];
     for(let i=0;i<=36;i++){
       const a=i*TAU/36;
       circle.push({x:o.x+3.5*Math.cos(a),y:o.y+3.5*Math.sin(a)});
     }
     let start=true;
     c.beginPath();
     for(const v of circle){
       const p=project(v,.06);
       if(p.d<.4){start=true;continue}
       if(start)c.moveTo(p.x,p.y);else c.lineTo(p.x,p.y);
       start=false;
     }
     c.strokeStyle=color+'c4';c.lineWidth=1.7;c.stroke();
     if(o.owner>=0&&fordSightAt(s.visibility,destination(o))){
       const to=destination(o),dir=Math.sign(to.x-o.x),points=[o];
       for(let i=1;i<Math.abs(to.x-o.x);i++)points.push({x:o.x+i*dir,y:o.y});
       points.push(to);
       line(points,color+'cd');
       for(let i=4;i<points.length;i+=6){
         if(!fordSightAt(s.visibility,points[i]))break;
         const p=project(points[i],.13),q=project(points[i-1],.13);
         if(p.d>.4&&q.d>.4)arrow(c,p.x,p.y,Math.atan2(p.y-q.y,p.x-q.x),color);
       }
       const goal=project(to,.13);
       if(goal.d>.4)diamond(c,goal.x,goal.y,8,'#102c25',color);
     }
     c.restore();
   }
   function markCargo(o,pending){
     const foot=project(o),top=project(o,pending?1.2:2.45),color=sideColor(pending?s.points[o.lane]?.owner:o.owner);
     const edge=foot.d<.4||foot.x<6||foot.x>w-6||foot.y<54||foot.y>h-7;
     const name=cargoNames[o.kind]||'商队';
     const title=pending?name+' · '+Math.max(0,Math.ceil((o.at-s.tick)/10))+'秒':
       name+' +'+o.value+(o.contested?' · 争夺':'');
     c.font='600 '+px+'px "Microsoft YaHei",sans-serif';
     const sw=Math.ceil(c.measureText(title).width)+34,sh=px+15;
     const left=sw*.5+9,right=w-left,upper=(compact?81:91)+sh*.5,lower=h-sh*.5-42;
     let x=foot.x,y=top.d>.4?Math.min(top.y,foot.y-10)-sh*.65:foot.y-sh;
     let angle=0;
     if(edge){
       // The projected point flips behind the eye. Use the camera's bearing
       // there so the edge pointer still points towards the world location.
       let dx=foot.x-w/2,dy=foot.y-h/2;
       if(foot.d<.4){
         const a=cam.yaw*Math.PI/180,X=o.x*2-84-cam.x,Z=o.y*2-50-cam.z;
         dx=X*Math.cos(a)-Z*Math.sin(a);dy=X*Math.sin(a)+Z*Math.cos(a);
       }
       angle=Math.atan2(dy,dx);
       const r=Math.min((w/2-left)/Math.max(.001,Math.abs(dx)),
         (dy<0?h/2-upper:lower-h/2)/Math.max(.001,Math.abs(dy)));
       x=w/2+dx*r;y=h/2+dy*r;
     }
     // Allocate cargo labels first. Unit tags use the same occupied zones.
     const X=clamp(x,left,right),Y=clamp(y,upper,lower);
     let best=Infinity;
     for(const row of [0,-1,1,-2,2])for(const col of [0,-1,1,-2,2]){
       const a=clamp(X+col*(sw+8),left,right),b=clamp(Y+row*(sh+10),upper,lower);
       if(a-sw/2<(compact?113:176)&&b+sh/2>h-(compact?75:113))continue;
       const cost=Math.abs(a-X)+Math.abs(b-Y);
       if(cost>=best||marks.some(m=>Math.abs(m.x-a)<(sw+m.sw)/2+6&&Math.abs(m.y-b)<sh+8))continue;
       best=cost;x=a;y=b;
     }
     if(!Number.isFinite(best)){x=X;y=Y}
     const m={obj:o,kind:'convoy',foot,edge,x,y,sw,sh,title,color,pending,angle};
     if(!edge){
       const mid=project(o,pending?.3:1.1);
       if(mid.d>.4)m.body={x:mid.x,y:mid.y,rx:Math.max(16,mid.k*1.48),ry:Math.max(16,Math.abs(mid.y-foot.y)+mid.k*.45)};
       zones.push({x:foot.x,y:foot.y-5,sw:30});
     }
     marks.push(m);zones.push(m);
   }
   function drawCargo(m){
     const {x,y,sw,sh,obj:o,color,edge,foot,pending}=m;
     const l=Math.round(x-sw/2),t=Math.round(y-sh/2),gold='#ffe09a';
     if(!edge){
       c.beginPath();c.moveTo(x,y);c.lineTo(foot.x,foot.y);
       c.lineWidth=1.2;c.strokeStyle=color+'bf';c.stroke();
       diamond(c,foot.x,foot.y,4.5,gold,'#172822');
     }
     c.fillStyle=pending?'#142923e6':'#102720f5';c.fillRect(l,t,sw,sh);
     c.strokeStyle=pending?'#c9b481':color;c.lineWidth=1.2;c.strokeRect(l+.5,t+.5,sw-1,sh-1);
     if(edge)arrow(c,l+13,y,m.angle,color);
     else diamond(c,l+13,y,5.5,pending?'#162e27':gold,pending?gold:color);
     c.font='600 '+px+'px "Microsoft YaHei",sans-serif';
     c.fillStyle=pending?'#f5daa1':'#fff6e0';c.fillText(m.title,x+8,y+.5);
     const claim=pending?s.points[o.lane]:o;
     if(claim?.progress>0){
       c.fillStyle='#10231e';c.fillRect(l,t+sh,sw,4);
       c.fillStyle=sideColor(claim.challenger);c.fillRect(l+1,t+sh,(sw-2)*clamp(claim.progress/100,0,1),3);
     }
     // Input resolves labels in reverse draw order, then bodies by depth.
     hits.push({...m,sh:Math.max(sh,36)});
   }
   if(trade){
     for(const cart of trade.carts){
       tradeRoute(cart,sideColor(cart.owner));
       markCargo(cart,false);
     }
     if(trade.next){
       const stop=s.points[trade.next.lane];
       if(stop&&!stop.hidden)ring(stop,sideColor(stop.owner),4.9);
       markCargo(trade.next,true);
     }
   }
   for(const u of s.units)if(ids.includes(u.id)&&cam.span>9){
     if(u.route?.length){
       const tail=u.waypoints?.slice((u.patrolIndex||0)+1)||[];
       line([u,...u.route,...tail],u.advance?'#ffb387':'#fff3a5');
       if(u===s.units.find(a=>ids.includes(a.id)))ring(tail.at(-1)||u.route.at(-1),'#ffe196',.82);
     }
     if(u.patrol)line(u.patrol,'#b2f0de');
     if(preview){
       if(preview.line){
         const [a,b]=preview.line;
         line([u,{x:(a.x+b.x)/2,y:(a.y+b.y)/2}],'#ffe59888');
       }else line([u,preview],'#fff4bf');
     }
     if(pins.length)line([u,...pins],'#fff6cf');
   }
   c.textBaseline='middle';c.textAlign='center';
   function tag(obj,title,color,kind,lift,bar,chosen=false,extra=''){
     const p=project(obj,lift),foot=project(obj);
     // At inspection distance the actual model is the tap target. Keep the
     // hit area, but do not cover a roof or a nearby face with callout lines.
     if(cam.span<16&&!chosen&&!extra&&!(kind==='unit'&&obj.engaged)&&
        ['unit','building','resource','camp'].includes(kind)){
       const mid=project(obj,lift*.46);
       if(mid.d>.35&&foot.d>.35){
         const rx=kind==='building'?Math.max(20,mid.k*lift*.64):kind==='resource'?22:Math.max(16,mid.k*.5);
         const ry=Math.max(18,Math.abs(mid.y-foot.y)*1.06);
         if(mid.x+rx>=0&&mid.x-rx<w&&mid.y+ry>=0&&mid.y-ry<h)
           hits.push({x:mid.x,y:mid.y,sw:24,sh:26,foot,kind,obj,body:{x:mid.x,y:mid.y,rx,ry}});
       }
       return;
     }
     if(p.d<.4||p.x<0||p.x>w||p.y<0||p.y>h){
       if(foot.d>0&&foot.x>=0&&foot.y>=0&&foot.x<=w&&foot.y<=h)hits.push({x:foot.x,y:foot.y,sw:24,sh:26,foot,kind,obj});
       return;
     }
     c.font='600 '+px+'px "Microsoft YaHei",sans-serif';
     const sw=Math.ceil(c.measureText(title).width)+16,sh=px+11;
     const margin=(compact?53:58)+sh*.5+3,center=p.y-sh*.62;
     let x=p.x,y=center,best=Infinity;
     // Stack friendly and opposing labels on separate sides of a crowded capture point.
     const dir=obj.side===0?-1:1;
     for(let i=0;i<9;i++)for(const j of [0,dir,-dir,dir*2,-dir*2]){
       const X=clamp(p.x+j*(sw*.6+18),sw/2+2,w-sw/2-2);
       const Y=center+(i%2?1:-1)*Math.ceil(i/2)*(sh+6);
       if(Y<margin||Y>h-sh*.6||X-sw/2<(compact?105:167)&&Y>h-margin-(compact?70:100))continue;
       const cost=Math.abs(X-p.x)+1.2*Math.abs(Y-center)+(Y>foot.y?9:0)+(j*dir<0?5:0);
       if(cost>=best||zones.some(q=>Math.abs(X-q.x)<(q.sw+sw)*.5+3&&Math.abs(Y-q.y)<sh+5))continue;
       x=X;y=Y;best=cost;
     }
     if(!Number.isFinite(best)){
       if(foot.y<margin||foot.y>h-margin)return;
       ring(obj,color,.64);
       hits.push({x:foot.x,y:foot.y,sw:14,sh:14,foot,kind,obj});return;
     }
     zones.push({x,y,sw});
     const l=Math.round(x-sw/2),top=Math.round(y-sh/2);
     if(Math.hypot(x-p.x,y-p.y)>sh*.9){
       c.beginPath();c.moveTo(x,y);c.lineTo(p.x,p.y);c.strokeStyle=color+'b5';c.lineWidth=1.3;c.stroke();
     }
     if(kind==='unit'&&(!chosen||ids.length>3)){
       c.strokeStyle='#15201ddd';c.lineJoin='round';c.lineWidth=3.5;c.strokeText(title,x,y+.5);
       c.fillStyle=chosen?'#ffe19a':'#fff9e7';c.fillText(title,x,y+.5);
     }else{
       c.fillStyle=chosen?'#f6d995':'#152b25ce';c.fillRect(l,top,sw,sh);
       c.fillStyle=chosen?'#1d312a':kind==='resource'||kind==='camp'?color:'#fff6df';c.fillText(title,x,y+.5);
     }
     if(bar!=null){c.fillStyle='#29261e';c.fillRect(l,top+sh,sw,3);c.fillStyle=color;c.fillRect(l,top+sh,sw*clamp(bar,0,1),3)}
     if(extra){c.fillStyle='#0d6065ee';c.fillRect(l,top-17,sw,17);c.fillStyle='#fff1bb';c.font='11px sans-serif';c.fillText(extra,x,top-8)}
     hits.push({x,y,sw,sh,foot,kind,obj});
   }
   if(lords){
     for(const r of s.resources||[])if(r.left>0){
       const color=resourceColor(r),wood=r.kind==='wood';
       const label=(wood?'木':'矿')+(cam.span<68?' '+Math.ceil(r.left):'');
       const n=hits.length;
       tag(r,label,color,'resource',wood?4.3:1.9,r.total?r.left/r.total:null);
       const foot=project(r),mid=project(r,wood?1.9:.85);
       if(mid.d>.3&&foot.d>.3){
         // Close zoom can crop the treetop label. The resource itself remains selectable.
         if(n===hits.length&&foot.x>=0&&foot.x<=w&&foot.y>0&&foot.y<h){
           hits.push({x:foot.x,y:foot.y,sw:28,sh:28,foot,kind:'resource',obj:r});
         }
         if(n<hits.length){
           const hit=hits[n];
           hit.sh=Math.max(hit.sh,32);
           hit.body={x:mid.x,y:mid.y,rx:Math.max(14,mid.k*1.95),ry:Math.max(14,Math.abs(foot.y-mid.y)+mid.k)};
         }
       }
     }
     for(const o of s.camps||[])if(!o.cleared){
       const title=(cam.span>72?'野营':o.name||'野营')+' · '+o.tier;
       tag(o,title,sideColor(2),'camp',3.4);
     }
   }else for(const q of s.points){
     if(q.hidden)continue;
     if(marks.some(m=>!m.edge&&Math.hypot(q.x-m.obj.x,q.y-m.obj.y)<1.5))continue;
     ring(q,sideColor(q.owner),4.9);
     tag(q,(q.flag>=0?'⚑ ':'')+q.name,sideColor(q.owner),'point',2,q.progress?q.progress/100:null,false,q.contested?'争夺中':'');
   }
   for(const b of s.buildings)if(b.hp>0){
     const job=b.queue[0];
     const detail=!b.ready?Math.ceil(b.left)+' 秒':job?'生产 '+Math.ceil(job.left)+'s':'';
     tag(b,FordEconomy.cost[b.kind]?.name||'建筑',sideColor(b.side),'building',b.kind==='base'?6:3,b.ready?b.hp/b.maxHp:b.progress,false,detail);
   }
   for(const u of s.units){
     const selected=ids.includes(u.id),mine=u.side===side;
     const group=mine?s.groups[side].findIndex(list=>list.includes(u.id)):-1;
     const label=(group>=0?group+1+' · ':'')+(mine?(u.patrol?'↔ ':u.escort||u.convoyId?'◈ ':u.station?'◆ ':u.advance?'› ':''):'');
     let title=u.name;
     if(lords&&mine&&u.base==='builder'&&u.harvest){
       const r=s.resources?.find(r=>r.id===u.harvest.target);
       const wood=(u.load?.kind||r?.kind)==='wood';
       title=u.harvest.phase==='return'?'运'+(wood?'木':'矿')+(u.load?.amount||''):
         u.harvest.phase==='gather'?(wood?'伐木':'采矿'):(wood?'赴林':'赴矿');
       if(selected&&r&&u.harvest.phase!=='return'&&cam.span>9)ring(r,resourceColor(r),2.3);
     }
     const mounted=u.role==='cavalry',machine=u.base==='breaker'||u.role==='cart';
     const foot=project(u),mid=project(u,mounted?1.48:machine?1.3:.95);
     if(mid.d<.35||foot.d<.1)continue;
     const rx=Math.max(12,mid.k*(mounted?1.03:machine?1.34:.44));
     const ry=Math.max(13,Math.abs(foot.y-mid.y)+mid.k*(mounted?.43:machine?.85:.17));
     if(mid.x+rx<0||mid.x-rx>w||mid.y+ry<0||mid.y-ry>h)continue;
     const n=hits.length;
     // In large formations or strategic zoom, use compact tactical counters
     // so armies stay readable without overlapping text labels.
     const dense=s.army===36&&cam.span>=25&&!(selected&&ids.length===1);
     const strategic=cam.span>=76&&!(selected&&ids.length===1);
     if(strategic){
       const icon=u.base==='builder'?'工':u.role==='cavalry'?'骑':u.role==='bow'?'弓':u.role==='cart'||u.base==='breaker'?'车':u.role==='scout'?'斥':u.base==='pike'?'枪':'盾';
       const r=selected?11:9,bx=mid.x,by=mid.y-6;
       c.fillStyle=selected?'#334d39ee':'#112420e6';
       c.strokeStyle=selected?'#ffe08a':sideColor(u.side);c.lineWidth=selected?2:1.4;
       c.fillRect(bx-r,by-r,r*2,r*2);c.strokeRect(bx-r,by-r,r*2,r*2);
       c.font='700 11px "Microsoft YaHei",sans-serif';
       c.fillStyle=selected?'#ffe8a3':'#f7f1dd';c.fillText(icon,bx,by+.5);
       c.fillStyle='#13201fd9';c.fillRect(bx-r,by+r+1,r*2,3);
       c.fillStyle=sideColor(u.side);c.fillRect(bx-r,by+r+1,r*2*clamp(u.hp/u.maxHp,0,1),3);
     }else if(dense){
       const top=project(u,mounted?3.45:2.15);
       const size=clamp(foot.k*1.7,8,22);
       c.fillStyle='#13201fd9';c.fillRect(top.x-size/2-1,top.y-3,size+2,4);
       c.fillStyle=sideColor(u.side);c.fillRect(top.x-size/2,top.y-2,size*u.hp/u.maxHp,2);
     }else if(cam.span>=16||u.waiting||u.engaged){
       tag(u,label+title,sideColor(u.side),'unit',mounted?3.6:2.3,u.hp/u.maxHp,selected&&cam.span>=16,mine?u.waiting:'');
     }
     // Labels may be culled or pushed aside. Keep the on-screen model itself
     // selectable at any zoom, including a clipped head or a hidden name.
     if(hits.length===n)hits.push({x:mid.x,y:mid.y,sw:0,sh:0,foot,kind:'unit',obj:u,unlabelled:true});
     const hit=hits[n];
     if(hit.x===foot.x&&hit.y===foot.y)hit.unlabelled=true;
     hit.body={...mid,rx,ry};
   }
   for(const [i,o] of pins.entries())tag(o,String(i+1),'#ffdf81','pin',.3);
   if(preview){
     if(preview.line){
       const [a,b]=preview.line,pa=project(a,.14),pb=project(b,.14);
       const len=Math.hypot(b.x-a.x,b.y-a.y);
       if(pa.d>.3&&pb.d>.3){
         c.save();
         c.beginPath();c.moveTo(pa.x,pa.y);c.lineTo(pb.x,pb.y);
         c.strokeStyle='#152a24cc';c.lineWidth=6;c.stroke();
         c.strokeStyle='#ffe394';c.lineWidth=2.6;c.stroke();
         diamond(c,pa.x,pa.y,5.5,'#ffe394','#172a23');
         diamond(c,pb.x,pb.y,5.5,'#ffe394','#172a23');
         const count=Math.min(Math.max(2,ids.length),18);
         for(let i=0;i<count;i++){
           const t=count>1?i/(count-1):.5;
           const pt=project({x:a.x+(b.x-a.x)*t,y:a.y+(b.y-a.y)*t},.12);
           if(pt.d>.3){
             c.beginPath();c.arc(pt.x,pt.y,3.2,0,TAU);
             c.fillStyle='#fff6d2';c.fill();
           }
         }
         if(len>=1.2){
           const mx=(a.x+b.x)/2,my=(a.y+b.y)/2;
           const lx=(b.x-a.x)/len,ly=(b.y-a.y)/len;
           let nx=-ly,ny=lx;
           const team=s.units.filter(u=>ids.includes(u.id));
           if(team.length){
             const ox=team.reduce((acc,u)=>acc+u.x,0)/team.length;
             const oy=team.reduce((acc,u)=>acc+u.y,0)/team.length;
             if(nx*(mx-ox)+ny*(my-oy)<0){nx=-nx;ny=-ny}
           }
           const m0=project({x:mx,y:my},.16),m1=project({x:mx+nx*2.6,y:my+ny*2.6},.16);
           if(m0.d>.3&&m1.d>.3){
             c.beginPath();c.moveTo(m0.x,m0.y);c.lineTo(m1.x,m1.y);
             c.strokeStyle='#96ffbe';c.lineWidth=2.6;c.stroke();
             arrow(c,m1.x,m1.y,Math.atan2(m1.y-m0.y,m1.x-m0.x),'#96ffbe',6);
           }
         }
         c.restore();
       }
     }else ring(preview,'#fff4bf');
   }
   for(const o of slots){
     if(cam.span<16&&!ids.length)continue;
     if(o.reason==='此处已有建筑')continue;
     const foot=project(o,.04),{x,y}=foot;
     if(foot.d<.3||x<0||x>w||y<45||y>h||zones.some(a=>!a.slot&&Math.abs(a.x-x)<a.sw*.5+10&&Math.abs(a.y-y)<22))continue;
     c.beginPath();c.arc(x,y,11,0,TAU);c.fillStyle='#0d6065d8';c.fill();
     c.strokeStyle='#e8ce8e';c.lineWidth=1;c.stroke();c.fillStyle='#ffebaf';
     c.font='bold '+(o.mine?12:17)+'px sans-serif';c.fillText(o.mine?'矿':'+',x,y);
     const hit={x,y,sw:26,sh:26,foot,kind:'slot',obj:o};
     if(buildingMode)hits.push(hit);else hits.unshift(hit);
   }
   if(marks.length){
     c.save();
     for(let i=marks.length-1;i>=0;i--)drawCargo(marks[i]);
     c.restore();
   }
   for(const hit of hits){
     if(hit.kind!=='building'||hit.body)continue;
     const {obj,foot}=hit;
     const centre=project(obj,obj.kind==='base'?2.7:1.8);
     if(centre.d<.1)continue;
     const k=centre.k;
     hit.body={x:centre.x,y:centre.y,rx:Math.max(11,k*(obj.kind==='base'?3.2:2.1)),
       ry:Math.max(12,Math.abs(foot.y-centre.y)+k*1.1)};
   }
   const active=drag?fordBoxIds(hits,side,drag,ids):ids;
   if(drag){
     const {a,b}=drag;
     c.fillStyle='#8eeac524';c.strokeStyle='#102923cc';c.lineWidth=3.5;
     c.fillRect(a.x,a.y,b.x-a.x,b.y-a.y);c.strokeRect(a.x,a.y,b.x-a.x,b.y-a.y);
     c.strokeStyle='#b5ffcf';c.lineWidth=1.5;c.strokeRect(a.x,a.y,b.x-a.x,b.y-a.y);
   }
   for(const hit of hits)if(hit.kind==='unit'&&active.includes(hit.obj.id)){
     const {foot:p,obj}=hit;
     const r=Math.max(8,p.k*(obj.role==='cavalry'?1.45:obj.base==='breaker'?1.58:.76));
     c.beginPath();c.ellipse(p.x,p.y,r,Math.max(4,r*Math.sin(cam.pitch*Math.PI/180)),0,0,TAU);
     c.strokeStyle='#14241fe0';c.lineWidth=4;c.stroke();
     c.strokeStyle=drag?'#96ffbe':'#ffe08a';c.lineWidth=2;c.stroke();
   }
   if(drag){
     const x=clamp(drag.a.x,44,w-44),y=clamp(drag.a.y-19,66,h-18);
     c.fillStyle='#0d6065f2';c.fillRect(x-40,y-12,80,24);
     c.font='bold 13px sans-serif';c.fillStyle='#b5ffcf';
     c.fillText('框选 '+active.length,x,y);
   }
   minimap(s,cam,active,side);return hits;
 }
}
