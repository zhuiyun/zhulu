// node preview/tests/selection-browser.cjs after preview/build-battle.ps1
// Only the disposable copy exposes the camera and observations. Unit positions,
// hit tests, selection and orders all come from the actual offline battlefield.
'use strict';
const {chromium}=require('playwright');
const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const root=path.resolve(__dirname,'../..'),out=path.join(root,'output/verification');
const fixture=path.join(root,'tmp/art-qa/selection.html');
const driver=`
 window.selectionCheck={
   look:frame=>{
     if(frame==='wide'){focus({x:68,y:25},66,0);return lastUi}
     const close=frame==='close';
     const horse=own().find(u=>u.role==='cavalry');
     if(frame==='portrait'){
       focus(horse,3.55,side?-59:53);
       cam.pitch=12;cam.y=FordMap.height(horse.x,horse.y,s.tick)+1.67;
       return lastUi;
     }
     focus(close?horse:{x:68.5,y:24.2},close?5.7:15,close?-46:-32);
     cam.pitch=close?18:28;cam.y+=close?1:.65;
     return lastUi;
   },
   ground:()=>{
     for(const y of [.54,.41,.64,.72])for(const x of [.39,.31,.23,.19]){
       const p={x:Math.round(x*ink.clientWidth),y:Math.round(y*ink.clientHeight)};
       const dest=view.pick(p.x,p.y);
       if(!at(p)&&dest&&FordMap.canWalk(dest.x,dest.y,'guard',s.tick)&&
         document.elementFromPoint(p.x,p.y)===ink)return [p.x,p.y];
     }
   },
   read:()=>{
     const commands=entries=>entries.filter(e=>e.side===side).map(e=>e.cmd);
     return {ids,paused,lastUi,drag,holding:!!hold,cam,fast:view.fast,
       orders:commands(s.orders),commands:commands(s.commands),
       rejected:s.events.filter(e=>e.side===side&&e.code==='reject'),
       units:hits.filter(h=>h.kind==='unit'&&h.obj.side===side&&h.body)
         .map(({obj,body,foot})=>({id:obj.id,role:obj.role,body,foot,x:obj.x,y:obj.y,upkeep:FordEconomy.ration(s,obj)}))};
   }
 };
`;
const sorted=ids=>[...ids].sort((a,b)=>a-b);
const atBody=u=>[Math.round(u.body.x),Math.round(u.body.y)];

async function check(browser,touch){
 const viewport=touch?{width:844,height:390}:{width:1280,height:720};
 const p=await browser.newPage({viewport,hasTouch:touch}),errors=[];
 p.setDefaultTimeout(30000);
 p.on('pageerror',e=>errors.push(e.message));
 await p.goto('file:///'+fixture.replace(/\\/g,'/'));
 const btn=id=>p.locator('[data-f="'+id+'"]:visible').first().click();
 const state=()=>p.evaluate(()=>window.selectionCheck.read());
 const nextFrame=stamp=>p.waitForFunction(t=>window.selectionCheck.read().lastUi>t,stamp);
 const look=async frame=>nextFrame(await p.evaluate(v=>window.selectionCheck.look(v),frame));
 const snap=async name=>{
   if(touch)return;
   await nextFrame((await state()).lastUi);
   await p.waitForTimeout(850);
   await p.screenshot({path:path.join(out,'0.5.2-'+name+'.jpg'),quality:95});
 };
 const c=touch?await p.context().newCDPSession(p):null;
 const send=(type,...points)=>c.send('Input.dispatchTouchEvent',{type,touchPoints:points.map(([x,y],id)=>({x,y,id}))});
 const tap=([x,y])=>touch?p.touchscreen.tap(x,y):p.mouse.click(x,y);
 const release=()=>touch?send('touchEnd'):p.mouse.up();
 const begin=async(a,b)=>{
   if(touch){
     await send('touchStart',a);await p.waitForTimeout(330);await send('touchMove',b);
   }else{
     await p.mouse.move(...a);await p.mouse.down();await p.mouse.move(...b,{steps:3});
   }
   await p.waitForFunction(()=>!!window.selectionCheck.read().drag);
 };
 const move=async expected=>{
   const dest=await p.evaluate(()=>window.selectionCheck.ground());
   assert.ok(dest,'no open ground');
   if(touch)await tap(dest);else await p.mouse.click(...dest,{button:'right'});
   const cmd=(await state()).orders.at(-1);
   assert.equal(cmd?.type,'move');assert.deepEqual(sorted(cmd.ids),expected);
 };
 const deploy=async (army,side='1')=>{
   await btn('settings');await p.selectOption('[name=mode]','points');
   await p.selectOption('[name=side]',side);
   await p.selectOption('[name=army]',army);await btn('apply');
   await btn('start');await btn('pause');
   await p.waitForFunction(()=>window.selectionCheck.read().units.length>1);
 };
 await deploy('12');await look('close');
 const near=await state();
 assert.ok(near.fast&&near.paused);assert.deepEqual(near.ids,[]);
 const horse=near.units.find(u=>u.role==='cavalry'&&Math.abs(u.body.x-viewport.width/2)<30);
 assert.ok(horse,'no mounted character in close view');
 await tap(atBody(horse));assert.deepEqual((await state()).ids,[horse.id]);
 assert.equal(horse.upkeep,6);
 await p.waitForFunction(()=>document.querySelector('#ford .fv-hint').textContent.includes('军需 6/分'));
 await snap('single');
 if(!touch){await look('portrait');await snap('lamellar')}

 await look('formation');
 const start=await state(),pack=start.units.filter(u=>u.x<=70&&u.y>=21&&u.y<=25);
 assert.equal(pack.length,4,'expected two rows of the home army');
 const bodies=pack.map(u=>u.body),feet=pack.map(u=>u.foot),scale=viewport.height/720;
 const left=Math.floor(Math.min(...bodies.map(v=>v.x))-64*scale);
 const right=Math.ceil(Math.max(...bodies.map(v=>v.x))+64*scale);
 const top=Math.max(68,Math.floor(Math.min(...bodies.map(v=>v.y))-112*scale));
 const bottom=Math.min(viewport.height-24,Math.ceil(Math.max(...feet.map(v=>v.y))+48*scale));
 const a=[left,top],b=[right,bottom];
 const inside=v=>v.x>=left&&v.x<=right&&v.y>=top&&v.y<=bottom;
 const group=sorted(start.units.filter(u=>inside(u.body)||inside(u.foot)).map(u=>u.id));
 assert.ok(group.length>=3&&group.length<start.units.length);
 if(touch){
   await begin(a,b);await send('touchCancel');
   const cancel=await state();
   assert.ok(!cancel.drag&&!cancel.holding);assert.deepEqual(cancel.ids,[horse.id]);
   await begin(a,b);await send('touchStart',b,a);await release();
   const pinch=await state();
   assert.ok(!pinch.drag&&!pinch.holding);assert.deepEqual(pinch.ids,[horse.id]);
   assert.deepEqual(pinch.orders,[]);
 }
 await begin(a,b);await snap('box');await release();
 assert.deepEqual(sorted((await state()).ids),group);
 const bill=start.units.filter(u=>group.includes(u.id)).reduce((sum,u)=>sum+u.upkeep,0);
 await p.waitForFunction(rate=>document.querySelector('#ford .fv-hint').textContent.includes('军需 '+rate+'/分'),bill);
 await snap('group');
 await tap(atBody(pack.find(u=>u.id!==horse.id)));
 assert.equal((await state()).ids.length,1);
 await begin(b,a);await release();
 const reversed=await state();
 assert.deepEqual(sorted(reversed.ids),group);assert.deepEqual(reversed.cam,start.cam);
 assert.deepEqual(reversed.orders,[]);assert.ok(!reversed.drag&&!reversed.holding);
 await move(group);
 const one=pack.find(u=>group.includes(u.id)&&u.id!==horse.id);
 await tap(atBody(one));assert.deepEqual((await state()).ids,[one.id]);
 await move([one.id]);
 await btn('pause');
 await p.waitForFunction(()=>window.selectionCheck.read().commands.length===2);
 const executed=await state();
 assert.deepEqual(executed.rejected,[]);assert.deepEqual(executed.orders,[]);
 assert.deepEqual(executed.commands.map(cmd=>sorted(cmd.ids)),[group,[one.id]]);
 console.log(touch?'touch':'mouse','single',horse.id,'box both ways',group,'single after group',one.id,
   touch?'cancel / second finger OK':'','both orders executed');
 await btn('menu');await btn('exit');await deploy('36');await look('wide');
 const all=sorted((await state()).units.map(u=>u.id));
 assert.equal(all.length,36);
 await begin([Math.round(viewport.width*.36),68],[Math.round(viewport.width*.81),viewport.height-16]);
 await release();assert.deepEqual(sorted((await state()).ids),all);
 await move(all);await btn('pause');
 await p.waitForFunction(()=>window.selectionCheck.read().commands.length===1);
 const large=await state();
 assert.deepEqual(large.rejected,[]);assert.deepEqual(sorted(large.commands[0].ids),all);
 assert.deepEqual(errors,[]);
 console.log(touch?'touch':'mouse','36 selected and ordered together');
 if(!touch){
   await btn('menu');await btn('exit');await deploy('12','0');await look('portrait');
   await snap('plate');
 }
 assert.deepEqual(errors,[]);
 await p.close();
}

(async()=>{
 const source=fs.readFileSync(path.join(root,'preview/battle.html'),'utf8');
 const html=source.replace(' home();\n if([',driver+' home();\n if([');
 assert.notEqual(html.length,source.length,'selection observation hook missing');
 fs.mkdirSync(path.dirname(fixture),{recursive:true});fs.mkdirSync(out,{recursive:true});
 fs.writeFileSync(fixture,html);
 const browser=await chromium.launch({executablePath:process.env.CHROME_PATH||'C:/Program Files/Google/Chrome/Application/chrome.exe',
   headless:true,args:['--enable-unsafe-swiftshader','--disable-background-networking']});
 try{await check(browser,false);await check(browser,true)}finally{await browser.close()}
})().catch(err=>{console.error(err);process.exitCode=1});
