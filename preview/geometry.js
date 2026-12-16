// Coordinates are in metres. The camera looks down at the XZ plane.
const TAU=2*Math.PI;
const clamp=(x,a,b)=>Math.max(a,Math.min(b,x));
function cross(a,b){return [a[1]*b[2]-b[1]*a[2],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0]]}
function unit(a){const d=Math.hypot(...a)||1;return a.map(x=>x/d)}
function sub(a,b){return [a[0]-b[0],a[1]-b[1],a[2]-b[2]]}
function diffuse(c,scale){
 const hex=Number.parseInt(c.slice(1),16);
 return '#'+[16,8,0].map(n=>Math.min(255,Math.round((hex>>n&255)*scale)).toString(16).padStart(2,'0')).join('')
}
function modelBuilder(capacity=150000){
 let buf=new Float32Array(27*capacity),count=0,origin=[0,0,0],co=1,si=0,mat=0;
 function material(id){mat=id*2}
 const colors=new Map();
 function transform([x,y,z]){return [origin[0]+co*x+si*z,origin[1]+y,origin[2]+co*z-si*x]}
 function vert(p,n,c){
  buf[count++]=p[0];buf[count++]=p[1];buf[count++]=p[2];
  buf[count++]=n[0];buf[count++]=n[1];buf[count++]=n[2];
  buf[count++]=c[0]+mat;buf[count++]=c[1];buf[count++]=c[2];
 }
 function tri(p,q,r,col){
  const a=transform(p),b=transform(q),c=transform(r);
  let norm=cross(sub(b,a),sub(c,a));
  const len=Math.hypot(...norm);if(len<1e-10)return;
  norm[0]/=len;norm[1]/=len;norm[2]/=len;
  emit(a,b,c,norm,norm,norm,col)
 }
 function rotate(n){return [co*n[0]+si*n[2],n[1],co*n[2]-si*n[0]]}
 function smoothTri(a,b,c,na,nb,nc,col){
  emit(transform(a),transform(b),transform(c),rotate(na),rotate(nb),rotate(nc),col)
 }
 function emit(a,b,c,na,nb,nc,col){
  let rgb=colors.get(col);
  if(!rgb){
   const n=parseInt(col.replace('#',''),16);
   rgb=[(n>>16&255)/255,(n>>8&255)/255,(n&255)/255];colors.set(col,rgb)
  }
  if(count+27>buf.length){let other=new Float32Array(buf.length*2);other.set(buf);buf=other}
  vert(a,na,rgb);vert(b,nb,rgb);vert(c,nc,rgb)
 }
 function quad(a,b,c,d,col){tri(a,b,c,col);tri(a,c,d,col)}
 function group(x,y,z,yaw,draw){
  const old=origin,C=co,S=si;
  origin=transform([x,y,z]);const u=Math.cos(yaw),v=Math.sin(yaw);co=C*u-S*v;si=C*v+S*u;
  draw();origin=old;co=C;si=S
 }
 function box(x,y,z,w,h,d,color,yaw=0){
  const c=Math.cos(yaw),s=Math.sin(yaw);
  const corner=(a,b,e)=>[x+.5*(a*w*c+e*d*s),y+b*h*.5,z+.5*(e*d*c-a*w*s)];
  const p=[-1,1].flatMap(b=>[corner(-1,b,-1),corner(1,b,-1),corner(1,b,1),corner(-1,b,1)]);
  quad(p[0],p[1],p[2],p[3],color);quad(p[4],p[5],p[6],p[7],color);
  for(let i=0;i<4;i++){const j=(i+1)%4;quad(p[i],p[j],p[j+4],p[i+4],color)}
 }
 function tube(a,b,ra,rb,color,n){
  const dir=unit(sub(b,a)),u=unit(cross(dir,Math.abs(dir[1])>.9?[0,0,1]:[0,1,0])),v=cross(dir,u);
  let pa,pb,pn;
  const slope=(ra-rb)/(Math.hypot(...sub(b,a))||1);
  for(let k=0;k<=n;k++){
   const f=TAU*k/n;
   const off=u.map((x,i)=>x*Math.cos(f)+v[i]*Math.sin(f));
   const A=a.map((x,i)=>x+ra*off[i]),B=b.map((x,i)=>x+rb*off[i]);
   const normal=unit(off.map((x,i)=>x+slope*dir[i]));
   if(k){
    if(n<7)quad(pa,pb,B,A,color);
    else{
     if(rb)smoothTri(pa,pb,B,pn,pn,normal,color);
     if(ra)smoothTri(pa,B,A,pn,normal,normal,color)
    }
    if(ra)tri(a,A,pa,color);if(rb)tri(b,pb,B,color)
   }
   pa=A;pb=B;pn=normal
  }
 }
 function cyl(x,y,z,rb,rt,h,c,n=8){tube([x,y-h*.5,z],[x,y+h*.5,z],rb,rt,c,n)}
 function beam(a,b,r,c,n=6){tube(a,b,r,r,c,n)}
 function ball(x,y,z,rx,ry,rz,c,n=8,m=5){
  let prev,ns;
  for(let j=0;j<=m;j++){
   let f=Math.PI*(j/m-.5);
   let ring=Array.from({length:n},(_,i)=>[x+rx*Math.cos(f)*Math.cos(i*TAU/n),y+ry*Math.sin(f),z+rz*Math.cos(f)*Math.sin(i*TAU/n)]);
   const normals=ring.map(p=>unit([(p[0]-x)/(rx*rx||1),(p[1]-y)/(ry*ry||1),(p[2]-z)/(rz*rz||1)]));
   if(prev)for(let i=0;i<n;i++){
    let k=(i+1)%n;
    if(j>1)smoothTri(prev[i],prev[k],ring[k],ns[i],ns[k],normals[k],c);
    if(j<m)smoothTri(prev[i],ring[k],ring[i],ns[i],normals[k],normals[i],c)
   }
   prev=ring;ns=normals
  }
 }
 const people=[];
 function person(x,z,yaw,draw){
  const start=count/9;group(x,0,z,yaw,draw);
  people.push({x,z,start,end:count/9})
 }
 function finish(){const data=buf.subarray(0,count);data.people=people;return data}
 return {box,cyl,tri,smoothTri,quad,beam,ball,group,material,person,finish}
}
function buildPlaza(g,level,east){
 let seed=21618;
 function rand(){seed=1664525*seed+1013904223>>>0;return seed/4294967296}
 function ground(x1,z1,x2,z2,h,c){
  if(Math.abs(x1-x2)>2.5){
   const u=(x1+x2)/2;ground(x1,z1,u,z2,h,c);ground(u,z1,x2,z2,h,c);return
  }
  if(Math.abs(z1-z2)>2.5){
   const u=(z1+z2)/2;ground(x1,z1,x2,u,h,c);ground(x1,u,x2,z2,h,c);return
  }
  g.quad([x1,h,z1],[x2,h,z1],[x2,h,z2],[x1,h,z2],c)
 }
 g.material(1);
 ground(-27,-29,27,20,-.014,'#778350');
 ground(-26,-28,26,16,-.009,'#9f886a');
 for(const side of [-1,1]){
  ground(6.4*side,-13.65,26*side,-11.95,-.006,'#dac39e');
  ground(16.6*side,-12.1,18.4*side,16,-.005,'#dbc5a3');
  ground(6.4*side,13.7,26*side,15.4,-.004,'#d9c39f');
 }
 ground(-6.4,-25,6.4,16,-.008,'#564e43');
 ground(-2.7,16,2.7,20,-.008,'#544f43');
 for(let j=-100;j<80;j++){
  const z=j*.25,road=z<16?6.35:2.69;
  if(!level){ground(-road,z,road,z+.25,.002,j%2?'#ab9f8c':'#a99e8e');continue}
  let x=-road;
  while(x<road-.02){
   const width=Math.min(road-x,.29+rand()*.32),h=rand()*.004;
   const stones=east?['#8f9291','#8b8a85','#938e89','#a2a09e','#92938e']:['#aca497','#b2ac9e','#aa9c8d','#b3a493','#a69d8d'];
   const c=diffuse(stones[Math.floor(5*rand())],.91+.176*rand());
   if(level===2&&Math.abs(z)<10&&width>.065){
    const l=x+.004,r=x+width-.004,f=z+.004,b=z+.246;
    const pts=[[l+.018,f],[r-.021,f],[r,f+.018],[r,b-.02],[r-.014,b],[l+.018,b],[l,b-.021],[l,f+.021]];
    const bottom=pts.map(([u,v])=>[u+(rand()-.5)*.008,-.007,v+(rand()-.5)*.008]);
    const top=bottom.map(([u,y,v])=>[u+((r+l)*.5-u)*.058,h,v+(z+.125-v)*.075]);
    const rim=diffuse(c,.85);
    for(let k=0;k<8;k++){
     const m=(k+1)%8;
     g.tri(top[k],top[m],[(r+l)*.5,h,z+.125],c);
     g.quad(bottom[k],bottom[m],top[m],top[k],rim);
    }
   }else ground(x+.004,z+.004,x+width-.004,z+.246,h,c);
   x+=width
  }
 }
 for(const a of [-1,1]){
  for(let j=-25;j<16;j++)g.box(a*6.39,.009,j+.5,.17,.058,.988,j%2?'#e6cc9c':'#bba483');
  for(let j=-24;j<16;j++)ground(a*4.48,j,a*4.68,j+.99,.005,east?'#4d5050':j%2?'#95684b':'#936044');
 }
 if(level&&!east){
  // A compass rose inlaid in the public square.
  for(let j=0;j<64;j++){
   const p=(i,r)=>[Math.cos(i*TAU/64)*r,.007,Math.sin(i*TAU/64)*r-.5];
   g.quad(p(j,4.02),p(j+1,4.02),p(j+1,4.24),p(j,4.24),j%2?'#a07753':'#8f674c');
   if(j%4===0){
    g.tri(p(j-1,3.96),p(j+1,3.96),p(j,j%8?3.70:3.36),'#b28a60')
   }
  }
 }
 function planter(x,z){
  g.cyl(x,.22,z,.32,.443,.46,'#86543c',14);
  g.cyl(x,.47,z,.47,.47,.07,'#a4694c',14);
  g.cyl(x,.51,z,.43,.43,.02,'#312618',14);
  if(!level)return;
  for(let j=0;j<94;j++){
   const a=j*2.4,r=.16+rand()*.42,h=.71+rand()*.31-r*.37;
   const X=x+Math.cos(a)*r,Z=z+Math.sin(a)*r;
   const w=.028+rand()*.08,dx=Math.sin(a)*w,dz=-Math.cos(a)*w;
   const p=[x+.85*(X-x),h,z+.85*(Z-z)],q=[X,h-.065,Z];
   g.quad([x,.49,z],[p[0]-dx,h,p[2]-dz],q,[p[0]+dx,h,p[2]+dz],['#617742','#48552a','#829449'][j%3]);
   if(j%4===0)g.ball(p[0],h+.016,p[2],.041,.034,.036,j%3?'#bb3929':'#e4b654',5,3)
  }
 }
 function lantern(x,z){
  g.material(0);
  g.cyl(x,.22,z,.33,.28,.46,'#998977',8);
  if(east){
   g.material(2);
   g.cyl(x,2.01,z,.108,.086,3.37,'#682f21',12);
   g.box(x,3.66,z,1.66,.106,.147,'#523126');
   for(const d of [-1,1]){
    const X=x+d*.57;
    g.beam([x,3.10,z],[x+d*.45,3.66,z],.055,'#653426');
    g.beam([X,3.42,z],[X,3.66,z],.017,'#635843');
    g.material(4);
    g.ball(X,3.05,z,.263,.373,.263,'#b32c16',14,10);
    for(const t of [-1,1])g.cyl(X,3.05+t*.33,z,.143,.143,.072,'#8f602f',12);
    g.cyl(X,2.536,z,.036,.016,.29,'#df9734',7);
    if(level)for(let j=-3;j<=3;j++){
     const r=.265*Math.sqrt(1-Math.pow(.08*j/.373,2));
     g.cyl(X,3.05+j*.08,z,r,r,.012,'#74291d',14);
    }
   }
   g.material(0);return
  }
  g.cyl(x,1.86,z,.135,.093,3.02,'#3a3934',8);
  g.cyl(x,3.41,z,.22,.33,.15,'#c28b41',6);
  g.cyl(x,3.79,z,.25,.31,.62,'#ffda82',6);
  g.cyl(x,4.25,z,.44,.047,.37,'#2c4967',6);
  if(level){
   g.ball(x,4.48,z,.09,.145,.09,'#f6be5e',6,4);
   for(const y of [.57,.74,2.94,3.13,4.09])g.cyl(x,y,z,.165,.165,.072,'#c99448',8);
   for(let k=0;k<6;k++){
    const a=k*TAU/6;
    g.beam([x+.25*Math.cos(a),3.46,z+.25*Math.sin(a)],[x+.31*Math.cos(a),4.11,z+.31*Math.sin(a)],.026,'#4b4031',4)
   }
  }
 }
 for(const a of [-1,1]){
  for(const z of [-11.1,4.65,13.25]){
   lantern(a*6.63,z);planter(a*6.94,z-.92);
  }
  for(const z of [-3.9,4.5,12.5]){
   const x=a*17.59;
   buildTree(g,x,0,z,6.3+rand()*1.7,level,Math.floor(rand()*500000))
  }
  planter(a*7.11,-3.85);
  for(let j=0;j<260;j++){
   const x=a*(3+rand()*23.8),z=16.15+rand()*3.64;
   const r=.035+rand()*.16;
   g.tri([x,-.01,z],[x+r,-.01,z],[x+r,.1+rand()*.25,z+.06],rand()>.5?'#739448':'#acba61')
  }
  for(let j=0;j<8;j++){
   const x=a*(7+j*2.55),z=17.6+rand();
   buildTree(g,x,0,z,3.1+rand()*2.8,Math.min(level,1),Math.floor(rand()*500000))
  }
 }
}
function geometry(level,east=false){
 const g=modelBuilder([178000,248000,470000][level]);
 for(const part of [buildValley,buildPlaza,east?buildEast:buildTown,buildGuards]){g.material(0);part(g,level,east)}
 return g.finish()
}
