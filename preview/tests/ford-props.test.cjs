const test=require('node:test');
const assert=require('node:assert/strict');
const {readFileSync}=require('node:fs');
const {join}=require('node:path');
const {runInNewContext}=require('node:vm');
const source=name=>readFileSync(join(__dirname,'..',name+'.js'),'utf8');
const nature={tree_oak:196,tree_pine:230,rock_large:80,rock_medium:136,bridge_stone:252,bridge_wood:220};
const shapes={...nature,factory_a:2046,factory_h:698,chimney:218};
const assets={corrupt:'AAAA'};
for(const name of Object.keys(shapes))
  assets[name]=readFileSync(join(__dirname,'..','assets',nature[name]?'nature':'buildings',name+'.glb')).toString('base64');
let loads=0;
const {modelBuilder,FordProps}=runInNewContext(source('ford-geometry')+'\n'+source('ford-props')+
  '\n;({modelBuilder,FordProps})',{TextDecoder,FordPropAssets:assets,atob:s=>{
    loads++;return Buffer.from(s,'base64').toString('binary');
  }});
const near=(a,b)=>assert.ok(Math.abs(a-b)<1e-5,a+' != '+b);
function draw(name,yaw){
  const g=modelBuilder(128);
  assert.ok(FordProps.place(g,name,11,-3,7,5,yaw));
  return g.finish();
}
test('九个包内 GLB 逐面导入，材质分区、法线和相对比例保留，贴地与旋转一致',()=>{
  for(const [name,triangles] of Object.entries(shapes)){
    const before=loads,straight=draw(name,0),turned=draw(name,Math.PI/2);
    assert.equal(loads,before+1);
    assert.equal(straight.length,triangles*27);
    const bounds=[[],[],[]],colors=new Set();
    for(let i=0;i<straight.length;i+=9){
      for(let j=0;j<3;j++)bounds[j].push(straight[i+j]);
      near(turned[i]-11,straight[i+2]-7);
      near(turned[i+1],straight[i+1]);
      near(turned[i+2]-7,11-straight[i]);
      near(Math.hypot(...straight.slice(i+3,i+6)),1);
      near(turned[i+3],straight[i+5]);
      near(turned[i+5],-straight[i+3]);
      colors.add(straight.slice(i+6,i+9).join('/'));
    }
    assert.ok(colors.size>=(nature[name]?2:5),name+' palette size '+colors.size);
    near(Math.min(...bounds[1]),-3);near(Math.max(...bounds[1]),2);
    near(Math.min(...bounds[0])+Math.max(...bounds[0]),22);
    near(Math.min(...bounds[2])+Math.max(...bounds[2]),14);
  }
});
test('树冠深绿、树干棕色、山石与桥梁低饱和，同位置重复渲染颜色一致',()=>{
  function palette(name,x,yaw){
    const g=modelBuilder(260),colors=new Set();
    assert.ok(FordProps.place(g,name,x,0,4,1,yaw));
    const data=g.finish();
    for(let i=0;i<data.length;i+=27)
      colors.add(Array.from(data.slice(i+6,i+9),v=>Math.round(v*255)).join(','));
    return Array.from(colors,v=>v.split(',').map(Number));
  }
  for(const name of Object.keys(nature)){
    const variants=new Set();
    for(let x=-8;x<=8;x+=2){
      const colors=palette(name,x,0);
      assert.deepEqual(colors,palette(name,x,2.7));
      variants.add(JSON.stringify(colors));
      if(name.startsWith('tree')){
        assert.ok(colors.some(([r,g,b])=>g>r&&g>b&&g<120&&r>b-10));
        assert.ok(colors.some(([r,g,b])=>r>g&&g>b&&r<130));
      }else for(const [r,g,b] of colors){
        assert.ok(r>=g&&g>=b&&r-b<=(name==='bridge_wood'?85:40),name+' '+[r,g,b]);
      }
    }
    assert.equal(variants.size,name.startsWith('bridge')?1:3,name);
  }
});
test('缺失、损坏和非法尺寸无副作用，重复加载复用解析结果',()=>{
  const g=modelBuilder(30);
  for(const name of ['unknown','__proto__','corrupt','corrupt'])assert.equal(FordProps.place(g,name,1,2,3,4),false);
  assert.equal(FordProps.place(g,'tree_oak',0,0,0,-1),false);
  assert.equal(g.finish().length,0);
  assert.ok(FordProps.place(g,'tree_oak',0,0,0,3));
});
