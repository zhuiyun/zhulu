// Static sun-space height maps. Shadow samples depend on geometry, never on camera orientation.
function sunMap(data, size, width, dx=.62, dz=-.54) {
 const grid=new Float32Array(size*size).fill(-30),scale=size/width;
 for(let k=0;k<data.length;k+=27){
  const ay=data[k+1],by=data[k+10],cy=data[k+19];
  const ax=(data[k]+ay*dx)*scale+size/2,az=(data[k+2]+ay*dz)*scale+size/2;
  const bx=(data[k+9]+by*dx)*scale+size/2,bz=(data[k+11]+by*dz)*scale+size/2;
  const cx=(data[k+18]+cy*dx)*scale+size/2,cz=(data[k+20]+cy*dz)*scale+size/2;
  const left=Math.max(0,Math.floor(Math.min(ax,bx,cx))),right=Math.min(size-1,Math.ceil(Math.max(ax,bx,cx)));
  const top=Math.max(0,Math.floor(Math.min(az,bz,cz))),bottom=Math.min(size-1,Math.ceil(Math.max(az,bz,cz)));
  if(right<left||bottom<top)continue;
  const D=(bx-ax)*(cz-az)-(bz-az)*(cx-ax);if(Math.abs(D)<1e-5)continue;
  const ix=(cz-az)/D,iz=-(cx-ax)/D,jx=-(bz-az)/D,jz=(bx-ax)/D;
  for(let z=top;z<=bottom;z++){
   let u=(left+.5-ax)*ix+(z+.5-az)*iz,v=(left+.5-ax)*jx+(z+.5-az)*jz;
   for(let x=left,at=z*size+left;x<=right;x++,at++,u+=ix,v+=jx){
    if(u<0||v<0||u+v>1)continue;
    const y=ay+(by-ay)*u+(cy-ay)*v;
    if(y>grid[at])grid[at]=y
   }
  }
 }
 return grid;
}
function cameraFrame(cam,aspect){
 const pitch=cam.pitch*Math.PI/180,rot=cam.yaw*Math.PI/180;
 const S=Math.sin(rot),C=Math.cos(rot),s=Math.sin(pitch),c=Math.cos(pitch);
 const right=[C,0,-S],up=[-s*S,c,-s*C],forward=[-c*S,-s,-c*C];
 const focal=1.58,span=cam.span*Math.max(1,1.37/aspect);
 const dist=focal*span,eye=[cam.x+S*c*dist,cam.y+s*dist,cam.z+C*c*dist];
 return {right,up,forward,eye,aspect,focal,dist,span,target:[cam.x,cam.y,cam.z]}
}
// During an orbit around a person, omit neighbours directly between them and the lens.
function obstructing(people,camera){
 const {eye,right:r,forward:f,dist,target:t,span}=camera;
 if(people[0]?.radius!=null){
  if(span>16)return [];
  const length=Math.hypot(f[0],f[2])*dist;
  return people.filter(p=>{
   const x=p.x-t[0],z=p.z-t[2],along=z*r[0]-x*r[2];
   if(x*x+z*z<(p.radius*.93)**2)return false;
   if(along<-p.radius*.4||along>length+p.radius)return false;
   const left=Math.abs(x*r[0]+z*r[2])-p.radius;
   return left<span*.25 && t[1]+(eye[1]-t[1])*Math.max(0,along-p.radius)/length<p.top+.2;
  });
 }
 if(span>4.3||Math.abs(t[0])>4.1||Math.abs(t[2])>3.8)return [];
 return people.filter(p=>{
  const x=p.x-t[0],z=p.z-t[2],side=x*r[0]+z*r[2],along=z*r[0]-x*r[2];
  if(along<.77||Math.abs(side)>.66)return false;
  const groundDist=Math.hypot(f[0],f[2])*dist;
  return along<groundDist+.63&&t[1]+(eye[1]-t[1])*along/groundDist<2.26
 })
}
const vertexShader=`
attribute vec3 pos,nrm,tint;
uniform vec3 right,up,fwd,eye;
uniform vec4 camera;
varying vec3 P,N,C;
varying float depth;
void main(){
 vec3 q=pos-eye;
 float d=dot(q,fwd);
 gl_Position=vec4(dot(q,right)*camera.x,dot(q,up)*camera.y,camera.z*d+camera.w,d);
 P=pos; N=nrm; C=tint;depth=d;
}`;
const fragmentShader=`
precision highp float;
varying vec3 P,N,C;
varying float depth;
uniform sampler2D wideShadow,nearShadow,stoneNoise,groundAO;
uniform sampler2D landscape,soilMask,facade;
#ifdef FORD_DETAIL
uniform sampler2D normals,properties;
#endif
uniform float landscapeReady,fogEnabled;
uniform vec3 eye;
uniform vec4 shade;
uniform float distanceToFocus;
float shadowAt(sampler2D map,vec2 uv,float d,float w,float bias){
 float t=0.;
 for(int j=-1;j<=1;j++)for(int i=-1;i<=1;i++){
  vec2 rg=texture2D(map,uv+vec2(float(i),float(j))*w).rg;
  float z=dot(rg,vec2(127.5,0.498046875))-32.;
  t+=smoothstep(bias,bias*1.65,z-d);
 }
 return 1.-t/9.;
}
float grain(vec2 a){vec3 b=fract(vec3(a.xyx)*vec3(.1031,.1030,.0973));b+=dot(b,b.yzx+33.33);return fract((b.x+b.y)*b.z);}
vec3 fieldSample(vec2 uv,vec2 quadrant){
 // Mirrored interior avoids repeating seams and keeps the four materials
 // apart in coarse mip levels.
 vec2 tiled=1.-abs(2.*fract(uv*.5)-1.);
 return texture2D(landscape,.5*quadrant+.038+.424*tiled).rgb;
}
// Use a horizontal plane along the view ray for the cloud texture. Sampling
// the hidden mesh itself would still outline a tree or a wall in the mist.
vec3 veil(vec3 view,float edge){
 vec2 p=eye.xz-view.xz*max(1.,eye.y)/max(.12,view.y);
 float wide=texture2D(stoneNoise,p*.0067).b-.5;
 float wisps=texture2D(stoneNoise,p*.022+wide*.049).b-.5;
 float cloud=smoothstep(-.46,.52,wide+.36*wisps);
 vec3 fog=mix(vec3(.035,.081,.111),vec3(.099,.188,.211),cloud);
 fog+=vec3(.046,.075,.073)*edge*(.77+.45*wisps);
 float beyond=max(abs(p.x)-85.,abs(p.y)-51.);
 return mix(fog,vec3(.70,.787,.814),smoothstep(8.,150.,beyond));
}
void main(){
 vec3 view=normalize(eye-P);
 vec2 sight=vec2(1.);
 vec3 fog=vec3(0.);
 if(fogEnabled>.5){
   vec2 cell=clamp(P.xz*.5+vec2(42.,25.),vec2(0.),vec2(84.,50.));
   vec4 state=texture2D(soilMask,(cell+vec2(.5,64.5))/128.);
   // An entirely unseen cell can receive up to 3/4 light from its three
   // bilinear neighbours at a corner. Feather inside the known side only.
   sight=smoothstep(vec2(.76,.51),vec2(.995),state.rg);
   sight*=mix(vec2(.16),vec2(1.),smoothstep(vec2(.57),vec2(.98),state.ba));
   if(sight.r<1.)fog=veil(view,state.r);
   if(sight.r<=0.){
     gl_FragColor=vec4(fog+(grain(gl_FragCoord.xy)-.5)*.012,1.);
     return;
   }
 }
 vec3 n=normalize(dot(view,N)<0.?-N:N);
 float mat=floor(C.r*.5+.01);
 vec3 albedo=vec3(C.r-mat*2.,C.gb);
 float steel=step(.243,albedo.r)*step(.062,albedo.b-albedo.r)*(1.-step(.211,albedo.b-albedo.r))*(1.-step(.063,abs(albedo.g-.5*(albedo.b+albedo.r))))*(1.-step(.5,mat));
 float brass=step(.54,albedo.r)*step(.124,albedo.r-albedo.g)*step(.189,albedo.g-albedo.b)*(1.-step(.5,mat));
 float metal=max(steel,brass*.88);
 vec3 an=abs(n);
 vec2 uv=an.y>max(an.x,an.z)?P.xz:(an.x>an.z?P.zy:P.xy);
 vec2 coord=uv*(mat==9.?.39:mat>=7.?.043:mat==5.?.031:.57);
 if(mat==2.)coord*=vec2(4.,.5);
 if(mat==6.)coord*=vec2(.084,.75);
 vec4 st=texture2D(stoneNoise,coord)-.5;
 vec4 fine=texture2D(stoneNoise,uv*2.21)-.5;
 float rough=mat==0.?.095:mat==4.?.11:mat==6.?.14:mat==7.?.32:mat==12.?.048:mat==5.?.21:.231;
 rough=mix(rough,.035,metal);
 vec2 bump=st.rg*.7+fine.rg*.6;
 vec3 dn=an.y>max(an.x,an.z)?vec3(bump.x,0.,bump.y):(an.x>an.z?vec3(0.,bump.y,bump.x):vec3(bump,0.));
 n=normalize(n+dn*rough);
 float weather=(st.b*.91+fine.b*.59+fine.a*.12)*rough;
 float finishRough=.84;
 if(mat==12.){
   albedo=texture2D(facade,C.gb).rgb;
   #ifdef FORD_DETAIL
   vec2 tex=C.gb;
   vec3 bumpNormal=texture2D(normals,tex).xyz*2.-1.;
   vec3 factors=texture2D(properties,tex).rgb;
   finishRough=clamp(factors.g,.16,1.);
   metal=clamp(factors.b,0.,.84);
   vec3 dx=dFdx(P),dy=dFdy(P);
   vec2 sx=dFdx(tex),sy=dFdy(tex);
   float hand=sign(sx.x*sy.y-sx.y*sy.x);
   vec3 tang=(dx*sy.y-dy*sx.y)*hand;
   vec3 binorm=(dy*sx.x-dx*sy.x)*hand;
   vec3 T=tang-dot(n,tang)*n;
   vec3 B=binorm-dot(n,binorm)*n;
   if(dot(T,T)>1.e-16&&dot(B,B)>1.e-16){
     vec3 perturbed=normalize(T)*bumpNormal.x+normalize(B)*bumpNormal.y;
     n=normalize(n*max(.32,bumpNormal.z)+perturbed*1.25);
   }
   albedo*=mix(.68,1.,factors.r);
   #endif
 }
 if(mat==7.||mat==6.){
  vec2 pos=P.xz;
  vec4 wide=texture2D(stoneNoise,pos*.0162)-.5;
  vec4 local=texture2D(stoneNoise,pos*.105)-.5;
  vec2 cell=clamp(pos*.5+vec2(42.,25.)+local.rg*.31+wide.rg*.28,vec2(0.),vec2(84.,50.));
  vec4 splat=texture2D(soilMask,(cell+.5)/128.);
  splat*=1.-smoothstep(0.,3.,max(abs(pos.x)-84.,abs(pos.y)-50.));
  float altitude=max(P.y,0.);
  float bank=smoothstep(.06,.46,splat.a);
  float path=smoothstep(.065,1.,splat.r+.34*local.b+.18*wide.b);
  float rock=clamp(splat.b+smoothstep(.04,.42,1.-an.y)*.91+smoothstep(6.,29.,altitude),0.,1.);
  vec2 tile=mat2(.87,.49,-.49,.87)*pos*.155+wide.rg*.085+local.rg*.013;
  // Blend two world-aligned samples with independent direction and scale.
  // The irregular patches break up the mirrored seams at inspection distance.
  vec2 secondTile=mat2(.37,-.93,.93,.37)*tile*1.71+vec2(.25,.47);
  float alternate=smoothstep(-.28,.28,wide.r+.8*local.g);
  vec3 meadow=mix(fieldSample(tile,vec2(0.)),fieldSample(secondTile,vec2(0.)),alternate);
  meadow=meadow*vec3(1.03,1.16,1.42)+vec3(.014,.039,.038);
  vec3 soil=fieldSample(tile*.71,vec2(1.,0.))*vec3(1.04,1.08,1.14);
  vec3 stone=fieldSample(uv*.093,vec2(0.,1.));
  vec3 litter=fieldSample(tile*.67,vec2(1.));
  float moisture=smoothstep(-.18,.15,wide.b+local.b*.3);
  vec3 turf=mix(meadow,meadow*vec3(.69,.88,1.05),moisture);
  turf=mix(turf,litter,clamp(splat.g+.1*local.b,0.,1.));
  vec3 land=mix(mix(turf,soil,path),stone,rock);
  land=mix(land,mix(soil,stone,.45)*.81,bank);
  land=mix(land,vec3(.77,.79,.78),smoothstep(27.,48.,altitude));
  albedo=mix(albedo,land,landscapeReady);
  float ripple=texture2D(stoneNoise,pos*vec2(.084,.29)+.07*local.rg).b-.5;
  vec3 water=mix(vec3(.24,.425,.392),vec3(.06,.235,.255),smoothstep(.48,1.,splat.a));
  water+=vec3(.20,.25,.24)*ripple+.08*local.b;
  float wet=smoothstep(.42,.61,splat.a+local.b*.13);
  // Keep the water normal independent of the triangulated riverbed.
  n=normalize(mix(n,normalize(vec3(.072*local.r,1.,.11*ripple)),smoothstep(.29,.58,splat.a)));
  albedo=mix(albedo,water,wet);
  mat=wet>.5?6.:7.;
  weather+=.29*wide.b+.12*local.b;
 }
 if(mat==9.){
  float leaf=st.b+.89*fine.b+.34*fine.a;
  if(leaf<-.45)discard;
  albedo*=.9+.33*smoothstep(-.08,.28,leaf);
 }
 albedo*=1.+weather;
 if(mat==2.)albedo*=.94+.1*sin(uv.x*138.+st.b*13.);
 if(mat==4.)albedo*=.96+.05*st.a;
 if(mat==1.||mat==3.)albedo*=.85+.15*smoothstep(-.6,.17,st.b+.45*fine.b+.5*min(1.,P.y));
 vec3 light=normalize(vec3(-.62,1.,.54));
 float nl=max(0.,dot(n,light));
 vec2 a=P.xz+vec2(.62,-.54)*P.y;
 float extent=max(abs(a.x),abs(a.y));
 float sun=1.;
 if(extent<shade.y*.487&&nl>.003){
  float bias=1.+3.35*(1.-nl);
  if(extent<shade.w*.49){
    sun=shadowAt(nearShadow,a/shade.w+.5,P.y,shade.z,shade.w*shade.z*1.14*bias);
  }else{
    sun=shadowAt(wideShadow,a/shade.y+.5,P.y,shade.x,shade.y*shade.x*1.1*bias);
  }
 }
 float top=clamp(n.y*.5+.5,0.,1.);
 vec3 ambient=mix(vec3(.347,.299,.257),vec3(.59,.647,.747),top);
 float rim=pow(1.-clamp(dot(view,n),0.,1.),3.);
 vec3 base=albedo*(ambient+vec3(.71,.617,.472)*nl*sun+.096*rim);
 vec3 ref=reflect(-view,n);
 if(metal>.1||mat==6.){
  vec3 sky=mix(vec3(.89,.902,.91),vec3(.22,.358,.529),smoothstep(.1,.97,ref.y));
  vec3 earth=mix(vec3(.49,.396,.28),vec3(.078,.093,.104),smoothstep(-.73,-.14,ref.y));
  float h=.22+.12*sin(ref.x*5.+ref.z*3.)+.055*sin(ref.z*15.);
  vec3 env=mix(earth,sky,smoothstep(h-.167,h+.108,ref.y));
  env*=.63+.37*sun;
  if(mat==6.)base=mix(base,sky,.075+rim*.69);
  else base=mix(base,albedo*(.235+1.28*env+.095*nl*sun)+.13*rim,.77*metal);
 }
 float shine=max(dot(n,normalize(view+light)),0.);
 if(mat==12.){
  float polish=1.-finishRough;
  base+=vec3(1.,.905,.752)*pow(shine,9.+polish*80.)*(.038+.29*polish)*sun;
  base=base/(1.+.8*max(base-.78,vec3(0.)));
 }
 base+=vec3(1.,.89,.69)*(pow(shine,112.)*.89+pow(shine,14.)*.26)*sun*(.026+metal*.78);
 if(P.y<.68&&max(abs(P.x),abs(P.z))<91.){
  float ao=texture2D(groundAO,P.xz/188.+.5).r;
  base*=mix(.24+.76*ao,1.,smoothstep(.014,.68,P.y));
 }
 base*=1.-.24*(1.-smoothstep(.0,.29,P.y))*(1.-max(n.y,0.));
 base=mix(vec3(dot(base,vec3(.23,.66,.11))),base,.87);
 base=(base-.44)*1.085+.441;
 float mist=1.-exp(-max(depth-.82*distanceToFocus,0.)*.0087);
 float horizon=smoothstep(85.,355.,depth-distanceToFocus);
 float outside=max(abs(P.x)-85.,abs(P.z)-51.);
 float farRange=smoothstep(9.,64.,outside);
 if(mat==12.&&outside>0.){
  vec3 foot=mix(vec3(.22,.30,.22),vec3(.36,.419,.425),smoothstep(-1.,10.,P.y));
  float grainRock=texture2D(stoneNoise,P.xz*.052+P.y*.021).b;
  vec3 highland=foot*(.50+.36*grainRock+.41*nl*sun+.24*albedo);
  highland=mix(highland,base,smoothstep(9.,28.,P.y));
  base=mix(base,highland,smoothstep(.0,3.,outside));
 }
 base=mix(base,vec3(.70,.787,.814),clamp(mist*.62+horizon*.53+.45*farRange,0.,.96));
 if(sight.g<1.){
  vec3 memory=mix(vec3(dot(base,vec3(.23,.66,.11))),base,.28);
  memory=memory*vec3(.34,.397,.435)+vec3(.008,.025,.039);
  base=mix(fog,mix(memory,base,sight.g),sight.r);
 }
 base += (grain(gl_FragCoord.xy)-.5)*.017;
 gl_FragColor=vec4(base,1.);
}`;
// Reuse the exact imported structure positions in the actors' depth buffer.
// The colour layer stays cached when only people and mounts move.
function fordActorDepth(gl){
 const prog=gl.createProgram();
 for(const [type,code] of [[gl.VERTEX_SHADER,`
   precision highp float;
   attribute vec3 pos;
   uniform vec3 eye,right,up,fwd;
   uniform vec2 lens;
   void main(){
    vec3 d=pos-eye;
    float w=dot(d,fwd);
    gl_Position=vec4(dot(d,right)*lens.x,dot(d,up)*lens.y,1.0004*w-.091,w);
   }`],[gl.FRAGMENT_SHADER,'precision mediump float;void main(){gl_FragColor=vec4(0.);}']]){
    const shader=gl.createShader(type);gl.shaderSource(shader,code);gl.compileShader(shader);
    if(!gl.getShaderParameter(shader,gl.COMPILE_STATUS))throw Error(gl.getShaderInfoLog(shader));
    gl.attachShader(prog,shader);
 }
 gl.linkProgram(prog);if(!gl.getProgramParameter(prog,gl.LINK_STATUS))throw Error(gl.getProgramInfoLog(prog));
 const buffer=gl.createBuffer(),pos=gl.getAttribLocation(prog,'pos'),u={};
 for(const key of ['eye','right','up','fwd','lens'])u[key]=gl.getUniformLocation(prog,key);
 let spans=[];
 function prepare(data){
   const count=data.people.reduce((n,p)=>n+p.end-p.start,0);
   const xy=new Float32Array(count*3);
   let write=0;
   spans=data.people.map(p=>{
     const start=write/3;
     for(let i=p.start*9;i<p.end*9;i+=9){
       xy[write++]=data[i];xy[write++]=data[i+1];xy[write++]=data[i+2];
     }
     return {source:p,start,end:write/3};
   });
   gl.bindBuffer(gl.ARRAY_BUFFER,buffer);gl.bufferData(gl.ARRAY_BUFFER,xy,gl.STATIC_DRAW);
 }
 function draw(c,hidden){
   if(!spans.length)return;
   gl.useProgram(prog);gl.bindBuffer(gl.ARRAY_BUFFER,buffer);
   gl.enableVertexAttribArray(pos);gl.vertexAttribPointer(pos,3,gl.FLOAT,false,12,0);
   gl.uniform3fv(u.eye,c.eye);gl.uniform3fv(u.right,c.right);gl.uniform3fv(u.up,c.up);gl.uniform3fv(u.fwd,c.forward);
   gl.uniform2f(u.lens,2*c.focal/c.aspect,2*c.focal);
   gl.enable(gl.DEPTH_TEST);gl.depthMask(true);gl.colorMask(false,false,false,false);
   try{
    let start=-1,end=0;
    for(const item of spans){
     const p=item.source,x=p.x-c.eye[0],z=p.z-c.eye[2];
     const depth=x*c.forward[0]+z*c.forward[2]-c.eye[1]*c.forward[1];
     const visible=depth>-p.radius&&Math.abs(x*c.right[0]+z*c.right[2])<depth*c.aspect/(2*c.focal)+p.radius*2&&!hidden.includes(p);
     if(visible){
       if(start<0)start=item.start;
       end=item.end;
     }else if(start>=0){gl.drawArrays(gl.TRIANGLES,start,end-start);start=-1}
    }
    if(start>=0)gl.drawArrays(gl.TRIANGLES,start,end-start);
   }finally{gl.colorMask(true,true,true,true);gl.disableVertexAttribArray(pos)}
 }
 return {prepare,draw};
}
function hardwareRenderer(canvas,gl,build=geometry,depth=null){
 function shader(type,src){
  const s=gl.createShader(type);gl.shaderSource(s,src);gl.compileShader(s);
  if(!gl.getShaderParameter(s,gl.COMPILE_STATUS))throw new Error(gl.getShaderInfoLog(s));return s
 }
 const prog=gl.createProgram();
 const detailed=gl.getParameter(gl.MAX_TEXTURE_IMAGE_UNITS)>=9&&!!gl.getExtension('OES_standard_derivatives');
 const prefix=detailed?'#extension GL_OES_standard_derivatives : enable\n#define FORD_DETAIL 1\n':'';
 gl.attachShader(prog,shader(gl.VERTEX_SHADER,vertexShader));gl.attachShader(prog,shader(gl.FRAGMENT_SHADER,prefix+fragmentShader));gl.linkProgram(prog);
 if(!gl.getProgramParameter(prog,gl.LINK_STATUS))throw new Error(gl.getProgramInfoLog(prog));
 gl.useProgram(prog);gl.enable(gl.DEPTH_TEST);
 gl.clearColor(.775,.85,.88,1);
 const slots=['pos','nrm','tint'].map(k=>gl.getAttribLocation(prog,k));
 const uniforms={};
 for(const key of ['eye','right','up','fwd','camera','distanceToFocus','wideShadow','nearShadow','stoneNoise','groundAO','shade','landscape','soilMask','facade','landscapeReady','fogEnabled'])uniforms[key]=gl.getUniformLocation(prog,key);
 function pattern(img,n,slot,format,name){
  gl.activeTexture(gl.TEXTURE0+slot);
  const tex=gl.createTexture();gl.bindTexture(gl.TEXTURE_2D,tex);
  gl.texImage2D(gl.TEXTURE_2D,0,format,n,n,0,format,gl.UNSIGNED_BYTE,img);
  gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR_MIPMAP_LINEAR);
  gl.generateMipmap(gl.TEXTURE_2D);gl.uniform1i(uniforms[name],slot);gl.activeTexture(gl.TEXTURE0);return tex
 }
 pattern(surfaceNoise(),512,2,gl.RGBA,'stoneNoise');
 // Lazily decode only the facades present in this encounter. Scene frames
 // are cached, so the revision invalidates just the background on completion.
 let revision=0;
 const skins=new Map(),tables=typeof fordEastTextures==='function'?fordEastTextures():{};
 const facadeFallback=pattern(new Uint8Array([133,117,96,255]),1,6,gl.RGBA,'facade');
 if(detailed){
   uniforms.normals=gl.getUniformLocation(prog,'normals');
   uniforms.properties=gl.getUniformLocation(prog,'properties');
   pattern(new Uint8Array([128,128,255,255]),1,7,gl.RGBA,'normals');
   pattern(new Uint8Array([255,207,0,255]),1,8,gl.RGBA,'properties');
 }
 const land=pattern(new Uint8Array([128,140,76,255]),1,4,gl.RGBA,'landscape');
 gl.uniform1i(uniforms.soilMask,5);
 const field=gl.createTexture();
 // Reserve the lower half of the same texture for vision. This works with
 // seven samplers on WebGL 1, or nine with the existing facade normals.
 gl.activeTexture(gl.TEXTURE0+5);gl.bindTexture(gl.TEXTURE_2D,field);
 gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA,128,128,0,gl.RGBA,gl.UNSIGNED_BYTE,null);
 gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR);
 gl.activeTexture(gl.TEXTURE0);
 const fogPixels=new Uint8Array(85*51*4);
 let vision=null;
 function setFog(fog){
   if(fog==null){
     if(!vision)return false;
     vision=null;return true;
   }
   if(!(fog instanceof Uint8Array)||fog.length!==85*51)throw Error('视野尺寸不符');
   // Keep an independent snapshot. The caller may update the very same
   // Uint8Array in place on the next simulation step.
   let first=0;
   if(vision){
     while(first<fog.length&&vision[first]===fog[first])first++;
     if(first===fog.length)return false;
   }else vision=new Uint8Array(fog.length);
   vision.set(fog);
   for(let i=first;i<fog.length;i++){
     const f=fog[i],p=4*i;
     fogPixels[p]=f>0?255:0;fogPixels[p+1]=f===2?255:0;
   }
   // Bake a soft boundary into the spare channels. The shader still gates
   // unexplored cells using R, so this filter cannot expose hidden terrain.
   for(let i=0;i<fog.length;i++){
     const p=i*4,x=i%85;
     const l=x?p-4:p,r=x<84?p+4:p,t=i>=85?p-340:p,b=i<4250?p+340:p;
     for(let k=0;k<2;k++)fogPixels[p+k+2]=Math.round(.2*(
       fogPixels[p+k]+fogPixels[l+k]+fogPixels[r+k]+fogPixels[t+k]+fogPixels[b+k]));
   }
   gl.activeTexture(gl.TEXTURE0+5);gl.bindTexture(gl.TEXTURE_2D,field);
   gl.texSubImage2D(gl.TEXTURE_2D,0,0,64,85,51,gl.RGBA,gl.UNSIGNED_BYTE,fogPixels);
   gl.activeTexture(gl.TEXTURE0);
   return true;
 }
 function uploadArt(src,tex,slot,isTerrain=false,limit=1024){
  const image=new Image();
  image.onload=()=>{
   const tile=document.createElement('canvas');
   tile.width=tile.height=limit;
   const painter=tile.getContext('2d');
   painter.imageSmoothingQuality='high';
   painter.drawImage(image,0,0,limit,limit);
   gl.activeTexture(gl.TEXTURE0+slot);gl.bindTexture(gl.TEXTURE_2D,tex);
   gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA,gl.RGBA,gl.UNSIGNED_BYTE,tile);
   gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR_MIPMAP_LINEAR);
   gl.generateMipmap(gl.TEXTURE_2D);gl.activeTexture(gl.TEXTURE0);
   if(isTerrain)gl.uniform1f(uniforms.landscapeReady,1);
   tile.width=tile.height=1;
   revision++;
  };
  image.onerror=()=>console.warn('Surface image unavailable: using fallback colour');
  image.src=src;
 }
 if(typeof FordSurfaceAtlas==='string')uploadArt(FordSurfaceAtlas,land,4,true);
 function prepareMaterials(data){
   gl.activeTexture(gl.TEXTURE0+5);gl.bindTexture(gl.TEXTURE_2D,field);
   gl.texSubImage2D(gl.TEXTURE_2D,0,0,0,128,64,gl.RGBA,gl.UNSIGNED_BYTE,data.surface||new Uint8Array(128*64*4));
   gl.activeTexture(gl.TEXTURE0);
   const ranges=[];
   for(const {key,start,end,uv} of data.uvRuns||[]){
    if(!skins.has(key)){
     const src=tables[key];
     if(!src)throw Error('Missing diffuse map '+key);
     const tex=pattern(new Uint8Array([133,117,96,255]),1,6,gl.RGBA,'facade');
     const item={tex};
     skins.set(key,item);uploadArt(src,tex,6);
     if(detailed){
       item.normal=pattern(new Uint8Array([128,128,255,255]),1,7,gl.RGBA,'normals');
       item.orm=pattern(new Uint8Array([255,207,0,255]),1,8,gl.RGBA,'properties');
       const normal=tables[key+':normal'],orm=tables[key+':orm'];
       if(normal)uploadArt(normal,item.normal,7);
       if(orm)uploadArt(orm,item.orm,8,false,512);
     }
    }
    if(uv)for(let vertex=start,i=0;vertex<end;vertex++){
      const j=9*vertex+6;
      data[j]=24;data[j+1]=uv[i++];data[j+2]=uv[i++];
    }
    ranges.push({start,end,texture:skins.get(key)});
   }
   return ranges;
 }
 function upload(depth,n){
  gl.activeTexture(gl.TEXTURE0);
  const packed=new Uint8Array(n*n*4);
  for(let i=0;i<depth.length;i++){const h=clamp(Math.round((depth[i]+32)*512),0,65535);packed[4*i]=h>>8;packed[4*i+1]=h&255;packed[4*i+3]=255}
  const tex=gl.createTexture();gl.bindTexture(gl.TEXTURE_2D,tex);
  for(const key of [gl.TEXTURE_MIN_FILTER,gl.TEXTURE_MAG_FILTER])gl.texParameteri(gl.TEXTURE_2D,key,gl.NEAREST);
  for(const key of [gl.TEXTURE_WRAP_S,gl.TEXTURE_WRAP_T])gl.texParameteri(gl.TEXTURE_2D,key,gl.CLAMP_TO_EDGE);
  gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA,n,n,0,gl.RGBA,gl.UNSIGNED_BYTE,packed);return tex
 }
 const levels=[];let baked=null,east=false;
 function setStyle(value){
  if(value===east)return;
  east=value;
  for(const item of levels)if(item){
   gl.deleteBuffer(item.buffer);gl.deleteTexture(item.wide);gl.deleteTexture(item.near)
  }
  levels.length=0;
  if(baked)gl.deleteTexture(baked);
  baked=null;
 }
 function prepare(d){
  if(levels[d])return levels[d];
  const data=build(d,east),buffer=gl.createBuffer(),ranges=prepareMaterials(data);
  depth?.prepare(data);
  if(!baked||d===2){
   if(baked)gl.deleteTexture(baked);
   baked=pattern(groundShade(data,1024,188),1024,3,gl.LUMINANCE,'groundAO')
  }
  gl.bindBuffer(gl.ARRAY_BUFFER,buffer);gl.bufferData(gl.ARRAY_BUFFER,data,gl.STATIC_DRAW);
  const W=d===0?220:100,wide=d===0?1024:1536,close=d===2?1024:512,R=d===2?16:32;
  return levels[d]={buffer,ranges,people:data.people,count:data.length/9,wide:upload(sunMap(data,wide,W),wide),near:upload(sunMap(data,close,R),close),shade:[1/wide,W,1/close,R]}
 }
 let hidden=[];
 function draw(c,d){
  const m=prepare(d),U=uniforms;
  gl.viewport(0,0,canvas.width,canvas.height);gl.clear(gl.COLOR_BUFFER_BIT|gl.DEPTH_BUFFER_BIT);
  gl.bindBuffer(gl.ARRAY_BUFFER,m.buffer);
  slots.forEach((a,i)=>{gl.enableVertexAttribArray(a);gl.vertexAttribPointer(a,3,gl.FLOAT,false,36,12*i)});
  gl.activeTexture(gl.TEXTURE0);gl.bindTexture(gl.TEXTURE_2D,m.wide);gl.uniform1i(U.wideShadow,0);
  gl.activeTexture(gl.TEXTURE1);gl.bindTexture(gl.TEXTURE_2D,m.near);gl.uniform1i(U.nearShadow,1);
  gl.uniform4fv(U.shade,m.shade);gl.uniform3fv(U.eye,c.eye);gl.uniform3fv(U.right,c.right);gl.uniform3fv(U.up,c.up);gl.uniform3fv(U.fwd,c.forward);
  const near=Math.max(.055,c.dist*.014),far=850;
  gl.uniform4f(U.camera,c.focal*2/c.aspect,c.focal*2,(far+near)/(far-near),-2*near*far/(far-near));
  gl.uniform1f(U.distanceToFocus,c.dist);
  gl.uniform1f(U.fogEnabled,vision?1:0);
  // Split the visible intervals at texture boundaries. Never draw across a
  // hidden tree or structure even if its neighbours use the same texture.
  gl.activeTexture(gl.TEXTURE0+6);gl.bindTexture(gl.TEXTURE_2D,facadeFallback);
  function span(start,end){
   for(const r of m.ranges){
    if(r.end<=start)continue;
    if(r.start>=end)break;
    if(start<r.start)gl.drawArrays(gl.TRIANGLES,start,r.start-start);
    const a=Math.max(start,r.start),b=Math.min(end,r.end);
    if(detailed){
      gl.activeTexture(gl.TEXTURE0+7);gl.bindTexture(gl.TEXTURE_2D,r.texture.normal);
      gl.activeTexture(gl.TEXTURE0+8);gl.bindTexture(gl.TEXTURE_2D,r.texture.orm);
      gl.activeTexture(gl.TEXTURE0+6);
    }
    gl.bindTexture(gl.TEXTURE_2D,r.texture.tex);
    gl.drawArrays(gl.TRIANGLES,a,b-a);
    start=b;
    if(start===end)return;
   }
   if(start<end)gl.drawArrays(gl.TRIANGLES,start,end-start);
  }
  let start=0;
  hidden=obstructing(m.people,c);
  for(const p of hidden){
   if(p.start>start)span(start,p.start);
   start=p.end
  }
  if(start<m.count)span(start,m.count);
  gl.activeTexture(gl.TEXTURE0);
 }
 return {prepare,draw,setStyle,setFog,drawDepth:depth?c=>depth.draw(c,hidden):null,get revision(){return revision}}
}
