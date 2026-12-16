// node --test preview/tests/ford-orders.test.cjs
'use strict';
const test=require('node:test');
const assert=require('node:assert/strict');
const {loadGame}=require('./ford-balance.cjs');
const game=loadGame();
const pos=({x,y})=>({x,y});
const distance=(a,b)=>Math.hypot(a.x-b.x,a.y-b.y);
const place=(unit,x,y=25)=>Object.assign(unit,{x,y});
const visible=(s,u)=>game.view(s,0).units.some(v=>v.id===u.id);
const copy=s=>game.restore(JSON.stringify(s));
function step(s,n=1){while(n-->0)game.step(s)}
function send(s,u,type,params={}){
  assert.equal(game.submit(s,u.side,{type,ids:[u.id],...params}),'');
}
function go(s,u,type,x,y=25){send(s,u,type,{points:[{x,y}]})}

test('持续追击共享视野中的快速目标，每次更新路线都能继续向前',()=>{
  const s=game.create(),[guard,eye,,runner]=s.units;
  place(guard,37);place(eye,47);place(runner,42);
  send(s,guard,'focus',{target:runner.id});
  go(s,runner,'move',52);
  // Re-routing every half second used to return the pursuer to x=37.
  for(let i=0;i<6;i++){
    const before=guard.x;
    step(s,10);
    assert.equal(guard.targetId,runner.id);
    assert.ok(guard.x>before+.9);
    assert.ok(distance(guard.route.at(-1),runner)<1);
  }
  assert.ok(distance(guard,runner)>6&&visible(s,runner));
  const restored=copy(s);
  step(s,100);step(restored,100);
  assert.equal(JSON.stringify(restored),JSON.stringify(s));
  assert.equal(guard.focus,runner.id);
  assert.ok(runner.hp<runner.maxHp&&distance(guard,runner)<=guard.reach);
  assert.equal(guard.route.length,0);
});

test('目标自然跑出视野，两个隐藏去向均不改变追兵的路径与终点',()=>{
  const s=game.create(),[guard,,,runner]=s.units;
  place(guard,37);place(runner,42);
  send(s,guard,'focus',{target:runner.id});
  go(s,runner,'move',52);
  step(s,10);
  assert.ok(visible(s,runner));
  const known=pos(guard.route.at(-1));
  assert.ok(known.x>42);
  step(s,10);
  assert.ok(!visible(s,runner));
  assert.equal(guard.targetId,null);
  step(s,10); // Leave clearance for either route through the next cell.
  const other=copy(s),[peer,,,hidden]=other.units;
  go(other,hidden,'move',52,27);
  for(let i=0;i<70;i++){
    step(s);step(other);
    assert.ok(!visible(s,runner)&&!visible(other,hidden));
    assert.deepEqual(peer,guard);
  }
  assert.notDeepEqual(pos(hidden),pos(runner));
  assert.deepEqual(pos(guard),known);
  assert.equal(guard.route.length,0);
});

test('驻守响应警戒圈内的敌人，敌人离圈后仍可见也归位',()=>{
  const s=game.create(),[guard,,enemy]=s.units;
  place(guard,42);place(enemy,46);
  const post=pos(guard);
  go(s,guard,'guard',42);
  step(s,10);
  assert.deepEqual(pos(guard),post);
  go(s,enemy,'move',45);
  step(s,40);
  assert.ok(guard.x>43&&guard.focus===enemy.id&&enemy.hp<enemy.maxHp);
  go(s,enemy,'move',47);
  step(s,35);
  assert.ok(visible(s,enemy));
  assert.deepEqual(guard.station,post);
  assert.ok(distance(guard,post)<=.6);
  assert.equal(guard.route.length,0);
  assert.equal(guard.focus,null);
});

test('多人一字阵驻守时保留各队的落点，周期检查不会挤回同一个格心',()=>{
  const s=game.create(),[a,b]=s.units;
  place(a,42);place(b,42,24);
  send(s,a,'guard',{ids:[a.id,b.id],formation:'line',points:[{x:46,y:25}]});
  step(s);
  const slots=[a,b].map(u=>pos(u.route.at(-1)));
  assert.ok(distance(...slots)>1);
  step(s,70);
  for(const [i,u] of [a,b].entries()){
    assert.deepEqual(u.station,slots[i]);
    assert.ok(distance(u,u.station)<=.6);
    assert.equal(u.route.length,0);
  }
  assert.ok(distance(a,b)>1);
});

test('停止会解除追击、驻守和护送，跨过多次检查也不会自行恢复旧命令',()=>{
  for(const type of ['focus','guard','escort']){
    const s=game.create(),[guard,friend,enemy]=s.units;
    place(guard,42);place(enemy,45);place(friend,47);
    if(type==='guard')go(s,guard,type,42);
    else send(s,guard,type,{target:type==='focus'?enemy.id:friend.id});
    step(s,10);
    assert.ok(guard.x>42&&guard.route.length);
    const here=pos(guard);
    send(s,guard,'stop');
    go(s,friend,'move',51);
    step(s,40);
    assert.deepEqual(pos(guard),here,type);
    assert.equal(guard.targetId,null);
    assert.equal(guard.station,null);
    assert.equal(guard.escort,null);
    assert.equal(guard.route.length,0);
  }
});

test('护送目标过桥后转向，跟随者保留桥头排队与拐点，等候期间可读档',()=>{
  const s=game.create(),[guard,friend]=s.units;
  place(guard,19);place(friend,22);
  send(s,guard,'escort',{target:friend.id});
  go(s,friend,'move',36,29);
  while(s.tick<60&&!guard.waiting)step(s);
  assert.ok(guard.waiting&&guard.arrival);
  const restored=copy(s);
  while(s.tick<210){
    step(s);step(restored);
    if(guard.x>=23&&guard.x<=31)assert.equal(guard.y,25);
  }
  assert.equal(JSON.stringify(s),JSON.stringify(restored));
  assert.equal(guard.escort,friend.id);
  assert.ok(distance(guard,friend)<=2.3&&guard.y>26);
});

test('无效命令保留驻守，指定目标与后续手动移动依次覆盖旧任务',()=>{
  const s=game.create(),[guard,,enemy,hidden]=s.units;
  place(guard,42);place(enemy,46);
  go(s,guard,'guard',42);
  send(s,guard,'focus',{target:hidden.id});
  step(s);
  assert.equal(s.events.at(-1).code,'reject');
  assert.deepEqual(guard.station,{x:42,y:25});
  send(s,guard,'focus',{target:enemy.id});
  step(s,10);
  assert.equal(guard.targetId,enemy.id);
  assert.equal(guard.station,null);
  go(s,guard,'move',37);
  go(s,enemy,'move',44);
  step(s,80);
  assert.equal(guard.targetId,null);
  assert.deepEqual(pos(guard),{x:37,y:25});
});

test('交战中下达手动移动，解除原地接战并立即执行',()=>{
  const s=game.create(),[guard,,enemy]=s.units;
  place(guard,42);place(enemy,44);
  go(s,guard,'advance',46);
  step(s,15);
  assert.ok(guard.contactHold&&guard.engaged);
  const from=guard.x;
  go(s,guard,'move',37);
  step(s);
  assert.ok(!guard.contactHold&&!guard.advance&&guard.x<from);
  step(s,75);
  assert.deepEqual(pos(guard),{x:37,y:25});
});

test('进攻移动和巡逻接敌会暂驻，战后继续原路，普通移动保持行军',()=>{
  for(const type of ['advance','patrol','move']){
    const s=game.create(),[guard,,enemy]=s.units;
    place(guard,42);place(enemy,44);
    enemy.hp=4;
    go(s,guard,type,46);
    step(s,12);
    assert.equal(!!guard.contactHold,type!=='move');
    assert.equal(guard.focus,enemy.id);
    assert.ok(guard.route.length);
    const atContact=guard.x;
    step(s);
    if(type==='move')assert.ok(guard.x>atContact);
    else assert.equal(guard.x,atContact);
    step(s,35);
    assert.equal(enemy.hp,0);
    assert.ok(!guard.contactHold&&guard.x>45);
    step(s,18);
    if(type==='patrol')assert.ok(guard.x<45&&guard.patrol);
    else assert.equal(guard.x,46);
  }
});
