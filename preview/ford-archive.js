// Offline encounters only. Each revision occupies one storage key. Automatic
// generations rotate by revision, independent of wall-clock changes. A failed
// write cannot tear the previous snapshot or either of the other two keys.
const FordArchive = (() => {
  'use strict';
  const prefix='com.zhuiyun.zhulu.ford.v1.';
  const autos=['auto','auto1','auto2'],manuals=['manual1','manual2','manual3'];
  const validSide=n=>n===0||n===1;
  const uint=n=>Number.isSafeInteger(n)&&n>=0;
  const inMap=p=>p&&Number.isFinite(p.x)&&p.x>=0&&p.x<=84&&Number.isFinite(p.y)&&p.y>=0&&p.y<=50;
  const listOf=(a,n)=>Array.isArray(a)&&a.length===n;
  const check=ok=>{if(!ok)throw Error('存档损坏或版本不兼容')};
  const prefixSlot=slot=>prefix+slot;
  function validate(s){
    check(s?.version===1&&uint(s.tick)&&s.tick<=(s.mode==='lords'?18000:12000)&&uint(s.seed)
      &&Object.hasOwn(FordGame.maps,s.map)&&Object.hasOwn(FordGame.eras,s.era)
      &&['lords','trade','points','base'].includes(s.mode)&&[0,1,2].includes(s.difficulty)
      &&[2,3].includes(s.maxLevel)&&uint(s.nextUnitId)&&uint(s.nextBuilding)&&uint(s.nextOrder));
    for(const key of ['players','score','groups','seq','ai','lastSeen','credit','flagReady','factions'])
      check(listOf(s[key],2));
    check(Array.isArray(s.units)&&s.units.length<s.nextUnitId&&Array.isArray(s.buildings)&&s.buildings.length<=18
      &&listOf(s.points,3)&&Array.isArray(s.orders)&&s.orders.length<=40
      &&Array.isArray(s.commands)&&Array.isArray(s.events)&&s.events.length<=40&&uint(s.eventId));
    check(FordRules.validFog(s));
    if(s.mode==='trade')check(FordTrade.valid(s));
    if(s.mode==='lords')check(FordLords.valid(s));
    const ids=new Set(),sides=[new Set(),new Set()];
    for(const u of s.units){
      check(inMap(u)&&(validSide(u.side)||s.mode==='lords'&&u.side===2)&&uint(u.id)&&u.id>0&&u.id<s.nextUnitId&&!ids.has(u.id)
        &&u.hp>0&&Number.isFinite(u.hp)&&u.hp<=u.maxHp&&Number.isFinite(u.maxHp)
        &&typeof u.kind==='string'&&Object.hasOwn(FordEconomy.catalog(s),u.kind)
        &&Array.isArray(u.route)&&u.route.length<5000&&u.route.every(inMap));
      for(const path of [u.patrol,u.waypoints])if(path!=null){
        check(Array.isArray(path)&&path.length>0&&path.length<=6&&path.every(inMap)
          &&uint(u.patrolIndex)&&u.patrolIndex<path.length);
      }
      ids.add(u.id);
      if(validSide(u.side))sides[u.side].add(u.id);
    }
    for(const b of s.buildings){
      check(inMap(b)&&validSide(b.side)&&typeof b.id==='string'&&!ids.has(b.id)
        &&['base','camp','mine','tower','workshop'].includes(b.kind)
        &&Number.isFinite(b.hp)&&Number.isFinite(b.maxHp)&&b.hp>=0&&b.hp<=b.maxHp
        &&Array.isArray(b.queue)&&b.queue.length<=3);
      for(const q of b.queue)check(typeof q.id==='string'&&uint(s.mode==='trade'?2*q.work:q.work)&&q.total>=q.work
        &&Object.hasOwn(FordEconomy.catalog(s),q.kind));
      ids.add(b.id);
    }
    for(const side of [0,1]){
      const p=s.players[side],brain=s.ai[side],g=s.groups[side];
      check(p?.side===side&&uint(p.food)&&uint(p.metal)&&[1,2,3].includes(p.level)
        &&(p.supplyCarry===undefined||uint(p.supplyCarry)&&p.supplyCarry<600)
        &&Array.isArray(p.recent)&&Array.isArray(p.wrecks)&&FordGame.factions.includes(p.faction)
        &&s.buildings.filter(b=>b.kind==='base'&&b.side===side).length===1);
      check(uint(s.seq[side])&&uint(s.score[side])&&s.score[side]<=420&&s.lastSeen[side]
        &&brain?.assignments&&Array.isArray(brain.trace)&&uint(brain.next)
        &&uint(s.flagReady[side])&&uint(s.credit[side]?.two)&&uint(s.credit[side]?.three));
      check(listOf(g,3)&&g.every(a=>Array.isArray(a)&&a.length<=sides[side].size&&
        a.every(id=>sides[side].has(id))&&new Set(a).size===a.length));
    }
    for(const p of s.points)check(inMap(p)&&[-1,0,1].includes(p.owner)&&Number.isFinite(p.progress));
    for(const order of s.orders)check(validSide(order.side)&&uint(order.seq)&&order.tick===s.tick+1&&
      typeof order.cmd?.type==='string');
    if(s.result!=null)check([-1,0,1].includes(s.result.winner)&&typeof s.result.reason==='string');
  }
  function checksum(text){
    let hash=2166136261;
    for(let i=0;i<text.length;i++)hash=Math.imul(hash^text.charCodeAt(i),16777619);
    return hash>>>0;
  }
  function write(storage,name,revision,s,side,running,at){
    const data=JSON.stringify({revision,at,side,running:!!running&&!s.result,state:s});
    storage.setItem(prefixSlot(name),JSON.stringify({format:1,data,sum:checksum(data)}));
  }
  function inspect(storage,name){
    const raw=storage.getItem(prefixSlot(name));
    if(!raw)return null;
    try{
      const v=JSON.parse(raw);
      check(v.format===1&&typeof v.data==='string'&&checksum(v.data)===v.sum);
      const entry=JSON.parse(v.data);
      check(uint(entry.revision)&&uint(entry.at)&&validSide(entry.side)&&typeof entry.running==='boolean');
      validate(entry.state);
      return {...entry,name};
    }catch{return null}
  }
  function history(storage){
    return autos.map(n=>inspect(storage,n)).filter(Boolean).sort((a,b)=>b.revision-a.revision);
  }
  function save(s,side,slot,running=false,now=Date.now()){
    if(![...autos,...manuals].includes(slot)||!validSide(side)||!uint(now))return '存档位置或时钟无效';
    if(!s?.players?.every(Boolean)||!s.ai||s.lan)return '局域网战局不可存档';
    try{validate(s)}catch{return '战局数据异常，已保留原存档'}
    try{
      const storage=localStorage;
      let target=slot,revision=1;
      if(autos.includes(slot)){
        const entries=history(storage);
        if(slot==='auto'){
          revision=(entries[0]?.revision||0)+1;
          target=autos.find(n=>!entries.some(a=>a.name===n))||entries.at(-1).name;
        }else{
          const entry=entries[autos.indexOf(slot)];
          if(!entry)return '还没有该历史记录';
          target=entry.name;revision=entry.revision;
        }
      }
      write(storage,target,revision,s,side,slot==='auto'&&running,now);
      return '';
    }catch{return '存档写入失败，请检查剩余空间或本地存储权限'}
  }
  function catchUp(s,side,elapsedMs){
    if(!validSide(side)||!s?.players?.every(Boolean)||!s.ai||s.lan||s.result
      ||!Number.isFinite(elapsedMs)||elapsedMs<100)return 0;
    const start=s.tick,count=Math.max(0,Math.min((s.mode==='lords'?18000:12000)-start,Math.floor(elapsedMs/100)));
    for(let i=0;i<count&&!s.result;i++)FordGame.step(s,[1-side]);
    return (s.tick-start)/10;
  }
  function read(slot,now=Date.now()){
    if(!uint(now))throw Error('本地时钟无效');
    let entry,storage;
    try{
      storage=localStorage;
      if(autos.includes(slot))entry=history(storage)[autos.indexOf(slot)];
      else if(manuals.includes(slot))entry=inspect(storage,slot);
    }catch{throw Error('无法读取本地存储，请检查存储权限')}
    if(!entry)throw Error('没有可读取的存档，或该档已损坏');
    const {at,side,running,name,revision}=entry;
    let state,elapsed=0;
    try{
      state=FordGame.restore(JSON.stringify(entry.state));
      if(slot==='auto'&&running)elapsed=catchUp(state,side,Math.max(0,now-at));
    }catch{throw Error('此存档无法恢复，请尝试其他历史记录')}
    // Reading a historical or manual save is a rewind, never a second idle run.
    // Seal the latest mobile checkpoint as paused without rotating history.
    if(slot==='auto'&&running){
      try{write(storage,name,revision,state,side,false,now)}
      catch{throw Error('恢复记录无法写回，原档已保留，请检查存储空间')}
    }
    return {state,side,elapsed};
  }
  function description(slot,entry){
    const {state:s,side}=entry;
    const title=slot==='auto'?'自动存档':autos.includes(slot)?'历史 '+slot.slice(-1):'手动 '+slot.slice(-1);
    const seconds=Math.floor(s.tick/10);
    const clock=Math.floor(seconds/60)+':'+String(seconds%60).padStart(2,'0');
    return [title,s.mode==='lords'?'开疆立国':s.mode==='trade'?'商路争夺':'',FordGame.maps[s.map],FordGame.eras[s.era],s.players[side].faction,clock,
      s.result?'已结算':slot==='auto'&&entry.running?'待同步':''].filter(Boolean).join(' · ');
  }
  function list(){
    const rows=[];
    try{
      const storage=localStorage;
      history(storage).forEach((a,i)=>rows.push({slot:autos[i],description:description(autos[i],a)}));
      for(const slot of manuals){
        const a=inspect(storage,slot);
        if(a)rows.push({slot,description:description(slot,a)});
      }
    }catch{}
    return rows;
  }
  return {save,read,list,catchUp};
})();
