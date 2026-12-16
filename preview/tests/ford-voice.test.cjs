// Run with: node --test preview/tests/ford-voice.test.cjs
// Decode the actual packaged phrases. No speakers, voice service, assets or network needed.
const test=require('node:test');
const assert=require('node:assert/strict');
const {readFileSync}=require('node:fs');
const {join}=require('node:path');
const {runInNewContext}=require('node:vm');
const source=name=>readFileSync(join(__dirname,'..',name+'.js'),'utf8');
const voices=source('ford-voice'), mixer=source('ford-audio');
const bytes=text=>Buffer.from(text,'base64').toString('binary');
const bank=runInNewContext(voices+';FordVoice',{atob:bytes});
const codes=['order','group','reject','blocked','built','trained','upgraded','alert','lost','fight',
  'warning','tide','capture','cargo','flag','victory','defeat','draw','trade','alliance','council',
  'supply','treaty','region'];
function makeBuffer(channels,length,rate){
  assert.equal(channels,1);
  const data=new Float32Array(length);
  return {data,length,sampleRate:rate,duration:length/rate,getChannelData:()=>data};
}
function fingerprint(buffer){
  let hash=0;
  for(const x of buffer.data) hash=(Math.imul(hash,31)+Math.round(x*32768))|0;
  return hash;
}
const signatures=new Map();
for(const era of ['kingdom','industry'])for(const code of codes){
  const decoded=bank.decode({createBuffer:makeBuffer},era,code);
  signatures.set(fingerprint(decoded),era+'/'+code);
}
function harness({broken=false,withoutBank=false,store=new Map()}={}){
  let ctx,change,decodes=0;
  const low=[],clips=[],levels=[];
  const param=()=>({value:0,cancelScheduledValues(){},setValueAtTime(){},linearRampToValueAtTime(){},
    exponentialRampToValueAtTime(){},setTargetAtTime(level){levels.push(level)}});
  function node(){
    return {gain:param(),frequency:param(),Q:param(),connect(){},stop(){this.stopped=true},
      start(){
        if(this.buffer?.sampleRate===22050){
          this.phrase=signatures.get(fingerprint(this.buffer));
          clips.push(this);
        } else low.push(this);
      }
    };
  }
  class Audio {
    constructor(){ctx=this;this.currentTime=0;this.sampleRate=44100;this.state='running'}
    createBuffer(...args){return makeBuffer(...args)}
    createBufferSource(){return node()}
    createGain(){return node()}
    createBiquadFilter(){return node()}
    createOscillator(){return node()}
    async resume(){this.state='running'}
    async suspend(){this.state='suspended'}
    async close(){this.state='closed'}
  }
  const document={hidden:false,addEventListener:(_,f)=>{change=f},removeEventListener(){}};
  const page={window:{AudioContext:Audio},setTimeout,clearTimeout,document,
    localStorage:{getItem:k=>store.get(k),setItem:(k,v)=>store.set(k,v)},
    atob:text=>{decodes++;if(broken)throw Error('decode unavailable');return bytes(text)}};
  const a=runInNewContext((withoutBank?'':voices)+'\n'+mixer+';fordAudio()',page);
  return {a,store,clips,levels,low,decodes:()=>decodes,advance:s=>{ctx.currentTime+=s},
    latest:()=>clips.at(-1),hide:v=>{document.hidden=v;change()}};
}

test('双年代 48 条真实包内语音均独立可解码，长度、响度、峰值和包体受控',()=>{
  assert.equal(signatures.size,48);
  assert.ok(Buffer.byteLength(voices)<900*1024);
  for(const era of ['kingdom','industry'])for(const code of codes){
    const pcm=bank.decode({createBuffer:makeBuffer},era,code);
    const label=era+'/'+code;
    assert.equal(pcm.sampleRate,22050,label);
    assert.ok(pcm.duration>=.35&&pcm.duration<2.5,label);
    assert.match(bank.text(era,code),/[\u4e00-\u9fff]/);
    let energy=0,peak=0;
    for(const x of pcm.data){energy+=x*x;peak=Math.max(peak,Math.abs(x))}
    const rms=Math.sqrt(energy/pcm.length);
    assert.ok(rms>.075&&rms<.16,label+' RMS '+rms);
    assert.ok(peak<.98,label+' peak '+peak);
  }
});

test('手势解锁后按需解码，快照重发去重，新局复用编号可再播',()=>{
  const h=harness(),{a}=h;
  a.cue('order');assert.equal(h.decodes(),0);
  a.unlock();assert.equal(h.decodes(),0);
  a.cue('order',{id:1},'kingdom');
  assert.equal(h.latest().phrase,'kingdom/order');
  h.advance(.7);a.cue('reject',{id:2},'kingdom');assert.equal(h.clips.length,1);
  h.advance(12);a.cue('order',{id:1},'kingdom');assert.equal(h.clips.length,1);
  a.resetVoice();a.cue('order',{id:1},'kingdom');assert.equal(h.clips.length,2);
  assert.equal(h.decodes(),1);
  a.dispose();
});

test('地图预告、退水与工业通车分别播报，平局和失利不播胜利',()=>{
  const h=harness(),{a}=h;
  a.unlock();
  for(const [index,code,event,era,outcome,expected] of [
    [1,'tide',{tick:3300},'kingdom',null,'warning'],
    [2,'tide',{tick:3600},'kingdom',null,'tide'],
    [3,'tide',{tick:3300},'industry',null,'warning'],
    [4,'tide',{tick:3600},'industry',null,'tide'],
    [5,'order',{text:'已调度'},'industry',null,'flag'],
    [6,'order',{text:'编队已保存'},'kingdom',null,'group'],
    [7,'alert',{text:'护送目标失效'},'kingdom',null,'blocked'],
    [8,'victory',{},'kingdom','draw','draw'],
    [9,'victory',{},'kingdom','defeat','defeat'],
    [10,'victory',{},'industry','victory','victory']
  ]){
    h.advance(15);
    a.cue(code,{...event,id:index},era,outcome);
    assert.equal(h.latest().phrase,era+'/'+expected);
  }
  assert.match(a.voiceText('dispatch','industry'),/站场/);
  assert.match(a.voiceText('warning','kingdom'),/退水/);
  a.dispose();
});

test('单路口播优先级、同地十秒冷却、抢占和音乐音量恢复',()=>{
  const h=harness(),{a}=h;
  a.unlock();
  a.cue('trained',{id:1});
  const first=h.latest();
  a.cue('warning',{id:2});
  assert.ok(first.stopped);
  const second=h.latest();
  a.cue('alert',{id:3,x:3,y:5,text:'主基地告急'});
  assert.ok(second.stopped);
  assert.equal(h.levels.at(-1),.5);
  a.cue('built',{id:4});
  assert.equal(h.clips.length,3);
  h.latest().onended();
  assert.equal(h.levels.at(-1),1);
  h.advance(4);
  a.cue('alert',{id:5,x:3,y:5,text:'主基地告急'});
  assert.equal(h.clips.length,3);
  a.cue('alert',{id:6,x:20,y:30,text:'主基地告急'});
  assert.equal(h.clips.length,4);
  h.advance(7);
  a.cue('alert',{id:7,x:3,y:5,text:'主基地告急'});
  assert.equal(h.clips.length,5);
  a.dispose();
});

test('静音立即停止，按偏好恢复，隐藏页面与全局静音不启动播报',()=>{
  const h=harness(),{a}=h;
  a.unlock();
  assert.ok(a.speech('trade','industry'));
  assert.equal(h.latest().phrase,'industry/trade');
  assert.equal(a.toggleVoice(),false);
  assert.ok(h.latest().stopped);
  const reloaded=harness({store:h.store});
  assert.equal(reloaded.a.voiceEnabled(),false);
  reloaded.a.dispose();
  assert.equal(a.toggleVoice(),true);
  h.advance(3);assert.ok(a.speech('council','kingdom'));
  h.hide(true);assert.ok(h.latest().stopped);
  h.advance(15);assert.equal(a.speech('alliance','kingdom'),false);
  h.hide(false);assert.ok(a.speech('alliance','kingdom'));
  a.toggle();assert.ok(h.latest().stopped);
  h.advance(15);assert.equal(a.speech('region','kingdom'),false);
  a.dispose();
});

test('语音不可用保留原提示音，任意外部文本不会被当作口播',()=>{
  for(const params of [{withoutBank:true},{broken:true}]){
    const h=harness(params),{a}=h;
    a.unlock();const before=h.low.length;
    assert.equal(a.speech('unknown','industry'),false);
    a.cue('built',{id:1,text:'不可控输入'});
    assert.equal(h.clips.length,0);
    assert.ok(h.low.length>before);
    assert.equal(a.voiceEnabled(),false);
    assert.match(a.voiceStatus(),/不可用/);
    a.dispose();
  }
});
