// 双河谷 · 声音只读己方事件和镜头。合成器自己计时，不参与战局随机流或回放。
function fordAudio() {
  'use strict';
  const key = 'zhulu.audio.1', voiceKey='zhulu.voice.1';
  let on = true, spoken=true;
  try { on = localStorage.getItem(key) !== '0'; } catch {}
  try { spoken = localStorage.getItem(voiceKey) !== '0'; } catch {}
  const hidden = () => typeof document !== 'undefined' && document.hidden;
  const clamp = (v,a,b) => Math.min(b,Math.max(a,v));
  let ctx, output, master, field, score, stream, bed, buffer, idleTimer;
  let live=false, running=false, industrial=false, lastTick=-1;
  let nextStep=0, nextBuild=0, nextNote=0, nextMix=0, duckUntil=0;
  let stride=0, beat=0, phase=0, wanted=0, changed=0, previous=Object.create(null);
  const wait = {select:.09,order:.12,group:.24,reject:.32,blocked:1.2,built:.55,
    trained:.5,upgraded:.9,alert:2,lost:1.4,fight:.7,tide:1,warning:1,capture:.7,
    victory:4,defeat:4,draw:4,cargo:1,dispatch:.5,flag:.5};
  function channel(target,value) {
    const node=ctx.createGain();
    node.gain.value=value;
    node.connect(target);
    return node;
  }
  function fade(node,volume,seconds) {
    node.gain.cancelScheduledValues(ctx.currentTime);
    node.gain.setTargetAtTime(volume,ctx.currentTime,seconds);
  }
  function filtered(hz,quality) {
    const src=ctx.createBufferSource(), filter=ctx.createBiquadFilter();
    src.buffer=buffer;
    filter.type='bandpass';
    filter.frequency.value=hz;
    filter.Q.value=quality;
    src.connect(filter);
    return {src,filter};
  }
  function ambience(hz,q) {
    const pair=filtered(hz,q), bus=channel(field,0);
    pair.filter.connect(bus);
    pair.src.loop=true;
    pair.src.start();
    return bus;
  }
  function setup() {
    const Audio=window.AudioContext || window.webkitAudioContext;
    ctx=new Audio();
    output=channel(ctx.destination,0);
    master=channel(output,1);
    field=channel(master,0);
    score=channel(field,1);
    buffer=ctx.createBuffer(1,ctx.sampleRate*2,ctx.sampleRate);
    const data=buffer.getChannelData(0);
    let noise=923;
    for (let i=0;i<data.length;i++) {
      noise=(Math.imul(noise,1664525)+1013904223)>>>0;
      data[i]=noise/2147483648-1;
    }
    bed=ambience(310,.7);
    stream=ambience(1450,1.35);
  }
  // 仅从点击和触摸解锁。不可用时维持字幕，声音故障不能阻止下令。
  function unlock() {
    if (!on || hidden()) return;
    clearTimeout(idleTimer);
    try {
      if (!ctx || ctx.state==='closed') setup();
      if (ctx.state!=='running') ctx.resume().catch(()=>{});
      if (!live) {
        live=true;
        fade(output,.66,.035);
        fade(field,running ? 1 : 0,.055);
        nextMix=0;
      }
    } catch { live=false; on=false; }
  }
  function quiet() {
    live=false;
    stopSpeech();
    if (!ctx || ctx.state==='closed') return;
    clearTimeout(idleTimer);
    fade(output,0,.016);
    const suspend=()=>{if (!live && ctx.state==='running') ctx.suspend().catch(()=>{});};
    if (hidden()) suspend();
    else idleTimer=setTimeout(suspend,120);
  }
  function visibility() {
    if (hidden()) quiet();
    else if (on && ctx) unlock();
  }
  if (typeof document!=='undefined') document.addEventListener('visibilitychange',visibility);
  function toggle() {
    on=!on;
    if (on) { unlock(); cue('select'); }
    else quiet();
    try { localStorage.setItem(key,on?'1':'0'); } catch {}
    return on;
  }
  function dispose() {
    if (typeof document!=='undefined') document.removeEventListener('visibilitychange',visibility);
    clearTimeout(idleTimer);
    live=false; resetVoice(); samples.clear();
    if (ctx && ctx.state!=='closed') ctx.close().catch(()=>{});
  }

  // 口播只接受内置短句编号。单独的输出支路让播报期间的音乐、环境与提示音降低约 6 dB。
  const available=()=>typeof FordVoice!=='undefined' && typeof atob==='function' && !voiceFailed;
  const voiceEnabled=()=>spoken && available();
  const voiceStatus=()=>!available()?'语音不可用':!spoken?'口播已关':!on?'声音已关':'离线中文';
  const samples=new Map(), notices=new Map();
  const priority={order:1,group:1,built:1,trained:1,cargo:1,supply:1,trade:1,
    flag:2,reject:2,blocked:2,fight:2,upgraded:2,alliance:2,treaty:2,region:2,
    capture:3,council:3,warning:3,tide:4,alert:5,lost:6,victory:8,defeat:8,draw:8};
  let active=null, voiceFailed=false, spokenUntil=0, lastPriority=0, lastEvent=0;
  function stopSpeech() {
    if (!active) return;
    active.onended=null;
    try { active.stop(); } catch {}
    active=null;
    fade(master,1,.07);
  }
  function resetVoice() {
    stopSpeech();
    lastEvent=lastPriority=spokenUntil=duckUntil=0;
    previous=Object.create(null);
    notices.clear();
  }
  function toggleVoice() {
    if (!available()) return false;
    spoken=!spoken;
    if (!spoken) stopSpeech();
    try { localStorage.setItem(voiceKey,spoken?'1':'0'); } catch {}
    return spoken;
  }
  function voiceText(code,era) {
    if (!available()) return '';
    return FordVoice.text(era==='industry'?'industry':'kingdom',code==='dispatch'?'flag':code);
  }
  function speech(code,era,event) {
    if (!live || !on || hidden() || !voiceEnabled()) return false;
    if (code==='dispatch') code='flag';
    if (!Object.hasOwn(priority,code)) return false;
    const epoch=era==='industry'?'industry':'kingdom';
    const urgency=code==='alert' && event?.text==='主基地告急' ? 7 : priority[code];
    const t=ctx.currentTime;
    if (t<spokenUntil && (urgency<=lastPriority || urgency<=2)) return false;
    const local=code==='alert'||code==='lost'||code==='blocked';
    const place=local&&event ? '/'+Math.round(event.x/2)+'/'+Math.round(event.y/2) : '';
    const token=epoch+'/'+code+'/'+urgency+place;
    if ((notices.get(token)??-1)>t) return false;
    // No queue. Skip stale reports while a higher-priority message is playing.
    try {
      const key=epoch+'/'+code;
      let pcm=samples.get(key);
      if (!pcm) {
        pcm=FordVoice.decode(ctx,epoch,code);
        if (!pcm) return false;
        if (samples.size>=6) samples.delete(samples.keys().next().value);
        samples.set(key,pcm);
      }
      stopSpeech();
      const source=ctx.createBufferSource();
      source.buffer=pcm;
      source.connect(output);
      active=source;
      source.onended=()=>{
        if (active!==source) return;
        active=null;
        fade(master,1,.09);
      };
      fade(master,.5,.018);
      source.start();
      lastPriority=urgency;
      spokenUntil=t+Math.max(1,pcm.duration+.06);
      if (notices.size>=64) notices.delete(notices.keys().next().value);
      notices.set(token,t+(local?10:code==='fight'?12:code==='order'?2:3));
      return true;
    } catch {
      stopSpeech();
      voiceFailed=true;
      return false;
    }
  }

  function envelope(bus,start,level,length,attack,pan) {
    let dest=bus;
    if (pan && ctx.createStereoPanner) {
      dest=ctx.createStereoPanner();
      dest.pan.value=pan;
      dest.connect(bus);
    }
    const gain=channel(dest,0);
    gain.gain.setValueAtTime(0,start);
    gain.gain.linearRampToValueAtTime(level,start+attack);
    gain.gain.exponentialRampToValueAtTime(.00005,start+length);
    return gain;
  }
  function tone(hz,level,length,delay=0,bus=master,shape='sine',end=hz,pan=0,attack=.005) {
    const when=ctx.currentTime+delay, src=ctx.createOscillator();
    src.type=shape;
    src.frequency.setValueAtTime(hz,when);
    if (end!==hz) src.frequency.exponentialRampToValueAtTime(end,when+length*.56);
    src.connect(envelope(bus,when,level,length,attack,pan));
    src.start(when);
    src.stop(when+length+.01);
  }
  function rustle(hz,level,length,delay=0,pan=0,bus=field) {
    const {src,filter}=filtered(hz,1), when=ctx.currentTime+delay;
    filter.connect(envelope(bus,when,level,length,.006,pan));
    src.start(when,when%1.4);
    src.stop(when+length+.01);
  }
  function chime(hz,level=.12,delay=0) {
    tone(hz,level,.78,delay);
    tone(2.006*hz,level*.29,.44,delay);
    tone(3.14*hz,level*.12,.28,delay);
  }
  function cue(code,event,era,outcome) {
    // Event IDs are monotonic within a game, including guest snapshots.
    if (Number.isSafeInteger(event?.id)) {
      if (event.id<=lastEvent) return;
      lastEvent=event.id;
    }
    if (!live || !on || hidden() || !Object.hasOwn(wait,code)) return;
    if (era) industrial=era==='industry';
    if (code==='victory' && (outcome==='defeat'||outcome==='draw')) code=outcome;
    if (code==='tide' && event?.tick===3300) code='warning';
    if (code==='order' && event?.text==='编队已保存') code='group';
    if (code==='order' && event?.text==='已立旗') code='flag';
    if (code==='order' && event?.text==='已调度') code='dispatch';
    if (code==='alert' && event?.text==='护送目标失效') code='blocked';
    const t=ctx.currentTime;
    speech(code,industrial?'industry':'kingdom',event);
    if (t-(previous[code]??-99)<wait[code]) return;
    if (t<duckUntil && ['fight','select','order','cargo'].includes(code)) return;
    previous[code]=t;
    switch (code) {
      case 'select': tone(720,.095,.115,0,master,'sine',882); break;
      case 'order': tone(390,.13,.13,0,master,'triangle',294); tone(588,.06,.14,.054); break;
      case 'group': tone(330,.115,.15); tone(494,.105,.22,.08); break;
      case 'reject': tone(218,.13,.22,0,master,'triangle',115); break;
      case 'blocked': tone(209,.15,.16); tone(155,.12,.18,.14); break;
      case 'built': chime(523); chime(783,.09,.14); break;
      case 'trained': tone(294,.125,.3,0,master,'triangle'); tone(440,.09,.34,.085); break;
      case 'upgraded': case 'flag': [392,494,588].forEach((f,i)=>chime(f,.1,i*.092)); break;
      case 'lost': case 'alert':
        duckUntil=t+1.1; nextMix=0;
        for (const delay of [0,.25]) tone(530,.19,.34,delay,master,'triangle',412);
        break;
      case 'fight':
        rustle(2000,.11,.2,0,0,master);
        tone(185,.13,.24,.018,master,'triangle',70);
        break;
      case 'warning': chime(370); chime(370,.08,.31); break;
      case 'dispatch': case 'tide':
        if (industrial) { chime(740); chime(988,.1,.18); }
        else { rustle(1130,.115,.48,0,0,master); chime(494,.1,.13); chime(659,.09,.32); }
        break;
      case 'capture': chime(392); chime(588,.12,.21); break;
      case 'cargo': chime(880,.065); break;
      case 'draw': chime(392);chime(392,.105,.26);break;
      case 'victory': case 'defeat':
        (code==='victory'?[294,392,494,588,784]:[392,330,294,220]).forEach((f,i)=>chime(f,.13,i*.2));
        break;
    }
  }
  function stepSound(u,volume,pan,tick) {
    const ground=typeof FordMap==='undefined'?'plain':FordMap.terrain(u.x,u.y,tick);
    const horse=u.role==='cavalry', cart=u.role==='cart';
    const accent=(stride++%2 ? .84 : 1)*volume;
    const strike=(frequency,level,delay=0)=>tone(frequency,level*accent,.14,delay,field,'triangle',frequency*.6,pan);
    if (ground==='ford') {
      rustle(1770,accent*.125,.29,0,pan);
      rustle(2900,accent*.064,.17,.038,pan);
    } else if (ground==='bridge') {
      strike(284,.103);
      strike(420,.032,.013);
    } else if (ground==='mud') {
      strike(112,.063);
      rustle(475,accent*.15,.24,0,pan);
    } else {
      rustle(ground==='forest'?1650:780,accent*.119,.16,0,pan);
      strike(155,.047);
    }
    if (horse) { strike(247,.08); strike(213,.053,.105); }
    if (cart) { strike(126,.064); rustle(550,accent*.09,.35,.055,pan); }
  }
  // 一个五声主题。持续三秒的状态变化才改变节奏，且跳帧时不补放积压音符。
  function music(t,state) {
    if (wanted!==state) { wanted=state; changed=t; }
    if (t-changed>=3) phase=wanted;
    if (t<nextNote) return;
    const pos=(beat++)%16;
    const f=[294,0,330,392,440,0,392,330,247,0,294,330,392,294,0,0][pos];
    if (f) tone(f,.042,1.7,0,score,industrial?'triangle':'sine',f,0,.075);
    if (pos%4===0) tone(pos===8?123.5:147,.046,2.25,0,score,'sine',pos===8?123.5:147,0,.16);
    if (phase===2 || (industrial && phase===1 && pos%2===0)) {
      tone(111,.068,.3,0,score,'triangle',64);
      if (industrial) rustle(2580,.033,.18,.24,0,score);
    }
    nextNote=t+[1.25,.94,.65][phase];
  }
  function update(s,side,playing,camera) {
    const advancing=!!(playing && s && !s.result);
    if (!live || !on || hidden()) return;
    const t=ctx.currentTime;
    if (running!==advancing) {
      running=advancing;
      fade(field,advancing?1:0,.065);
      if (!advancing && !s?.result) stopSpeech();
      nextMix=0;
    }
    if (!advancing || t<nextMix) return;
    nextMix=t+.095;
    if (s.tick<lastTick) {
      beat=stride=phase=wanted=0;
      nextNote=nextStep=nextBuild=duckUntil=0;
      previous=Object.create(null);
    }
    lastTick=s.tick;
    industrial=s.era==='industry';
    const x=(camera?.x??0)*.5+42, y=(camera?.z??0)*.5+25;
    const span=clamp(camera?.span??48,4,100), near=1-span/112;
    const river=Math.min(Math.abs(x-27),Math.abs(x-57));
    const duck=t<duckUntil ? .22 : 1;
    fade(score,.7*duck,.17);
    fade(bed,(.019+.018*near)*duck,.42);
    fade(stream,(s.map==='ridge'||s.map==='plateau'?0:Math.max(0,1-river/13)*near*.046)*duck,.35);
    let moving=null, nearest=span*.45+5, contact=false, building=null;
    const distance=o=>Math.hypot(x-o.x,y-o.y);
    const pan=o=>clamp(2*(o.x-x)/span,-.7,.7);
    for (const u of s.units) {
      if (u.side!==side || u.hp<=0) continue;
      if (u.engaged) contact=true;
      if (!u.route?.length || u.waiting) continue;
      const d=distance(u);
      if (d<nearest) { moving=u;nearest=d; }
    }
    for (const b of s.buildings) {
      if (b.side!==side || b.ready || b.hp<=0 || distance(b)>span*.34+3) continue;
      if (!building || distance(b)<distance(building)) building=b;
    }
    if (moving && t>=nextStep && span<90) {
      stepSound(moving,near*duck/(1+nearest*.085),pan(moving),s.tick);
      nextStep=t+(moving.role==='cavalry'?.31:moving.role==='cart'?.55:.41);
    }
    if (building && t>=nextBuild && span<80) {
      tone(370,.069*near*duck,.17,0,field,'triangle',181,pan(building));
      rustle(2100,.055*near*duck,.14,.01,pan(building));
      nextBuild=t+1.32;
    }
    music(t,contact?2:moving?1:0);
  }
  return {unlock,enabled:()=>on,toggle,cue,update,dispose,voiceEnabled,toggleVoice,voiceStatus,
    speech,voiceText,resetVoice};
}
