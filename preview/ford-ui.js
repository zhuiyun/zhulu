function mountFord(){
 'use strict';
 const root=document.getElementById('ford'),el=n=>root.querySelector('.fv-'+n);
 const stage=el('stage'),lobby=el('lobby'),board=el('play'),box=el('box'),dialog=el('dialog'),sheet=el('sheet');
 const realm=document.getElementById('realm'),lan=document.getElementById('lan'),ink=el('ink');
 const view=fordView(root),overlay=fordOverlays(el('mini')),sound=fordAudio();
 const text=(el,v)=>{if(el.textContent!==v)el.textContent=v};
 const html=(el,v)=>{if(el._last!==v){el.innerHTML=v;el._last=v}};
 const safe=x=>String(x).replace(/[<>&"'\x60]/g,'');
 const button=(act,label,style='',extra='')=>'<button data-f="'+safe(act)+'" class="'+style+'">'+label+(extra?'<small>'+extra+'</small>':'')+'</button>';
 const grid=str=>'<div class="fv-grid">'+str+'</div>';
 const fmt=t=>String(Math.floor(t/600)).padStart(2,'0')+':'+String(Math.floor(t/10)%60).padStart(2,'0');
 const esc=value=>safe(value??'');
 const modes={lords:'开疆立国',trade:'商路争夺',points:'据点争夺',base:'基地决胜'};
 const descriptions={
   lords:'一座主基地和四名工人起家。扩建营地，争夺野外图纸，摧毁对手主基地。',
   trade:'护送商队到己方河岸，先交付 8 张商票，或摧毁敌方主基地。',
   points:'第 3 分钟起控制两处据点得分。达到 420 分或摧毁敌方主基地。',
   base:'带预设部队开战。摧毁对方主基地，超时比较基地耐久。'
 };
 const worker=u=>u.base==='builder';
 let options={army:2,era:'kingdom',map:'valley',mode:'lords',seed:2718,difficulty:1,factions:['河冠','长原']};
 let s,side=1,net=null,netNote='',atHome=true,paused=true,factor=1,last=0,acc=0,since=0,saved=0;
 let visibility=null,lastWireFog=null;
 const inSight=p=>fordSightAt(visibility,p)===2;
 function refreshVisibility(){
   if(!net)visibility=FordRules.explore(s,side);
   else if(!visibility||lastWireFog!==s.fog){
     lastWireFog=s.fog;
     visibility=s.fog?.length===4335?Uint8Array.from(s.fog,Number):new Uint8Array(4335);
   }
 }
 let ids=[],intent='',pins=[],building='',plot=null,panel='',hits=[],drag=null,preview=null;
 let front=null,soloSide=1,anchor={x:0,y:0},lastSlot=-1,lastRecall=0;
 let formation='auto';
 const formations={auto:'自动',line:'横队',column:'纵队',compact:'紧凑'};
 let cam,prior,follow=0,tip='',until=0,event=null,eventUntil=0,seen=0,resultShown=false,lobbyPainted='',lastUi=0,openSheetAt=0;
 const self=()=>s.players[side],own=()=>s.units.filter(u=>u.side===side&&u.hp>0);
 const cost=FordEconomy.cost;
 function selected(){
   if(!ids.length)return [];
   const selectedIds=new Set(ids);
   return own().filter(u=>selectedIds.has(u.id));
 }
 function teamSupply(team){
   const bill=FordEconomy.upkeep(s,side,team);
   return front?'军需权重 '+bill:bill?'军需 '+bill+'/分':'自给';
 }
 // Selection can span a simulation tick or a LAN state replacement. Validate
 // every entry point against the live roster, preserving formation order.
 function controllable(list){
   if(!list.length)return [];
   const alive=new Set(own().map(u=>u.id));
   return [...new Set(list)].filter(id=>alive.has(id));
 }
 const selectedBuilding=()=>s.buildings.find(b=>b.side===side&&b.hp>0&&b.id===building);
 const running=()=>!root.hidden&&!atHome&&!document.hidden&&!s.result&&(net?!netNote:!paused&&dialog.hidden);
 const setTip=(str,ms=2400)=>{tip=str;until=performance.now()+ms;text(el('hint'),str)};
 const clearIntent=()=>{intent='';pins=[];drag=null;preview=null;plot=null};
 function focus(o,span=31,yaw=0){
   if(!o)return;
   prior={...cam};follow=0;
   cam={x:o.x*2-84,z:o.y*2-50,y:FordMap.height(o.x,o.y,s.tick)+.6,
     span,yaw,pitch:span<9?18:span<37?44:57};
 }
 function home(){
   if(net)net.leave();net=null;netNote='';root.hidden=false;atHome=true;paused=true;follow=0;
   for(const slot of [lan,realm]){slot.hidden=true;slot.replaceChildren()}
   document.documentElement.classList.add('ford-body');
   root.querySelectorAll('.fv-dialog,.fv-play,.fv-sheet').forEach(n=>n.hidden=true);
   lobby.hidden=false;panel='';clearIntent();ids=[];hits=[];event=null;
   s=FordGame.create(options);
   cam={x:60,z:3,y:2.45,pitch:20,yaw:-19,span:21};lobbyPainted='';
   const name=FordGame.maps[s.map];
   text(el('intro'),name+'　/　'+FordGame.eras[s.era]+'　/　'+(s.mode==='lords'?'四名工人':(s.army||2)+' 个单位'));
   html(lobby.querySelector('[data-f=start]'),modes[s.mode]+' <b>➝</b>');
   html(el('caption'),(s.era==='kingdom'?'合历三一二年':'合历六七二年')+' · '+s.factions[0]+' 与 '+s.factions[1]+'<small>'+descriptions[s.mode]+'</small>');
   sound.update(s,side,false,cam);
 }
 function closeBox(){dialog.hidden=true;last=performance.now()}
 function modal(title,content,canClose=true){
   box.innerHTML='<div class="fv-row"><h2>'+title+'</h2>'+(canClose?button('close','×','x'):'')+'</div>'+content;
   dialog.hidden=false;box.scrollTop=0;
 }
 function settings(){
   const select=(k,label,vals,current)=>'<label>'+label+'<select name="'+k+'">'+Object.entries(vals).map(([x,name])=>'<option value="'+x+'" '+(String(current)===x?'selected':'')+'>'+name+'</option>').join('')+'</select></label>';
   const f=Object.fromEntries(FordGame.factions.map(name=>[name,name]));
   modal('部署战局',grid(select('mode','玩法',modes,options.mode)+select('map','地图',FordGame.maps,options.map)+select('era','年代',FordGame.eras,options.era)
    +select('side','我的营地',['西岸 · 蓝','东岸 · 红'],side)+select('difficulty','电脑对手',['新手','普通','困难'],options.difficulty)
    +select('west','西岸势力',f,options.factions[0])+select('east','东岸势力',f,options.factions[1])
    +select('army','初始兵力',{2:'标准 · 每方 2 个单位',6:'增援 · 每方 6 个单位',12:'混编 · 每方 12 个单位',36:'大会战 · 每方 36 个单位'},options.army)
    +'<label>地貌种子<input type="number" name="seed" inputmode="numeric" value="'+options.seed+'"></label>')
    +'<p class="fv-rule"></p>'
    +grid(button('random','随机地貌')+button('apply','确认部署','gold')));
   const mode=box.querySelector('[name=mode]');
   mode.onchange=()=>{
     box.querySelector('[name=army]').parentElement.hidden=mode.value==='lords';
     text(el('rule'),descriptions[mode.value]);
   };
   mode.onchange();
 }
 function restore(slot){
   try{
     const loaded=FordArchive.read(slot);start(loaded.state,loaded.side,null,true);
     setTip('已读档 · 补算 '+Math.round(loaded.elapsed)+' 秒，点继续开战');
   }catch(e){modal('无法读档','<p>'+safe(e.message)+'</p>')}
 }
 function save(slot,clock=false){
   if(net||atHome)return;
   const err=front?(FordFront.save(front,localStorage,clock)?'':'全境保存失败'):FordArchive.save(s,side,slot,clock);
   if(err){
     setTip(err,4800);
     if(slot!=='auto')modal('保存失败','<p>'+safe(err)+'</p>'+button('close','留在战场','wide'));
   }
   else if(slot!=='auto'){closeBox();paused=true;setTip('战局已保存 · 点继续开战')}
   saved=s.tick;
   return !err;
 }
 function start(state,who,session=null,restorePaused=false){
   s=state;net=session;netNote='';side=who;FordGame.activate(s);closeBox();atHome=false;
   visibility=null;lastWireFog=null;refreshVisibility();
   if(net){
     net.onUpdate((fresh,note)=>{
       if(fresh&&net===session){s=fresh;FordGame.activate(s)}
       if(net===session)netNote=note||'';
     });
   }
   root.hidden=false;lan.hidden=true;paused=restorePaused;lobby.hidden=true;board.hidden=false;
   since=0;last=performance.now();acc=0;factor=1;formation='auto';seen=s.eventId;resultShown=false;event=null;
   clearIntent();hideSheet();saved=s.tick;
   ids=[];building='';prior=null;hits=[];sound.resetVoice();resetPointers();lastSlot=-1;
   focus({x:s.mode==='lords'?(side?69:15):(side?62:22),y:25},innerWidth/innerHeight<1?66:s.mode==='lords'?44:59);prior=null;
   const mobile=matchMedia('(pointer:coarse)').matches;
   const selectTip=mobile?'点角色单选 · 按住再拖动框选':'左键点选或拖框 · 右键下令';
   setTip(restorePaused?'战局暂停 · 点继续开战':selectTip+' · 派人入雾探索',5400);
   if(!net&&!restorePaused)save('auto',true);
 }
 function showSheet(title,content){
   const val='<div class="fv-row"><h2>'+title+'</h2>'+button('dismiss','×','x')+'</div>'+content;
   if(sheet._last!==val){const y=sheet.scrollTop;html(sheet,val);sheet.scrollTop=y}
   sheet.hidden=false;
   const x=anchor.x+22+sheet.offsetWidth<board.clientWidth?anchor.x+22:anchor.x-22-sheet.offsetWidth;
   sheet.style.left=clamp(x,6,Math.max(6,board.clientWidth-sheet.offsetWidth-6))+'px';
   sheet.style.top=clamp(anchor.y-sheet.offsetHeight*.36,el('bar').offsetHeight+4,board.clientHeight-sheet.offsetHeight-6)+'px';
 }
 function hideSheet(){panel='';sheet.hidden=true}
 function section(v){panel=v;sheet.scrollTop=0;openSheetAt=performance.now();refreshSheet()}
 function leaveFront(mode){
   const err=FordFront.leave(front,mode,localStorage);
   if(err)return modal('前线尚未交接','<p>'+safe(err)+'</p>'+button('finish:'+mode,'重试','wide'),false);
   front=null;atHome=true;side=soloSide;root.hidden=true;board.hidden=true;closeBox();
   sound.update(null,side,false,cam);resetPointers();hideSheet();
 }
 function menu(){
   const desc=(s.lease?.required===1?descriptions.points.replace('两处','一处'):descriptions[s.mode])+
     (s.mode==='lords'?'第 18 分钟起建筑受到的伤害增加 50%，30 分钟时依次比较基地耐久比例、野营数、剩余队伍。':'第 20 分钟结算。');
   modal(FordGame.maps[s.map]+' · '+FordGame.eras[s.era],
     '<p>'+safe(self().faction)+' · '+(side?'东岸':'西岸')+'　'+(net?'局域网对战 · 菜单不暂停':front?'全境前线 · 不可增援':'单机 · 计时暂停')+'</p><p>'+desc+'</p>'+
     grid((net||front?'':button('save','保存战局')+button('load','读取存档'))
       +button('sound','声音 · '+(sound.enabled()?'开':'关'))+button('voice','语音 · '+(sound.voiceEnabled()?'开':'关'))+button('help','操作指南')
       +(front?button('withdraw','撤回队伍')+button('finish:hold','保存并回全境'):button('exit',net?'离开房间':'存档并返回'))+button('close','回到战场','gold')));
 }
 function submit(command){
   const err=net?net.send(command):FordGame.submit(s,side,command);
   if(err){setTip(err);sound.cue('reject');return false}
   if(paused)setTip('已排入 '+s.orders.length+' 条命令 · 继续后执行');
   return true;
 }
 function go(cmd){
   if(formation!=='auto'&&['move','advance','guard','patrol','return','escort','focus'].includes(cmd.type))cmd.formation=formation;
   if(submit({...cmd,ids:ids.slice()})){clearIntent();hideSheet()}
 }
 function choose(next){
   ids=controllable(next);building='';clearIntent();hideSheet();follow=0;
   until=0;
   if(ids.length)sound.cue('select');
 }
 function group(slot,save){
   if(save){
     if(!ids.length)return setTip('请先选择己方单位');
     if(submit({type:'group',ids:[...ids],slot}))hideSheet();
     return;
   }
   const list=s.groups[side][slot];
   if(!list.length)return setTip('长按数字保存当前选择');
   choose(list);
   const now=performance.now();
   if(lastSlot===slot&&now-lastRecall<460)focus(selected()[0]);
   lastSlot=slot;lastRecall=now;
 }
 function price(c){return c.food+' 物资 · '+c.metal+' 金属 · '+c.seconds+' 秒'}
 function studyMenu(p){
   const remaining=p.study?Math.ceil((p.study.until-s.tick)/10):0;
   const progress=p.study?FordLords.branches[p.study.key].name+' · 还需 '+remaining+' 秒':p.tech.length>=p.level?
     p.level===3?'科技已齐备':'升级主基地可继续研究':p.plans?'可用图纸 '+p.plans+' 张，优先抵扣':'120 物资 · 45 金属 · 30 秒';
   return '<h3>研究　'+p.tech.length+' / '+p.level+'</h3><small>'+progress+'</small>'+grid(
     Object.entries(FordLords.branches).map(([k,r])=>button('study:'+k,r.name+
       (p.tech.includes(k)?' ✓':p.study?.key===k?' …':''),p.tech.includes(k)?'active':'',r.bonus)).join(''));
 }
 function charterMenu(p){
   const remaining=Math.ceil((p.charterReady-s.tick)/10);
   return '<h3>签约　'+(remaining>0?remaining+' 秒后可转约':'免费 · 90 秒后可转约')+'</h3>'+grid(
     button('charter:guild','商会',p.charter==='guild'?'active':'','每 30 秒 +20 物资 +5 金属')+
     button('charter:relay','驿站',p.charter==='relay'?'active':'','商队速度 +25%'));
 }
 function refreshSheet(){
   if(!panel)return;
   const p=self(),b=selectedBuilding(),catalog=FordEconomy.catalog(s,side);
   if(panel==='build'&&plot){
     const kinds=plot.free?['camp','mine','tower','workshop']:plot.mine?['mine']:['camp','tower','workshop'];
     showSheet(plot.free?'就地建造':plot.mine?'矿位':'营建地块',grid(kinds.map(k=>{
       const c=FordEconomy.quote(s,side,k);
       const reason=plot.free?FordEconomy.site(s,side,k,plot).reason:'';
       return button('buildAt:'+k,c.name+(c.level>p.level?' · '+c.level+' 级':''),'',reason?safe(reason):price(c));
     }).join('')));return;
   }
   if(panel==='upgrade'){
     const title='主基地 · '+p.level+' 级',u=p.upgrade;
     const upgrade=u?'<p>升级中　'+Math.ceil(u.left)+' 秒</p>'+button('cancelUpgrade','取消升级','wide'):
      p.level===3?'<p>已达最高等级。</p>':
      '<h3>升级主基地</h3><small>'+price(p.level===1?cost.upgrade:cost.upgrade3)+'</small>'+grid(p.level===1?
        button('level:expand','开拓','',s.mode==='lords'?'采集站交付 +25%':'采集站物资 +25%')+button('level:drill','整备','','营地用时 −15%'):
        button('level:third','升至三级','wide gold'));
     const workers=s.mode==='lords'&&b?grid(button('train:builder','训练平民　'+b.queue.length+'/3','wide gold',price(catalog.builder)+' · 自给')+
       b.queue.map((q,i)=>button('cancel:'+q.id,'取消 · '+(i?'排队中':Math.ceil(q.left)+' 秒'))).join('')):'';
     const supply='<p>现役 '+own().length+' · 每分钟消耗 '+FordEconomy.upkeep(s,side)+' 物资。'+
       (s.mode==='lords'?'平民自给。':'')+'各兵种出营后按服役时间扣除军需。'+
       ['scout','guard','bow','pike','cavalry','breaker'].map(k=>safe(catalog[k].name)+' '+catalog[k].upkeep).join('、')+' 物资/分。</p>';
     showSheet(title,workers+supply+upgrade+(s.trade?charterMenu(p):s.mode==='lords'?studyMenu(p):''));return;
   }
   if(panel==='orders'){
     if(!ids.length)return hideSheet();
     const opts={advance:'进攻移动',lineup:'画线排阵',stop:'停止',patrol:'巡逻',guard:'驻守',escort:'护送',return:'撤回',route:'途经点',shape:'队形 · '+formations[formation],near:'跟随',all:'全选',clear:'取消选择'};
     if(s.era==='kingdom'&&s.mode!=='lords')opts.flag='立旗';
     const team=selected();
     if(!team.length)return hideSheet();
     const groups=s.groups[side].map((a,i)=>button('slot:'+i,(i+1)+(a.length?' · '+a.length:''))).join('');
     showSheet(team.length===1?safe(team[0].name)+' · '+Math.ceil(team[0].hp)+'/'+team[0].maxHp:'已选 '+team.length+' 个单位',
       '<div class="fv-groups">'+groups+'</div><small>'+teamSupply(team)+' · 点数字选队，长按保存</small>'+
       grid(Object.entries(opts).map(([k,v])=>button(k,v)).join('')));return;
   }
   if(panel==='flag'){
     showSheet('立旗', '<p>二级基地、两个单位在场。20 秒内加快占领。</p>'+grid(s.points.map((o,i)=>inSight(o)?button('flagAt:'+i,o.name):'').join('')||'<p>先派人找到据点</p>'));return;
   }
   if(!b){hideSheet();setTip('需要已建成的营地或工坊');return}
   const name=cost[b.kind].name;
   if(!b.ready){
     showSheet(name+' · 施工中','<p>'+(b.paused?'等待工人到场 · ':'')+'还需 '+Math.ceil(b.left)+' 秒</p>'+button('demolish','取消施工 · 返还一半','wide'));return;
   }
   if(!['workshop','camp'].includes(b.kind)){
     if(b.kind==='base'){section('upgrade');return}
     showSheet(name,'<p>耐久 '+Math.ceil(b.hp)+' / '+b.maxHp+'</p><p>'+(b.kind==='mine'?(s.mode==='lords'?'工人可在这里就近交付木材和矿石':'持续增加物资与金属收入'):(s.mode==='lords'?'驻守周围区域并自动防御':'提供周围区域视野'))+'</p>');return;
   }
   const queue=b.queue.map((q,i)=>'<div class="fv-row fv-queue"><span>'+safe(catalog[q.kind]?.name)+'　'+(i?'排队中':Math.ceil(q.left)+' 秒')+'</span>'+
     (s.mode!=='lords'&&s.era==='industry'&&b.kind==='camp'&&p.level>1&&s.tick>=3600?(q.site!=null?'已调度':button('north:'+q.id,'北')+button('south:'+q.id,'南')):'')+button('cancel:'+q.id,'取消')+'</div>').join('');
   const cards=Object.values(catalog).filter(c=>c.building===b.kind).sort((a,b)=>a.level-b.level).map(c=>
     button('train:'+c.kind,c.name+(c.level>p.level?' · '+c.level+' 级':''),'',price(c)+' · 军需 '+FordEconomy.ration(s,c)+'/分')).join('');
   showSheet(name+' · '+b.queue.length+'/3',queue+grid(button('rally','设置集结点','wide')+cards)+(b.kind==='workshop'&&s.mode==='lords'?studyMenu(p):''));
 }
 function handle(action){
   sound.unlock();const [a,v]=action.split(':'),n=Number(v);
   const named=key=>box.querySelector('[name="'+key+'"]');
   if(a==='start')start(FordGame.create(options),side);
   else if(a==='settings')settings();
   else if(a==='random'){
     named('seed').value=1+Math.floor(Math.random()*999999);
     named('map').value=Object.keys(FordGame.maps)[2+Math.floor(Math.random()*6)];
   }else if(a==='apply'){
     side=+named('side').value;
     options={army:+named('army').value,era:named('era').value,map:named('map').value,mode:named('mode').value,
        difficulty:+named('difficulty').value,seed:(+named('seed').value>>>0)||2718,factions:[named('west').value,named('east').value]};
     home();
   }else if(a==='lan'||a==='campaign'){
     root.hidden=true;
     if(a==='lan'){lan.hidden=false;mountLan(lan,session=>start(session.state,session.side,session),home,options)}
     else {realm.hidden=false;mountRealm(realm,home,context=>{
       soloSide=side;front=FordFront.open(context);
       start(front.battle,0,null,front.paused);
     })}
   }else if(a==='close')closeBox();
   else if(a==='menu')menu();
   else if(a==='idle')findIdle();
   else if(a==='help'||a==='guide')modal('战场指挥',
     '<p><b>'+modes[s.mode]+'</b>　'+descriptions[s.mode]+'</p>'+
     '<p>军需 · 兵力没有人数上限。招募卡显示造价和每分钟消耗。选中部队查看合计开销。物资耗尽时保留现有部队，补足费用后可继续招募。全境前线按权重计入全境军粮，每 100 点每五分钟消耗 1 物资。</p>'+
     '<p>探索 · 深色浓雾代表未知区域。选中己方角色后向雾中下达移动指令。斥候看得更远，山丘和密林能阻挡视线。部队离开后，已探地形会变暗，敌人和资源的实时状态随视野消失。移动镜头不会开雾。</p>'+
     (s.mode==='lords'?'<p>工人自动往返交付。选工人后点木材或矿石可重新分工，长按空地就地建造，也可点＋建营地，点矿位建采集站。工人到场才开工，完工自动复工。木材换物资，矿石换金属。</p><p>山寨提供资源。河心古驿、书楼各有一张图纸，旧府有两张。点主基地或工坊研究全军科技，每张图纸免一次研究费。每升一级多开放一项研究。</p>':
      s.trade?'<p>选队后点预告或商队标志可接货、抢货和跟车。独占 3 秒接手，夺取他方商队需 5 秒。双方同时在场或无人护送时停驶，120 秒未送达会撤走。6 分钟后城契价值两票。</p><p>北仓增加物资，南矿增加金属，中镇加快招募。点基地可签商会或驿站契约。</p>':'')+
     '<p>手机 · 轻点己方角色单选，双点选中屏内同兵种。按住约 0.26 秒再向任意方向拖动，绿圈预览入选角色，松手确认。点地移动，点敌交战。快速拖兵可直接下令，拖空地平移，双指缩放旋转。</p>'+
     '<p>电脑 · 左键单选或拉框，Shift 加选，右键移动、交战或护送，中键拖图，滚轮缩放。Shift + 右键追加路径，A 进攻移动，S 停止，P 巡逻，F 跟随，空格全景，Esc 取消。Ctrl + 1~3 保存编队，按数字召回。</p>'+
     '<p>按住角色不拖动，松手打开就地命令。巡逻或途经时依次点位置，再点最后一个标记确认，长按空地取消。长按小地图切换全景。</p>'+
     (front?'<p>前线与全境同步保存，撤回会结束本次接管。</p>':'<p>未选兵时点空地标记建造，点营地或工坊训练，点主基地升级。营造队靠近受损建筑会自动维修。</p>')+
     '<h3>美术署名</h3><p style="overflow-wrap:anywhere">Plate Armour Knight · vinish.dev<br>https://vinish.dev/free-3d-models/knights<br>Samurai Warrior · vinish.dev<br>https://vinish.dev/free-3d-models/samurai-and-ninja<br>保留原网格，合并贴图，适配骑姿、阵营色与动作。<br>War Horse · vinish.dev<br>https://vinish.dev/free-3d-models/horses<br>已减面、合并贴图并适配骑乘姿态。<br>Grass / Sand / Farmland Terrain Tile · vinish.dev<br>https://vinish.dev/free-3d-models/terrain-tiles<br>已提取地表、减面并替换材质。<br>以上作品采用 CC BY 4.0 · https://creativecommons.org/licenses/by/4.0/<br>其他模型来源包括 Mint、System G6、mujtaba-io、Kenney 与 Quaternius。</p>'+button(atHome?'close':'menu','返回','wide gold'));
   else if(a==='finish')leaveFront(v);
   else if(a==='withdraw')modal('撤回队伍？','<p>幸存队伍将返回全境，本次前线战斗结束。</p>'+grid(button('close','留在这里')+button('finish:withdraw','确认撤回')));
   else if(a==='voice'){sound.toggleVoice();menu()}
   else if(a==='sound'){sound.toggle();menu()}
   else if(a==='exit'){
     if(net)return modal('离开局域网对战','<p>离开后本局将中断。</p>'+grid(button('close','取消')+button('leave','确认离开','gold')));
     if(!save('auto'))return modal('自动存档未成功','<p>本局最新进度无法写入。可以留在战场重试，或放弃这段进度。</p>'+grid(button('close','返回战场')+button('leave','放弃进度退出')));
     home();
   }else if(a==='leave')home();
   else if(a==='time'){if(net||front)return;factor=factor===1?2:factor===2?4:factor===4?.5:1;setTip('时间速度 ×'+factor)}
   else if(a==='pause'){if(net)return;paused=!paused;last=performance.now();save('auto',!paused);setTip(paused?'已暂停 · 仍可排入命令':'战局继续')}
   else if(a==='save'||a==='load'){
     const files=FordArchive.list(),saving=a==='save';
     const slots=saving?['manual1','manual2','manual3']:['auto','auto1','auto2','manual1','manual2','manual3'];
     const labels=['自动档','自动档 · 前一次','自动档 · 前两次','手动档 1','手动档 2','手动档 3'];
     modal(saving?'保存并暂停':'选择存档',grid(slots.map((slot,i)=>{
       const file=files.find(o=>o.slot===slot);
       if(!file&&!saving)return '';
       return button((saving?(file?'overwrite:':'store:'):'read:')+slot,labels[i+(saving?3:0)],saving?'wide':'',file?safe(file.description):'空位');
     }).join('')||'<p>还没有存档。</p>'));
   }else if(a==='overwrite')modal('覆盖这份手动档？',grid(button('save','返回')+button('store:'+v,'确认覆盖','gold')));
   else if(a==='store')save(v);
   else if(a==='read')restore(v);
   else if(a==='again')start(FordGame.create({...options,army:s.army||2,map:s.map,era:s.era,factions:s.factions,mode:s.mode,seed:s.seed,difficulty:s.difficulty}),1-side);
   else if(a==='overview'){focus({x:42,y:25},Math.max(93,220/(innerWidth/innerHeight)/Math.max(1,1.37*innerHeight/innerWidth)));cam.pitch=67}
   else if(a==='back'){
     if(prior){const was={...cam};cam=prior;prior=was;follow=0}
     else focus({x:side?68:16,y:25},44);
   }else if(a==='near'){
     const u=selected()[0]||own()[0];
     if(!u)return setTip('没有可跟随的小队');
     hideSheet();focus(u,5.5,side?-36:36);cam.y=1.15+FordMap.height(u.x,u.y,s.tick);follow=u.id;
   }else if(a==='all')choose(own().map(u=>u.id));
   else if(a==='army'){
     const fighters=own().filter(u=>!worker(u));
     const list=(fighters.length?fighters:own()).map(u=>u.id);
     if(!list.length)return setTip('暂无可指挥单位');
     choose(list);
     setTip(fighters.length?'已选全部战兵 '+list.length+' 个 · 可点「排阵」划定战线':'已选全部单位 '+list.length+' 个');
   }else if(a==='lineup'){
     if(intent==='lineup'){clearIntent();setTip('已退出画线排阵');updateHud(performance.now());return}
     if(!ids.length){
       const fighters=own().filter(u=>!worker(u));
       if(fighters.length)choose(fighters.map(u=>u.id));
     }
     if(!ids.length)return setTip('请先选择要布阵的部队');
     hideSheet();clearIntent();intent='lineup';until=0;
     setTip('在地面拖动划出战线 · 盾前弓后自动排阵',4200);
   }else if(a==='homebase'){
     if(front)return setTip('全境前线 · 无法增援');
     const base=s.buildings.find(b=>b.side===side&&b.hp>0&&b.kind==='base');
     if(!base)return setTip('主基地已失守');
     choose([]);building=base.id;anchor={x:board.clientWidth-340,y:board.clientHeight-260};
     section('upgrade');
   }else if(a==='zoomview'){
     handle(cam.span>75?'back':'overview');return;
   }
   else if(a==='slot'){
     group(n,false);
   }else if(a==='stop'||a==='return')go({type:a});
   else if(a==='clear')choose([]);
   else if(a==='dismiss'){hideSheet();clearIntent()}
   else if(a==='ok'){
     if(pins.length)go({type:intent==='patrol'?'patrol':'move',points:pins});
     else setTip('先点地图添加位置');
   }else if(['advance','patrol','guard','escort','route','rally'].includes(a)){
     hideSheet();clearIntent();intent=a;until=0;
   }else if(a==='shape'){
     const keys=Object.keys(formations);formation=keys[(keys.indexOf(formation)+1)%keys.length];refreshSheet();
     setTip('下次行军使用'+formations[formation]+'队形');
   }else if(a==='flag'){clearIntent();section(a)}
   else if(a==='flagAt'){submit({type:'flag',point:n});hideSheet()}
   else if(a==='buildAt'&&plot){
     const chosen=s.mode==='lords'&&selected().find(u=>worker(u)&&!u.buildSite);
     const site=plot.free?FordEconomy.site(s,side,v,plot,chosen?.id):FordEconomy.slots(s,side,v).find(q=>q.id===plot.id);
     if(site?.reason)return setTip(site.reason);
     if(site&&submit({type:'build',kind:v,...(plot.free?{point:xy(plot)}:{slot:plot.id}),...(chosen?{worker:chosen.id}:{})})){clearIntent();hideSheet()}
   }else if(a==='train')submit({type:'train',kind:v,building});
   else if(a==='cancel')submit({type:'cancelTrain',building,order:v});
   else if(a==='north'||a==='south')submit({type:'dispatch',building,order:v,site:a==='north'?0:2});
   else if(a==='study')submit({type:'research',branch:v});
   else if(a==='charter')submit({type:'charter',branch:v});
   else if(a==='level'){submit({type:'upgrade',branch:v});hideSheet()}
   else if(a==='cancelUpgrade'){submit({type:a});hideSheet()}
   else if(a==='demolish'){submit({type:'cancelBuild',building});hideSheet()}
   updateHud(performance.now());
 }
 let groupPress=null;
 root.addEventListener('pointerdown',e=>{
   const key=e.target.closest('[data-f^="slot:"]');
   groupPress=key?{key,start:performance.now()}:null;
 });
 root.oncontextmenu=e=>e.preventDefault();
 root.addEventListener('click',e=>{
   const b=e.target.closest('[data-f]');
   if(!b||b.disabled)return;
   if(groupPress?.key===b&&performance.now()-groupPress.start>450)group(+b.dataset.f.split(':')[1],true);
   else handle(b.dataset.f);
   groupPress=null;
 });
 const at=p=>fordHit(hits,p),boxDelay=260;
 const xy=o=>({x:o.x,y:o.y});
 function order(p,hit,direct=false,append=false){
   const o=hit?.obj,k=hit?.kind,dest=o?xy(o):view.pick(p.x,p.y);
   if(!dest)return setTip('请点地图内的目标');
   if(intent==='rally'||(direct&&!ids.length&&selectedBuilding()?.queue&&['camp','workshop'].includes(selectedBuilding().kind))){
     if(submit({type:'rally',building,point:dest})){clearIntent();hideSheet()}return;
   }
   if(!ids.length)return;
   if(intent==='escort'){
     if(!o||!['unit','building'].includes(k)||o.side!==side||ids.includes(o.id))return setTip('选择其他友军护送');
     return go({type:'escort',target:o.id});
   }
   if(intent==='advance')return go({type:'advance',points:[dest]});
   if(intent==='lineup')return go({type:'move',points:[dest],formation:'line'});
   if(intent==='guard')return go({type:'guard',points:[dest]});
   if(intent==='patrol'||intent==='route'){
     if(k==='pin'&&o===pins.at(-1))return handle('ok');
     if(!FordMap.canWalk(dest.x,dest.y,'guard',s.tick))return setTip('此处不可通行');
     pins.push(dest);sound.cue('select');
     if(pins.length>=(intent==='patrol'?6:4))handle('ok');
     return;
   }
   if(k==='resource'&&selected().some(worker))return go({type:'gather',target:o.id});
   if(k==='convoy')return go({type:'convoy',target:o.id});
   if(k==='camp')return go({type:'advance',points:[dest]});
   if(k==='unit'||k==='building'){
     if(o.side!==side)return go({type:'focus',target:o.id});
     if(k==='unit')return ids.includes(o.id)?undefined:go({type:'escort',target:o.id});
   }
   go({type:append?'append':'move',points:[dest]});
 }
 const fingers=new Map();
 let hold=null,gesture=false,previous={time:0},miniDown=0;
 const pos=e=>{const b=ink.getBoundingClientRect();return {x:e.clientX-b.left,y:e.clientY-b.top}};
 const gap=(a,b)=>Math.hypot(a.x-b.x,a.y-b.y);
 function tap(p,h,e){
   const hit=h.hit,o=hit?.obj,k=hit?.kind,now=performance.now();
   const long=now-h.when>=420,twice=previous.time&&now-previous.time<330&&previous.id===o?.id&&gap(previous.p,p)<28;
   previous={time:now,p,id:o?.id};anchor=p;
   if(h.mode==='pan'&&!h.touch)return;
   if(intent&&long){clearIntent();return setTip('已取消指令')}
   if(intent&&h.mode==='command'){clearIntent();return}
   if(intent||h.mode==='command')return order(p,hit,true,e.shiftKey);
   if(k==='unit'&&o.side===side){
     if(!own().some(u=>u.id===o.id))return;
     if(long){
       if(!ids.includes(o.id))choose([o.id]);
       return section('orders');
     }
     if(e.shiftKey)return choose(ids.includes(o.id)?ids.filter(id=>id!==o.id):ids.concat(o.id));
     if(twice){
       return choose(hits.filter(v=>v.kind==='unit'&&v.obj.side===side&&v.obj.kind===o.kind&&
         [v.body,v.foot].some(p=>p&&p.x>=0&&p.x<ink.clientWidth&&p.y>=0&&p.y<ink.clientHeight)).map(v=>v.obj.id));
     }
     const remove=h.touch&&ids.length===1&&ids[0]===o.id;
     choose(remove?[]:[o.id]);
     if(!remove&&s.mode==='lords'&&worker(o))setTip('已选工人 · 点资源采集 · 长按空地建造');
     return;
   }
   if(k==='building'&&o.side===side){
     if(h.touch&&selected().some(u=>u.base==='builder')&&(o.hp<o.maxHp||!o.ready))return order(p,hit);
     choose([]);building=o.id;
     if(front)return setTip('全境前线 · 无增援');
     return section('building');
   }
   if(long&&!k&&s.mode==='lords'&&selected().some(worker)){
     const site=view.pick(p.x,p.y);
     if(!site)return setTip('请在地图内选择空地');
     if(!inSight(site))return setTip('先派人探索，保持视野后再建造');
     clearIntent();plot={free:true,x:Math.round(site.x),y:Math.round(site.y)};
     return section('build');
   }
   if(long){choose([]);return}
   if(!sheet.hidden){choose([]);return}
   if(k==='slot'&&(!ids.length||s.mode==='lords'&&selected().some(worker))){
     if(!ids.length)choose([]);
     plot=o;return section('build');
   }
   if(h.touch&&ids.length)return order(p,hit);
   choose([]);
   if(k==='convoy'){
     if(hit.edge)focus(o,44);
     const until=o.at!=null?'发车倒计时 '+Math.ceil((o.at-s.tick)/10)+' 秒':o.contested?'争夺中':o.moving?'正在运送':'等待护送';
     setTip(FordTrade.names[o.lane]+' · '+o.value+' 票 · '+until);
   }else if(k==='resource')setTip((o.kind==='wood'?'林场 · 木材换物资':'矿区 · 矿石换金属')+' · 剩余 '+o.left);
   else if(k==='camp')setTip(o.name+' · '+(o.tier>1?'图纸 ×'+(o.tier-1)+' 和物资':'物资与金属')+' · 派队前往');
   else if(k==='point')focus(o);
   else if(k==='unit'||k==='building')setTip(safe(o.name||cost[o.kind]?.name)+' · '+Math.ceil(o.hp)+' / '+o.maxHp);
   else if(twice&&h.touch)handle(cam.span>80?'back':'overview');
 }
 function zoom(value){
   cam.span=clamp(value,3.4,165);cam.pitch=clamp(16+cam.span*.73,17,68);
   cam.y=cam.span<12?1.2+FordMap.height(clamp(42+cam.x/2,0,84),clamp(25+cam.z/2,0,50),s.tick):.65;
 }
 function resetPointers(){
   fingers.clear();hold=null;gesture=false;drag=null;preview=null;previous={time:0};
 }
 ink.onpointerdown=e=>{
   if(atHome||!dialog.hidden)return;
   sound.unlock();const p=pos(e);ink.setPointerCapture(e.pointerId);fingers.set(e.pointerId,p);
   if(fingers.size===1){
     const touch=e.pointerType!=='mouse',hit=at(p);
     const mode=e.button===2?'command':(e.button===1||e.altKey)?'pan':intent==='lineup'?'lineup':touch?'touch':'box';
     const world=mode==='lineup'?view.pick(p.x,p.y):null;
     hold={from:p,cam:{...cam},moved:false,mode,hit,touch,when:performance.now(),world};
   }else{
     const [a,b]=[...fingers.values()];
     gesture={pivot:view.pick((a.x+b.x)/2,(a.y+b.y)/2),from:Math.max(2,gap(a,b)),angle:Math.atan2(b.y-a.y,b.x-a.x),cam:{...cam}};
     hold=null;drag=null;preview=null;hideSheet();previous={time:0};
   }
 };
 ink.onpointermove=e=>{
   if(!fingers.has(e.pointerId))return;
   const q=pos(e);fingers.set(e.pointerId,q);
   if(gesture&&fingers.size>=2){
     const [a,b]=[...fingers.values()];follow=0;
     cam.yaw=gesture.cam.yaw+(Math.atan2(b.y-a.y,b.x-a.x)-gesture.angle)*180/Math.PI;
     zoom(gesture.cam.span*gesture.from/Math.max(2,gap(a,b)));
     correctPivot(gesture.pivot,{x:(a.x+b.x)/2,y:(a.y+b.y)/2});return;
   }
   if(!hold||gesture)return;
   const dx=q.x-hold.from.x,dy=q.y-hold.from.y;
   if(!hold.moved){
     if(Math.hypot(dx,dy)<(hold.touch?10:5))return;
     hold.moved=true;follow=0;hideSheet();previous={time:0};
     if(hold.mode==='touch'){
       const hit=hold.hit;
       if(performance.now()-hold.when>=boxDelay)hold.mode='box';
       else if(!intent&&hit?.kind==='unit'&&hit.obj.side===side){
         hold.mode='command';
         if(!ids.includes(hit.obj.id))choose([hit.obj.id]);
       }else hold.mode='pan';
     }
   }
   if(hold.mode==='lineup'){
     const dest=view.pick(q.x,q.y);
     if(hold.world&&dest)preview={line:[hold.world,dest]};
     return;
   }
   if(hold.mode==='box'){drag={a:hold.from,b:q,append:e.shiftKey};return}
   if(hold.mode==='command'){preview=view.pick(q.x,q.y);return}
   const a=cam.yaw*Math.PI/180,k=cam.span/ink.clientHeight;
   cam.x=clamp(hold.cam.x-k*(dx*Math.cos(a)+dy*Math.sin(a)),-84,84);
   cam.z=clamp(hold.cam.z-k*(dy*Math.cos(a)-dx*Math.sin(a)),-50,50);
 };
 function end(e,cancel){
   if(!fingers.has(e.pointerId))return;
   fingers.delete(e.pointerId);
   if(!cancel&&!gesture&&hold&&!atHome&&dialog.hidden){
     const p=pos(e);
     if(drag){
       choose(fordBoxIds(hits,side,{...drag,b:p,append:e.shiftKey},ids));
       if(!ids.length)setTip('框内没有己方单位',1000);
     }else if(!hold.moved)tap(p,hold,e);
     else if(hold.mode==='lineup'&&hold.world){
       const dest=view.pick(p.x,p.y);
       if(dest&&Math.hypot(dest.x-hold.world.x,dest.y-hold.world.y)>=1.2){
         go({type:'move',points:[{x:(hold.world.x+dest.x)/2,y:(hold.world.y+dest.y)/2}],formation:'line',line:[hold.world,dest]});
       }else if(dest)go({type:'move',points:[dest],formation:'line'});
     }else if(hold.mode==='command'&&document.elementFromPoint(e.clientX,e.clientY)===ink)order(p,at(p),true,e.shiftKey);
   }
   if(!fingers.size)gesture=false;
   hold=null;drag=null;preview=null;
 }
 ink.onpointerup=e=>end(e,false);ink.onpointercancel=e=>end(e,true);
 ink.onlostpointercapture=e=>end(e,true);
 function correctPivot(pivot,screen){
   if(!pivot)return;
   const other=view.pick(screen.x,screen.y,cam);
   if(!other)return;
   cam.x=clamp(cam.x+2*(pivot.x-other.x),-84,84);
   cam.z=clamp(cam.z+2*(pivot.y-other.y),-50,50);
 }
 ink.onwheel=e=>{
   e.preventDefault();hideSheet();follow=0;
   const screen=pos(e),pivot=view.pick(screen.x,screen.y);
   zoom(cam.span*Math.exp(e.deltaY*.001));correctPivot(pivot,screen);
 };
 const mini=el('mini');
 mini.onpointerdown=()=>{miniDown=performance.now()};
 mini.oncontextmenu=e=>e.preventDefault();
 mini.onpointerup=e=>{
   const r=mini.getBoundingClientRect(),p={x:clamp(84*(e.clientX-r.left)/r.width,0,84),y:clamp(50*(e.clientY-r.top)/r.height,0,50)};
   hideSheet();
   if(e.button===2&&ids.length)return go({type:'move',points:[p]});
   if(performance.now()-miniDown>420)return handle(cam.span>80?'back':'overview');
   focus(p,clamp(cam.span,18,57),cam.yaw);
 };
 window.addEventListener('blur',resetPointers);
 window.addEventListener('keydown',e=>{
   if(atHome||root.hidden||e.repeat||e.altKey||e.metaKey)return;
   const k=e.key.toLowerCase();
   if(!dialog.hidden){if(k==='escape'&&box.querySelector('[data-f=close]'))closeBox();return}
   if(/^[123]$/.test(k)){e.preventDefault();return group(+k-1,e.ctrlKey)}
   if(e.ctrlKey)return;
   if(k==='escape'){if(hold||gesture)resetPointers();else if(intent||panel){hideSheet();clearIntent()}else choose([])}
   else if(k===' '){e.preventDefault();handle(cam.span>80?'back':'overview')}
   else if(k==='h')focus({x:side?74:10,y:25});
   else if(k==='.'&&s.mode==='lords')findIdle();
   else if(k==='enter'&&pins.length)handle('ok');
   else if(k==='backspace'&&pins.length)pins.pop();
   else if(ids.length&&['s','p','f','g','a','l'].includes(k))handle(({a:'advance',s:'stop',p:'patrol',f:'near',g:'guard',l:'lineup'})[k]);
 });
 function findIdle(){
   const units=own().filter(u=>worker(u)&&!u.buildSite&&!u.harvest&&!u.route?.length);
   if(!units.length)return setTip('暂无空闲工人');
   const u=units[(units.findIndex(u=>ids.includes(u.id))+1)%units.length];
   choose([u.id]);focus(u,31);setTip('空闲工人 · 点木材或矿石开始采集');
 }
 function updateHud(now){
   if(atHome)return;
   const p=self();
   ids=controllable(ids);
   if(!ids.length&&['advance','patrol','route','escort','guard','lineup'].includes(intent))clearIntent();
   const score=s.points.map(q=>'<i style="background:'+(inSight(q)&&['#69b5f1','#fb795b'][q.owner]||'transparent')+'"></i>').join('');
   const goal=s.mode==='base'?'基地决胜':s.tick<1800?'3 分钟起计分':'目标 420';
   if(front)html(el('budget'),'<span>前线 · '+own().length+' 队</span>');
   else{
     const bill=FordEconomy.upkeep(s,side),inc=FordEconomy.income(s,side).food,netRate=Math.round(inc-bill);
     const rateTag=s.mode==='lords'?(bill>0&&p.food<bill?'<em class="fv-net neg">告急</em>':''):
       '<em class="fv-net '+(netRate>=0?'pos':'neg')+'">'+(netRate>=0?'+':'')+netRate+'</em>';
     html(el('budget'),'<span><b>物资</b>'+Math.floor(p.food)+'</span><span><b>金属</b>'+Math.floor(p.metal)+'</span><span><b>在场</b>'+own().length+'</span><span><b>军需</b>'+bill+'/分'+rateTag+'</span>');
   }
   const quick=el('quick');
   if(quick){
     const lineBtn=quick.querySelector('[data-f="lineup"]');
     const baseBtn=quick.querySelector('[data-f="homebase"]');
     const zoomBtn=quick.querySelector('[data-f="zoomview"]');
     if(lineBtn)lineBtn.classList.toggle('active',intent==='lineup');
     if(baseBtn)baseBtn.hidden=!!front;
     if(zoomBtn)text(zoomBtn,cam.span>75?'返回':'全景');
   }
   if(s.mode==='lords'){
     const idle=own().filter(u=>worker(u)&&!u.harvest&&!u.buildSite&&!u.route?.length).length;
     const summary=idle?'空闲 '+idle+' 人':p.study?FordLords.branches[p.study.key].name+' '+Math.ceil((p.study.until-s.tick)/10)+' 秒':
       s.tick>=FordLords.late?'决战期':'图纸 '+p.plans;
     html(el('score'),'<span class="fv-status">主城 '+p.level+' 级<small>摧毁对方主城</small></span><span class="fv-status"'+(idle?' data-f="idle" role="button" aria-label="定位空闲工人"':'')+'>'+summary+'<small>科技 '+p.tech.length+' / '+p.level+'</small></span>');
   }else{
     const next=s.trade?.next;
     const title=next?FordTrade.names[next.lane]+' '+Math.ceil((next.at-s.tick)/10)+'s':'末班已发';
     html(el('score'),'<span style="color:#89c8ff">'+Number(s.score[0])+'</span><span>'+(s.trade?'<b class="fv-status">'+title+'</b><small>商票目标 8</small>':score+'<small>'+goal+'</small>')+'</span><span style="color:#ff987e">'+Number(s.score[1])+'</span>');
   }
   text(el('clock'),fmt(s.tick)+(net?' 联机':' ×'+factor));text(el('bar').querySelector('[data-f="pause"]'),paused?'继续':'暂停');
   el('bar').querySelector('[data-f="pause"]').hidden=!!net;
   const hint={advance:'点进攻移动终点 · 遇敌停下，脱离后继续',lineup:'在地面拖动划出战线 · 松手后按盾前弓后自动排阵',patrol:'点巡逻位置，再点末点确认',route:'点途经位置，再点末点确认',
    guard:'点要驻守的位置',escort:'选择要护送的小队',rally:'点新队的集结位置'}[intent]||'';
   if(!sheet.hidden&&!sheet.matches(':active')&&now-openSheetAt>500){refreshSheet();openSheetAt=now}
   const ready=hold?.mode==='touch'&&!hold.moved&&now-hold.when>=boxDelay;
   const team=selected(),unit=team.length===1&&team[0];
   const label=unit?unit.name+' · '+Math.ceil(unit.hp)+' / '+unit.maxHp:'已选 '+team.length+' 个单位';
   const selection=team.length?label+' · '+teamSupply(team):'';
   const status=paused?'暂停中 · '+s.orders.length+' 条待执行':follow?'跟随中 · 拖动解除':'';
   text(el('hint'),netNote||(drag?'松手确认框选':ready?'拖动框选 · 双指取消':now<until?tip:hint||[selection,status].filter(Boolean).join('　')));
   el('event').hidden=!event||eventUntil<now;
   if(!el('event').hidden)text(el('event'),event.text);
 }
 function notify(now){
   for(const e of s.events)if(e.id>seen&&(e.side===side||e.side===-1)){
     if(e.code!=='fight'||now>eventUntil){
       if(e.code==='order'||e.code==='reject')setTip(e.text);
       else {event=e;eventUntil=now+(e.code==='tide'?6400:2600)}
       sound.cue(e.code,e,s.era,s.result?.winner===side?'victory':s.result?.winner===-1?'draw':'defeat');
     }
   }
   seen=s.eventId;
   if(s.result&&!resultShown){
     resultShown=true;const won=s.result.winner===side;
     if(!net)save('auto');
     modal(s.result.winner<0?'双方平局':won?'战局胜利':'战局失利',
       '<p>'+safe(s.result.reason)+'　'+fmt(s.tick)+'</p><p>'+
       (s.mode==='lords'?'主城 '+self().level+' 级　清理 '+self().cleared+' 座营地　研究 '+self().tech.length+' 项':
       (s.trade?'商票 · ':'')+'西岸 '+Number(s.score[0])+'　/　东岸 '+Number(s.score[1]))+'</p>'+
       grid(front?button('finish:result','带队返回全境','wide gold'):button('leave','返回首页')+(net?'':button('again','换边再战','gold'))),false);
   }
 }
 function render(now){
   requestAnimationFrame(render);
   if(root.hidden||document.hidden)return;
   const delay=now-last;last=now;
   if(atHome){
     const key=[innerWidth,innerHeight,view.revision||0].join();
     if(lobbyPainted!==key){view.draw(s,cam,now);lobbyPainted=key}
     return;
   }
   if(!net&&running()){
     acc+=Math.max(0,delay)*factor;
     while(acc>=100&&!s.result){if(front)FordFront.step(front);else FordGame.step(s,[1-side]);acc-=100}
     if(s.tick-saved>=100&&!s.result)save('auto',true);
   }
   if(now-lastUi<(view.fast?30:92))return;
   lastUi=now;refreshVisibility();notify(now);updateHud(now);sound.update(s,side,running(),cam);
   if(follow){
     const u=s.units.find(x=>x.id===follow);
     if(u)Object.assign(cam,{x:u.x*2-84,z:u.y*2-50,y:FordMap.height(u.x,u.y,s.tick)+1.15});
     else follow=0;
   }
   const visible=fordSightView(s,side,visibility,!!net);
   const scene=view.draw(visible,cam,now,net?(running()?null:0):(s.result?0:acc/100),net||s);
   const plots=front||(ids.length&&!(s.mode==='lords'&&selected().some(worker)))||intent||cam.span>78?[]:FordEconomy.slots(s,side,'camp')
     .concat(FordEconomy.slots(s,side,'mine').map(v=>({...v,mine:true})));
   if(scene)hits=overlay(scene,visible,side,cam,ids,plots.filter(inSight),pins,drag,preview||(panel==='build'?plot:null));
 }
 function suspend(){
   resetPointers();
   if(atHome||root.hidden||net||since)return;
   const active=!paused&&dialog.hidden&&!s.result;
   since=active?Date.now():0;save('auto',active);sound.update(null,side,false,cam);
 }
 function resume(){
   last=performance.now();
   if(since&&!atHome&&!net){
     const elapsed=front?FordFront.catchUp(front,Date.now()-since):FordArchive.catchUp(s,side,Date.now()-since);since=0;
     seen=s.eventId;save('auto',!s.result);setTip('离开期间推进 '+Math.floor(elapsed)+' 秒');
   }
 }
 document.addEventListener('visibilitychange',()=>document.hidden?suspend():resume());
 window.addEventListener('pagehide',suspend);window.addEventListener('pageshow',resume);
 home();
 if(['#lan','#realm'].includes(location.hash))handle({'#lan':'lan','#realm':'campaign'}[location.hash]);
 requestAnimationFrame(render);
}
