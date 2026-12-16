const test=require('node:test'),assert=require('node:assert/strict');
const {readFileSync}=require('node:fs'),{join}=require('node:path');
const {runInThisContext}=require('node:vm');
const files=['map','economy','rules','game'];
const source=files.map(k=>readFileSync(join(__dirname,'..','ford-'+k+'.js'),'utf8')).join('\n');
const [MapGrid,Economy,Rules,Game]=runInThisContext('(()=>{'+source+';return [FordMap,FordEconomy,FordRules,FordGame]})()');
function advance(s,n,sides=[]){while(n--&&!s.result)Game.step(s,sides)}

test('独占、暂停争夺、十秒中立化再占领，营造作业期间不推进',()=>{
  const s=Game.create(),u=s.units[0],v=s.units[2],p=s.points[1];
  Object.assign(u,{x:40,y:p.y});
  advance(s,99);assert.equal(p.progress,99);
  Object.assign(v,{x:44,y:p.y});
  advance(s,20);assert.equal(p.progress,99);assert.equal(p.contested,true);
  v.x=62;advance(s,1);assert.equal(p.active,0);
  v.x=44;advance(s,1);assert.equal(p.active,-1);
  u.x=23;advance(s,99);assert.equal(p.owner,0);
  advance(s,1);assert.equal(p.owner,-1);
  advance(s,100);assert.equal(p.owner,1);
  v.x=67;
  const worker=Rules.spawn(s,0,'builder',p.x,p.y);
  worker.working='b1';Rules.step(s);assert.equal(p.progress,0);
});
test('立旗要求二级且两队，撤队后加速占点、撤旗和冷却',()=>{
  const s=Game.create(),p=s.points[0];
  const send=()=>Game.issue(s,0,{type:'flag',point:0});
  assert.ok(send());s.players[0].level=2;assert.ok(send());
  for(const u of s.units.filter(u=>u.side===0))Object.assign(u,{x:p.x,y:p.y});
  assert.equal(send(),'');assert.ok(send());
  for(const u of s.units.filter(u=>u.side===0))u.x=21;
  advance(s,79);assert.equal(p.owner,-1);advance(s,1);assert.equal(p.owner,0);
  Object.assign(s.units[2],{x:p.x,y:p.y});
  advance(s,1);assert.equal(p.flag,-1);assert.equal(s.flagReady[0],750);
});
test('第三分钟之后才给分，2 点逐秒、3 点每两秒，达到 420 后冻结',()=>{
  const s=Game.create();
  s.points[0].owner=s.points[1].owner=1;
  s.tick=1799;advance(s,10);assert.equal(s.score[1],0);
  advance(s,1);assert.equal(s.score[1],1);
  s.points[2].owner=1;advance(s,19);assert.equal(s.score[1],1);
  advance(s,1);assert.equal(s.score[1],4);
  s.score[1]=419;advance(s,20);assert.equal(s.score[1],420);
  assert.equal(s.result.winner,1);const same=JSON.stringify(s);Game.step(s);
  assert.equal(JSON.stringify(s),same);
});
test('同一步双基地损失先于计分。超时两种比较顺序，三项相同判和',()=>{
  const s=Game.create();
  for(const side of [0,1]){
    const b=s.buildings.find(b=>b.side===side&&b.kind==='base');
    b.hp=.4;Rules.spawn(s,1-side,'guard',b.x,b.y);
  }
  s.points[0].owner=s.points[1].owner=1;s.tick=11999;s.score[1]=419;s.credit[1].two=9;
  advance(s,1);assert.equal(s.result.winner,-1);assert.equal(s.score[1],419);
  for(const mode of ['points','base']){
    const a=Game.create({mode});a.tick=11999;
    a.buildings[0].hp=750;a.points[0].owner=0;
    advance(a,1);assert.equal(a.result.winner,mode==='base'?1:0);
  }
  const draw=Game.create();draw.tick=11999;advance(draw,1);assert.equal(draw.result.winner,-1);
});
test('可见位置有时效，隐藏订单与队伍的位置不改变电脑指令',()=>{
  const s=Game.create({difficulty:2}),u=s.units[0],v=s.units[2];
  v.x=u.x+4;advance(s,1);assert.equal(s.lastSeen[0][v.id].tick,s.tick);
  u.x=2;u.y=45;v.x=70;
  const ghost=s.lastSeen[0][v.id];ghost.x=20;ghost.y=45;
  advance(s,149);assert.equal(s.lastSeen[0][v.id].tick,1);
  advance(s,1);assert.equal(s.lastSeen[0][v.id],undefined);
  const a=Game.create(),b=Game.create();b.units[2].x=58;b.players[1].food=4;
  const decisions=[a,b].map(z=>{
    const commands=[];Rules.think(z,0,(state,side,c)=>{commands.push(c);return ''});return commands;
  });
  assert.deepEqual(decisions[0],decisions[1]);assert.ok(decisions[0].length>=2);
});
test('两时代的驻足、移动和整备效果有区别。各 24 个单位编号均可生成',()=>{
  for(const era of ['kingdom','industry']){
    const s=Game.create({era});s.units=[];
    const bow=Rules.spawn(s,0,'bow',40,25),target=Rules.spawn(s,1,'guard',43,25);
    advance(s,60);const hp=target.hp;advance(s,20);
    if(era==='industry')assert.equal(target.hp,hp);else assert.ok(target.hp<hp);
    const catalog=Economy.catalog(s);
    for(const [kind,card] of Object.entries(catalog)){
      const u=Rules.spawn(s,0,kind,6,20);assert.ok(u.maxHp>0);assert.equal(u.name,card.name);
    }
    assert.equal(Object.keys(catalog).length,24);advance(s,3);assert.ok(bow.stationary>0);
  }
});
test('三档 AI 与两个时代可以跑完十局，JSON 读档恢复决策，无失序产出',()=>{
  for(let i=0;i<10;i++){
    const s=Game.create({map:Object.keys(Game.maps)[i%8],difficulty:i%3,seed:i+1,mode:i%5?'points':'base',era:i%2?'industry':'kingdom'});
    advance(s,820,[0,1]);
    const restored=Game.restore(JSON.stringify(s));advance(s,350,[0,1]);advance(restored,350,[0,1]);
    assert.equal(JSON.stringify(s),JSON.stringify(restored));
    advance(s,12000,[0,1]);
    assert.ok(s.result&&s.tick<=12000);assert.ok(s.ai.every(a=>a.trace.length>0));
    for(const p of s.players)assert.ok(p.food>=0&&p.metal>=0);
  }
});
