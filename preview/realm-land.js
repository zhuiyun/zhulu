// Orthographic relief under the campaign's labels. The viewport-sized canvas
// follows the existing scroll surface, so a 576-region map needs no giant
// framebuffer. Only the visible subset of the immutable templates is drawn.
function realmLand(canvas,atlas){
 const gl=canvas.getContext('webgl',{alpha:false,antialias:true,preserveDrawingBuffer:true});
 if(!gl||typeof FordRelief==='undefined')return null;
 let disposed=false,pending=false,world,scale,width,height;
 const prog=gl.createProgram();
 for(const [type,src] of [[gl.VERTEX_SHADER,`
 attribute vec3 pos,nrm,mat;
 uniform vec4 lens;
 varying vec3 data;
 varying float light;
 void main(){
  vec3 p=pos;
  gl_Position=vec4(lens.xy+vec2(p.x,-.735*p.z+.678*p.y)*lens.zw,
   (.678*(p.z-lens.y/lens.w)+.735*p.y)*-.0002,1.);
  data=mat;
  light=.49+.60*max(0.,dot(normalize(nrm),normalize(vec3(-.5,1.,.42))));
 }`],[gl.FRAGMENT_SHADER,`
 precision highp float;
 varying vec3 data;
 varying float light;
 uniform sampler2D skin;
 void main(){
   vec3 base=data.r>23.?texture2D(skin,data.gb).rgb:data.rgb;
   gl_FragColor=vec4(base*light,1.);
 }`]]){
   const sh=gl.createShader(type);gl.shaderSource(sh,src);gl.compileShader(sh);
   if(!gl.getShaderParameter(sh,gl.COMPILE_STATUS))return null;
   gl.attachShader(prog,sh);
 }
 gl.linkProgram(prog);if(!gl.getProgramParameter(prog,gl.LINK_STATUS))return null;
 gl.useProgram(prog);gl.enable(gl.DEPTH_TEST);
 gl.clearColor(.063,.15,.13,1);
 const attrs=['pos','nrm','mat'].map(k=>gl.getAttribLocation(prog,k));
 for(const a of attrs)gl.enableVertexAttribArray(a);
 const lens=gl.getUniformLocation(prog,'lens');
 const models=new Map(),art=fordEastTextures();
 const empty=gl.createTexture();gl.bindTexture(gl.TEXTURE_2D,empty);
 gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA,1,1,0,gl.RGBA,gl.UNSIGNED_BYTE,new Uint8Array([99,110,83,255]));
 gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR);
 const grounds=['#67855a','#8e7a5c','#ae9660','#477e7c','#476b46','#3c757c'];
 function model(key){
   if(models.has(key))return models.get(key);
   const ground=typeof key==='number';
   const g=modelBuilder(ground?80:24000,true);
   if(ground){
     const tile=FordRelief[key===2?'sand':key===1?'dirt':'grass'];
     const vertices=tile.verts.map(([x,y,z])=>[x*58,y*112,z*61.23]);
     const f=tile.indices;
     for(let i=0;i<f.length;i+=3)g.tri(vertices[f[i]],vertices[f[i+1]],vertices[f[i+2]],grounds[key]);
   }else if(key==='citadel'||key==='palace'){
     const name=key==='palace'?'chinese-palace-hall':'medieval-stone-castle';
     FordKingdom.landscape(g,name,0,.8,-9,key==='palace'?25:32,-.28);
   }else{
     const props={
       grove:['fir-tree',27],cedar:['japanese-black-pine-tree',25],hill:['basalt-column-rock',23],
       rocks:['mossy-boulder',10],pine:['cypress-tree',24]
     };
     const [name,h]=props[key];
     FordKingdom.landscape(g,name,0,0,0,h,.32);
   }
   const data=g.finish(),buffer=gl.createBuffer(),item={buffer,count:data.length/9,tex:empty};
   gl.bindBuffer(gl.ARRAY_BUFFER,buffer);gl.bufferData(gl.ARRAY_BUFFER,data,gl.STATIC_DRAW);
   if(!ground){
     const image=new Image();
     image.onload=()=>{
       if(disposed)return;
       const source=document.createElement('canvas');source.width=source.height=512;
       source.getContext('2d').drawImage(image,0,0,512,512);
       item.tex=gl.createTexture();gl.bindTexture(gl.TEXTURE_2D,item.tex);
       gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA,gl.RGBA,gl.UNSIGNED_BYTE,source);
       gl.generateMipmap(gl.TEXTURE_2D);
       gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR_MIPMAP_LINEAR);
       request();
     };
     image.src=art[data.uvRuns[0].key];
   }
   models.set(key,item);return item;
 }
 function paint(){
   pending=false;
   if(disposed||!world||!canvas.clientWidth)return;
   const svg=atlas.querySelector('svg');if(!svg)return;
   const vp=canvas.getBoundingClientRect(),box=svg.getBoundingClientRect();
   const density=Math.min(window.devicePixelRatio||1,1.75,1560/vp.width);
   const W=Math.round(vp.width*density),H=Math.round(vp.height*density);
   if(W!==canvas.width||H!==canvas.height){canvas.width=W;canvas.height=H}
   gl.viewport(0,0,W,H);gl.clear(gl.COLOR_BUFFER_BIT|gl.DEPTH_BUFFER_BIT);
   const draws=new Map();
   for(const c of world.cells){
     // Never enqueue unseen assets. Memory uses the frozen survey, while
     // the matching SVG tile dims it independently of WebGL availability.
     if(c.sight==='unknown')continue;
     const x=box.left-vp.left+(c.id%world.w+.5)*width*scale;
     const y=box.top-vp.top+(Math.floor(c.id/world.w)+.5)*height*scale;
     if(x< -70*scale||y< -60*scale||x>vp.width+70*scale||y>vp.height+70*scale)continue;
     function queue(key,dx=0,dy=0){
       if(!draws.has(key))draws.set(key,[]);
       draws.get(key).push([x+dx*scale,y+dy*scale]);
     }
     queue(c.b);
     const trees=['pine','hill','cedar','rocks','grove','rocks'];
     queue(trees[c.b],c.cap?-35:-23,-9);
     if(scale>.42){
       queue(c.b===4?'pine':c.b===1?'hill':'rocks',32,-3);
       if(c.b===4)queue('grove',17,-17);
       if(c.cap)queue(/^(长原|雾港|临川)/.test(c.ownerName||'')?'palace':'citadel',0,-2);
       else queue(['cedar','rocks','rocks','cedar','grove','pine'][c.b],0,-5);
     }
   }
   for(const [key,positions] of draws){
     const item=model(key);
     gl.bindTexture(gl.TEXTURE_2D,item.tex);gl.bindBuffer(gl.ARRAY_BUFFER,item.buffer);
     attrs.forEach((a,i)=>gl.vertexAttribPointer(a,3,gl.FLOAT,false,36,i*12));
     for(const [x,y] of positions){
       gl.uniform4f(lens,2*x/vp.width-1,1-2*y/vp.height,2*scale/vp.width,2*scale/vp.height);
       gl.drawArrays(gl.TRIANGLES,0,item.count);
     }
   }
 }
 function request(){if(!pending&&!disposed){pending=true;requestAnimationFrame(paint)}}
 atlas.addEventListener('scroll',request);
 window.addEventListener('resize',request);
 return {
  update(s,z,w,h){world=s;scale=z;width=w;height=h;request()},
  close(){disposed=true;atlas.removeEventListener('scroll',request);window.removeEventListener('resize',request);
    for(const item of models.values()){gl.deleteBuffer(item.buffer);if(item.tex!==empty)gl.deleteTexture(item.tex)}
    gl.deleteTexture(empty);gl.deleteProgram(prog)}
 };
}
