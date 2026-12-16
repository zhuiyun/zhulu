// One phone owns the authoritative simulation. The other exchanges bounded
// JSON messages via the local Android bridge. Neither seat runs an AI.
const FordLan = (() => {
  'use strict';
  const protocol=1,port=31718, requestLimit=4096,replyLimit=524288;
  const record=v=>v && typeof v==='object' && !Array.isArray(v);
  const token=()=>Array.from(globalThis.crypto.getRandomValues(new Uint32Array(4)),
    v=>v.toString(16).padStart(8,'0')).join('');
  const point=p=>record(p)&&Object.keys(p).length===2&&Number.isFinite(p.x)&&Number.isFinite(p.y)
    &&p.x>=0&&p.x<=84&&p.y>=0&&p.y<=50;
  const uid=n=>Number.isSafeInteger(n)&&n>0;
  const bid=id=>typeof id==='string'&&/^b[0-9]{1,6}$/.test(id);
  const anyId=id=>uid(id)||bid(id);
  const fields=(obj,allowed)=>Object.keys(obj).every(k=>allowed.includes(k));
  const size=text=>new TextEncoder().encode(text).length;
  const copy=v=>JSON.parse(JSON.stringify(v));
  let nextRequest=0;

  function validCommand(c){
    if(!record(c)||typeof c.type!=='string')return false;
    const shaped=['move','advance','convoy','guard','patrol','return','escort','focus'].includes(c.type);
    if(shaped&&c.formation!==undefined&&!['auto','line','column','compact'].includes(c.formation))return false;
    const keys=(...list)=>fields(c,['type',...list,...(shaped?['formation']:[])]);
    const squad=()=>Array.isArray(c.ids)&&c.ids.length>0&&
      c.ids.every(uid)&&new Set(c.ids).size===c.ids.length;
    const order=()=>bid(c.building)&&typeof c.order==='string'&&/^q[0-9]{1,6}$/.test(c.order);
    const kind=()=>typeof c.kind==='string'&&/^[a-z]{1,15}$/.test(c.kind)&&c.kind!=='constructor';
    switch(c.type){
      case 'gather':return keys('ids','target')&&squad()&&typeof c.target==='string'&&/^r([1-9]|1[0-2])$/.test(c.target);
      case 'research':return keys('branch')&&['craft','march','care'].includes(c.branch);
      case 'charter':return keys('branch')&&['guild','relay'].includes(c.branch);
      case 'convoy':return keys('ids','target')&&squad()&&uid(c.target)&&c.target<=18;
      case 'append':return keys('ids','points')&&squad()&&Array.isArray(c.points)&&c.points.length===1&&point(c.points[0]);
      case 'move':case 'advance':case 'guard':case 'patrol':
        return keys('ids','points')&&squad()&&Array.isArray(c.points)&&c.points.length>=1&&
          c.points.length<=6&&c.points.every(point);
      case 'return':case 'stop':return keys('ids')&&squad();
      case 'escort':case 'focus':return keys('ids','target')&&squad()&&anyId(c.target);
      case 'group':return keys('ids','slot')&&squad()&&[0,1,2].includes(c.slot);
      case 'flag':return keys('point')&&[0,1,2].includes(c.point);
      case 'rally':return keys('building','point')&&bid(c.building)&&point(c.point);
      case 'upgrade':return keys('branch')&&[undefined,'expand','drill','third'].includes(c.branch);
      case 'cancelUpgrade':return keys();
      case 'cancelTrain':return keys('building','order')&&order();
      case 'cancelBuild':return keys('building')&&bid(c.building);
      case 'dispatch':return keys('building','order','site')&&order()&&[0,2].includes(c.site);
      case 'train':return keys('building','kind')&&bid(c.building)&&kind();
      case 'build':return (c.worker===undefined||uid(c.worker))&&kind()&&
        (keys('point','kind','worker')&&point(c.point)||keys('slot','kind','worker')&&typeof c.slot==='string'&&
         /^(0|1)-(land[0-5]|home|outer)$/.test(c.slot));
      default:return false;
    }
  }
  function addressOf(input){
    const parts=String(input).trim().replace(/:31718$/,'').split('.');
    if(parts.length!==4||!parts.every(n=>/^(0|[1-9][0-9]{0,2})$/.test(n)&&+n<=255))return '';
    const [a,b]=parts.map(Number);
    if(!(a===10||a===192&&b===168||a===172&&b>=16&&b<=31))return '';
    return parts.join('.')+':'+port;
  }

  function createHost(options={}){
    const game=FordGame.create(options);
    const code=String(parseInt(token().slice(0,8),16)%900000+100000);
    const room=token();
    const ready=[false,false],last=[-100,-100];
    let guest='',started=false,clock=0,lastAttempt=0,failures=0,flood=0;
    const settings={map:game.map,mode:game.mode,seed:game.seed,era:game.era,factions:game.factions,army:game.army||2};
    const connected=()=>last.map(t=>clock-t<35);
    function handle(req,local=false){
      if(!record(req)||req.v!==protocol||!['join','ready','poll','leave'].includes(req.op)||
          !fields(req,['v','op','token',...(req.op==='join'?['code']:req.op==='poll'?['room','seq','cmd']:['room'])]))
        return {error:'连接协议不匹配'};
      const side=local?0:1;
      if(req.op!=='join'&&req.room!==room)return {error:'房间已变更，请重新加入'};
      const submitting=req.cmd!==undefined||req.seq!==undefined;
      if(submitting&&(!started||!uid(req.seq)||!validCommand(req.cmd)))return {error:'指令格式无效'};
      if(!local){
        if(++flood>6)return {error:'稍后重试'};
        if(typeof req.token!=='string'||!/^[a-f0-9]{32}$/.test(req.token))return {error:'席位凭证无效'};
        if(req.op==='join'){
          if(clock-lastAttempt>=100)failures=0;
          if(failures>=6)return {error:'请稍后再试'};
          if(req.code!==code){lastAttempt=clock;failures++;return {error:'房间码不正确'}}
          if(guest && guest!==req.token && !started && clock-last[1]>150){guest='';ready[1]=false}
          if(guest && guest!==req.token)return {error:'房间已有对手'};
          guest=req.token;
        }
        if(!guest || req.token!==guest)return {error:'请重新加入房间'};
      }
      if(submitting&&req.seq>game.seq[side]+1)return {error:'指令顺序错误'};
      if(req.op==='leave'){
        if(!started){ready[side]=false;if(side===1)guest=''}
        last[side]=-100;
        return {left:true};
      }
      if(req.op==='ready')ready[side]=true;
      last[side]=clock;
      const online=connected();
      if(ready.every(Boolean)&&online.every(Boolean))started=true;
      const paused=started && !online.every(Boolean);
      // Replay of the last packet is acknowledged without executing it twice.
      if(submitting&&!game.result&&!paused&&req.seq===game.seq[side]+1){
        const error=FordGame.submit(game,side,req.cmd,req.seq);
        if(error)return {error};
      }
      const reply={v:protocol,room,side,started,ready:[...ready],online,settings:copy(settings),paused};
      if(started)reply.state=FordGame.view(game,side);
      return reply;
    }
    function step(){
      ++clock;flood=0;
      if(!started || !connected().every(Boolean)||game.result)return;
      FordGame.step(game,[]);
      if(game.commands.length>256)game.commands.splice(0,128);
    }
    return {code,step,handle};
  }

  // Keep the only string boundary here. Server messages can never select the
  // local seat, invoke a function by name or inject markup into the WebView.
  function bridge(target){
    const native=target.ZhuLan,waiting=new Map();
    let host=null,closed=false;
    const fail=()=>({error:'连接暂时中断'});
    const validId=n=>/^[0-9]{1,16}$/.test(String(n));
    function decoded(text,max){
      if(typeof text!=='string'||text.length>max||size(text)>max)return fail();
      try{
        return JSON.parse(text,(key,v)=>{
          if(max===replyLimit&&key==='fog'&&typeof v==='string'&&v.length===85*51&&!/[^012]/.test(v))return v;
          if(['__proto__','prototype','constructor'].includes(key)||typeof v==='number'&&!Number.isFinite(v)||
              /[<>&"']/.test(key)||typeof v==='string'&&(/[<>&"']/.test(v)||v.length>384))throw Error();
          return v;
        });
      }catch{return fail()}
    }
    target.zhuLanReceive=(requestId,text)=>{
      if(closed||!validId(requestId))return;
      let raw;
      try{
        const req=decoded(text,requestLimit);
        raw=JSON.stringify(host?host.handle(req):{error:'房间已关闭'});
        if(size(raw)>replyLimit)raw=JSON.stringify({error:'战局过大'});
      }catch{raw=JSON.stringify({error:'请求无效'})}
      native.reply(String(requestId),raw);
    };
    target.zhuLanResponse=(requestId,text)=>{
      const finish=waiting.get(String(requestId));
      if(finish)finish(decoded(text,replyLimit));
    };
    function open(room){
      const info=decoded(native.start(),requestLimit);
      if(!addressOf(info?.address)){
        native.stop?.();
        return {error:info?.error||'未找到局域网地址'};
      }
      host=room;
      return {address:addressOf(info.address)};
    }
    function request(address,req){
      const raw=JSON.stringify(req);
      if(closed||waiting.size>=2||addressOf(address)!==address||size(raw)>requestLimit)
        return Promise.resolve(fail());
      return new Promise(resolve=>{
        const key=String(++nextRequest);
        const timer=setTimeout(()=>finish(fail()),1900);
        function finish(result){
          clearTimeout(timer);waiting.delete(key);
          resolve(record(result)?result:fail());
        }
        waiting.set(key,finish);
        try{native.request(address,raw,key)}catch{finish(fail())}
      });
    }
    function close(){
      if(closed)return;
      closed=true;
      for(const fn of waiting.values())fn(fail());
      host=null;
      try{native.stop?.()}catch{}
      delete target.zhuLanReceive;delete target.zhuLanResponse;
    }
    function status(){
      if(!host||typeof native.status!=='function')return '';
      try{
        const info=decoded(native.status(),requestLimit);
        if(typeof info?.error==='string')return info.error;
        if(addressOf(info?.address))return '';
      }catch{}
      return '房主网络已变化，请退出后重新开房';
    }
    return {open,request,close,status};
  }

  // The host sends only records in current sight. Reuse the full-state
  // validator against the fixed scenario template, then give the old UI its
  // fixed slots with no coordinates or live information for hidden records.
  let sites;
  function visibleSites(s,lit){
    if(!sites){
      const {resources,camps}=FordGame.create({map:s.map,seed:s.seed,era:s.era,mode:'lords'});
      sites={resources,camps};
    }
    const full={...s},masked={};
    for(const key of ['resources','camps']){
      const list=s[key],resource=key==='resources';
      if(!Array.isArray(list)||list.length>sites[key].length)return false;
      const known=new Map();
      for(const v of list){
        if(!record(v)||known.has(v.id)||!lit(v))return false;
        const site=sites[key].find(z=>z.id===v.id);
        if(!site||v.x!==site.x||v.y!==site.y)return false;
        if(resource&&(v.kind!==site.kind||v.total!==site.total||v.left>v.total))return false;
        known.set(v.id,v);
      }
      if(sites[key].some(v=>lit(v)!==known.has(v.id)))return false;
      full[key]=sites[key].map(v=>known.get(v.id)||v);
      masked[key]=sites[key].map(v=>known.get(v.id)||(resource?{hidden:true,left:0}:{hidden:true,cleared:true}));
    }
    if(!FordLords.valid(full))return false;
    Object.assign(s,masked);
    return true;
  }
  function validReply(r,side,prev){
    const pair=(p,test)=>Array.isArray(p)&&p.length===2&&p.every(test);
    const bool=v=>typeof v==='boolean';
    const own=p=>Array.isArray(p)&&p.length===2&&p[1-side]===null;
    const uint=n=>Number.isSafeInteger(n)&&n>=0;
    if(!record(r)||r.v!==protocol||r.side!==side||typeof r.room!=='string'||!/^[a-f0-9]{32}$/.test(r.room)
      ||!bool(r.started)||!bool(r.paused)||!pair(r.ready,bool)||!pair(r.online,bool)
      ||prev&&(r.room!==prev.room||prev.started&&!r.started))return false;
    const settings=r.settings;
    if(!record(settings)||![2,6,12,36].includes(settings.army??2)||!Object.hasOwn(FordGame.maps,settings.map)||!Object.hasOwn(FordGame.eras,settings.era)
      ||!['lords','trade','points','base'].includes(settings.mode)||!uint(settings.seed)||
      !pair(settings.factions,f=>FordGame.factions.includes(f)))return false;
    if(!r.started)return !r.state;
    const s=r.state,located=o=>o&&point({x:o.x,y:o.y}),validSide=i=>i===0||i===1;
    if(!record(s)||s.version!==1||s.map!==settings.map||s.era!==settings.era||s.mode!==settings.mode||s.army!==settings.army||
      typeof s.fog!=='string'||s.fog.length!==85*51||/[^012]/.test(s.fog)||s.explored!==undefined||
      s.seed!==settings.seed||!pair(s.factions,(f,i)=>f===settings.factions[i])||
      !uint(s.tick)||s.tick>(s.mode==='lords'?18000:12000)||s.tick<(prev?.state?.tick||0)||!pair(s.score,uint)||
      !own(s.players)||!own(s.seq)||!uint(s.seq[side])||s.seq[side]<(prev?.state?.seq[side]||0)||
      !own(s.groups)||!own(s.flagReady)||!uint(s.flagReady[side])||
      !Array.isArray(s.points)||s.points.length!==3||s.points.some(p=>!located(p)||typeof p.name!=='string'||
        ![-1,0,1].includes(p.owner)||!Number.isFinite(p.progress))||
      !Array.isArray(s.units)||!Array.isArray(s.buildings)||s.buildings.length>18||
      !Array.isArray(s.events)||s.events.length>40||!uint(s.eventId))return false;
    const lit=v=>s.fog[FordRules.cell(v)]==='2';
    const player=s.players[side],groups=s.groups[side];
    if(player?.side!==side||player.faction!==settings.factions[side]||!uint(player.food)||!uint(player.metal)||
      ![1,2,3].includes(player.level)||!Array.isArray(player.wrecks)||!Array.isArray(player.recent)||
      !Array.isArray(groups)||groups.length!==3)return false;
    const deck=FordEconomy.catalog(s),known=k=>typeof k==='string'&&Object.hasOwn(deck,k);
    if(!player.recent.every(known)||s.result&&(![-1,0,1].includes(s.result.winner)||typeof s.result.reason!=='string'))return false;
    const entity=o=>located(o)&&validSide(o.side)&&Number.isFinite(o.hp)&&o.hp>=0&&Number.isFinite(o.maxHp)&&o.maxHp>0;
    const roster=new Map();
    for(const u of s.units){
      const wild=s.mode==='lords'&&u?.side===2;
      if(!entity(wild?{...u,side:0}:u)||u.side!==side&&!lit(u)||!uid(u.id)||!known(u.kind)||u.role!==deck[u.kind].role||
        !(wild?['山寨守卫','旧府守卫'].includes(u.name):u.name===deck[u.kind].name))return false;
      if(roster.has(u.id))return false;
      roster.set(u.id,u.side);
      for(const a of [u.route,u.patrol,u.waypoints])if(a!=null&&(!Array.isArray(a)||a.length>5000||!a.every(located)))return false;
    }
    if(!groups.every(g=>Array.isArray(g)&&g.length<=roster.size&&g.every(id=>roster.get(id)===side)&&new Set(g).size===g.length))return false;
    for(const b of s.buildings)if(!entity(b)||b.side!==side&&!lit(b)||!bid(b.id)||!['base','camp','mine','workshop','tower'].includes(b.kind)||
      !Array.isArray(b.queue)||b.queue.length>3||b.queue.some(q=>!q||!known(q.kind)))return false;
    if(s.mode==='trade'&&!FordTrade.valid(s)||s.mode==='lords'&&!visibleSites(s,lit))return false;
    return s.events.every(e=>e&&(e.side===side||e.side===-1)&&uint(e.id)&&typeof e.code==='string'&&typeof e.text==='string');
  }

  function client(side,exchange,key=token()){
    let last=null,busy=false,closed=false,next=1,disconnected=false;
    const pending=[];
    function send(cmd){
      if(closed||!last?.started||last.state?.result)return '战局尚未开始或已结束';
      if(last.paused||disconnected)return '对手重连后才能下令';
      if(!validCommand(cmd))return '指令格式无效';
      // Reject oversized requests before enqueueing, avoiding a permanent
      // retry of the same untransmittable command after a reconnect.
      if(size(JSON.stringify({v:protocol,op:'poll',token:key,room:last.room,seq:next,cmd}))>requestLimit)
        return '该指令超过联机报文大小，请分批下令';
      if(pending.length>=16)return '请稍候，正在同步指令';
      pending.push({cmd:copy(cmd),seq:next++});
      return '';
    }
    async function sync(op='poll',code){
      if(closed||busy)return null;
      busy=true;
      try{
        const packet={v:protocol,op,token:key};
        if(op==='join')packet.code=code;
        else packet.room=last?.room;
        if(op==='poll'&&pending.length)Object.assign(packet,pending[0]);
        const reply=await exchange(packet);
        if(closed)return null;
        if(reply?.error){
          disconnected=true;
          return {error:typeof reply.error==='string'?reply.error:'连接暂时中断'};
        }
        const s=reply?.state;
        if(!validReply(reply,side,last))throw Error();
        if(reply.started){
          const ack=s.seq[side];
          while(pending.length&&pending[0].seq<=ack)pending.shift();
          next=Math.max(next,ack+1);
        }
        last=reply;disconnected=false;
        return reply;
      }catch{disconnected=true;return {error:'正在重新连接'}}
      finally{busy=false}
    }
    function leave(){
      if(closed)return;
      closed=true;
      try{if(last)exchange({v:protocol,op:'leave',room:last.room,token:key})}catch{}
    }
    return {send,sync,leave};
  }
  return {createHost,client,bridge,addressOf,token};
})();
function createLanHost(opts){return FordLan.createHost(opts)}

// Full-screen lobby. All network strings enter the page as text nodes.
function mountLan(root,play,back,options={}){
  mountLan.dispose?.();
  const tpl=`
    <style>
      .zll{width:100%;height:100%;min-height:100%;overflow:auto;box-sizing:border-box;color:#f6f0dc;
        font:15px/1.55 system-ui,sans-serif;background:radial-gradient(ellipse at 22% 0,#36554c,transparent 56%),#0b211e;
        padding:max(12px,env(safe-area-inset-top)) max(18px,env(safe-area-inset-right)) max(12px,env(safe-area-inset-bottom)) max(18px,env(safe-area-inset-left))}
      .zll *{box-sizing:border-box}.zll [hidden]{display:none!important}
      .zll .zl-box{max-width:840px;margin:auto;display:grid;gap:12px;align-content:center;min-height:100%}
      .zll header,.zll footer{display:flex;align-items:center;justify-content:space-between;gap:12px}
      .zll h2,.zll h3,.zll p{margin:0}.zll h2,.zll h3{font-family:serif;letter-spacing:.1em}
      .zll h3{font-size:20px;color:#dfc693}.zll h2{font-size:27px}.zll p{color:#c3d3ca;font-size:13px}
      .zll main{display:grid;grid-template-columns:1fr 1fr;gap:14px}
      .zll article,.zll .zl-room{display:grid;gap:12px;padding:18px;align-content:center;border:1px solid #77937a66;background:#19332fbb;border-radius:10px}
      .zll button,.zll select,.zll input{min-height:46px;min-width:0;max-width:100%;padding:0 12px;color:inherit;font:inherit;
        border:1px solid #8fa79a66;border-radius:6px;background:#102b27;outline-color:#ebc28b}
      .zll button{cursor:pointer;touch-action:manipulation}
      .zll button:active{filter:brightness(1.25)}.zll button:disabled{opacity:.55;cursor:default}
      .zll .zl-go{color:#1c2e27;background:#e1c599;font-weight:700;border:1px solid #f8d795}
      .zll .zl-line{display:flex;gap:10px}.zll .zl-line>*{flex:1}
      .zll input{width:100%;background:#102924}.zll input::placeholder{color:#a5b9ac}
      .zll .zl-room b{font:600 23px/1.4 monospace;color:#e6c991}
      .zll #zl-tip{color:#f0c782;min-height:20px}
      @media(max-height:440px){.zll .zl-box,.zll article,.zll .zl-room{gap:7px}.zll h2{font-size:20px}.zll h3{font-size:17px}
        .zll article,.zll .zl-room{padding:10px 13px}.zll button,.zll select,.zll input{min-height:42px}}
      @media(max-width:560px){.zll main{grid-template-columns:1fr}.zll footer{display:grid;gap:4px}}
    </style>
    <div class="zll"><div class="zl-box">
      <header><h2>逐鹿 · 局域网对战</h2><button id="zl-back">返回</button></header>
      <main id="zl-start">
        <article>
          <h3>一　创建房间</h3>
          <div class="zl-line"><select id="zl-map" aria-label="地图"></select><select id="zl-era" aria-label="年代"></select></div>
          <div class="zl-line">
            <select id="zl-mode" aria-label="胜负规则"><option value="lords">开疆立国</option><option value="trade">商路争夺</option><option value="points">据点争夺</option><option value="base">基地决胜</option></select>
            <select id="zl-army" aria-label="初始兵力"><option value="2">每方 2 个单位</option><option value="6">每方 6 个单位</option><option value="12">每方 12 个单位</option><option value="36">每方 36 个单位</option></select>
          </div>
          <button id="zl-host" class="zl-go">在本机开房</button>
        </article>
        <article>
          <h3>二　加入房间</h3>
          <input id="zl-ip" placeholder="房主地址，例如 192.168.1.8" aria-label="房主地址" maxlength="21" autocapitalize="off" autocomplete="off" spellcheck="false">
          <input id="zl-code" placeholder="6 位房间码" aria-label="房间码" maxlength="6" inputmode="numeric" autocomplete="off">
          <button id="zl-join">加入对战</button>
        </article>
      </main>
      <div class="zl-room" id="zl-room" hidden>
        <h3 id="zl-title"></h3>
        <div class="zl-line"><div>房主地址<br><b id="zl-address"></b></div><div>房间码<br><b id="zl-pin"></b></div></div>
        <p id="zl-users"></p><button id="zl-ready" class="zl-go">准备开局</button>
      </div>
      <footer><p id="zl-note">请连接同一个可信 Wi-Fi。对战由房主手机运行，保持前台。</p><p role="status" id="zl-tip"></p></footer>
    </div></div>`;
  root.innerHTML=tpl;
  const get=id=>root.querySelector('#zl-'+id);
  const msg=text=>{const el=get('tip');if(el)el.textContent=text};
  for(const [id,dict] of [['map',FordGame.maps],['era',FordGame.eras]]){
    for(const [value,name] of Object.entries(dict)){
      const option=document.createElement('option');
      option.value=value;option.textContent=name;get(id).appendChild(option);
    }
    if(Object.hasOwn(dict,options[id]))get(id).value=options[id];
  }
  if(['points','lords','base','trade'].includes(options.mode))get('mode').value=options.mode;
  const preset=()=>{get('army').hidden=get('mode').value==='lords'};
  get('mode').onchange=preset;preset();
  if([6,12,36].includes(options.army))get('army').value=String(options.army);
  let native,seat,host,refresh,ticker,closed=false,entered=false,ready=false,side=0,updater,current;
  let busy=false,joining=false,nextStatus=0,networkError='';
  function leave(){
    if(closed)return;
    closed=true;
    clearInterval(refresh);clearInterval(ticker);
    window.removeEventListener('pagehide',leave);
    if(mountLan.dispose===leave)mountLan.dispose=null;
    seat?.leave();native?.close();
  }
  mountLan.dispose=leave;
  window.addEventListener('pagehide',leave,{once:true});
  get('back').onclick=()=>{leave();back()};
  if(!window.ZhuLan){
    get('host').disabled=get('join').disabled=true;
    msg('请在支持局域网的安卓安装包内打开');
    return;
  }
  native=FordLan.bridge(window);
  async function poll(){
    if(closed||busy)return;
    if(side===0&&Date.now()>=nextStatus){
      networkError=native.status();
      nextStatus=Date.now()+2000;
    }
    if(networkError){
      if(entered)updater?.(current,networkError);
      else msg(networkError);
      return;
    }
    busy=true;
    const data=await seat.sync(ready?'ready':'poll');
    busy=false;
    if(closed||!data)return;
    if(data.error){
      if(entered)updater?.(current,'连接中断，正在重试');
      else msg(data.error);
      return;
    }
    const status=data.paused?'对手连接中断，等待重连':'';
    if(data.started){
      current=data.state;
      ready=false;
      if(!entered){
        entered=true;
        play({side,state:current,send:seat.send,onUpdate(fn){updater=fn},leave});
      }else updater?.(current,status);
      return;
    }
    get('users').textContent=data.online.map((online,i)=>
      (i===side?'我方':'对方')+' · '+data.settings.factions[i]+'  '+(!online?'等待加入':data.ready[i]?'已就绪':'未准备')).join('　　 ');
    msg(data.ready[side]?'等待双方就绪':'准备完成后自动开局');
  }
  function lobby(address,code,data){
    const info=data.settings;
    get('start').hidden=true;
    get('room').hidden=false;
    get('title').textContent=FordGame.maps[info.map]+'  ·  '+FordGame.eras[info.era]+'  ·  '+
      (info.mode==='lords'?'开疆立国 · 4 名工人':(info.mode==='trade'?'商路争夺':info.mode==='base'?'基地决胜':'据点争夺')+' · 每方 '+(info.army||2)+' 个单位');
    get('address').textContent=address.split(':')[0];
    get('pin').textContent=code;
    get('ready').onclick=()=>{
      ready=true;get('ready').disabled=true;get('ready').textContent='已准备';
      poll();
    };
    refresh=setInterval(poll,100);
    poll();
  }
  function lock(locked){
    joining=locked;get('host').disabled=get('join').disabled=locked;
  }
  get('host').onclick=async()=>{
    if(joining||closed)return;
    lock(true);
    try{
      host=FordLan.createHost({map:get('map').value,era:get('era').value,mode:get('mode').value,army:+get('army').value,
        seed:options.seed||parseInt(FordLan.token().slice(0,8),16),factions:options.factions});
      const info=native.open(host);
      if(info.error){msg(info.error);lock(false);return}
      side=0;
      seat=FordLan.client(side,req=>host.handle(req,true));
      const data=await seat.sync('join');
      if(closed)return;
      if(!data||data.error)throw Error();
      ticker=setInterval(()=>{if(!networkError)host.step()},100);
      lobby(info.address,host.code,data);
    }catch{
      if(closed)return;
      clearInterval(refresh);clearInterval(ticker);
      native.close();native=FordLan.bridge(window);
      msg('开房失败，请检查 Wi-Fi 后重试');lock(false)
    }
  };
  get('join').onclick=async()=>{
    if(joining||closed)return;
    const address=FordLan.addressOf(get('ip').value),code=get('code').value.trim();
    if(!address||!/^\d{6}$/.test(code)){msg('请输入房主的局域网地址和 6 位房间码');return}
    lock(true);
    try{
      side=1;msg('正在连接房主…');
      let key=FordLan.token();
      // A guest can reload and re-enter the same room, without persisting the room code.
      try{
        const cached=JSON.parse(sessionStorage.getItem('zl-seat'));
        if(cached?.address===address&&/^[a-f0-9]{32}$/.test(cached.key))key=cached.key;
        sessionStorage.setItem('zl-seat',JSON.stringify({address,key}));
      }catch{}
      seat=FordLan.client(side,req=>native.request(address,req),key);
      const data=await seat.sync('join',code);
      if(closed)return;
      if(!data||data.error){msg(data?.error||'无法加入房间');lock(false);return}
      lobby(address,code,data);
    }catch{if(!closed){msg('无法加入，请确认两台手机在同一网络');lock(false)}}
  };
}
