// node --test preview/tests/ford-lords-ai.test.cjs
const test=require('node:test'),assert=require('node:assert/strict');
const {readFileSync}=require('node:fs'),{join}=require('node:path');
const src=['map','economy','lords','lords-ai','rules','game']
  .map(n=>readFileSync(join(__dirname,'..','ford-'+n+'.js'),'utf8')).join('\n');
const [Game,Rules,AI,Economy]=new Function(src+';return [FordGame,FordRules,FordLordsAI,FordEconomy]')();
const create=(extra={})=>Game.create({mode:'lords',difficulty:2,seed:37,...extra});
function orders(s,side=0){
  const commands=[],team=s.units.filter(u=>u.side===side&&u.hp>0);
  AI.think(s,side,s.ai[side],(state,who,c)=>{
    assert.equal(who,side);
    commands.push(c);return '';
  },team);
  return commands;
}
function advance(s,steps,sides){
  for(let i=0;i<steps&&!s.result;i++)Game.step(s,sides);
}
function army(s,count){
  return Array.from({length:count},(_,i)=>Rules.spawn(s,0,i%3?'guard':'bow',11+i*.4,25));
}

test('仅基地与四名平民的镜像开局，采集、派工、建营到招募均执行真实指令',()=>{
  const s=create();
  for(const side of [0,1]){
    const crew=s.units.filter(u=>u.side===side);
    assert.equal(crew.length,4);
    assert.ok(crew.every(u=>u.base==='builder'));
    const wood=crew.filter(u=>s.resources.find(r=>r.id===u.harvest.target)?.kind==='wood');
    assert.equal(wood.length,3);
    assert.equal(s.buildings.filter(b=>b.side===side).length,1);
  }
  advance(s,1,[0,1]);
  for(const side of [0,1]){
    const camp=s.buildings.find(b=>b.side===side&&b.kind==='camp');
    assert.ok(camp&&!camp.ready);
    assert.equal(s.units.find(u=>u.id===camp.worker).buildSite,camp.id);
    assert.equal(s.players[side].food,210);
  }
  advance(s,590,[0,1]);
  for(const side of [0,1]){
    assert.ok(s.buildings.some(b=>b.side===side&&b.kind==='camp'&&b.ready));
    assert.ok(s.units.some(u=>u.side===side&&u.base!=='builder'));
    assert.ok(s.resources.filter(r=>(r.x<42)===(side===0)).some(r=>r.left<r.total));
  }
});

test('缺人先补平民，空闲工人补采矿，不打断施工、在采和返程',()=>{
  const s=create();
  const [idle,busy,carry,working]=s.units;
  delete idle.harvest;
  busy.buildSite='b0';
  carry.harvest.phase='return';carry.load={kind:'wood',amount:20};
  working.harvest={target:'r1',phase:'gather',ticks:15};working.working='r1';
  assert.deepEqual(orders(s).filter(c=>c.type==='gather'),[{type:'gather',ids:[idle.id],target:'r2'}]);
  s.units=s.units.filter(u=>u.side!==0);
  assert.ok(orders(s).some(c=>c.type==='train'&&c.kind==='builder'));
});

test('以可见过的中立守卫和公开营地选路，不读取隐藏敌军位置及敌方存量',()=>{
  const s=create();army(s,2);
  s.lastSeen[0][100]={side:2,campId:'n0',tick:0,until:150,x:16,y:13};
  const before=orders(s);
  assert.ok(before.some(c=>c.type==='advance'&&c.points[0].x===16));
  assert.notEqual(s.ai[0].plan,'回防基地');
  const fail=()=>{throw Error('访问了不可见的敌方资料')};
  Object.defineProperty(s.players,1,{get:fail});
  for(const u of s.units)if(u.side!==0){
    Object.defineProperty(u,'x',{get:fail});
    Object.defineProperty(u,'y',{get:fail});
  }
  s.ai[0].assignments={};
  assert.deepEqual(orders(s),before);
});

test('主城告警派回援军，伤员整补，威胁过期后恢复分路推进',()=>{
  const s=create(),squads=army(s,7);
  s.tick=2300;squads[0].hp=5;
  s.lastSeen[0][70]={side:1,x:10,y:24,tick:2299,until:2449};
  const first=orders(s);
  assert.ok(first.some(c=>c.type==='return'&&c.ids.includes(squads[0].id)));
  assert.ok(first.some(c=>c.type==='advance'&&c.points[0].x===10));
  assert.equal(s.ai[0].plan,'回防基地');
  s.tick=2500;squads[0].hp=squads[0].maxHp;
  const paths=orders(s).filter(c=>c.type==='advance'&&c.points.at(-1).x===78);
  assert.equal(paths.length,7);
  assert.equal(new Set(paths.map(c=>c.points[0].y)).size,2);
  for(const cmd of paths)assert.equal(Game.issue(s,0,cmd),'');
  s.tick+=20;
  assert.ok(!orders(s).some(c=>c.type==='advance'),'不能频繁重置同一路线');
  s.buildings[0].lastHit=s.tick;
  assert.equal(orders(s).filter(c=>c.type==='advance'&&c.points[0].x===6).length,7);
});

test('决战期保留的少量作战队也会进攻，其他模式不会启动领主电脑',()=>{
  const s=create();army(s,1);s.tick=10800;
  assert.ok(orders(s).some(c=>c.type==='advance'&&c.points.at(-1).x===78));
  s.mode='points';assert.deepEqual(orders(s),[]);
});

test('两时代实战推进到清营、科研、三级与基地胜利，存档重放决策一致',()=>{
  for(const [side,era,difficulty] of [[0,'kingdom',2],[1,'industry',1]]){
    const s=create({era,difficulty});
    advance(s,860,[side]);
    const restored=Game.restore(JSON.stringify(s));
    advance(s,420,[side]);advance(restored,420,[side]);
    assert.equal(JSON.stringify(s),JSON.stringify(restored));
    advance(s,5000,[side]);
    const p=s.players[side];
    assert.ok(p.cleared>=2&&p.tech.length>=1);
    assert.equal(p.level,3);
    assert.equal(s.result?.winner,side);
    assert.equal(s.buildings.find(b=>b.side!==side&&b.kind==='base').hp,0);
    assert.ok(Economy.upkeep(s,side)>0&&p.food>=0&&p.metal>=0);
    assert.ok(s.ai[side].trace.length<=12);
  }
});
