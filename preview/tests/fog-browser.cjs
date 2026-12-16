// node preview/tests/fog-browser.cjs after preview/build-battle.ps1
// Only a private temporary test page gets this probe and a fixed camera.
// All selection, movement, time control and save/load actions use game inputs.
'use strict';
const {chromium}=require('playwright'),fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const out=path.resolve(__dirname,'../../output/verification');
const fixture=path.join(require('node:os').tmpdir(),'zhulu-fog-'+process.pid+'-'+Date.now()+'.html');
const probe=`
 window.fogCheck={
   frame:()=>{
     focus({x:17.6,y:25.4},36,-12);cam.pitch=51;
     return lastUi;
   },
   read:()=>{
     const scout=own().find(u=>u.base==='scout');
     const tag=hits.find(h=>h.kind==='unit'&&h.obj.id===scout?.id);
     const target=at({x:ink.clientWidth/2,y:ink.clientHeight/2});
     const enemy=s.buildings.find(b=>b.side!==side&&b.kind==='base');
     return {
       tick:s.tick,mode:s.mode,paused,lastUi,ids,fast:view.fast,cam,factor,
       mask:visibility?.join(''),enemy:enemy&&{x:enemy.x,y:enemy.y},
       aimed:target?.kind,enemyHits:hits.filter(h=>['building','unit'].includes(h.kind)&&h.obj.side!==side).length,
       pointHits:hits.filter(h=>h.kind==='point').length,
       scout:scout&&{id:scout.id,x:scout.x,y:scout.y,walking:!!scout.route.length},
       body:tag?.body&&[Math.round(tag.body.x),Math.round(tag.body.y)],
       orders:s.orders.filter(e=>e.side===side).map(e=>e.cmd),
       accepted:s.commands.filter(e=>e.side===side).map(e=>e.cmd),
       errors:s.events.filter(e=>e.side===side&&e.code==='reject').map(e=>e.text)
     }
   },
   errors:()=>[el('land'),el('actors')].map(c=>c.getContext('webgl')?.getError())
 };
`;
const tile=(v,x,y)=>Number(v.mask[85*y+x]);
const counts=v=>[0,1,2].map(k=>v.mask.split(String(k)).length-1);
async function check(browser){
 const p=await browser.newPage({viewport:{width:1360,height:768}}),errors=[];
 p.setDefaultTimeout(45000);
 p.on('pageerror',e=>{errors.push(e.message);console.error(e.message)});
 const source=fs.readFileSync(path.resolve(__dirname,'../battle.html'),'utf8');
 const html=source.replace(' home();\n if([',probe+' home();\n if([');
 assert.notEqual(source.length,html.length,'missing fog test hook');
 fs.writeFileSync(fixture,html,{flag:'wx'});
 try{await p.goto(require('node:url').pathToFileURL(fixture).href,{timeout:85000})}
 finally{fs.unlinkSync(fixture)}
 console.log('loaded offline fog fixture');
 const btn=id=>p.locator('[data-f="'+id+'"]:visible').first().click();
 const read=()=>p.evaluate(()=>window.fogCheck.read());
 const next=stamp=>p.waitForFunction(t=>window.fogCheck.read().lastUi>t,stamp);
 const frame=async()=>next(await p.evaluate(()=>window.fogCheck.frame()));
 async function shot(name){
   await p.waitForTimeout(2600);
   await next((await read()).lastUi);
   assert.deepEqual(await p.evaluate(()=>window.fogCheck.errors()),[0,0]);
   await p.screenshot({path:path.join(out,'0.5.2-fog-'+name+'.jpg'),quality:96});
 }
 await btn('settings');await p.selectOption('[name=mode]','points');
 await p.selectOption('[name=side]','0');await p.selectOption('[name=army]','2');
 await p.selectOption('[name=difficulty]','0');await btn('apply');
 await btn('start');await btn('pause');
 await p.waitForFunction(()=>!!window.fogCheck.read().body);
 await frame();
 const start=await read();
 assert(start.fast&&start.paused);assert.equal(start.mode,'points');
 assert.equal(start.mask.length,4335);assert.equal(tile(start,10,26),2);
 assert.equal(tile(start,27,25),0);assert.equal(tile(start,42,25),0);
 assert.equal(tile(start,start.enemy.x,start.enemy.y),0);
 assert.equal(start.enemyHits+start.pointHits,0);
 await shot('start');
 console.log('start',counts(start));
 const mini=await p.locator('.fv-mini').boundingBox();
 const miniClick=(x,y,button='left')=>p.mouse.click(mini.x+mini.width*x/84,mini.y+mini.height*y/50,{button});
 await p.mouse.click(...start.body);
 assert.deepEqual((await read()).ids,[start.scout.id]);
 await miniClick(start.enemy.x,start.enemy.y);
 await next((await read()).lastUi);
 const remote=await read();
 assert(Math.abs(remote.cam.x-(start.enemy.x*2-84))<2);
 assert.equal(remote.mask,start.mask);
 assert.equal(remote.enemyHits+remote.pointHits,0);assert.equal(remote.aimed,undefined);
 // Clicking the location of the hidden enemy base must yield ground movement
 // only. While paused, replace that command with the actual scout trip.
 await p.mouse.click(680,384,{button:'right'});
 const blind=(await read()).orders.at(-1);
 assert.equal(blind.type,'move');assert.equal(blind.target,undefined);
 assert(Math.hypot(blind.points[0].x-start.enemy.x,blind.points[0].y-start.enemy.y)<1.5);
 await frame();
 await miniClick(34,25,'right');
 const move=(await read()).orders.at(-1);
 assert.deepEqual(move.ids,[start.scout.id]);assert.equal(move.type,'move');
 await btn('time');await btn('time');assert.equal((await read()).factor,4);
 await btn('pause');
 await p.waitForFunction(()=>window.fogCheck.read().scout?.x>33);
 await btn('pause');
 const away=await read();
 assert.equal(tile(away,27,25),2);assert.equal(tile(away,34,25),2);
 assert.equal(tile(away,start.enemy.x,start.enemy.y),0);
 assert.equal(away.accepted.length,2);assert.deepEqual(away.errors,[]);
 console.log('scout reached east end of bridge',counts(away));
 await miniClick(11,25,'right');await btn('pause');
 await p.waitForFunction(()=>{const u=window.fogCheck.read().scout;return u&&u.x<12&&!u.walking});
 await btn('pause');await p.keyboard.press('Escape');await frame();
 const home=await read();
 assert.equal(tile(home,27,25),1);assert.equal(tile(home,34,25),1);
 assert.equal(tile(home,10,25),2);assert.equal(tile(home,start.enemy.x,start.enemy.y),0);
 assert.equal(home.enemyHits+home.pointHits,0);
 assert.equal(home.accepted.length,3);assert.deepEqual(home.errors,[]);
 assert(counts(home)[1]>100&&counts(home)[0]<counts(start)[0]);
 await shot('explored');
 console.log('withdrawn',counts(home));
 await btn('menu');await btn('save');await btn('store:manual1');
 await btn('menu');await btn('exit');await btn('load');await btn('read:manual1');
 await frame();
 const restored=await read();
 assert(restored.paused&&restored.fast);assert.equal(restored.tick,home.tick);
 assert.equal(restored.mask,home.mask);assert.deepEqual(restored.scout,home.scout);
 assert.deepEqual(await p.evaluate(()=>window.fogCheck.errors()),[0,0]);
 assert.deepEqual(errors,[]);
 console.log('All 4335 visibility cells survived manual save and reload. WebGL errors 0.');
}
(async()=>{
 fs.mkdirSync(out,{recursive:true});
 const browser=await chromium.launch({executablePath:process.env.CHROME_PATH||'C:/Program Files/Google/Chrome/Application/chrome.exe',
   headless:true,args:['--enable-unsafe-swiftshader','--disable-background-networking']});
 try{await check(browser)}finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
