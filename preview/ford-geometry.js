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
function modelBuilder(capacity=150000,packed=false){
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
 const ranges=[];
 function scenery(x,y,z,height,radius,draw){
   const start=count/9;
   draw();
   if(count/9>start)ranges.push({x,z,top:y+height,radius,start,end:count/9});
 }
 // Keep original diffuse colours for the CPU path, with a compact list of
 // spans where the hardware renderer replaces those colours with mesh UVs.
 const uvRuns=[];
 function uvTri(a,b,c,ua,ub,uc,col,key,na,nb,nc){
   const start=count/9;
   if(na&&nb&&nc)smoothTri(a,b,c,na,nb,nc,col);
   else tri(a,b,c,col);
   if(count/9===start)return;
   let run=uvRuns[uvRuns.length-1];
   if(!run||run.key!==key||run.end!==start){
     run={start,end:start,key,uv:packed?null:[]};uvRuns.push(run);
   }
   if(packed){
     // In hardware mode the vertex colour triplet is the material ID and UV.
     // Avoid a second map-sized array of boxed JS numbers on mobile.
     buf[count-21]=24;buf[count-20]=ua[0];buf[count-19]=ua[1];
     buf[count-12]=24;buf[count-11]=ub[0];buf[count-10]=ub[1];
     buf[count-3]=24;buf[count-2]=uc[0];buf[count-1]=uc[1];
   }else run.uv.push(ua[0],ua[1],ub[0],ub[1],uc[0],uc[1]);
   run.end+=3;
 }
 function finish(){const data=buf.subarray(0,count);data.people=ranges;data.uvRuns=uvRuns;return data}
 return {tri,smoothTri,quad,group,material,scenery,finish,uvTri}
}
