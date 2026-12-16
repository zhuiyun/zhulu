// node --test preview/tests/ford-trade-ai.test.cjs
const assert=require('node:assert/strict'),test=require('node:test');
const {readFileSync}=require('node:fs'),{join}=require('node:path');
const source=['map','trade','trade-ai'].map(k=>readFileSync(join(__dirname,'..','ford-'+k+'.js'),'utf8')).join('\n');
const [Trade,AI]=new Function(source+';return [FordTrade,FordTradeAI]')();
function setup(difficulty=2,side=0){
  const s={mode:'trade',tick:0,seed:810,era:'kingdom',difficulty,score:[0,0],lastSeen:[{},{}],
    buildings:[{side,kind:'base',x:side?78:6,y:25,hp:1800,maxHp:1800}],
    points:[7,25,43].map(y=>({x:42,y,active:-1,owner:-1})),players:[{},{}]};
  Trade.init(s);
  const brain={assignments:{},trace:[],style:0},team=[];
  const player=s.players[side]={charter:null,charterReady:0};
  function add(role,x=10,y=25){
    const u={id:team.length+1,side,x:side?84-x:x,y,base:role,role,hp:100,maxHp:100};
    team.push(u);return u;
  }
  function run(){
    const orders=[];
    AI.think(s,side,brain,(state,i,c)=>{
      assert.equal(i,side);
      orders.push(c);
      if(c.type==='charter'){player.charter=c.branch;player.charterReady=s.tick+900;return ''}
      const u=team.find(u=>u.id===c.ids[0]);
      assert.ok(u);
      u.convoyId=c.type==='convoy'?c.target:null;
      u.route=c.points||[];
      return '';
    },team);
    return orders;
  }
  function cart(owner,x){
    const c={id:1,owner,lane:1,x:side?84-x:x,y:25,expires:1600,moving:true,speed:.68,value:1};
    s.trade.carts=[c];s.trade.next=null;s.tick=500;return c;
  }
  return {s,brain,team,add,run,cart,player};
}
test('三档预判窗口不同，预接后维持跟车，商会按冷却转驿站',()=>{
  for(const d of [0,1,2]){
    const {s,add,run,player,brain,cart}=setup(d);
    add('guard');add('scout');
    const orders=run();
    assert.equal(player.charter,'guild');
    assert.equal(orders.filter(o=>o.type==='convoy').length,d?2:0);
    s.tick=20;assert.deepEqual(run(),[]);
    const c=cart(0,39);c.value=2;
    run();assert.equal(player.charter,'guild');
    assert.equal(brain.tradeCharter,d?'relay':'guild');
    s.tick=920;run();assert.equal(player.charter,brain.tradeCharter);
  }
});
test('镜像双方都能分兵截车，交割前来不及则放弃追赶，最后一班没有预告也能决策',()=>{
  for(const side of [0,1]){
    const {s,add,run,cart}=setup(2,side);
    const c=cart(1-side,48);add('scout',44);add('guard',60);
    const orders=run();
    assert.ok(orders.some(o=>o.type==='convoy'&&o.target===c.id));
    assert.ok(orders.some(o=>o.type==='advance'&&o.points[0].y===25&&
      (o.points[0].x-c.x)*(side?-1:1)>0));
    c.x=side?14.5:69.5;s.tick+=40;
    assert.ok(!run().some(o=>o.type==='convoy'));
  }
});
test('留一队护车并预派快队，不打断营造，不追已过时的敌情',()=>{
  const {s,run,add,cart}=setup();
  const escort=add('guard',34),scout=add('scout',36),worker=add('builder');
  worker.working='camp';const c=cart(0,34);
  s.trade.next={id:2,lane:2,x:42,y:43,at:1050,value:1};
  s.lastSeen[0][6]={tick:300,until:500,x:6,y:25};
  const orders=run().filter(o=>o.ids);
  assert.deepEqual(orders.map(o=>[o.target,o.ids[0]]),[[c.id,escort.id],[2,scout.id]]);
});
test('只读己方和公开信息，有主城警报优先回防，恢复后继续商路',()=>{
  const {s,add,run,brain}=setup();add('guard');add('scout');add('bow');
  s.lastSeen[0][4]={x:8,y:25,tick:0,until:150};
  const hidden=()=>{throw Error('不允许读取隐藏敌情')};
  Object.defineProperty(s,'units',{get:hidden});Object.defineProperty(s.players,1,{get:hidden});
  s.buildings.push({side:1,get hp(){return hidden()}});
  const orders=run();
  assert.ok(orders.some(o=>o.type==='advance'&&o.points[0].x===8));
  assert.equal(brain.plan,'保护主城');
  s.tick=160;assert.ok(run().some(o=>o.type==='convoy'));
  s.mode='points';assert.deepEqual(run(),[]);
});
test('伤员脱离护送休整，健康后归队，不向失效目标反复下令',()=>{
  const {s,add,run}=setup();const u=add('guard');u.hp=14;
  assert.ok(run().some(o=>o.type==='return'));
  s.tick=40;u.hp=60;assert.deepEqual(run(),[]);
  s.tick=100;u.hp=80;assert.ok(run().some(o=>o.type==='convoy'));
  s.result={winner:1};assert.deepEqual(run(),[]);
});

test('真实命令层跨时代镜像开局，预接、交付与读档重放能达成商票胜利',()=>{
  const files=['map','economy','trade','trade-ai','rules','game'];
  const game=new Function(files.map(n=>readFileSync(join(__dirname,'..','ford-'+n+'.js'),'utf8')).join('\n')+
    ';return FordGame')();
  for(const [side,era] of [[0,'kingdom'],[1,'industry']]){
    const state=game.create({mode:'trade',era,difficulty:1,seed:37});
    for(let i=0;i<430;i++)game.step(state,[side]);
    assert.ok(state.units.some(u=>u.side===side&&u.convoyId===1));
    const restored=game.restore(JSON.stringify(state));
    for(let i=0;i<500;i++){game.step(state,[side]);game.step(restored,[side])}
    assert.equal(JSON.stringify(state),JSON.stringify(restored));
    assert.ok(state.trade.log.some(c=>c.side===side));
    for(let i=0;i<6000&&!state.result;i++)game.step(state,[side]);
    assert.equal(state.result?.winner,side);
    assert.ok(state.score[side]>=state.trade.goal);
    assert.equal(state.players[side].charter,'relay');
  }
});
