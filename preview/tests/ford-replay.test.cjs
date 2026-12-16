// node --test preview/tests/ford-replay.test.cjs
// Two local players submit from their restricted views. A fresh engine then consumes
// only the accepted command journal and an initial scenario, without rerunning the players.
'use strict';
const test=require('node:test');
const assert=require('node:assert/strict');
const {loadGame}=require('./ford-balance.cjs');
const live=loadGame(),playback=loadGame();
const maps=Object.keys(live.maps),eras=Object.keys(live.eras);
const json=JSON.stringify,copy=x=>JSON.parse(json(x));
function config(i){
  return {seed:731+37*i,map:maps[i%maps.length],era:eras[Math.floor(i/maps.length)%eras.length],
    difficulty:i%3,mode:i%9?'points':'base',factions:[live.factions[i%4],live.factions[(i+1)%4]]};
}
function clients(s,side,turn){
  const v=live.view(s,side),other=1-side;
  assert.equal(v.players[other],null);assert.equal(v.groups[other],null);
  assert.equal(v.seq[side],s.seq[side]);assert.equal(v.commands,undefined);
  assert.ok(v.units.every(u=>u.side===side||(!u.route&&!u.patrol)));
  const allies=v.units.filter(u=>u.side===side&&u.hp>0);
  const camp=v.buildings.find(b=>b.kind==='camp'&&b.side===side);
  const output=[];
  if(camp)output.push({type:'train',kind:['guard','bow','scout'][(v.seed+side+turn)%3],building:camp.id});
  if(turn===0){
    output.push({type:'group',slot:0,ids:allies.map(u=>u.id)});
    output.push({type:'rally',building:camp.id,point:{x:side?64:20,y:25}});
  }
  if(turn===3)output.push({type:'upgrade',branch:side?'drill':'expand'});
  if(turn===6&&v.era==='kingdom')output.push({type:'flag',point:v.seed%3});
  if(allies.length){
    const squad=allies[(turn+side)%allies.length];
    const p=v.points[(Math.floor(v.seed/5)+turn+side)%3];
    const to={x:p.x,y:p.y};
    if(turn%5===2)output.push({type:'patrol',ids:[squad.id],points:[to]});
    else if(turn%5===4)output.push({type:'stop',ids:[squad.id]});
    else output.push({type:'move',ids:[squad.id],points:[to]});
    const rest=allies.filter(u=>u!==squad);
    if(rest.length){
      const next=v.points[(turn*2+side+v.seed)%3];
      output.push({type:'guard',ids:rest.map(u=>u.id),points:[{x:next.x,y:next.y}]});
    }
  }
  return output;
}
function same(a,b,label){
  if(json(a)!==json(b))assert.fail('状态不一致 '+label);
}
test('镜像开局交换 AI 性格与势力，出营格、站位及同时退场后的侦察记忆不偏向任何方',()=>{
  // River 2720 and islands 2723 previously diverged at the first decision
  // after both scouts retired. Check decisions, not just the final result.
  for(const [map,seed] of [['river',2720],['islands',2723]]){
    const options={map,seed,era:'industry'};
    const a=live.create(options),b=playback.create({...options,factions:[...a.factions].reverse()});
    [b.ai[0].style,b.ai[1].style]=[b.ai[1].style,b.ai[0].style];
    const brain=[0,1];
    while(!a.result&&!b.result&&a.tick<12000){
      live.step(a,brain);playback.step(b,brain);
      if(a.tick%20!==1&&a.tick!==440)continue;
      for(const side of brain){
        const own=(s,i)=>s.units.filter(u=>u.side===i);
        const west=own(a,side),east=own(b,1-side);
        assert.equal(west.length,east.length);
        assert.equal(Object.keys(a.lastSeen[side]).length,Object.keys(b.lastSeen[1-side]).length);
        for(let j=0;j<west.length;j++){
          assert.equal(west[j].formationSlot,east[j].formationSlot);
          assert.equal(west[j].hp,east[j].hp);
          assert.ok(Math.abs(west[j].x+east[j].x-84)<1e-6&&Math.abs(west[j].y-east[j].y)<1e-6,
            map+' / '+a.tick);
        }
      }
    }
    assert.equal(a.tick,b.tick);
    assert.deepEqual(a.score,[...b.score].reverse());
    assert.equal(a.result.winner,b.result.winner===-1?-1:1-b.result.winner);
  }
});
test('100 个独立种子，双端受限视图生成输入；逐步重放命令、存档中断恢复与整局结果一致',t=>{
  let commands=0,ticks=0,ended=0,restored=0;
  const seen=new Set();
  for(let i=0;i<100;i++){
    const options=config(i),a=live.create(options);
    const checkpoints=new Map(),interval=550+(options.seed%83);
    const middle=i%2?3599:interval*5;
    const key=options.map+'/'+options.era+'/'+options.seed;
    const milestones=new Set([1,interval,middle,middle+1,3600,3601,4600]);
    while(!a.result&&a.tick<12000){
      if(a.tick%interval===0){
        const turn=a.tick/interval;
        for(const side of (i+turn)%2?[0,1]:[1,0]){
          for(const cmd of clients(a,side,turn)){
            const seq=a.seq[side]+1;
            assert.equal(live.submit(a,side,cmd,seq),'');
            // Mutating UI selection after submitting cannot change the queued action.
            if(cmd.ids)cmd.ids.length=0;
            if(cmd.points)cmd.points[0].x=-1;
            assert.notEqual(live.submit(a,side,cmd,seq),'');
          }
        }
      }
      live.step(a);
      if(milestones.has(a.tick)){
        checkpoints.set(a.tick,{state:json(a),views:[0,1].map(side=>json(live.view(a,side)))});
      }
    }
    assert.ok(a.result,key);
    assert.ok(a.commands.every(r=>!r.cmd.ids||r.cmd.ids.length>0));
    assert.ok(a.seq.every(x=>x>=10));
    assert.equal(a.seq[0]+a.seq[1],a.commands.length);
    // The second engine has its own map cache and starts with no authoritative state.
    const journal=copy(a.commands);
    let b=playback.create(options),cursor=0;
    while(b.tick<a.tick&&!b.result){
      while(cursor<journal.length&&journal[cursor].tick===b.tick+1){
        const r=journal[cursor++];
        assert.equal(playback.submit(b,r.side,r.cmd,r.seq),'',key);
      }
      if(b.tick===middle){
        // Half the saves include pending orders; the remainder cross the 6-minute event.
        if(i%2===0)assert.ok(b.orders.length);
        const snapshot=json(b);
        playback.create({map:'ridge',seed:987654,era:'industry'});
        b=playback.restore(snapshot);
        assert.ok(snapshot===json(b),key);
        restored++;
      }
      playback.step(b);
      const expected=checkpoints.get(b.tick);
      if(expected){
        assert.ok(json(b)===expected.state,key+' · tick '+b.tick);
        for(const side of [0,1]){
          assert.ok(json(playback.view(b,side))===expected.views[side],key+' · 视图 '+side+' · '+b.tick);
        }
      }
    }
    assert.equal(cursor,journal.length,key);
    same(a,b,key);
    same(a.result,b.result,key);
    for(const side of [0,1])same(live.view(a,side),playback.view(b,side),key);
    commands+=cursor;ticks+=a.tick;ended++;
    seen.add(a.map+'/'+a.era);
  }
  assert.equal(seen.size,maps.length*eras.length);
  assert.equal(ended,100);assert.equal(restored,100);
  t.diagnostic('100 局完成，'+commands+' 条命令，单路累计 '+ticks+' 步，100 次存读，'+seen.size+' 种地图年代组合');
});
