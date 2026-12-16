// Run locally with Node and Playwright. All input and storage are in a disposable browser context.
'use strict';
const {chromium}=require('playwright'),fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
(async()=>{
 const browser=await chromium.launch({executablePath:process.env.CHROME_PATH||'C:/Program Files/Google/Chrome/Application/chrome.exe',headless:true,args:['--enable-unsafe-swiftshader','--disable-background-networking']});
 try{
 const errors=[],test=async (touch)=>{
   const p=await browser.newPage({viewport:touch?{width:844,height:390}:{width:1200,height:740},hasTouch:touch});
   p.setDefaultTimeout(28000);
   p.on('pageerror',err=>{errors.push(err.message);console.error(err.stack)});
   const src=fs.readFileSync(path.join(__dirname,'../battle.html'),'utf8');
   // Read only the current selection, projected anchors and accepted order log.
   const html=src.replace(' home();\n if([', ' window.inspect=()=>({ids,side,mode:s.mode,tech:self().tech,buildings:s.buildings.filter(b=>b.side===side),kind:panel,orders:s.commands.filter(d=>d.side===side).map(d=>d.cmd),hits:hits.map(h=>[h.kind,h.obj.kind,h.obj.side,Math.round(h.x),Math.round(h.y),h.obj.id]),cam,front:!!front,groups:s.groups[side],tick:s.tick});\n home();\n if([');
   assert.notEqual(src.length,html.length);
   const fixture=path.resolve(__dirname,'../../tmp/art-qa/controls-'+(touch?'touch':'mouse')+'.html');
   fs.mkdirSync(path.dirname(fixture),{recursive:true});
   fs.writeFileSync(fixture,html);
   await p.goto('file:///'+fixture.replace(/\\/g,'/'));
   const btn=async id=>p.locator('[data-f="'+id+'"]:visible').first().click(),state=()=>p.evaluate(()=>window.inspect());
   const point=async(kind,type)=>{const r=await state(),a=r.hits.find(h=>h[0]===kind&&(kind!=='slot'||h[5].includes('land'))&&(!type||h[1]===type)&&(h[2]==null||h[2]===r.side));assert(a,JSON.stringify(r.hits));return a.slice(3,5)};
   const expectOrder=async type=>{await p.waitForFunction(t=>window.inspect().orders.at(-1)?.type===t,type);console.log('✓',touch?'touch':'mouse',type)};
   const click=(x,y)=>touch?p.touchscreen.tap(x,y):p.mouse.click(x,y);
   const wait=ms=>p.waitForTimeout(ms);
   const launch=async()=>{await btn('start');await p.waitForFunction(()=>window.inspect().hits.length>0)};
   const mode=async key=>{await btn('settings');await p.selectOption('[name=mode]',key);await btn('apply');await launch()};
   const exit=async()=>{await btn('menu');await btn('exit')};
   const target=(x,y)=>touch?click(x,y):p.mouse.click(x,y,{button:'right'});
   await launch();
   assert.equal((await state()).mode,'lords');
   assert.equal((await state()).buildings.length,1);
   assert.equal((await state()).hits.filter(h=>h[0]==='unit'&&h[1]==='builder').length,4);
   await btn('pause');
   await click(...await point('unit','builder'));
   const chosen=(await state()).ids[0];assert.ok(chosen);
   await target(...await point('resource','ore'));
   await btn('pause');await expectOrder('gather');
   if(touch)await click(...await point('slot'));
   else{
     await p.mouse.move(792,274);await p.mouse.down();await wait(550);await p.mouse.up();
     assert.match(await p.locator('.fv-sheet').innerText(),/就地建造/);
   }
   await btn('buildAt:camp');await expectOrder('build');
   if(!touch)assert.ok((await state()).orders.at(-1).point);
   assert.equal((await state()).orders.at(-1).worker,chosen);
   await click(...await point('building','base'));
   assert.equal(await p.locator('.fv-sheet [data-f^="train:"]').count(),1);
   assert.equal((await p.locator('.fv-sheet').innerText()).includes('英雄'),false);
   await btn('train:builder');await expectOrder('train');
   await btn('study:craft');await expectOrder('research');
   await btn('dismiss');await btn('time');await btn('time');
   await p.waitForFunction(()=>window.inspect().tech.includes('craft')&&window.inspect().buildings.some(b=>b.kind==='camp'&&b.ready),null,{timeout:18000});
   await click(...await point('building','camp'));await btn('train:guard');
   await p.waitForFunction(()=>window.inspect().orders.at(-1)?.kind==='guard');
   await exit();console.log('✓ main base / workers / research / train');
   await mode('trade');
   assert.ok(!(await state()).hits.some(h=>h[0]==='convoy'));
   await click(...await point('unit','scout'));
   // The first caravan starts in the unseen middle town. Scout it before
   // dispatching the guard. Use the actual map input and simulation clock.
   const mini=await p.locator('.fv-mini').boundingBox();
   await p.mouse.click(mini.x+mini.width*.5,mini.y+mini.height*.5,{button:'right'});
   await expectOrder('move');await btn('time');await btn('time');
   await p.waitForFunction(()=>window.inspect().hits.some(h=>h[0]==='convoy'));
   await click(...await point('unit','guard'));
   await target(...await point('convoy'));await expectOrder('convoy');
   await click(...await point('building','base'));await btn('charter:guild');await expectOrder('charter');
   await exit();await mode('points');
   assert.deepEqual((await state()).ids,[]);assert.equal(await p.locator('.fv-camera,.fv-dock').count(),0);
   await click(300,200);assert.equal((await state()).orders.length,0);
   const u=await point('unit','guard');
   await click(...u);assert.equal((await state()).ids.length,1);
   if(!touch){
     await p.mouse.click(726,362);assert.equal((await state()).orders.length,0);
     await p.mouse.move(810,282);await p.mouse.down();await p.mouse.move(941,425,{steps:4});await p.mouse.up();
     assert.equal((await state()).ids.length,2);
     await p.keyboard.press('Control+1');await expectOrder('group');
     await p.mouse.click(696,362,{button:'right'});await expectOrder('move');
     await p.keyboard.down('Shift');await p.mouse.click(681,414,{button:'right'});await p.keyboard.up('Shift');await expectOrder('append');
     await p.keyboard.press('Escape');assert.equal((await state()).ids.length,0);
     await p.keyboard.press('1');assert.equal((await state()).ids.length,2);
     await p.keyboard.press('a');await click(743,363);await expectOrder('advance');
     await p.keyboard.press('p');await click(703,361);await p.keyboard.press('Enter');await expectOrder('patrol');
     await p.keyboard.press('s');await expectOrder('stop');
     await click(...await point('building','camp'));await btn('train:guard');await expectOrder('train');
     await p.mouse.click(936,461,{button:'right'});await expectOrder('rally');
     await click(...await point('slot'));await btn('buildAt:camp');await expectOrder('build');
     await btn('menu');await btn('save');await btn('store:manual1');await btn('menu');await btn('exit');
     await btn('load');await btn('read:manual1');await p.waitForFunction(()=>window.inspect().orders.length>0);
     assert.equal((await state()).orders.at(-1).type,'build');console.log('✓ save / reload');
     await btn('menu');await btn('exit');await btn('campaign');
     const a=async key=>p.locator('[data-a="'+key+'"]:visible').first().click();
     await a('start');await wait(900);
     await p.waitForFunction(()=>document.querySelector('.atlas.relief')&&document.querySelector('.campaign-land').width>320);
     assert.equal(await p.evaluate(()=>document.querySelector('.campaign-land').getContext('webgl').getError()),0);
     await p.screenshot({path:path.join(__dirname,'../../output/verification/0.5.2-realm.jpg'),quality:92});
     await p.locator('[data-region="31"]').click();await a('take');
     await p.waitForFunction(()=>window.inspect().front);await btn('menu');await btn('finish:hold');
     await p.locator('[data-region="31"]').click();await a('reenter');
     await p.waitForFunction(()=>window.inspect().front);await btn('menu');await btn('withdraw');await btn('finish:withdraw');
     assert.equal((await state()).front,false);console.log('✓ realm > battle > hold > resume > withdraw');
   }else{
     const c=await p.context().newCDPSession(p);
     const send=(type,...points)=>c.send('Input.dispatchTouchEvent',{type,touchPoints:points.map(([x,y],id)=>({id,x,y}))});
     const down=(...p)=>send('touchStart',...p),move=(...p)=>send('touchMove',...p),up=()=>send('touchEnd');
     await down([350,260]);await move([395,258]);await up();
     assert.equal((await state()).orders.length,0);assert.notEqual((await state()).cam.x,40);
     await down([300,180]);await down([300,180],[500,205]);await move([256,180],[534,210]);await up();
     const r=await state();assert(r.cam.span<59);assert.equal(r.orders.length,0);console.log('✓ pan / pinch without orders');
     await wait(350);
     await click(492,190);await expectOrder('move');
     const before=(await state()).orders.length;
     const unit=await point('unit','scout');
     await down(unit);await move([488,200]);await up();
     await p.waitForFunction(n=>window.inspect().orders.length>n,before);
     assert.equal((await state()).orders.at(-1).type,'move');console.log('✓ drag from unit');
     await down([317,105]);await wait(450);await move([764,301]);await up();
     assert.equal((await state()).ids.length,2);
     await down(await point('unit','guard'));await wait(520);await up();
     await p.locator('[data-f="slot:0"]').waitFor({state:'visible'});
     const box=await p.locator('[data-f="slot:0"]').boundingBox();
     await down([box.x+15,box.y+15]);await wait(500);await up();await expectOrder('group');
     assert.equal((await state()).groups[0].length,2);
     await down(await point('unit','guard'));await wait(510);await up();
     await btn('patrol');await click(410,180);await wait(300);await click(...await point('pin'));await expectOrder('patrol');
   }
   await p.close();
 };
 await test(false);await test(true);assert.deepEqual(errors,[]);
 }finally{await browser.close()}
})().catch(err=>{console.error(err);process.exitCode=1});

