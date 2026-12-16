'use strict';
const test=require('node:test'),assert=require('node:assert/strict');
const {readFileSync}=require('node:fs'),{join}=require('node:path');
const renderer=new Function('surfaceNoise',readFileSync(join(__dirname,'..','renderer.js'),'utf8')+
  '\nreturn hardwareRenderer')(()=>new Uint8Array(4));

// Capture the exact fog bytes and texture unit without a display or a GPU.
function fixture(units){
  const writes=[],bindings=[];
  const gl=new Proxy({
    TEXTURE0:0,getParameter:()=>units,getExtension:()=>true,
    getShaderParameter:()=>true,getProgramParameter:()=>true,
    activeTexture(slot){bindings.push(slot)},
    texSubImage2D(_,level,x,y,w,h,format,type,data){
      writes.push({slot:bindings.at(-1),level,x,y,w,h,data:data.slice()});
    }
  },{get:(target,key)=>target[key]??(()=>{})});
  const {setFog}=renderer({},gl,()=>{throw Error('fog must not rebuild geometry')});
  return {setFog,writes,bindings};
}

test('独立视野更新检测原地数组变动，等值、清空、重启和纹理预算正确',()=>{
  for(const units of [8,9]){
    const {setFog,writes,bindings}=fixture(units);
    const mask=new Uint8Array(85*51);
    assert.equal(setFog(null),false);
    assert.equal(setFog(mask),true);
    assert.equal(setFog(mask.slice()),false);
    mask[mask.length-1]=2;
    assert.equal(setFog(mask),true);
    assert.equal(setFog(mask),false);
    assert.equal(setFog(null),true);
    assert.equal(setFog(null),false);
    assert.equal(setFog(mask),true);
    assert.equal(writes.length,3);
    assert(Math.max(...bindings)<units);
    assert.deepEqual(writes[1],writes[2]);
    assert.throws(()=>setFog(new Uint8Array(85*50)),/视野尺寸/);
  }
});

test('雾图位于地貌纹理下半区，探索和当前可见度分通道，边缘不跨行泄漏',()=>{
  const {setFog,writes}=fixture(8),mask=new Uint8Array(85*51);
  mask[84]=2;mask[25*85+42]=1;
  setFog(mask);
  const [{data,...rect}]=writes;
  assert.deepEqual(rect,{slot:5,level:0,x:0,y:64,w:85,h:51});
  const rgba=i=>Array.from(data.subarray(i*4,i*4+4));
  assert.deepEqual(rgba(84),[255,255,153,153]);
  assert.deepEqual(rgba(85),[0,0,0,0]);
  assert.deepEqual(rgba(25*85+42),[255,0,51,0]);
  assert.deepEqual(rgba(25*85+43),[0,0,51,0]);
  mask.fill(2);setFog(mask);
  assert.ok(writes.at(-1).data.every(value=>value===255));
});
