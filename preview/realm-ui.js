// 独立的千川全境战略视图。进入时挂载，退出时撤销时钟、监听器和样式。
function mountRealm(root,back,launch){
  'use strict';
  const R=Realm,styles=`
#realm{position:fixed;inset:0;overflow:hidden;background:#0d6065;color:#f0e6cb;font:14px/1.5 "Microsoft Yahei",sans-serif;color-scheme:dark;z-index:15;--line:#b5ae8252;--gold:#efcf8e}
#realm *{box-sizing:border-box}
#realm :is(button,input,select){font:inherit;min-height:40px;color:#f1e9d1;border:1px solid var(--line);background:#0c7370;border-radius:5px;padding:6px 11px;touch-action:manipulation;cursor:pointer}
#realm button:is(:hover,:focus-visible),#realm button.active{background:#aa471e;border-color:var(--gold);color:#fff5e0}
#realm button:disabled{opacity:.46;cursor:default}
#realm button.gold{color:#1a3328;background:var(--gold);border-color:var(--gold);font-weight:700}
#realm :is(b,strong){color:var(--gold)}
#realm h1,#realm h2,#realm h3{font-family:STKaiti,KaiTi,"Songti SC",serif;letter-spacing:.08em;color:#f5e9ca;margin:.3em 0 .5em;font-weight:600}
#realm h1{font-size:clamp(24px,4vw,46px);line-height:1.1}
#realm h2{font-size:22px}
#realm h3{font-size:18px}
#realm .eyebrow{font-size:12px;color:var(--gold);letter-spacing:.17em}
#realm p{margin:7px 0 12px}
#realm small,#realm .muted{font-size:12px;color:#b8ccb8;line-height:1.6}
#realm .home{height:100%;display:grid;grid-template-rows:auto minmax(0,1fr) auto;grid-template-columns:minmax(0,1fr) clamp(246px,24vw,350px)}
#realm .hbar,#realm .fbar{grid-column:1/-1;display:flex;align-items:center;gap:8px;padding:7px 12px;background:#0d6065;z-index:1}
#realm .hbar{border-bottom:1px solid var(--line)}
#realm .fbar{border-top:1px solid var(--line)}
#realm .status{display:flex;align-items:center;gap:12px;flex-wrap:wrap;line-height:1.2;flex:1;font-variant-numeric:tabular-nums}
#realm .hbar .status span{white-space:nowrap}
#realm .summary{overflow:hidden;text-overflow:ellipsis;white-space:nowrap;flex:1;min-width:16px;text-align:left;border:0;background:none;color:var(--gold)}
#realm .board{position:relative;min-width:0;min-height:0;background:radial-gradient(ellipse,#147a75,#0d6065)}
#realm .callout{position:absolute;z-index:3;max-height:calc(100% - 12px);overflow:auto;width:min(276px,calc(100% - 12px));background:#0d6065fa;border:1px solid #efcf8ead;box-shadow:0 8px 32px #0007;border-radius:9px;padding:7px 10px;line-height:1.35}
#realm .callout .split{gap:4px}
#realm .callout .num{min-width:40px;font-weight:700}
#realm .callout input[type=range]{min-width:0;flex:1;padding:0;margin:0;accent-color:var(--gold)}
#realm .callout .dots button{min-height:44px;padding-inline:5px}
#realm .callout .count{margin:4px 0;display:flex;align-items:center;justify-content:center;gap:8px}
#realm .guide{position:absolute;pointer-events:none;transform-origin:left center;height:3px;background:var(--gold);box-shadow:0 0 5px #000}
#realm .guide:after{content:"";position:absolute;right:-2px;top:-5px;border-left:10px solid var(--gold);border-block:6px solid transparent}
#realm .atlas{height:100%;width:100%;padding-bottom:56px;overflow:auto;overscroll-behavior:contain;scrollbar-width:thin;cursor:grab;touch-action:none;user-select:none}
#realm .atlas svg{display:block;user-select:none;max-width:none;margin:auto}
#realm .campaign-land{display:none;position:absolute;inset:0;width:100%;height:100%;pointer-events:none}
#realm .campaign-land.ready{display:block}
#realm .atlas{position:relative}
#realm .relief [data-region]>use,#realm .relief [data-region]>path,#realm .relief [data-region]>circle[r="11"]{display:none}
#realm .relief [data-region]>rect{fill-opacity:.22}
#realm .atlas [data-sight=unknown]>rect{fill-opacity:1}
#realm .atlas [data-sight=memory]>.mist{fill-opacity:.57}
#realm .relief [data-region]>g{stroke-width:4}
#realm .atlas [data-region]{cursor:pointer}
#realm .controls{position:absolute;bottom:8px;left:8px;display:flex;gap:5px}
#realm .controls button{background:#0d6065e8;min-width:42px}
#realm .tip{position:absolute;left:10px;top:9px;padding:5px 10px;background:#0d6065ed;color:var(--gold);border-left:3px solid var(--gold);border-radius:3px;pointer-events:none;max-width:94%}
#realm .side{overflow:auto;background:#0d6065;padding:14px 16px;border-left:1px solid var(--line);scrollbar-width:thin}
#realm .split{display:flex;gap:6px;align-items:center;justify-content:space-between}
#realm .stack{display:grid;gap:7px;margin:8px 0}
#realm .row{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:6px;margin:7px 0}
#realm .tint{background:#1379777d;border:1px solid var(--line);padding:9px 12px;border-radius:6px;margin:9px 0}
#realm .veil{position:absolute;inset:0;z-index:5;background:#096261bf;display:flex;overflow:auto;overscroll-behavior:contain;padding:12px 16px}
#realm .veil[hidden]{display:none}
#realm .card{margin:auto;width:min(100%,650px);padding:18px 24px;background:linear-gradient(130deg,#137570,#0b6065 58%);border:1px solid #a59567;border-radius:10px;box-shadow:0 18px 56px #0006}
#realm .card .head{position:sticky;top:-12px;background:#0d6065;margin:-6px -8px 9px;padding:4px 8px;z-index:2;display:flex;align-items:center;justify-content:space-between}
#realm .form{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:9px;margin:12px 0}
#realm .form label{display:grid;gap:4px;color:#bdcdbb}
#realm .form :is(input,select){min-width:0;width:100%}
#realm .pill{border-radius:3px;background:#0d6863;padding:3px 6px;color:#fff6dc;white-space:nowrap}
#realm .line{border-bottom:1px solid var(--line);padding:8px 0}
#realm .dots{display:flex;gap:5px;flex-wrap:wrap}
#realm .dots button{flex:1;white-space:nowrap}
#realm .toast{position:absolute;left:50%;transform:translateX(-50%);bottom:14%;max-width:86%;padding:8px 16px;z-index:7;background:#ffc966;color:#102620;box-shadow:0 5px 20px #0006;border-radius:5px;font-weight:600;pointer-events:none}
#realm .toast:empty{display:none}
@media(max-height:550px),(max-width:800px){
#realm{font-size:13px}
#realm .home{grid-template-columns:minmax(0,1fr) 220px}
#realm .hbar,#realm .fbar{gap:4px;padding:4px 6px}
#realm .status{gap:6px}
#realm .side{padding:7px 10px}
#realm .card{padding:12px 16px}
#realm :is(button,input,select){padding:5px 8px;min-height:38px}
#realm .form{gap:6px;margin:6px 0}
#realm .veil{padding:6px 12px}
#realm .card .head{top:-6px}
#realm h1{font-size:26px}
#realm .tint{padding:6px 8px}
#realm .wide{display:none}
}
@media(max-width:570px) and (orientation:portrait){
#realm .home{grid-template-columns:1fr;grid-template-rows:auto minmax(0,1fr) 34% auto}
#realm .side{border-left:none;border-top:1px solid var(--line)}
#realm .form{grid-template-columns:repeat(2,minmax(0,1fr))}
#realm .fbar .summary,#realm .hbar .hide{display:none}
#realm .fbar button{flex:1;white-space:nowrap}
}
`;
  root.innerHTML=`<style>${styles}</style>
    <div class="home">
      <div class="hbar"><button data-a="exit">返回</button><div class="status"></div><button data-a="help">指南</button><button data-a="pause">暂停</button><button data-a="storage">存档</button></div>
      <div class="board">
        <canvas class="campaign-land" aria-hidden="true"></canvas><div class="atlas"></div>
        <div class="controls"><button data-a="out" aria-label="缩小">−</button><button data-a="in" aria-label="放大">＋</button><button data-a="fit">全图</button><button data-a="city">首府</button></div>
        <div class="tip"></div>
        <div class="guide" hidden></div>
        <div class="callout" hidden></div>
      </div>
      <div class="side"></div>
      <div class="fbar"><button data-a="topic">议题</button><button data-a="diplomacy">外交</button><button data-a="ranking">议会</button><button data-a="log">纪事</button><button class="summary" data-a="latest"></button><button data-a="setup">新局</button></div>
    </div>
    <div class="veil" hidden><div class="card"></div></div><div class="toast" role="status"></div>`;
  const $=x=>root.querySelector('.'+x),atlas=$('atlas'),side=$('side'),veil=$('veil'),card=$('card');
  const land=typeof realmLand==='function'?realmLand($('campaign-land'),atlas):null;
  if(land){atlas.classList.add('relief');$('campaign-land').classList.add('ready')}
  const button=(a,t,c='',off=false)=>`<button data-a="${a}" class="${c}" ${off?'disabled':''}>${t}</button>`;
  const label=(text,input)=>`<label>${text}${input}</label>`;
  const select=(id,list,v)=>`<select id="rr-${id}">${list.map(([k,t])=>`<option value="${k}" ${k===v?'selected':''}>${t}</option>`).join('')}</select>`;
  const fmt=n=>String(n).padStart(2,'0');
  const clock=t=>`${fmt(Math.floor(t/3600))}:${fmt(Math.floor(t/60)%60)}:${fmt(t%60)}`;
  const duration=t=>t>=3600?Math.ceil(t/60)+' 分钟':Math.ceil(t)+' 秒';
  const identity=f=>f?f.name+(f.id===s.player?' · 我方':''):'无主';
  const player=()=>s.factions[s.player];
  const colors=['#d7a454','#cf7764','#83bbd5','#74bb8a','#cd9bcd','#d6cfab'];
  const color=id=>id<0?'#729980':colors[id]||'hsl('+((137*id)%360)+' 41% 67%)';
  const coords=id=>(Math.floor(id/s.w)+1)+' 行 '+(id%s.w+1)+' 列';
  const name=id=>map.cells[id]?.name||coords(id);
  let store;
  try{store=window.localStorage;}catch{}
  const recent=()=>R.latest(store);
  let s=R.create(),running=false,sel=player().city,origin=-1,zoom=1,noticeTimer,wall=Date.now(),auto=wall;
  let map,hours=6,partner=-1,saveWarning=false,screenOff=false;
  const callout=$('callout'),guide=$('guide');
  let takingOver=false,partySize=0,preview=null;
  const toast=text=>{clearTimeout(noticeTimer);$('toast').textContent=text;noticeTimer=setTimeout(()=>{$('toast').textContent='';},2800);};
  function save(id='auto',time=wall,state=s){
    const ok=R.save(store,state,id,time);
    if(!ok&&!saveWarning){saveWarning=true;toast('无法写入存储，请检查本地空间');}
    return ok;
  }
  function stage(frame){
    const t=wall+1000*(frame.time-catchupStart);
    save('stage'+Math.floor(frame.time/86400)%7,t,frame);
  }
  let catchupStart=0;
  function tick(){
    if(!running||takingOver)return;
    const now=Date.now();
    if(s.paused){wall=now;return;}
    if(now<wall){s.paused=true;toast('系统时钟变更，战局已暂停');render();return;}
    const elapsed=Math.floor((now-wall)/1000);
    if(!elapsed)return;
    const before=s.logs[0],prior=s.jobs.length,previous=s.time,revision=s.recon.revision;
    catchupStart=s.time;
    R.advance(s,elapsed,stage);wall+=elapsed*1000;
    if(revision!==s.recon.revision||before!==s.logs[0]||s.jobs.length!==prior||
      Math.floor(previous/90)!==Math.floor(s.time/90)||Math.floor(previous/300)!==Math.floor(s.time/300)||elapsed>30)render();
    else header();
    if(now-auto>=30000){auto=now;save();}
  }
  // 地图平铺为可缩放的矢量图，所有地名与色块共用同一个点选区域。
  const X=116,Y=90;
  const cx=i=>(i%s.w+.5)*X,cy=i=>(Math.floor(i/s.w)+.5)*Y;
  const symbols=[
    '<path d="M-50 -40 Q-31 -31 -36 -9 T-22 45 M-32 4 Q-25 -12 -2 -21" stroke="#84bcc4" fill="none" stroke-width="5"/>',
    '<path d="M-55 -10 L-34 -38 L-13 -10 Z M-30 -12 L-12 -31 L5 -11 Z M13 37l15 -21 24 21Z" fill="#aa916c" stroke="#e3c7a0"/>',
    '<path d="M-57 -16Q-26 -44 12 -29 T49 -31 M-56 -25Q-26 -52 2 -39 M10 33Q30 17 51 35" stroke="#cbc282" stroke-width="2" fill="none"/>',
    '<path d="M-57 -30 Q-36 4 -45 25 T-25 45 H-56 Z M56 -16 Q17 -30 31 -43 L56 -43 Z" fill="#72b7c5"/><ellipse cx="-51" cy="8" rx="6" ry="9" fill="#4d7966"/>',
    '<path d="M-54 -17l9 -22 9 22Z M-38 -21l7 -16 7 16Z M-26 -13l8 -23 9 23Z M20 -13l8 -21 10 21Z M30 -7l11 -29 11 29Z" fill="#91b087" stroke="#a2c498"/>',
    '<path d="M-55 43 Q-1 38 24 9 T57 -34 L57 43 Z" fill="#6eacba"/><path d="M9 34h15m-19 4h12m18 -28h15" stroke="#bde6df"/>'
  ];
  function draw(){
    map=R.view(s);
    const width=s.w*X,height=s.h*Y;
    const route=origin>=0&&origin!==sel?R.road(s,s.player,origin,sel):null;
    const queue=new Set(s.jobs.filter(j=>j.a===s.player).map(j=>j.to));
    const base=`<defs>${symbols.map((x,i)=>`<g id="rr-biome-${i}">${x}</g>`).join('')}
      <linearGradient id="rr-haze" x2=".5" y2="1"><stop stop-color="#28443e"/><stop offset="1" stop-color="#162e31"/></linearGradient>
      <pattern id="rr-cloud" width="232" height="90" patternUnits="userSpaceOnUse">
        <rect width="232" height="90" fill="url(#rr-haze)"/>
        <path d="M-4 50 Q42 27 76 44 T151 45 T237 32 M-4 57 Q42 34 76 51 T151 52 T237 39 M-4 25 Q38 2 97 22 T237 16" fill="none" stroke="#8fa79c" opacity=".13"/>
      </pattern></defs>`;
    const roads=map.cells.filter(c=>c.sight!=='unknown').map(c=>`<path d="M${cx(c.id)} ${cy(c.id)}h${c.id%s.w===s.w-1||map.cells[c.id+1].sight==='unknown'?0:X} M${cx(c.id)} ${cy(c.id)}v${c.id+s.w>=map.cells.length||map.cells[c.id+s.w].sight==='unknown'?0:Y}"/>`).join('');
    const tiles=map.cells.map(c=>{
      const i=c.id,live=c.sight==='live',own=live&&c.owner===s.player,mark=own?'#ffe39a':live?color(c.owner):'#bacbc2';
      const front=s.front?.to===i;
      const border=sel===i?'#fff2ca':front?'#ef8860':i===origin?'#e88d66':i===s.topic?'#e3b764':'#acaf8799';
      const label=zoom*X>=38;
      if(c.sight==='unknown'){
        const badge=i===s.topic?'议题':queue.has(i)?'在途':sel===i?'未探索':'';
        return `<g transform="translate(${cx(i)} ${cy(i)})" data-region="${i}" data-sight="unknown">
          <rect x="-58" y="-45" width="116" height="90" fill="url(#rr-cloud)"/>
          <rect x="-56" y="-43" width="112" height="86" rx="7" fill="none" stroke="${badge?border:'#87afa33d'}" stroke-width="${badge?3:1}"/>
          ${badge?`<text y="5" text-anchor="middle" font-size="15" fill="${border}">${badge}</text>`:''}</g>`;
      }
      return `<g transform="translate(${cx(i)} ${cy(i)})" data-region="${i}" data-sight="${c.sight}">
        <rect x="-56" y="-43" rx="8" width="112" height="86" fill="${mark}" fill-opacity="${own?.46:c.owner<0?.14:.33}" stroke="${border}" stroke-width="${i===sel?4:i===s.topic||i===origin?3:1}"/>
        <use href="#rr-biome-${c.b}" opacity=".48"/>
        ${live?'':'<rect class="mist" x="-56" y="-43" width="112" height="86" rx="8" fill="#0e222a"/>'}
        ${label?`<circle r="11" cy="-8" fill="#112b23" stroke="${mark}" stroke-width="2"/>
        <path fill="${mark}" d="${c.cap?'M-7 -12h3v2h3v-2h3v2h3v-2h2v10h-14Z':'M-7 -8l7 -6 7 6h-2v6h-10v-6Z'}"/>
        <g text-anchor="middle" fill="#fff7dc" paint-order="stroke" stroke="#142b22" stroke-width="3" font-family="sans-serif">
         <text y="17" font-weight="bold" font-size="16">${c.name}</text>
         <text y="35" font-size="13" fill="${mark}">${live?(c.ownerName.slice(0,4)||'无主')+' · '+c.n:'旧情报'}</text>
         <text x="35" y="-19" font-size="13">${front?'前线':i===s.topic?'议题':queue.has(i)?'在途':live&&c.road?'驿':''}</text>
        </g>`:`<circle r="${c.cap?18:10}" fill="${mark}"/>`}
        ${front?'<path d="M-45 -37h24l-5 8 5 9h-24Z" fill="#e88356" stroke="#ffe3a5" stroke-width="2"/>':''}
        <rect x="-57" y="-44" width="114" height="88" fill="transparent"/>
      </g>`;
    }).join('');
    const line=route?[origin,...route.route].map(i=>cx(i)+','+cy(i)).join(' '):'';
    atlas.innerHTML=`<svg xmlns="http://www.w3.org/2000/svg" width="${width*zoom}" height="${height*zoom}" viewBox="0 0 ${width} ${height}">
      ${base}<g fill="none" stroke="#ceba82" stroke-width="2" stroke-dasharray="5 4" opacity=".52">${roads}</g>
      ${tiles}<polyline pointer-events="none" points="${line}" stroke="#ffe098" stroke-width="4" stroke-dasharray="8 5" fill="none"/></svg>`;
    land?.update(map,zoom,X,Y);
  }
  function center(){
    atlas.scrollLeft=cx(sel)*zoom-atlas.clientWidth/2;
    atlas.scrollTop=cy(sel)*zoom-atlas.clientHeight/2;
    positionCallout();
  }
  function magnify(scale){
    zoom=Math.max(.08,Math.min(scale,2.8));
    draw();center();
  }
  function focus(id){
    origin=-1;sel=id;render();side.scrollTop=0;
    if(zoom<.55)magnify(.85);else center();
  }
  function header(){
    const me=player();
    $('status').innerHTML=`<strong>${me.name} · ${s.paused?'已暂停':clock(s.time)}</strong><span>物资 ${me.grain}</span><span>金属 ${me.metal}</span><span class="hide">声望 ${me.score}</span><small class="wide">第 ${s.history.length+1} 届　${s.agenda}</small>`;
    const pending=s.pending?.length||0;
    root.querySelector('[data-a="pause"]').textContent=s.paused?'继续'+(pending?' '+pending:''):'暂停';
    $('summary').textContent=s.logs[0]?.text||'查看纪事';
    const suggestion=R.nearby(s,player().city).find(i=>!s.cells[i].cap&&s.cells[i].owner!==s.player);
    $('tip').textContent=origin===sel?'点目标派遣 · 长按目标接管':
      s.front?'前线 · '+name(s.front.to)+'　点旗继续':
      origin>=0?'从 '+name(origin)+' 出发':launch&&s.time<90&&suggestion!=null?
        '点'+name(suggestion)+'接管 · 或从己方城镇拖动':'议题 '+name(s.topic)+'　'+clock(21600-s.time%21600);
    for(const el of root.querySelectorAll('[data-due]'))el.textContent=duration(Math.max(0,+el.dataset.due-s.time));
  }
  const due=j=>`<b data-due="${j.due}">${duration(j.due-s.time)}</b>`;
  const tasks={mine:'采集升级',road:'修路',raise:'征募',project:'共建',move:'抵达'};
  function positionCallout(){
    if(callout.hidden||!callout.style)return;
    const target=atlas.querySelector('[data-region="'+sel+'"]');
    if(!target)return;
    const b=target.getBoundingClientRect(),a=atlas.getBoundingClientRect();
    const x=b.left-a.left+b.width/2,y=b.top-a.top+b.height/2;
    const w=callout.offsetWidth,h=callout.offsetHeight;
    const right=x+w+16<a.width||x<a.width*.5;
    callout.style.left=Math.max(6,Math.min(a.width-w-6,right?x+16:x-16-w))+'px';
    callout.style.top=Math.max(6,Math.min(a.height-h-6,y-h*.5))+'px';
  }
  function partyCount(){
    const source=s.cells[origin],slider=input('march');
    if(!slider||!source)return;
    slider.value=partySize;
    $('available').textContent=partySize+' 队 · 留 '+(source.n-partySize);
  }
  function choices(){
    callout.hidden=true;callout.innerHTML='';preview=null;
    if(typeof launch!=='function')return;
    const target=map.cells[sel],from=map.cells[origin],f=s.front;
    if(origin===sel&&from?.owner===s.player&&from.n>1){
      partyCount();return;
    }else if(f?.to===sel){
      callout.innerHTML=`<div class="split"><b>${name(sel)} · 前线封存</b>${button('hideMenu','关闭')}</div>
        <p>${f.factions[0]} ${f.attack} 队　${f.factions[1]} ${f.defense} 队</p>
        <div class="dots">${button('reenter','继续 3D 战斗','gold')}</div>`;
    }else{
      if(origin===sel||!from||from.owner!==s.player||from.n<2)return;
      const plan=R.road(s,s.player,origin,sel);
      const adjacent=R.nearby(s,origin).includes(sel);
      const blind=target.sight!=='live',hostile=!blind&&target.owner!==s.player;
      const blocked=hostile&&(target.cap||R.has(s,s.player,target.owner,'peace'));
      const message=hostile?R.frontError(s,origin,sel,1):'';
      const tactical=adjacent&&hostile&&!message;
      if(tactical)preview={from:origin,to:sel,owner:target.owner,defense:target.n,source:from.n};
      const max=from.n-1;
      partySize=Math.min(partySize||Math.min(5,max),max);
      const detail=blind?'沿途探查，到达后按驻军结算。遇保护地区则返回首府。':
        blocked?message:tactical?'守方 '+target.n+' 队 · 可投入 '+max+' 队':
        message||'增援已控制地区';
      callout.innerHTML=`<div class="split"><b>${from.name} → ${name(sel)}</b>${button('cancel','取消')}</div>
        <small>${detail}</small>
        ${blocked?'':`<div class="count">${button('minus','−','num')}<b class="available"></b>${button('plus','＋','num')}</div>
        ${max>8?`<div class="split"><input id="rr-march" aria-label="调动队数" type="range" value="${partySize}" min="1" max="${max}"></div>`:`<input id="rr-march" type="hidden" value="${partySize}">`}
        <div class="dots">${button('go',(blind?'探路派遣':'派遣')+' · '+(plan.estimate?'约 ':'')+duration(plan.seconds))}${tactical?button('take','3D 接管','gold'):''}</div>`}`;
      if(!blocked)partyCount();
    }
    callout.hidden=false;positionCallout();
  }
  function region(){
    const c=map.cells[sel],me=player(),live=c.sight==='live',owner=live?s.factions[c.owner]:null,own=live&&c.owner===s.player;
    const work=s.jobs.filter(j=>j.to===sel&&j.a===s.player),supply=R.supply(s);
    const discovered=map.cells.filter(x=>x.sight!=='unknown').length;
    let body=`<div class="split"><span class="eyebrow">${R.biomes[c.b]||'未探索'}</span><small>${coords(sel)}</small></div>`;
    if(c.sight==='unknown'){
      body+=`<h2>雾中地区</h2><p>地形、归属和驻军尚未探明。派遣队伍沿途侦察，途经各区和四邻会显现。</p>`;
    }else{
      body+=`<div class="split"><h2>${c.name}</h2><span class="pill">${live?identity(owner):'旧情报'}</span></div>
        ${live?'':`<div class="tint">最后侦察 ${clock(c.seenAt)} · 当时${c.ownerName?'由'+c.ownerName+'管理':'无主'}</div>`}
        <div>${c.cap?'首府':'地区'} · ${R.goods[c.b]} ${c.richness} 级 · ${live?'':'当时 ' }${c.n} 队</div>
        <small>采集 ${c.level}/2　${c.road?s.era==='industry'?'铁路':'驿道':'公共路'}${live?'　每 5 分钟生产 '+(c.cap?18:2+2*c.level+c.richness)+' / '+(c.cap?8:1+c.level+c.richness):'　已离开视野'}</small>`;
    }
    body+=work.map(j=>`<div class="tint">${j.route?.length>1?'到下一站':tasks[j.type]} · ${due(j)}</div>`).join('');
    if(!live&&origin<0){
      body+=`<div class="stack">${button('fromhome','从首府探路','gold',map.cells[me.city].n<=1)}</div>
        <small>抵达后按双方队数结算。遇受保护的地区，队伍返回首府。</small>`;
    }
    if(typeof launch==='function'&&live){
      if(own){
        if(origin===sel&&c.n>1){
          partySize=Math.max(1,Math.min(partySize||5,c.n-1));
          body+=`<div class="split">${button('minus','−','num')}<b class="available"></b>${button('plus','＋','num')}${button('cancel','取消')}</div>
            <input id="rr-march" aria-label="调动队数" type="${c.n>9?'range':'hidden'}" min="1" max="${c.n-1}" value="${partySize}">`;
        }
        body+=`<div class="muted">点选再点目标派遣。拖动或长按目标接管。</div>`;
      }else{
        body+=`<div class="stack">${owner?button('partner:'+owner.id,'与'+owner.name+'交涉'):''}</div>
          <small>${c.cap?'首府受旧约保护。':s.front?.to===sel?'交战区暂停生产与声望计时，其余地区照常发展。':'接管由你指挥。普通派遣按抵达时双方队数差结算。'}</small>`;
      }
    }else if(typeof launch!=='function'&&origin>=0){
      const plan=R.road(s,s.player,origin,sel);
      const source=s.cells[origin],max=source.n-1;
      if(plan&&source.owner===s.player&&max>0){
        body+=`<div class="tint"><b>${source.name} → ${name(sel)}</b><p>经过 ${plan.route.length} 区 · 约 ${duration(plan.seconds)}</p>
          ${label('调动队数',`<input id="rr-march" type="number" min="1" max="${max}" value="${Math.min(5,max)}">`)}</div>
          <div class="row">${button('go','确认调动','gold')}${button('cancel','取消')}</div>`;
      }else body+=`<p>点选另一地区，查看路线和抵达时间。</p>${button('cancel','取消调动')}`;
    }
    if(own){
      if(typeof launch!=='function'&&origin<0)body+=`<div class="stack">${button('march','调动队伍','gold',c.n<=1)}</div>`;
      body+=`<div class="row">${button('raise','征募两队<br><small>30 / 5</small>','',supply.arrears>0)}${button('mine','提升采集<br><small>80 / 30</small>','',c.level>=2)}
        ${button('road',(s.era==='industry'?'铺设铁路':'修筑驿道')+'<br><small>60 / 20</small>','',!!c.road)}
        ${button('project','议会共建<br><small>60 / 15</small>','',me.project)}</div>
        <div class="stack">${button('authorize',s.delegation?'管理委托':'委托六小时')}</div>`;
    }else if(live&&typeof launch!=='function'&&origin<0){
      body+=`<div class="stack">${button('fromhome','从首府调动','gold',c.cap)}
      ${owner?button('partner:'+owner.id,'与'+owner.name+'交涉'):''}</div>
      <small>${c.cap?'旧约保护首府，驻地不会易主。':'抵达时剩余队数较多的一方取得管理权。驻地至少留一队。'}</small>`;
    }
    body+=`<div class="line"><div class="split"><b>下次军粮</b><span>${supply.due} 物资</span></div>
      <small>每 5 分钟结算 · 我方驻军 ${supply.stationed}　行军 ${supply.travel}　前线 ${supply.front}</small>
      ${supply.front?`<small>前线按兵种折算 ${supply.frontWeight} 队 · 全军合计按 ${supply.weight} 队计粮</small>`:''}
      ${supply.arrears?`<div class="tint">含欠粮 ${supply.arrears}，结清后恢复征募</div>`:''}</div>
      <div class="line muted">${s.era==='industry'?'工业时代':'王国时代'} · 已探索 ${discovered} / ${s.cells.length} 区 · 种子 ${s.seed}</div>`;
    if(s.paused&&s.pending?.length)body='<div class="split"><b>待执行 '+s.pending.length+' 项</b>'+button('undo','撤回末项')+'</div>'+body;
    side.innerHTML=body;
  }
  function render(){draw();region();header();choices();}

  function show(id,title,body,closable=true){
    card.innerHTML=`<div class="head"><h3>${title}</h3>${closable?button('close','返回地图'):''}</div>${body}`;
    veil.hidden=false;
    veil.scrollTop=0;
  }
  function close(){veil.hidden=true;render();}
  function setup(){
    const last=recent();
    const size=running?s.cells.length:36;
    show('setup','千川大陆　/　长局',`
      <h1>千川全境</h1>
      <div class="eyebrow">界碑重现　·　七日一议　·　疆土长存</div>
      <p>选择治理者，从首府调动队伍。每六小时争取三份声望，七日之后保留疆域与盟约，继续下一届。</p>
      ${!running&&last?`<div class="tint split"><div><b>${last.s.factions[last.s.player].name} · ${last.s.cells.length} 区</b><br><small>${last.s.front?'前线 · '+last.s.front.region:last.s.paused?'暂停中':'持续计时'}　${clock(last.s.time)}</small></div>${button('resume','继续战局','gold')}</div>`:''}
      <div class="form">
        ${label('地图规模',select('size',R.sizes.map(x=>[x,x+' 区'+(x===576?' · 压测':'')]),size))}
        ${label('年代',select('era',[['kingdom','王国 · 312 年'],['industry','工业 · 672 年']],s.era))}
        ${label('主地貌',select('biome',[[-1,'混合山河'],...R.biomes.map((x,i)=>[i,x])],s.biome))}
        ${label('山河种子',`<input id="rr-seed" type="number" min="0" max="4294967295" value="${s.seed}">`)}
        ${label('局势种子',`<input id="rr-alignment" type="number" min="0" max="4294967295" value="${s.alignment}">`)}
        ${label('初始势力',`<input id="rr-count" type="number" min="2" value="${Math.min(size-1,s.factions.filter(f=>f.active).length)}">`)}
        ${label('我方',select('player',R.homes.slice(0,4).map((x,i)=>[i,x]),s.player))}
        ${button('random','换一张')}${button('shuffle','换局势')}
      </div>
      <p class="muted">双种子相同保留旧地六省的首府。山河种子不变可单独调整局势。6 区至多四家，其他地图留一处公共争夺区。${running?'新局将接替当前自动档，请先保留手动档。':''}</p>
      <div class="dots">${button('start','建立长局','gold')}${button('storage','存档')}${!running?button('exit','返回'):''}</div>`,running);
  }
  function help(){
    show('help','治理手册',`
      <p><b>战争迷雾</b>　己方领区、行军队和接管前线能看见所在区及四邻。暗色为上次侦察记录，云纹为未探索。点雾中地区可从首府派队，也可从己方城镇拖过去。沿途逐站更新情报，离开视野后不再更新。雾中行程仅为估算，抵达时遇受保护地区会返回首府。</p>
      <p><b>地图</b>　拖动浏览，双指缩放，金框标记议题，本方地区为浅金色。点击首府可返回根据地。地图上空心城标为地区，城垛标出受保护的首府。</p>
      <p><b>开局</b>　点己方城镇选队，原位加减调动数量，再点目标直接派遣。留守至少一队。抵达时按队数差结算，差额归胜方，同数由守方留守一队。</p>
      ${launch?'<p><b>接管前线</b>　从己方城镇拖到相邻地区，或选队后长按目标，可选普通派遣或 3D 接管。未选队时点邻接的非己方地区也能接管。出发地至少留守一队，守军全部参战。首府和停战对象受保护。回到全境时前线封存，点地图旗标继续。接管地区暂停在建任务、生产和议会管理计时，其他地区照常运行。</p>':''}
      <p><b>建设</b>　先物资、后金属。每五分钟入库。征募 45 秒、道路 60 秒、采集 90 秒、共建 120 秒。地区易主会中止原主在建工程。工业铁路比王国驿道更快。</p>
      <p><b>军粮</b>　每五分钟结算一次，每 25 队消耗 1 物资，零头累计到下次。驻军和行军按实际队数计算。接管前线后，只按存活部队的兵种计粮，每分钟军需 4 物资折算为 1 队。前线不重复扣粮。欠粮时保留部队，暂缓征募。</p>
      <p><b>外交</b>　购买通行可走捷径，停战禁止争夺彼此地区。同时拥有两项条约即联合，期限结束自动回到公共路。贸易签约即锁定库存，交割计入完成时段。</p>
      <p><b>议会</b>　每六小时按本时段议题管理时间最长、共同工程、完成贸易各记一点。每日刷新，168 小时公布排名，声望归零，原有疆域和行动继续。</p>
      <p><b>离开</b>　切后台按现实时间继续，可能失地。实际暂停和保存退出停止计时。自动存每 30 秒轮换，主动载入手动档保持暂停。</p>
      <p><b>操作</b>　右侧地区栏可以上下滚动。菜单打开时计时继续，按顶部暂停可停表。暂停时最多排 12 项，地区栏可撤回末项。继续时按顺序检查预算，未执行的指令写入纪事。</p>`);
  }
  // Principal signatories are public. Local guilds carry the name of their
  // city, so listing every one would disclose unseen towns and new borders.
  function contacts(){
    const known=new Set(map.cells.map(c=>c.owner));
    for(const t of s.treaties)if(t.a===s.player||t.b===s.player){known.add(t.a);known.add(t.b);}
    return s.factions.filter(f=>f.active&&(f.id<R.homes.length||known.has(f.id)));
  }
  function diplomacy(){
    const others=contacts().filter(f=>f.id!==s.player);
    if(!others.length)return show('diplomacy','契约与联盟','尚无可联系的势力。');
    if(!others.some(f=>f.id===partner))partner=others[0].id;
    const p=s.player,b=partner;
    const check=t=>R.has(s,p,b,t);
    const goods={trade:'贸易',pass:'通行',peace:'停战'};
    show('diplomacy','契约与联盟',`
      <div class="row">${label('交涉对象',select('partner',others.map(f=>[f.id,f.name+(f.joint?' · 自治':'')]),b))}
      ${label('有效期',select('hours',[2,6,12].map(t=>[t,t+' 小时']),hours))}</div>
      <div class="tint">
        <div class="split"><h3>${s.factions[b].name}</h3>${check('peace')&&check('pass')?'<span class="pill">联合执政</span>':''}</div>
        <p>贸易　交付 40 物资，期满收取 18 金属。签约后双方锁定库存。首笔交货计本时段贸易声望。</p>
        <p>通行　交付 ${hours*3} 物资。双方通过彼此管理的地区用时减少 30%。</p>
        <p>停战　交付 ${hours*3} 物资。双方不得争夺彼此地区。签下通行与停战即可联合。</p>
        <div class="dots">${Object.keys(goods).map(k=>button('pact:'+k,check(k)?goods[k]+'生效中':'签订'+goods[k],'',check(k))).join('')}</div>
      </div>
      <b>当前协议</b>
      ${s.treaties.filter(t=>t.a===p||t.b===p).map(t=>`<div class="line split"><span>${s.factions[t.a===p?t.b:t.a].name} · ${goods[t.type]}</span>${due({due:t.until})}</div>`).join('')||'<p class="muted">暂无生效合约。</p>'}`);
  }
  function authorize(){
    const d=s.delegation;
    show('authorize','六小时委托',`<h2>${name(sel)}</h2><p>每 15 分钟检查一次。预算共 180 物资，至少保留 80 物资。委托不会自动签约、对外调动或更改外交。新委托替换旧委托。</p>
      <div class="tint">建设优先升级采集，再修路。守成补充驻地，共建完成当期议会工程。</div>
      ${d?`<p>当前委托在 ${name(d.at)}，预算尚余 ${d.budget}，${duration(d.until-s.time)} 后结束。</p>`:''}
      <div class="dots">${button('assign:develop','建设')}${button('assign:defend','守成')}${button('assign:project','共建')}${d?button('assign:','撤销委托'):''}</div>`);
  }
  function ranking(){
    const me=player();
    show('ranking','千川议会 · 第 '+(s.history.length+1)+' 届',`
      <div class="split"><b>${s.agenda}</b><small>距议会 ${clock(604800-s.time%604800)}</small></div>
      <div class="tint">
      <p>管理 ${name(s.topic)} 已累计 ${clock(s.held[s.player]||0)}。时段内累计管理时间最长可得一点，平手同获。共建与履约可各得一点。</p>
      <div class="split">${button('topic','定位 '+name(s.topic))}<span>共建 ${me.project?'已达成':'未完成'}　贸易 ${me.trade?'已交付':'未完成'}</span></div>
      </div>
      <h3>已知势力声望</h3>
      <div class="muted">仅公示声望。正式结算依次比较声望、相连地区、完成的合约。仍同分可共同执政。自治机构不参与排名。</div>
      ${contacts().filter(f=>!f.joint).sort((a,b)=>b.score-a.score||a.id-b.id).map(f=>`<div class="line split"><span>${identity(f)}</span><span><b>${f.score}</b> 声望${f===me?'　'+R.connected(s,me)+' 区　'+me.done+' 约':''}</span></div>`).join('')}
      <h3>历届记录</h3>${s.history.map(h=>`<div class="line">第 ${h.t/604800} 届　${h.names} · ${h.score} 点　我方 ${h.player} 点</div>`).join('')||'首届尚未结算'}`);
  }
  function log(){
    const moves=s.jobs.filter(j=>j.a===s.player);
    show('log','行程与纪事',`
      ${moves.map(j=>`<div class="line split"><span>${tasks[j.type]} · ${name(j.to)}　${due(j)}${j.route?.length>1?' 至下一站':''}</span>${button('loc:'+j.to,'定位')}</div>`).join('')}
      <h3>近期事件</h3>${s.logs.map(l=>`<div class="line split"><span><small>${clock(l.t)}</small>　${l.text}</span>${l.at>=0?button('loc:'+l.at,'查看'):''}</div>`).join('')}`);
  }
  function storage(){
    const line=(id,label,writable=false)=>{
      const rec=R.load(store,id);
      if(!rec&&!writable)return '';
      const desc=rec?`${rec.s.factions[rec.s.player].name} · ${rec.s.cells.length} 区 · ${clock(rec.s.time)}`:'空白';
      return `<div class="line split"><span>${label}　${desc}</span><div class="dots">${running&&writable?button('save:'+id,rec?'覆盖':'写入'):''}${rec?button('load:'+id,'读取'):''}</div></div>`;
    };
    show('storage','全境存档',`
      <p class="muted">手动读回时保持暂停，不重复计算等待。主动退出保存自动档并停时。独立手动档可保留其他世界。</p>
      ${running?button('exit','保存并退出','gold'):''}
      <h3>手动槽</h3>${Array.from({length:5},(_,i)=>line('save'+i,'存档 '+(i+1),true)).join('')}
      <h3>滚动记录</h3>${Array.from({length:3},(_,i)=>line('auto'+i,'自动 '+(i+1))).join('')}
      ${Array.from({length:7},(_,i)=>line('stage'+i,'阶段 '+(i+1))).join('')}`);
  }
  function enterFront(autoRestore=false){
    const front=s.front;
    if(!front||takingOver||typeof launch!=='function')return;
    if(!autoRestore){
      if(s.paused)R.pause(s,false);
      wall=Date.now();
      if(front.resume)front.resume.at=wall;
      save();
    }
    takingOver=true;
    const display=root.style?.display||'';
    root.hidden=true;if(root.style)root.style.display='none';
    let returned=false;
    const onReturn=(result=null,at=Date.now(),rollback=false)=>{
      if(returned||s.front!==front)return '此地已结算';
      const stamp=Number.isFinite(at)?at:Date.now();
      const next=JSON.parse(JSON.stringify(s));
      const error=result?R.resolveFront(next,result):'';
      if(error)return error;
      if(next.front?.resume)next.front.resume.running=false;
      if(!save('auto',stamp,next)&&!rollback)return '全境写入失败，请保留前线并重试';
      returned=true;
      Object.assign(s,next);
      auto=wall=stamp;
      takingOver=false;screenOff=!!document.hidden;
      root.hidden=false;if(root.style)root.style.display=display;
      origin=-1;sel=front.to;partySize=0;
      render();center();
      if(result)toast(s.logs[0].text);
      return '';
    };
    try{launch({s,front,wall,onReturn});}
    catch(error){
      if(returned)return;
      // A fresh launch failed before the battle was established. Refund the
      // exact reservation. Never discard a previously saved combat snapshot.
      const rollback=front.resume?null:{token:front.token,winner:-1,remaining:[front.attack,front.defense]};
      onReturn(rollback,autoRestore?wall:Date.now(),true);
      toast(error?.message||'无法载入前线，请重试');
    }
  }
  function begin(state,autoWall){
    s=state;origin=-1;sel=s.front?.to??player().city;partner=-1;running=true;partySize=0;
    auto=wall=autoWall??Date.now();close();
    if(autoWall==null)save();
    magnify(Math.max(.72,Math.min(1.3,atlas.clientWidth/(s.w*X),atlas.clientHeight/(s.h*Y))));
    side.scrollTop=0;
    if(autoWall!=null)enterFront(true);
  }
  function restore(id,manual){
    const frame=manual?R.load(store,id):recent();
    if(!frame){toast('这份记录不可用，请试另一份');return;}
    if(!manual&&frame.s.front?.resume?.running&&typeof launch==='function'){
      // The combat controller advances both clocks from this timestamp.
      begin(frame.s,frame.wall);return;
    }
    wall=frame.wall;catchupStart=frame.s.time;
    const restored=R.resume(frame,Date.now(),manual,stage);
    if(restored.front?.resume)restored.front.resume.running=false;
    const diff=restored.time-frame.s.time;
    begin(restored);
    if(diff>60){
      const lines=restored.logs.filter(l=>l.t>frame.s.time).slice(0,3);
      show('report','回归战报',`<p>经过 ${clock(diff)}，当前 ${clock(s.time)}。</p>
        ${lines.map(l=>`<div class="line">${l.text}</div>`).join('')}${button('log','全部纪事')}`);
    }else if(manual)toast('已读档，继续前可先检查战局');
  }
  const input=id=>root.querySelector('#rr-'+id);
  function start(){
    const size=+input('size').value,player=+input('player').value,count=+input('count').value;
    const seed=+input('seed').value,alignment=+input('alignment').value;
    if(![seed,alignment].every(x=>Number.isInteger(x)&&x>=0&&x<=4294967295)){toast('请输入 0 至 4294967295 的整数种子');return;}
    if(!Number.isInteger(count)||count<2||count>(size===6?4:size-1)){toast('此地图势力数可选 2 至 '+(size===6?4:size-1));return;}
    if(player>=count){toast('初始势力不足，请增加数量或改选我方');return;}
    begin(R.create({seed,alignment,size,count,player,era:input('era').value,biome:+input('biome').value}));
  }
  function leave(discard=false){
    if(running&&!discard){
      tick();s.paused=true;
      if(!save()){
        show('saveError','存档失败','<p>本地空间不足。保留上个完整记录，当前战局暂停中。</p>'+button('exit','重试保存','gold')+' '+button('discard','放弃未保存进度并退出'));return;
      }
    }
    clearInterval(timer);clearTimeout(noticeTimer);land?.close();
    document.removeEventListener('visibilitychange',visibility);
    window.removeEventListener('pagehide',hide);
    window.removeEventListener('pageshow',wake);
    root.removeEventListener('click',action);
    root.removeEventListener('change',change);
    root.removeEventListener('input',amountChange);
    root.innerHTML='';back();
  }
  function done(error,ok){
    if(error){toast(error);return;}
    if(ok)toast(ok);
    if(running)save();
    render();
  }
  function action(e){
    if(takingOver)return;
    const b=e.target.closest('button[data-a]');
    if(!b)return;
    const shown=preview;
    tick();
    const [a,arg]=b.dataset.a.split(':');
    switch(a){
      case 'close':if(!running)setup();else close();return;
      case 'setup':setup();return;
      case 'help':help();return;
      case 'exit':leave();return;
      case 'discard':leave(true);return;
      case 'storage':storage();return;
      case 'start':start();return;
      case 'resume':restore('',false);return;
      case 'save':
        if(R.load(store,arg)){show('replace','替换存档','此操作会覆盖该手动槽。'+button('write:'+arg,'确认覆盖','gold'));return;}
        // 空白槽直接写入。
      case 'write':if(save(arg)){storage();toast('已写入手动档');}return;
      case 'load':
        if(running){show('load','载入记录','读取后将替换当前进度。'+button('read:'+arg,'确认读取','gold'));return;}
      case 'read':restore(arg,true);return;
      case 'random':input('seed').value=Math.floor(Math.random()*1e9);input('alignment').value=input('seed').value;return;
      case 'shuffle':input('alignment').value=Math.floor(Math.random()*1e9);return;
      case 'pause':{
        const failed=R.pause(s,!s.paused);
        wall=Date.now();done('',failed?failed+' 项未执行，请查阅纪事':'');return;
      }
      case 'undo':s.pending.pop();done('','已撤回末项');return;
      case 'in':magnify(zoom*1.3);return;
      case 'out':magnify(zoom/1.3);return;
      case 'fit':magnify(Math.min(atlas.clientWidth/(s.w*X),(atlas.clientHeight-56)/(s.h*Y)));return;
      case 'city':focus(player().city);return;
      case 'topic':close();focus(s.topic);return;
      case 'latest':if(s.logs[0]?.at>=0)focus(s.logs[0].at);else log();return;
      case 'loc':close();focus(+arg);return;
      case 'ranking':ranking();return;
      case 'log':log();return;
      case 'partner':partner=+arg;diplomacy();return;
      case 'diplomacy':diplomacy();return;
      case 'authorize':authorize();return;
      case 'assign':done(R.submit(s,'delegate',[sel,arg]),s.paused?'委托已排队':arg?'已设置六小时委托':'已取消委托');close();return;
      case 'pact':done(R.submit(s,'pact',[partner,arg,hours]),s.paused?'签约已排队':'双方已签约');diplomacy();return;
      case 'march':origin=sel;render();return;
      case 'fromhome':origin=player().city;partySize=1;render();return;
      case 'cancel':origin=-1;partySize=0;render();return;
      case 'hideMenu':callout.hidden=true;return;
      case 'minus':case 'plus':
        partySize=Math.max(1,Math.min(s.cells[origin].n-1,partySize+(a==='minus'?-1:1)));partyCount();return;
      case 'take':{
        if(!shown||origin!==shown.from||sel!==shown.to||s.cells[sel].owner!==shown.owner||
          s.cells[sel].n!==shown.defense||s.cells[origin].n!==shown.source){
          toast('当地驻军已变化，请核对后重新接管');render();return;
        }
        const error=R.startFront(s,origin,sel,partySize);
        if(error){toast(error);render();return;}
        enterFront();return;
      }
      case 'reenter':enterFront();return;
      case 'go':{
        const n=+input('march')?.value;
        const err=R.submit(s,'march',[origin,sel,n]);
        if(!err)origin=-1;
        done(err,s.paused?'调动已排队':'调动已发出');return;
      }
      case 'road':case 'mine':case 'raise':case 'project':done(R.submit(s,'build',[sel,a]),s.paused?'指令已排队':'已安排'+tasks[a]);return;
    }
  }
  function amountChange(e){
    if(e.target===input('march')){partySize=+e.target.value;partyCount();}
  }
  function change(e){
    if(e.target===input('partner')){partner=+e.target.value;diplomacy();}
    else if(e.target===input('hours')){hours=+e.target.value;diplomacy();}
    else if(e.target===input('size')){
      const size=+e.target.value;
      input('count').value=size===6?4:Math.max(6,Math.min(+input('count').value,size-1));
    }
  }
  const touches=new Map();
  let drag=null;
  const pinch=()=>{const [a,b]=[...touches.values()];return Math.hypot(a.x-b.x,a.y-b.y);};
  function drop(e){
    const bounds=atlas.getBoundingClientRect();
    if(e.clientX<bounds.left||e.clientY<bounds.top||
      e.clientX>=bounds.left+bounds.width||e.clientY>=bounds.top+bounds.height)return null;
    const svg=atlas.querySelector('svg'),rect=svg.getBoundingClientRect();
    const x=Math.floor((e.clientX-rect.left)*s.w/rect.width),y=Math.floor((e.clientY-rect.top)*s.h/rect.height);
    return x>=0&&x<s.w&&y>=0&&y<s.h?y*s.w+x:null;
  }
  function target(id,from,longPress){
    tick();
    const c=map.cells[id];
    if(!c)return;
    const armed=origin===sel&&s.cells[origin]?.owner===s.player;
    if(typeof launch!=='function'){sel=id;}
    else if(s.front?.to===id){origin=-1;sel=id;}
    else if(from!=null&&from!==id){
      origin=from;sel=id;partySize=Math.min(5,s.cells[from].n-1);
    }else if(armed&&sel!==id){
      if(!longPress&&c.sight==='live'){
        const err=R.submit(s,'march',[origin,id,partySize]);
        if(!err){origin=-1;partySize=0;sel=id;}
        done(err,s.paused?'调动已排队':'调动已发出');return;
      }
      sel=id;
    }else{
      sel=id;partySize=0;
      if(c.sight!=='live')origin=-1;
      else if(c.owner===s.player)origin=c.n>1?id:-1;
      else{
        const sources=R.nearby(s,id).filter(i=>s.cells[i].owner===s.player&&s.cells[i].n>1);
        origin=sources.sort((a,b)=>s.cells[b].n-s.cells[a].n)[0]??-1;
      }
    }
    if(zoom<.48)magnify(.95);
    render();side.scrollTop=0;
  }
  atlas.addEventListener('pointerdown',e=>{
    touches.set(e.pointerId,{x:e.clientX,y:e.clientY});
    atlas.setPointerCapture(e.pointerId);
    if(touches.size===1){
      const id=e.target.closest('[data-region]')?.dataset.region,c=map.cells[id];
      drag={x:e.clientX,y:e.clientY,left:atlas.scrollLeft,top:atlas.scrollTop,id,at:Date.now(),
        send:typeof launch==='function'&&c?.sight==='live'&&c.owner===s.player&&c.n>1};
    }else{drag.multi=drag.used=true;drag.span=pinch();drag.zoom=zoom;guide.hidden=true;}
  });
  atlas.addEventListener('pointermove',e=>{
    if(!touches.has(e.pointerId)||!drag)return;
    touches.set(e.pointerId,{x:e.clientX,y:e.clientY});
    if(touches.size===2){
      drag.multi=true;
      const z=drag.zoom*pinch()/Math.max(1,drag.span);
      if(Math.abs(z-zoom)>.07)magnify(z);
    }else if(touches.size===1&&!drag.multi){
      const dx=e.clientX-drag.x,dy=e.clientY-drag.y;
      if(Math.abs(dx)+Math.abs(dy)>6)drag.used=true;
      if(drag.used&&drag.send){
        callout.hidden=true;
        const box=atlas.getBoundingClientRect();
        guide.hidden=false;
        Object.assign(guide.style,{left:drag.x-box.left+'px',top:drag.y-box.top+'px',
          width:Math.hypot(dx,dy)+'px',transform:'rotate('+Math.atan2(dy,dx)+'rad)'});
      }else if(drag.used){
        callout.hidden=true;
        atlas.scrollLeft=drag.left-dx;atlas.scrollTop=drag.top-dy;
      }
    }
  });
  function release(e){
    if(!touches.delete(e.pointerId))return;
    guide.hidden=true;
    if(drag&&e.type==='pointerup'&&!drag.multi&&drag.id!=null){
      if(!drag.used)target(+drag.id,null,Date.now()-drag.at>=380);
      else if(drag.send){
        const id=drop(e);
        if(id!=null&&id!==+drag.id)target(id,+drag.id,true);
        else choices();
      }
    }
    if(!touches.size)drag=null;
  }
  atlas.addEventListener('pointercancel',release);
  atlas.addEventListener('pointerup',release);
  atlas.addEventListener('wheel',e=>{e.preventDefault();magnify(zoom*(e.deltaY>0?.85:1.15));},{passive:false});
  function hide(){if(takingOver)return;if(!screenOff&&running){tick();save();}screenOff=true;}
  function wake(){if(takingOver)return;screenOff=false;tick();}
  function visibility(){if(document.hidden)hide();else wake();}
  document.addEventListener('visibilitychange',visibility);
  window.addEventListener('pagehide',hide);
  window.addEventListener('pageshow',wake);
  root.addEventListener('click',action);
  root.addEventListener('change',change);
  root.addEventListener('input',amountChange);
  const timer=setInterval(()=>{if(!screenOff)tick();},500);
  render();setup();
}
