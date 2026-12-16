// Exercise the real offline WebGL pipelines on the development computer.
// The formation and camera driver exist only in the intercepted test page.
// Usage: node preview/tests/art-browser.cjs [--frames]
'use strict';
const {chromium}=require('playwright');
const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const root=path.resolve(__dirname,'../..'),out=path.join(root,'output/verification');
const frames=path.join(root,'tmp/art-qa/frames');
const record=process.argv.includes('--frames');
const driver=`
 let capturing=false;
 window.artCheck={
   info:()=>({fast:view.fast,revision:view.revision,errors:[...document.querySelectorAll('.fv-land,.fv-actors')].map(el=>el.getContext('webgl')?.getError())}),
   // Isolate the imported scenery for art checks, irrespective of exploration.
   camera:(x,y,span,yaw,pitch,up)=>{
     capturing=true;
     document.querySelector('.fv-play').style.visibility='hidden';
     document.querySelector('.fv-ink').style.visibility='hidden';
     focus({x,y},span,yaw);cam.pitch=pitch;cam.y=up;
     view.draw(s,cam,performance.now(),0,s);
   },
   // Place a small mixed formation outside the eastern home. Game simulation
   // and animations advance through the same commands and ticks as normal play.
   muster:()=>{
     capturing=true;
     s=FordGame.create({mode:'lords',era:'kingdom',map:'valley',seed:2718});
     s.units=s.units.filter(u=>u.side===2);
     s.tick=10;
     for(const team of [0,1]){
       const sign=team?1:-1;
       for(const [kind,dist,y] of [['guard',2.25,22.6],['pike',2.4,25.1],['bow',3.9,24.8],['cavalry',3.0,27.8],['cavalry',3.7,29.4],['breaker',5.35,22.8]]){
         if(team&&kind==='breaker')continue;
         const u=FordRules.spawn(s,team,kind,69.5+sign*dist,y);
         if(kind==='breaker')continue;
         const err=FordGame.issue(s,team,{type:'advance',ids:[u.id],points:[{x:69.5-sign*3,y}]});
         if(err)throw Error(err);
       }
     }
     document.querySelector('.fv-play').style.visibility='hidden';
     document.querySelector('.fv-ink').style.visibility='hidden';
   },
   frame:(i,shot)=>{
     if(i>0&&i%2===0)FordGame.step(s,[]);
     const rig=shot===0?[69.5,25.9,15.8,-9,19,1.75]:
        shot===1?[69.5,28.5,8.15,6,12,1.51]:
        shot===2?[69.5,24.8,10.15,-23,13,1.58]:[64.5,22.8,7.4,-41,17,2.0];
     const [x,y,span,yaw,pitch,up]=rig;
     view.draw(s,{x:x*2-84,z:y*2-50,span,yaw,pitch,y:up},100000+i*50,(i%2)*.5,s);
     return s.units.filter(u=>u.side!==2&&u.engaged).length;
   }
 };
`;
(async()=>{
 const browser=await chromium.launch({executablePath:process.env.CHROME_PATH||'C:/Program Files/Google/Chrome/Application/chrome.exe',headless:true,args:['--enable-unsafe-swiftshader','--disable-background-networking']});
 try{
  const errors=[],p=await browser.newPage({viewport:{width:1216,height:684}});
  p.setDefaultTimeout(28000);
  p.on('pageerror',err=>errors.push(err.message));
  p.on('console',m=>{if(['warning','error'].includes(m.type()))errors.push(m.text().slice(0,140))});
  const src=fs.readFileSync(path.join(root,'preview/battle.html'),'utf8');
  const html=src.replace(' home();\n if([',driver+' home();\n if([').replace('requestAnimationFrame(render);\n   if(root.hidden','requestAnimationFrame(render);\n   if(capturing)return;\n   if(root.hidden');
  assert.ok(html.includes('if(capturing)return;'));
  const csp="default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src data: blob:; media-src data: blob:; frame-src 'none'; base-uri 'none'; form-action 'none'";
  // Large GLBs can exceed the browser protocol's single-message limit. Open
  // a local fixture, just as in the standalone desktop preview.
  const fixture=path.join(root,'tmp/art-qa/battle-art.html');
  fs.mkdirSync(path.dirname(fixture),{recursive:true});
  fs.writeFileSync(fixture,html.replace('<head>','<head><meta http-equiv="Content-Security-Policy" content="'+csp+'">'));
  await p.goto('file:///'+fixture.replace(/\\/g,'/'));
  const info=()=>p.evaluate(()=>window.artCheck.info());
  const wait=ms=>p.waitForTimeout(ms);
  const snap=async name=>p.screenshot({path:path.join(out,'0.5.2-'+name+'.jpg'),quality:94});
  const btn=id=>p.locator('[data-f="'+id+'"]:visible').first().click();
  assert.equal((await info()).fast,true,'WebGL unexpectedly fell back to software');
  await p.waitForFunction(()=>window.artCheck.info().revision>=8);
  await wait(550);await snap('menu');
  await btn('start');await wait(1200);await btn('pause');await wait(550);await snap('play');
  for(const [name,...camera] of [['east',78,25,11.5,-25,15,2.9],['west',6,25,13,23,17,3.3],['crossing',27,25,16,-13,20,1.4]]){
   await p.evaluate(c=>window.artCheck.camera(...c),camera);await wait(700);await snap(name);
  }
  await p.evaluate(()=>window.artCheck.muster());
  const frame=(i,shot)=>p.evaluate(([i,k])=>window.artCheck.frame(i,k),[i,shot]);
  await frame(0,0);await wait(950);await frame(0,0);await snap('muster');
  await frame(-1,3);await snap('engine');
  if(record)fs.mkdirSync(frames,{recursive:true});
  let peak=0;
  for(let i=0;i<140;i++){
   const shot=i<52?0:i<92?1:2;
   const engaged=await frame(i,shot);peak=Math.max(peak,engaged);
   if(i===58)await snap('horse');
   if(i===113)await snap('contact');
   if(record)await p.screenshot({path:path.join(frames,'run-'+String(i).padStart(3,'0')+'.jpg'),quality:94});
   if(i%40===0)console.log('frame',i,'engaged',engaged);
  }
  const result=await info();console.log('WebGL',result,'peak engaged squads',peak);
  assert.deepEqual(result.errors,[0,0]);assert.deepEqual(errors,[]);assert.ok(peak>=4);
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
