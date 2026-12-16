'use strict';
const test=require('node:test'),assert=require('node:assert/strict');
const {readFileSync}=require('node:fs'),{join}=require('node:path');
const read=file=>readFileSync(join(__dirname,'..',file));
const glb=key=>read('assets/recruits/'+key+'.glb');
const documentOf=b=>JSON.parse(b.toString('utf8',20,20+b.readUInt32LE(12)));
const bytes=glb('warhorse'),doc=documentOf(bytes);

test('战马保留原件 13 种材质、6 张原法线的映射和原有骨架动作',()=>{
  const source=documentOf(glb('source/war-horse'));
  assert.equal(doc.materials.length,13);
  assert.deepEqual(doc.nodes,source.nodes);
  assert.deepEqual(doc.animations.map(a=>a.channels),source.animations.map(a=>a.channels));
  const normals=new Set();
  for(const [i,part] of source.materials.entries()){
    const actual=doc.materials[i];
    assert.equal(actual.name,part.name);
    for(const k of ['metallicFactor','roughnessFactor'])
      assert.equal(actual.pbrMetallicRoughness[k],part.pbrMetallicRoughness[k]);
    if(part.normalTexture){
      normals.add(part.normalTexture.index);
      assert.equal(doc.textures[actual.normalTexture.index].source,1);
      assert.equal(actual.normalTexture.texCoord??0,0);
    }else assert.equal(actual.normalTexture,undefined);
  }
  assert.equal(normals.size,6);
  const v=doc.bufferViews[doc.images[1].bufferView],offset=28+bytes.readUInt32LE(12)+v.byteOffset;
  assert.equal(doc.images[1].mimeType,'image/png');
  assert.equal(bytes.readUInt32BE(offset+16),1024);
  assert.equal(bytes.readUInt32BE(offset+20),1024);
});

test('战马逐顶点传入金属度与粗糙度，默认金属值、原图和阵营共用图集均有效',()=>{
  const assets={warhorse:bytes.toString('base64'),guard:glb('guard').toString('base64')};
  const imported=new Function('FordUnitAssets',read('ford-industry.js')+'\nreturn FordImported')(assets);
  const horse=east=>imported.mesh({asset:'warhorse',east},true);
  const a=horse(true),b=horse(false);
  assert.equal(a.pbr.length,a.uv.length);
  assert.deepEqual(a.pbr,b.pbr);
  assert.equal(a.normalAtlas,b.normalAtlas);
  assert.equal(a.normalAtlas.mime,'image/png');
  assert.equal(a.normalAtlas.bytes.length,doc.bufferViews[doc.images[1].bufferView].byteLength);
  let i=0;
  for(const p of doc.meshes[0].primitives){
    const mat=doc.materials[p.material].pbrMetallicRoughness;
    for(let j=0;j<doc.accessors[p.indices].count;j++){
      assert.equal(a.pbr[i++],Math.fround(mat.metallicFactor??1));
      assert.equal(a.pbr[i++],Math.fround(mat.roughnessFactor??1));
    }
  }
  assert.equal(i,a.pbr.length);
  const guard=imported.mesh({asset:'guard',east:true},true);
  assert.ok(guard.atlas&&!guard.normalAtlas&&!guard.pbr);
});
