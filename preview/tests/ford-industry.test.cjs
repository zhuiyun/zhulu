// node --test preview/tests/ford-industry.test.cjs
const test=require('node:test');
const assert=require('node:assert/strict');
const {readFileSync}=require('node:fs');
const {join}=require('node:path');
const {createHash}=require('node:crypto');
const read=name=>readFileSync(join(__dirname,'..',name));
const knight=read('assets/units/knight.glb');
const assets={knight:knight.toString('base64')};
const bundled={...assets};
for(const id of ['helmet','horse','industrial'])bundled[id]=read('assets/units/'+id+'.glb').toString('base64');
const source=[read('ford-industry.js'),read('actors.js')].join('\n');
function scene(files=assets){
  let latest;
  const draw=(c,level,vertices)=>{latest=vertices.slice()};
  const api=new Function('FordUnitAssets','softwareRenderer','console',
    '"use strict";'+source+'\nreturn {FordImported,actorFrame,squadCPU,squadGL,skinRanges}')(
      files,()=>({draw}),{warn(){}});
  const cpu=api.squadCPU({}),poses=[];
  const camera={eye:[0,0,-6],right:[1,0,0],forward:[0,0,1],up:[0,1,0],span:9,aspect:2,focal:1};
  function frame(units,time){return api.actorFrame(camera,{units},time,poses)}
  function render(units,time){
    cpu.render(camera,frame(units,time));
    return latest;
  }
  return {...api,frame,render};
}
const person={asset:'knight',id:1,role:0,x:0,z:0,yaw:0,floor:0,east:false,walk:0,ready:.1,hurt:0,fall:0};

test('来源 GLB 保持原样，实际渲染复用原文件的索引、顶点、法线和蒙皮权重',()=>{
  assert.equal(createHash('sha256').update(knight).digest('hex'),
    '71d710f21e01566e4c4d8fb3e2f06af9222f62132a01455855fd9353ee54a685');
  const {FordImported}=scene();
  assert.equal(FordImported.pick(),'knight');
  const mesh=FordImported.mesh(person),other=FordImported.mesh({...person,east:true});
  const n=knight.readUInt32LE(12),doc=JSON.parse(knight.subarray(20,20+n)),bin=knight.subarray(n+28);
  assert.equal(doc.animations.length,12);
  assert.equal(doc.skins[0].joints.length,42);
  const start=(a,i,bytes)=>{
    const view=doc.bufferViews[a.bufferView];
    return (view.byteOffset||0)+(a.byteOffset||0)+i*(view.byteStride||bytes);
  };
  let vertex=0;
  const joints=new Map();
  for(const p of doc.meshes[0].primitives){
    const ids=doc.accessors[p.indices],a=key=>doc.accessors[p.attributes[key]];
    for(let i=0;i<ids.count;i++,vertex++){
      const idx=knightIndex(ids,i);
      for(let j=0;j<6;j++){
        const src=start(a(j<3?'POSITION':'NORMAL'),idx,12)+(j%3)*4;
        assert.equal(mesh[vertex*9+j],bin.readFloatLE(src));
        assert.equal(other[vertex*9+j],mesh[vertex*9+j]);
      }
      for(let j=0;j<4;j++){
        const w=bin.readFloatLE(start(a('WEIGHTS_0'),idx,16)+j*4);
        assert.equal(mesh.skin[vertex*8+4+j],w);
        if(!w)continue;
        const src=bin[start(a('JOINTS_0'),idx,4)+j],dest=mesh.skin[vertex*8+j];
        if(joints.has(src))assert.equal(joints.get(src),dest);
        joints.set(src,dest);
      }
    }
    function knightIndex(ids,i){return bin.readUInt16LE(start(ids,i,2))}
  }
  assert.equal(joints.size,28);
  assert.equal(new Set(joints.values()).size,28);
  assert.equal(vertex,956*3);
  assert.equal(mesh.length,vertex*9);
  assert.notEqual(mesh[6],other[6]);
});

test('离线 CPU 蒙皮播放待机、移动、交锋动作，地面偏移不会累积',()=>{
  const {render,frame}=scene();
  const standing=render([person],0);
  const height=[];
  for(let k=1;k<standing.length;k+=9)height.push(standing[k]);
  assert.ok(Math.abs(Math.min(...height))<.01);
  assert.ok(Math.abs(Math.max(...height)-1.82)<.02);
  const raised={...person,floor:2.4};
  const first=render([raised],0);
  assert.deepEqual(first,render([raised],0));
  assert.ok(Math.abs(first[1]-standing[1]-2.4)<1e-5);
  const poses=new Set();
  for(const mode of [{},{walk:1},{walk:1,role:1},{ready:1}]){
    for(const time of [0,.3]){
      const data=render([{...person,...mode}],time);
      assert.ok(data.every(Number.isFinite));
      poses.add(createHash('sha256').update(data).digest('hex'));
    }
  }
  assert.equal(poses.size,8);
  assert.equal(frame([{...person,z:-50}],1).length,0);
  assert.equal(frame([{...person,role:3},{...person,id:2,role:7}],1).length,2);
});

test('缺件和截断文件不调用历史版本建模函数',()=>{
  for(const files of [{},{knight:assets.knight.slice(0,88)}]){
    const {FordImported,render}=scene(files);
    const asset=FordImported.pick();
    assert.equal(asset,null);
    assert.equal(render([{...person,asset}],0).length,0);
  }
  assert.doesNotMatch(source,/modelBuilder|buildGuards|buildHorse|buildConvoy/);
});

test('全部资产与许可清单一致，WebGL 1 分批保留原三角顺序和每项关节权重',()=>{
  const {FordImported,skinRanges}=scene(bundled);
  const licenses=read('assets/units/LICENSE.md').toString();
  for(const [asset,encoded] of Object.entries(bundled)){
    const bytes=Buffer.from(encoded,'base64');
    assert.ok(licenses.includes(createHash('sha256').update(bytes).digest('hex')),asset);
    const gltf=JSON.parse(bytes.subarray(20,20+bytes.readUInt32LE(12)));
    const count=gltf.meshes.flatMap(m=>m.primitives).reduce((sum,p)=>sum+gltf.accessors[p.indices].count,0);
    const data=FordImported.mesh({asset}),local=data.skin.slice();
    assert.equal(data.length,count*9);
    const ranges=skinRanges(local);
    let at=0;
    for(const range of ranges){
      assert.equal(range.first,at);
      assert.equal(range.count%3,0);
      assert.ok(range.joints.length<=28);
      assert.equal(range.joints.length*16,range.palette.length);
      for(let i=at*8;i<(at+range.count)*8;i+=8)for(let j=i;j<i+4;j++){
        assert.equal(local[j+4],data.skin[j+4]);
        if(local[j+4]>0)assert.equal(range.joints[local[j]],data.skin[j]);
      }
      at+=range.count;
    }
    assert.equal(at,count);
  }
});

test('两时代人物和战马播放原文件动作，配套头盔跟随头骨',()=>{
  const {FordImported,frame,render}=scene(bundled);
  const kingdom=FordImported.pick({era:'kingdom'},{role:'guard'});
  const industry=FordImported.pick({era:'industry'},{role:'guard'});
  const horse=FordImported.pick({era:'kingdom'},{role:'cavalry'});
  assert.deepEqual([kingdom,industry,horse],['knight','industrial','horse']);
  const head=frame([person],0)[1];
  assert.equal(head.u.asset,'helmet');
  const initial=head.bones.slice();
  assert.notDeepEqual(frame([{...person,walk:1}],.5)[1].bones,initial);
  for(const asset of [kingdom,industry,horse]){
    const u={...person,asset};
    const idle=render([u],0);
    const walking=render([{...u,walk:1}],.3);
    assert.ok(walking.every(Number.isFinite));
    for(let i=3;i<walking.length;i+=9){
      const n=Math.hypot(walking[i],walking[i+1],walking[i+2]);
      assert.ok(Math.abs(n-1)<1e-5);
    }
    assert.notDeepEqual(idle,walking);
    let top=-Infinity,bottom=Infinity;
    for(let i=1;i<idle.length;i+=9){top=Math.max(top,idle[i]);bottom=Math.min(bottom,idle[i])}
    assert.ok(Math.abs(bottom)<.015);
    assert.ok(top>1.75&&top<2.4);
  }
});

test('24 帧骨骼采样服从模拟时钟，暂停和读档不漂移，联机最多前进一拍',()=>{
  const {FordImported,render}=scene(bundled);
  const clock=FordImported.animationClock(),u={...person,walk:1};
  const pose=render([u],clock(20,.1,2000));
  assert.notDeepEqual(pose,render([u],clock(20,.88,2078)));
  assert.deepEqual(pose,render([u],clock(20,.1,60000)));
  assert.equal(clock(5,0,70000),.5);
  assert.equal(clock(5,0,99000),.5);
  assert.equal(clock(6,null,99020),6*.1);
  assert.equal(clock(6,null,99070),6.5*.1);
  assert.equal(clock(6,null,105000),7*.1);
});

test('软件光栅器离线绘制三种角色，法线单位化保证明暗有层次',()=>{
  const make=new Function('FordUnitAssets','clamp',source+'\n'+read('cpu.js')+
    '\nreturn {squadCPU,actorFrame}');
  const {squadCPU,actorFrame}=make(bundled,(x,a,b)=>Math.min(b,Math.max(a,x)));
  let image;
  const ctx={createImageData:(w,h)=>({data:new Uint8ClampedArray(w*h*4)}),putImageData:v=>image=v.data};
  const canvas={width:300,height:180,getContext:()=>ctx},cpu=squadCPU(canvas);
  const c={eye:[0,1,-4],right:[1,0,0],forward:[0,0,1],up:[0,1,0],span:6,aspect:5/3,focal:1,dist:4};
  for(const asset of ['knight','industrial','horse']){
    cpu.render(c,actorFrame(c,{units:[{...person,asset,yaw:1.4}]},.25,[]));
    let covered=0,blown=0;
    for(let i=0;i<image.length;i+=4)if(image[i+3]){
      covered++;
      if(image[i]===255&&image[i+1]===255&&image[i+2]===255)blown++;
    }
    assert.ok(covered>350&&blown===0,asset);
  }
});
