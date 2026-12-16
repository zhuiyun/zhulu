// Test control flow and numeric envelopes without a speaker or a browser autoplay grant.
const test = require('node:test');
const assert = require('node:assert/strict');
const {readFileSync} = require('node:fs');
const {join} = require('node:path');
const {runInNewContext} = require('node:vm');
const source = readFileSync(join(__dirname,'..','ford-audio.js'),'utf8');
const check = (...numbers) => {
  for (const n of numbers) assert.ok(Number.isFinite(n) && n>=0,'invalid envelope value '+n);
};
function createAudio(supported=true, saved='1') {
  let contexts=0, ctx, visibility, samples=[], surface='plain';
  const param=()=>({
    value:0,setValueAtTime:check,cancelScheduledValues:check,setTargetAtTime:check,
    linearRampToValueAtTime:check,exponentialRampToValueAtTime:check
  });
  const node=()=>({
    connect(){},gain:param(),pan:param(),frequency:param(),Q:param(),
    start(...args){samples.push(this);check(...args)},stop(t){check(t)}
  });
  class Audio {
    constructor(){ctx=this;this.state='suspended';this.currentTime=0;this.sampleRate=44100;contexts++}
    createGain(){return node()}
    createBuffer(channels,n){assert.equal(channels,1);return {getChannelData:()=>new Float32Array(n)}}
    createBiquadFilter(){return node()}
    createBufferSource(){return node()}
    createOscillator(){return node()}
    createStereoPanner(){return node()}
    async suspend(){this.state='suspended'}
    async resume(){this.state='running'}
    async close(){this.state='closed'}
  }
  const document={hidden:false,addEventListener:(k,fn)=>{visibility=fn},removeEventListener:()=>{visibility=null}};
  const store={getItem:()=>saved,setItem:(k,v)=>{saved=v}};
  const surfaces=[];
  const page={window:supported?{AudioContext:Audio}:{},document,setTimeout,clearTimeout,localStorage:store,
    FordMap:{terrain:(x,y,t)=>{surfaces.push([x,y,t,surface]);return surface}}};
  const audio=runInNewContext(source+';fordAudio()',page);
  return {
    audio,surfaces,count:()=>samples.length,contexts:()=>contexts,state:()=>ctx?.state,
    surface:s=>{surface=s},advance:seconds=>{ctx.currentTime+=seconds},saved:()=>saved,
    hide:flag=>{document.hidden=flag;visibility()},listening:()=>!!visibility
  };
}

test('手势前无声，同一手势不重复初始化，事件冷却和高优先级告警',()=>{
  const a=createAudio(), audio=a.audio;
  audio.cue('select');
  assert.equal(a.contexts(),0);
  audio.unlock();audio.unlock();
  assert.equal(a.contexts(),1);
  const initial=a.count();
  for(const code of ['built','trained','order','reject','select','group','blocked','tide','upgraded',
    'alert','fight','capture','victory','defeat','cargo','dispatch','lost','flag','warning']){
    a.advance(5);
    const before=a.count();
    audio.cue(code);
    const after=a.count();
    assert.ok(after>before,'silent event '+code);
    audio.cue(code);
    assert.equal(a.count(),after);
  }
  assert.ok(a.count()>initial);
  audio.cue('alert');
  const end=a.count();
  audio.cue('select');audio.cue('fight');audio.cue('unknown');
  assert.equal(a.count(),end);
  audio.dispose();
});

test('五类地表只按己方小队采样，500次更新不改变模拟状态、不补放积压声音',()=>{
  const a=createAudio(),audio=a.audio, camera={x:-33,z:2,span:18};
  audio.unlock();
  const u={x:26,y:25,hp:30,side:0,kind:'guard',role:'guard',route:[{x:42,y:25}]};
  const s={tick:0,units:[u,{...u,x:25.5,y:26,side:1}],buildings:[{side:0,x:25,y:24,hp:30,ready:false}]};
  const land=['mud','forest','bridge','ford','plain'];
  for (let i=0;i<500;i++){
    a.surface(land[Math.floor(i/100)]);
    s.tick=i;u.y=25+i%5;u.engaged=i>=300;u.role=i<150?'guard':i<250?'cavalry':'cart';
    s.era=i<200?'kingdom':'industry';
    a.advance(.105);
    const before=JSON.stringify(s);
    audio.update(s,0,true,camera);
    assert.equal(JSON.stringify(s),before);
  }
  assert.deepEqual([...new Set(a.surfaces.map(e=>e[3]))],land);
  assert.ok(a.surfaces.every(e=>e[0]===26));
  const count=a.count();
  a.advance(7200);
  audio.update(s,0,true,camera);
  assert.ok(a.count()-count<=10);
  audio.dispose();
});

test('暂停、静音、切后台与资源释放',()=>{
  const a=createAudio(),audio=a.audio;
  audio.unlock();
  const count=a.count();
  audio.update(null,0,false);
  assert.equal(a.count(),count);
  a.hide(true);assert.equal(a.state(),'suspended');
  audio.cue('alert');assert.equal(a.count(),count);
  a.hide(false);assert.equal(a.state(),'running');
  assert.equal(audio.toggle(),false);assert.equal(a.saved(),'0');
  a.advance(20);audio.update({},0,true,{});audio.cue('order');assert.equal(a.count(),count);
  assert.equal(audio.toggle(),true);
  assert.equal(a.saved(),'1');
  audio.dispose();assert.equal(a.state(),'closed');assert.equal(a.listening(),false);
});

test('已保存静音和不支持合成器的环境均可继续游戏',()=>{
  const muted=createAudio(true,'0'),missing=createAudio(false);
  for (const a of [muted,missing]) {
    a.audio.unlock();
    a.audio.update({},0,true,{});
    a.audio.cue('tide');
    assert.equal(a.audio.enabled(),false);
    assert.equal(a.contexts(),0);
    a.audio.dispose();
  }
});
