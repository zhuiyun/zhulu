// One immutable GLB mesh per asset and livery. Each actor owns a joint palette.
function actorFrame(c,sim,clock,matrices,fast=false){
 const visible=[];
 for(let u of sim.units){
  if(!u.asset||u.fall>=1)continue;
  const dx=u.x-c.eye[0],dz=u.z-c.eye[2],dy=1+(u.floor||0)-c.eye[1];
  const d=dx*c.forward[0]+dy*c.forward[1]+dz*c.forward[2];
  const a=dx*c.right[0]+dz*c.right[2];
  const b=dx*c.up[0]+dy*c.up[1]+dz*c.up[2];
  if(d<.47||Math.abs(a)>d*c.aspect/(2*c.focal)+2||Math.abs(b)>d/(2*c.focal)+3)continue;
  // A close mounted figure may use the detailed rig. Keep the light horse
  // for the strategic view, CPU rendering and the unridden trade caravan.
  if(fast&&c.span<25&&d<47&&u.asset==='horse'&&u.role===3&&!u.convoy&&FordImported.warhorse()){
    u={...u,asset:'warhorse'};
  }
  const length=FordImported.jointCount(u)*16;
  const bones=matrices[u.id]?.length===length?matrices[u.id]:(matrices[u.id]=new Float32Array(length));
  FordImported.pose(u,clock,bones);
  for(let i=13;i<bones.length;i+=16)bones[i]+=u.floor||0;
  visible.push({u,bones});
  const rider=FordImported.mounted(u,bones,clock);
  if(rider)visible.push(rider);
  const wearer=rider?.u||u;
  const helmet=FordImported.headwear(wearer,rider?.bones||bones);
  if(helmet)visible.push({u:{...wearer,asset:'helmet'},bones:helmet});
 }
 return visible
}
function skinID(u){return u.asset+'-'+Number(u.east)+(u.livery?'-'+u.livery:'')+(u.eastern&&u.asset==='guard'?'-imperial':'')}
// Preserve all four source weights even on WebGL 1 with 128 vertex uniforms.
// Split the index stream into draw ranges, never split an original triangle.
function skinRanges(skin){
 const ranges=[],map=new Map();
 let first=0;
 function flush(end){
   ranges.push({first,count:end-first,joints:[...map.keys()],palette:new Float32Array(map.size*16)});
   map.clear();first=end;
 }
 for(let i=0;i<skin.length;i+=24){
   const used=new Set();
   for(let v=i;v<i+24;v+=8)for(let k=0;k<4;k++)if(skin[v+k+4]>0)used.add(skin[v+k]);
   let count=map.size;
   for(const joint of used)if(!map.has(joint))count++;
   if(count>28)flush(i/8);
   for(const joint of used)if(!map.has(joint))map.set(joint,map.size);
   for(let v=i;v<i+24;v+=8)for(let k=0;k<4;k++)skin[v+k]=map.get(skin[v+k])||0;
 }
 flush(skin.length/8);
 return ranges;
}
function squadGL(canvas,gl){
 const source=`
 precision highp float;
 attribute vec3 pos,nrm,tint;
 attribute vec4 joints,weights;
 attribute vec3 texcoord;
 attribute vec2 material;
 uniform mat4 bones[28];
 uniform vec3 eye,right,up,fwd;
 uniform vec4 lens;
 uniform float ground,floorY;
 varying vec3 C,N,D;
 varying vec3 fabric;
 varying vec3 UV;
 varying vec2 finish;
 void main(){
  mat4 rig=weights.x*bones[int(joints.x)]+weights.y*bones[int(joints.y)]
          +weights.z*bones[int(joints.z)]+weights.w*bones[int(joints.w)];
  vec3 p=(rig*vec4(pos,1.)).xyz;
  fabric=vec3(pos.x+pos.z*.82,pos.y+pos.z*.31,p.y-floorY);
  N=mat3(rig)*nrm;C=tint;UV=texcoord;finish=material;
  if(ground>0.){
    p.xz+=vec2(.62,-.54)*(p.y-floorY);
    p.y=floorY+.009;
  }else if(p.y<floorY){p.y=floorY;}
  D=eye-p;
  float w=-dot(D,fwd);
  gl_Position=vec4(-dot(D,right)*lens.x,-dot(D,up)*lens.y,lens.z*w+lens.w,w);
 }`;
 const derivatives=!!gl.getExtension('OES_standard_derivatives');
 const shades=(derivatives?'#extension GL_OES_standard_derivatives : enable\n#define FORD_NORMAL_MAP\n':'')+`
 precision highp float;
 varying vec3 C,N,D;
 uniform float ground,flash,opacity,focus;
 uniform sampler2D grain,albedo;
 uniform float textured,surface;
 varying vec3 fabric;
 varying vec3 UV;
 varying vec2 finish;
 #ifdef FORD_NORMAL_MAP
 uniform sampler2D detail;
 // Build a frame from the deformed surface and the artist's UVs. D points
 // toward the eye, so its screen derivatives have the opposite sign to P.
 vec3 mappedNormal(vec3 n){
  vec3 dx=-dFdx(D),dy=-dFdy(D);
  vec2 sx=dFdx(UV.xy),sy=dFdy(UV.xy);
  vec3 m=texture2D(detail,UV.xy).xyz*2.-1.;
  float hand=sign(sx.x*sy.y-sx.y*sy.x);
  vec3 t=(dx*sy.y-dy*sx.y)*hand,b=(dy*sx.x-dx*sy.x)*hand;
  t-=n*dot(n,t);b-=n*dot(n,b);
  if(dot(t,t)<1.e-16||dot(b,b)<1.e-16)return n;
  return normalize(n*max(.32,m.z)+1.35*(normalize(t)*m.x+normalize(b)*m.y));
 }
 #endif
 void main(){
  if(ground>0.){gl_FragColor=vec4(.082,.066,.075,.34*opacity);return;}
  vec3 v=normalize(D),n=normalize(N);
  if(dot(n,v)<0.)n=-n;
  #ifdef FORD_NORMAL_MAP
  if(surface>1.5)n=mappedNormal(n);
  #endif
  vec3 light=normalize(vec3(-.62,1.,.54));
  float lum=max(dot(n,light),0.);
  float edge=pow(1.-clamp(dot(n,v),0.,1.),3.);
  vec3 base=C;
  if(textured>0.){
    vec3 team=UV.z>2.5?vec3(.95,.63,.58):UV.z< -2.5?vec3(.54,.72,.94):
              UV.z>1.5?vec3(1.44,1.12,.56):UV.z>.5?vec3(1.18,.76,.72):UV.z<-.5?vec3(.65,1.03,1.5):vec3(1.);
    vec3 cloth=texture2D(albedo,UV.xy).rgb;
    if(UV.z>4.75){
     float red=smoothstep(.02,.25,cloth.r-max(cloth.g,cloth.b));
     vec3 blue=vec3(.25,.60,1.)*cloth.r;
     base=mix(cloth,UV.z>5.5?blue:cloth*vec3(.95,.78,.73),red);
    }else if(UV.z>3.75)base=cloth*C;
    else if(textured>1.5){
     // The heraldry belongs to the faction. A subdued team dye survives
     // switching shores, without repainting skin or metallic ornament.
     float enamel=step(.5,abs(UV.z))*(1.-smoothstep(.025,.18,cloth.r-cloth.b));
     base=cloth*mix(vec3(1.),team,.55*enamel);
    }else base=cloth*team;
  }
  float steel=step(.245,base.r)*step(.054,base.b-base.r)*(1.-step(.205,base.b-base.r));
  float brass=step(.53,base.r)*step(.13,base.r-base.g)*step(.192,base.g-base.b);
  float iron=step(.22,base.r)*step(.012,base.b-base.r)*(1.-step(.054,base.b-base.r));
  float metal=max(steel,max(.72*brass,.60*iron))*(1.-step(.5,textured));
  if(surface>.5)metal=finish.x;
  else if(textured>1.5){
    float cool=1.-smoothstep(.038,.18,abs(base.r-base.b));
    metal=(.40+.22*cool)*smoothstep(.13,.48,max(base.r,base.b));
    if(UV.x>.5&&UV.x<.75&&UV.y<.5)metal=0.;
  }
  // Bind-pose coordinates keep weathering attached to each moving surface.
  vec4 weave=texture2D(grain,fabric.xy*1.78)-.5;
  vec4 streak=texture2D(grain,fabric.xy*vec2(.56,4.2))-.5;
  float grainScale=surface>.5?.022:.089+.064*metal;
  n=normalize(n+vec3(weave.r,streak.g,weave.g)*grainScale);
  vec3 diffuse=base*(mix(vec3(.32,.281,.247),vec3(.60,.664,.75),n.y*.5+.5)+vec3(.75,.64,.49)*lum+.09*edge);
  vec3 r=reflect(-v,n);
  vec3 env=mix(vec3(.42,.33,.21),vec3(.088,.08,.075),smoothstep(-.78,-.09,r.y));
  vec3 sky=mix(vec3(.95,.945,.91),vec3(.26,.44,.67),smoothstep(.15,1.,r.y));
  float blur=surface>.5?finish.y:0.;
  env=mix(env,sky,smoothstep(.038-.92*blur,.282+.92*blur,r.y-.125*sin(6.*r.x+3.*r.z)));
  float h=max(dot(n,normalize(v+light)),0.);
  vec3 col;
  if(surface>.5){
   // Authored metal and roughness use the same sky/ground as the landscape.
   // Blur the reflection on worn metal, retain a small highlight on leather.
   float rough=clamp(finish.y,.08,1.),smoothness=1.-rough;
   env=mix(env,vec3(.47,.49,.52),rough*.78);
   vec3 mirror=base*(.145+1.03*env+.19*lum)+.10*edge;
   col=mix(diffuse,mirror,metal*.87);
   float glint=pow(h,2.+220.*smoothness*smoothness);
   vec3 spec=mix(vec3(.22*smoothness+.01),base*.66,metal);
   col+=vec3(1.,.94,.82)*spec*(glint+.15*pow(h,12.))*smoothness;
  }else{
   col=mix(diffuse,base*(.24+1.10*env+.11*lum)+.092*edge,.72*metal);
   col+=vec3(.95,.84,.68)*(pow(h,68.)+.21*pow(h,16.))*(.045+.48*metal);
  }
  float ao=.69+.31*smoothstep(.0,.53,fabric.z);
  col=mix(col,vec3(dot(col,vec3(.26,.62,.12))),.105);
  col*=ao*(1.+(surface>.5?.38:1.)*(.25*weave.b+.18*streak.b+.14*weave.a));
  col=mix(col,vec3(.34,.271,.183),(.12+.18*weave.b)*(1.-smoothstep(.0,.53,fabric.z)));
  col=col/(1.+.57*max(col-.68,vec3(0.)));
  float haze=1.-exp(-max(0.,length(D)-.89*focus)*.0054);
  col=mix(col,vec3(.774,.848,.867),haze*.58);
  col+=flash*vec3(.046,.023,.009);
  gl_FragColor=vec4(col,opacity);
 }`;
 const prog=gl.createProgram();
 for(const [kind,src] of [[gl.VERTEX_SHADER,source],[gl.FRAGMENT_SHADER,shades]]){
  const sh=gl.createShader(kind);gl.shaderSource(sh,src);gl.compileShader(sh);
  if(!gl.getShaderParameter(sh,gl.COMPILE_STATUS))throw Error(gl.getShaderInfoLog(sh));
  gl.attachShader(prog,sh)
 }
 gl.linkProgram(prog);if(!gl.getProgramParameter(prog,gl.LINK_STATUS))throw Error(gl.getProgramInfoLog(prog));
 gl.useProgram(prog);
 const patina=gl.createTexture();
 gl.activeTexture(gl.TEXTURE0);gl.bindTexture(gl.TEXTURE_2D,patina);
 gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA,512,512,0,gl.RGBA,gl.UNSIGNED_BYTE,surfaceNoise());
 gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR_MIPMAP_LINEAR);
 gl.generateMipmap(gl.TEXTURE_2D);gl.uniform1i(gl.getUniformLocation(prog,'grain'),0);
 const attrs=['pos','nrm','tint'].map(key=>gl.getAttribLocation(prog,key));
 const skinAttrs=['joints','weights'].map(key=>gl.getAttribLocation(prog,key));
 const coord=gl.getAttribLocation(prog,'texcoord');
 const material=gl.getAttribLocation(prog,'material');
 for(const at of [...attrs,...skinAttrs])gl.enableVertexAttribArray(at);
 const loc={};
 for(const k of ['eye','right','up','fwd','lens','ground','floorY','flash','opacity','focus','textured','surface','bones[0]'])loc[k]=gl.getUniformLocation(prog,k);
 if(derivatives){
   gl.activeTexture(gl.TEXTURE2);gl.bindTexture(gl.TEXTURE_2D,patina);
   gl.uniform1i(gl.getUniformLocation(prog,'detail'),2);
 }
 gl.activeTexture(gl.TEXTURE1);gl.bindTexture(gl.TEXTURE_2D,patina);
 gl.uniform1i(gl.getUniformLocation(prog,'albedo'),1);
 const atlases=new Map();
 function decode(atlas){
   if(atlases.has(atlas))return atlases.get(atlas);
   const result={texture:null};atlases.set(atlas,result);
  const painted=typeof atlas==='string';
  const url=painted?atlas:URL.createObjectURL(new Blob([atlas.bytes],{type:atlas.mime}));
   const image=new Image();
   image.onload=()=>{
    if(!painted)URL.revokeObjectURL(url);
     if(Math.max(image.width,image.height)>gl.getParameter(gl.MAX_TEXTURE_SIZE))return;
     const texture=gl.createTexture();
     if(!texture)return;
     gl.activeTexture(gl.TEXTURE1);gl.bindTexture(gl.TEXTURE_2D,texture);
     // glTF's top-left image origin matches the unflipped browser upload.
    let source=image;
    if(painted){
      source=document.createElement('canvas');source.width=2048;source.height=1024;
      source.getContext('2d').drawImage(image,0,0,2048,1024);
    }
    gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA,gl.RGBA,gl.UNSIGNED_BYTE,source);
     const pot=n=>(n&(n-1))===0;
    if(pot(source.width)&&pot(source.height)){
       gl.generateMipmap(gl.TEXTURE_2D);
       gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR_MIPMAP_LINEAR);
     }else{
       gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR);
       gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_S,gl.CLAMP_TO_EDGE);
       gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE);
     }
     result.texture=texture;
   };
   image.onerror=()=>{if(!painted)URL.revokeObjectURL(url);console.warn('Unit atlas unavailable')};
   image.src=url;
   return result;
 }
 const cache=Object.create(null);
 function batch(u){
  const index=skinID(u);
  if(cache[index])return cache[index];
  const data=FordImported.mesh(u,true),buffer=gl.createBuffer(),skin=gl.createBuffer();
  const ranges=skinRanges(data.skin);
  gl.bindBuffer(gl.ARRAY_BUFFER,buffer);gl.bufferData(gl.ARRAY_BUFFER,data,gl.STATIC_DRAW);
  gl.bindBuffer(gl.ARRAY_BUFFER,skin);gl.bufferData(gl.ARRAY_BUFFER,data.skin,gl.STATIC_DRAW);
  let uv=null,atlas=null,normal=null;
  const stride=data.pbr?5:3;
  if(data.uv){
    const coords=new Float32Array(data.dye.length*stride);
    for(let i=0;i<data.dye.length;i++){
      const at=i*stride;
      coords[at]=data.uv[i*2];coords[at+1]=data.uv[i*2+1];coords[at+2]=data.dye[i];
      if(data.pbr){coords[at+3]=data.pbr[2*i];coords[at+4]=data.pbr[2*i+1]}
    }
    uv=gl.createBuffer();gl.bindBuffer(gl.ARRAY_BUFFER,uv);
    const painted=u.asset==='guard'&&typeof FordGuardAtlas!=='undefined';
    gl.bufferData(gl.ARRAY_BUFFER,coords,gl.STATIC_DRAW);
    atlas=decode(painted?FordGuardAtlas[u.eastern?'imperial':'griffin']:data.atlas);
    if(derivatives&&data.pbr&&data.normalAtlas)normal=decode(data.normalAtlas);
  }
  return cache[index]={buffer,skin,ranges,uv,atlas,normal,stride:stride*4}
 }
 function render(c,list,drawDepth){
  gl.viewport(0,0,canvas.width,canvas.height);
  gl.clearColor(0,0,0,0);gl.clear(gl.COLOR_BUFFER_BIT|gl.DEPTH_BUFFER_BIT);
  if(drawDepth){
    for(const at of [...attrs,...skinAttrs,coord,material])gl.disableVertexAttribArray(at);
    drawDepth();gl.useProgram(prog);
    gl.activeTexture(gl.TEXTURE0);gl.bindTexture(gl.TEXTURE_2D,patina);
    gl.activeTexture(gl.TEXTURE1);gl.bindTexture(gl.TEXTURE_2D,patina);
    for(const at of [...attrs,...skinAttrs])gl.enableVertexAttribArray(at);
  }
  gl.uniform3fv(loc.eye,c.eye);gl.uniform3fv(loc.right,c.right);gl.uniform3fv(loc.up,c.up);gl.uniform3fv(loc.fwd,c.forward);
  gl.uniform4f(loc.lens,c.focal*2/c.aspect,c.focal*2,1.0004,-.091);
  gl.uniform1f(loc.focus,c.dist);
  for(const shadow of [true,false]){
   if(shadow&&!drawDepth)gl.disable(gl.DEPTH_TEST);else gl.enable(gl.DEPTH_TEST);
   if(drawDepth)gl.depthMask(!shadow);
   gl.uniform1f(loc.ground,shadow?1:0);
   let bound=null;
   for(const item of list){
    const {u,bones}=item,m=batch(u);
    if(m!==bound){
     gl.bindBuffer(gl.ARRAY_BUFFER,m.buffer);
     attrs.forEach((at,i)=>gl.vertexAttribPointer(at,3,gl.FLOAT,false,36,12*i));
     gl.bindBuffer(gl.ARRAY_BUFFER,m.skin);
     skinAttrs.forEach((at,i)=>gl.vertexAttribPointer(at,4,gl.FLOAT,false,32,16*i));
     const texture=!shadow&&m.atlas?.texture;
     const pbr=texture&&m.stride===20,normal=pbr&&m.normal?.texture;
     gl.uniform1f(loc.surface,normal?2:pbr?1:0);
     if(normal){
       gl.activeTexture(gl.TEXTURE2);gl.bindTexture(gl.TEXTURE_2D,normal);
       gl.activeTexture(gl.TEXTURE1);
     }
     gl.uniform1f(loc.textured,texture?(u.asset==='guard'?2:1):0);
     if(texture){
       gl.enableVertexAttribArray(coord);gl.bindBuffer(gl.ARRAY_BUFFER,m.uv);
       gl.vertexAttribPointer(coord,3,gl.FLOAT,false,m.stride,0);
       gl.bindTexture(gl.TEXTURE_2D,texture);
     }else gl.disableVertexAttribArray(coord);
     if(pbr){
       gl.enableVertexAttribArray(material);
       gl.vertexAttribPointer(material,2,gl.FLOAT,false,m.stride,12);
     }else gl.disableVertexAttribArray(material);
     bound=m
    }
    gl.uniform1f(loc.floorY,u.floor||0);
    gl.uniform1f(loc.flash,u.hurt*u.hurt);
    gl.uniform1f(loc.opacity,Math.min(1,4*(1-u.fall)));
    for(const {first,count,joints,palette} of m.ranges){
     for(let i=0;i<joints.length;i++){
      const src=joints[i]*16;
      for(let j=0;j<16;j++)palette[i*16+j]=bones[src+j];
     }
     gl.uniformMatrix4fv(loc['bones[0]'],false,palette);
     gl.drawArrays(gl.TRIANGLES,first,count)
    }
   }
  }
 }
 return {render}
}
// CPU fallback for webviews with no WebGL. Transform the same bind-pose meshes.
function squadCPU(canvas){
 const raster=softwareRenderer(canvas,null,true);
 const models=Object.create(null);
 const blend=new Float32Array(16);
 let buf=new Float32Array(27*70000);
 function render(c,list){
  let at=0;
  for(const item of list){
   const {u,bones}=item,key=skinID(u);
   const m=models[key]??(models[key]=FordImported.mesh(u));
   if(at+m.length>buf.length){const next=new Float32Array(at+m.length+buf.length);next.set(buf);buf=next}
   for(let k=0;k<m.length;k+=9){
    const idx=k/9*8;blend.fill(0);
    for(let i=0;i<4;i++){
     const weight=m.skin[idx+4+i],src=m.skin[idx+i]*16;
     if(weight>0)for(let j=0;j<16;j++)blend[j]+=weight*bones[src+j];
    }
    for(let i=0;i<6;i+=3){
     const x=m[k+i],y=m[k+i+1],z=m[k+i+2];
     for(let j=0;j<3;j++)buf[at++]=blend[j]*x+blend[j+4]*y+blend[j+8]*z+(i?0:blend[j+12])
    }
    // Imported authoring units differ by up to 100×. The fragment shader
    // normalizes normals, while the software rasterizer expects unit vectors.
    const nx=buf[at-3],ny=buf[at-2],nz=buf[at-1];
    const inv=1/(Math.sqrt(nx*nx+ny*ny+nz*nz)||1);
    buf[at-3]*=inv;buf[at-2]*=inv;buf[at-1]*=inv;
    buf[at++]=m[k+6]+u.hurt*.042;buf[at++]=m[k+7]+u.hurt*.018;buf[at++]=m[k+8]
   }
  }
  raster.draw(c,1,buf.subarray(0,at))
 }
 return {render}
}
