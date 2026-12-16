'use strict';
const test=require('node:test'),assert=require('node:assert/strict');
const {readFileSync}=require('node:fs'),{join}=require('node:path');
const source=['map','economy','trade','trade-ai','lords','lords-ai','rules','game','archive']
  .map(k=>readFileSync(join(__dirname,'..','ford-'+k+'.js'),'utf8')).join('\n');
const data=new Map();
const [G,M]=new Function('localStorage',source+';return [FordGame,FordMap]')({
  getItem:k=>data.get(k)||null,setItem:(k,v)=>data.set(k,v)
});
const own=(s,side=0)=>s.units.filter(u=>u.side===side&&u.hp>0);

test('混编排阵按战术职责分层，前排近战位于弓手和支援单位之前',()=>{
  const s=G.create({mode:'points',army:12,map:'valley',era:'kingdom'});
  const troops=own(s,0),ids=troops.map(u=>u.id);
  assert.equal(G.issue(s,0,{type:'move',ids,points:[{x:42,y:25}],formation:'compact'}),'');
  const avgX=pred=>{
    const group=troops.filter(pred);
    assert.ok(group.length>0);
    return group.reduce((sum,u)=>sum+u.waypoints[0].x,0)/group.length;
  };
  const meleeX=avgX(u=>u.role==='guard'||u.role==='scout');
  const bowX=avgX(u=>u.role==='bow');
  const supportX=avgX(u=>u.role==='builder');
  assert.ok(meleeX>bowX,`expected melee (${meleeX.toFixed(2)}) ahead of bow (${bowX.toFixed(2)})`);
  assert.ok(bowX>=supportX-0.01,`expected bow (${bowX.toFixed(2)}) ahead of support (${supportX.toFixed(2)})`);
});

test('画线布阵沿战线展开并朝向前方，长线成横阵、短线成纵深方阵',()=>{
  const s=G.create({mode:'points',army:12,map:'valley',era:'kingdom'});
  const troops=own(s,0),ids=troops.map(u=>u.id);
  // Long vertical line across the center: wide thin line facing east (+x)
  assert.equal(G.issue(s,0,{type:'move',ids,points:[{x:42,y:25}],formation:'line',line:[{x:42,y:17},{x:42,y:33}]}),'');
  const wideSpanY=Math.max(...troops.map(u=>u.waypoints[0].y))-Math.min(...troops.map(u=>u.waypoints[0].y));
  const wideDepthX=Math.max(...troops.map(u=>u.waypoints[0].x))-Math.min(...troops.map(u=>u.waypoints[0].x));
  assert.ok(wideSpanY>10,`expected wide vertical line, got spanY=${wideSpanY.toFixed(2)}`);
  assert.ok(wideDepthX<wideSpanY,'wide line should be wider than deep');

  // Short vertical line: deeper multi-rank block, guards in front of bows
  assert.equal(G.issue(s,0,{type:'move',ids,points:[{x:42,y:25}],formation:'line',line:[{x:42,y:23},{x:42,y:27}]}),'');
  const narrowSpanY=Math.max(...troops.map(u=>u.waypoints[0].y))-Math.min(...troops.map(u=>u.waypoints[0].y));
  const narrowDepthX=Math.max(...troops.map(u=>u.waypoints[0].x))-Math.min(...troops.map(u=>u.waypoints[0].x));
  assert.ok(narrowSpanY<wideSpanY,'short line should be narrower');
  assert.ok(narrowDepthX>wideDepthX,'short line should be deeper');

  const guardX=troops.filter(u=>u.role==='guard').reduce((a,u)=>a+u.waypoints[0].x,0)/troops.filter(u=>u.role==='guard').length;
  const bowX=troops.filter(u=>u.role==='bow').reduce((a,u)=>a+u.waypoints[0].x,0)/troops.filter(u=>u.role==='bow').length;
  assert.ok(guardX>bowX,`expected guards (${guardX.toFixed(2)}) in front of bows (${bowX.toFixed(2)})`);
});

test('画线布阵经命令队列提交后可确定性重放并播报展开阵线事件',()=>{
  const run=()=>{
    const s=G.create({mode:'points',army:12,map:'valley',era:'kingdom'});
    const ids=own(s,0).map(u=>u.id);
    assert.equal(G.submit(s,0,{type:'move',ids,points:[{x:42,y:25}],formation:'line',line:[{x:42,y:19},{x:42,y:31}]}),'');
    for(let i=0;i<20;i++)G.step(s);
    return {
      events:s.events.map(e=>e.text),
      pos:own(s,0).map(u=>[u.id,Math.round(u.x*100),Math.round(u.y*100),Math.round(u.waypoints[0].x*100),Math.round(u.waypoints[0].y*100)])
    };
  };
  const a=run(),b=run();
  assert.deepEqual(a,b);
  assert.ok(a.events.some(t=>t.includes('展开阵线')));
  assert.ok(M.canWalk(42,25,'guard',0));
});
