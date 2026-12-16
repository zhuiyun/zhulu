// node --test preview/tests/campaign.test.cjs
const test=require('node:test');
const assert=require('node:assert/strict');
const {readFileSync}=require('node:fs');
const {join}=require('node:path');
const {runInThisContext}=require('node:vm');
const source=['skirmish.js','campaign.js'].map(file=>readFileSync(join(__dirname,'..',file),'utf8')).join('\n');
const campaign=runInThisContext(`(()=>{"use strict";${source}\nreturn createCampaign})()`);
const close=(actual,want)=>assert.ok(Math.abs(actual-want)<1e-7,`${actual} ≠ ${want}`);
const advance=(sim,seconds)=>{
  for(let i=0;i<seconds*60;i++)sim.step(1/60)
};
const snapshot=sim=>JSON.stringify(sim);

test('布阵只推进动作，允许预购和升级，预购数量与军需受限',()=>{
  const sim=campaign(5,false),team=sim.sides[1];
  assert.equal(sim.campaign,true);
  assert.equal(sim.playerEast,false);
  assert.equal(sim.move([0],0,0),false);
  assert.equal(sim.move([9],0,-5.8),true);
  assert.equal(sim.order(3),false);
  assert.equal(sim.order(1),true);
  assert.equal(sim.improve(),true);
  assert.equal(sim.improve(),false);
  assert.equal(sim.order(0),false);
  const before=snapshot(sim.sides);
  sim.step(12);
  close(sim.time,12);close(sim.played,0);
  assert.equal(sim.phase,'ready');
  assert.equal(snapshot(sim.sides),before);
  assert.equal(team.stock,0);
  assert.equal(team.queue[0].left,4.6);
  assert.ok(sim.sites.every(p=>p.owner===null&&p.progress===0));
  close(sim.units[9].z,-5.8);
  const full=campaign(5);
  for(let i=0;i<3;i++)assert.equal(full.order(i),true);
  assert.equal(full.order(0),false);
  full.start();full.step(21);
  assert.ok(full.sides[0].stock>=full.cost);
  assert.equal(full.order(1),false);
});

test('据点分数、生产加成和库存按所属阵营结算，升级保留已有生产进度',()=>{
  for(const east of [true,false]){
    const sim=campaign(81,east),team=sim.sides[east?0:1];
    sim.order(0);sim.start();
    for(const p of sim.sites){p.owner=east;p.progress=east?1:-1}
    sim.step(1);
    close(team.score,3.5);close(team.stock,87);close(team.queue[0].left,5.75);
    assert.equal(sim.improve(),true);
    close(team.queue[0].left,5.75*4.6/7);
    close(team.stock,7);
    sim.paused=true;
    const before=snapshot(sim);
    sim.step(8);assert.equal(snapshot(sim),before);
    sim.paused=false;advance(sim,1);
    close(sim.played,2);close(team.score,7)
  }
});

test('满员时首单待命，空槽在退场动画播放完毕后才复用',()=>{
  const sim=campaign(9),team=sim.sides[0];
  sim.order(1);sim.order(2);sim.start();advance(sim,8);
  assert.deepEqual(team.queue.map(q=>q.left),[0,7]);
  const vacant=sim.units[6];
  vacant.hp=0;
  advance(sim,1);
  assert.equal(vacant.hp,0);
  assert.equal(team.queue.length,2);
  advance(sim,.1);
  assert.equal(vacant.hp,vacant.maxHp);
  assert.equal(vacant.role,1);
  assert.equal(vacant.fall,0);
  assert.equal(team.queue.length,1);
  assert.ok(vacant.x<-10);
});

test('守军不会离开据点追远敌，重新移动或指定交锋立即生效',()=>{
  const sim=campaign(17);
  const guard=sim.units[0];
  sim.move([0],0,5.8);sim.step(9);
  // Keep the test's distant opposition in place to exercise the guard radius.
  for(const u of sim.units)if(!u.east)u.pace=0;
  sim.start();advance(sim,9);
  assert.ok(Math.hypot(guard.x,guard.z-5.8)<sim.radius);
  assert.equal(sim.sites[2].owner,true);
  assert.equal(sim.attack([0],1),false);
  assert.equal(sim.attack([0],9),true);
  assert.equal(guard.focus,9);
  assert.equal(sim.move([0],-4,0),true);
  assert.equal(guard.focus,null);
  assert.deepEqual(guard.goal,{x:-4,z:0});
  const duel=campaign(7);
  assert.equal(duel.attack([0],9),true);
  assert.equal(duel.phase,'fighting');
  for(let f=0;f<900&&!duel.units.some(u=>u.east&&u.partner!==null);f++)duel.step(1/60);
  const engaged=duel.units.find(u=>u.east&&u.partner!==null);
  assert.ok(engaged);
  assert.equal(duel.move([engaged.id],-8,0),true);
  assert.equal(engaged.partner,null);
});

test('电脑自主分兵和增援，玩家不下令时不代购，终局停止更新',()=>{
  for(const east of [true,false]){
    const sim=campaign(31,east),human=sim.sides[east?0:1],bot=sim.sides[east?1:0];
    assert.equal(sim.start(),true);assert.equal(sim.start(),false);
    const lanes=sim.units.filter(u=>u.east!==east).map(u=>u.goal.z);
    assert.ok(lanes.some(z=>z<-3)&&lanes.some(z=>z>3)&&lanes.some(z=>Math.abs(z)<2));
    assert.equal(bot.level,2);
    assert.equal(bot.stock,0);
    sim.step(240);
    assert.equal(sim.phase,'finished');
    assert.equal(sim.winner,!east);
    close(bot.score,sim.goal);
    assert.ok(sim.played>=50&&sim.played<=120);
    assert.ok(sim.reason);
    assert.equal(human.level,1);
    assert.equal(human.queue.length,0);
    const end=snapshot(sim);
    assert.equal(sim.order(2),false);
    assert.equal(sim.improve(),false);
    assert.equal(sim.move([0,9],0,0),false);
    assert.equal(sim.attack([0,9],1),false);
    sim.step(9);assert.equal(snapshot(sim),end)
  }
});

test('玩家仅通过分兵、招募和调度即可赢得东西方对局',()=>{
  for(const [seed,east] of [[0,true],[3,false]]){
    const sim=campaign(seed,east),human=sim.sides[east?0:1];
    const squad=sim.units.filter(u=>u.east===east).sort((a,b)=>a.z-b.z);
    sim.order(2);sim.improve();
    for(const [i,z] of [-5.8,0,5.8].entries())
      sim.move(squad.slice(i*3,i*3+3).map(u=>u.id),east?-.75:.75,z);
    sim.step(10);sim.start();
    for(let t=0;t<180&&sim.phase==='fighting';t++){
      if(t&&human.queue.length<2)sim.order((t+seed)%3);
      for(const u of squad)if(t&&u.hp&&!u.goal&&Math.abs(u.x)>7){
        const site=sim.sites.slice().sort((a,b)=>(a.owner===east)-(b.owner===east)||b.points-a.points)[0];
        sim.move([u.id],east?-.8:.8,site.z)
      }
      advance(sim,1)
    }
    assert.equal(sim.winner,east);
    close(human.score,sim.goal)
  }
});
