'use strict';
const test=require('node:test'),assert=require('node:assert/strict');
const {loadGame}=require('./ford-balance.cjs');
const game=loadGame();
const send=(s,u,type,x)=>game.issue(s,u.side,{type,ids:[u.id],points:[{x,y:25}]});
test('两年代、八地图的 2/6/12 队预设都从可通行位置出发，存读保持原兵力',()=>{
 for(const era of Object.keys(game.eras))for(const map of Object.keys(game.maps))for(const army of [2,6,12]){
   const s=game.create({era,map,army});
   for(const side of [0,1]){
     const troops=s.units.filter(u=>u.side===side);
     assert.equal(troops.length,army);
     assert.equal(s.players[side].level,army===2?1:army===6?2:3);
     assert.equal(game.issue(s,side,{type:'move',ids:troops.map(u=>u.id),points:[{x:42,y:25}]}),'');
   }
   assert.equal(game.restore(JSON.stringify(s)).units.length,army*2);
 }
});
test('进攻移动和巡逻遇到可见敌人暂停，敌人离开后恢复路线，停止立即接管',()=>{
 for(const type of ['advance','patrol']){
   const s=game.create(),[u,,v]=s.units;
   Object.assign(u,{x:37,y:25});Object.assign(v,{x:37.7,y:25});
   assert.equal(send(s,u,type,44),'');game.step(s);
   assert.equal(u.contactHold,true);assert.equal(u.x,37);assert(v.hp<v.maxHp);
   v.x=58;game.step(s);assert(!u.contactHold);assert(u.x>37);
   assert.equal(send(s,u,'stop',40),'');const x=u.x;game.step(s);
   assert.equal(u.x,x);assert(!u.advance&&!u.contactHold&&!u.patrol);
 }
});
test('追加途经点保留原目标，超限失败时整编队维持原命令',()=>{
 const s=game.create(),[u,v]=s.units;
 assert.equal(send(s,u,'move',13),'');
 for(const x of [15,18,20])assert.equal(send(s,u,'append',x),'');
 assert.deepEqual(Array.from(u.waypoints,o=>o.x),[13,15,18,20]);
 const before=JSON.stringify([u,v]);
 assert.ok(game.issue(s,0,{type:'append',ids:[v.id,u.id],points:[{x:23,y:25}]}));
 assert.equal(JSON.stringify([u,v]),before);
});

