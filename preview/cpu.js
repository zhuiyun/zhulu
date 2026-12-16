// Triangle rasterizer for embedded browsers without a WebGL context.
function softwareRenderer(canvas,build=geometry,overlay=false){
 const ctx=canvas.getContext('2d',{alpha:overlay}),cache=[];
 let east=false,visibility=null;
 function setFog(next){
   if(!next&&!visibility)return false;
   if(next&&visibility&&next.every((v,i)=>v===visibility[i]))return false;
   visibility=next?next.slice():null;return true;
 }
 function setStyle(value){if(value!==east){cache.length=0;east=value}}
 function prepare(level){
  if(cache[level])return cache[level];
  const data=build(level,east),side=level===0?204:96;
  const map=sunMap(data,1024,side),small=sunMap(data,512,14);
  return cache[level]={data,map,small,side}
 }
 function draw(frame,level,vertices){
  const {data:v,map,small,side}=vertices?{data:vertices}:prepare(level);
  const W=canvas.width,H=canvas.height,img=ctx.createImageData(W,H),out=img.data,depth=new Float32Array(W*H);
  if(!overlay)new Uint32Array(out.buffer).fill(visibility?0xff292019:0xffe1dac6);
  const {right:r,up:u,forward:f,eye:e,dist}=frame,scale=frame.focal*H;
  const xy=new Float64Array(9);
  const hidden=overlay?[]:obstructing(v.people,frame);
  let skip=0;
  outer:for(let k=0;k<v.length;k+=27){
   if(skip<hidden.length&&k===9*hidden[skip].start){k=9*hidden[skip++].end-27;continue}
   for(let j=0;j<9;j+=3){
    const off=k+j*3,x=v[off]-e[0],y=v[off+1]-e[1],z=v[off+2]-e[2];
    const d=x*f[0]+y*f[1]+z*f[2];if(d<.05)continue outer;
    xy[j]=W*.5+scale*(x*r[0]+z*r[2])/d;xy[j+1]=H*.5-scale*(x*u[0]+y*u[1]+z*u[2])/d;xy[j+2]=1/d;
   }
   const ax=xy[0],ay=xy[1],bx=xy[3],by=xy[4],cx=xy[6],cy=xy[7];
   const x0=Math.max(0,Math.floor(Math.min(ax,bx,cx))),x1=Math.min(W-1,Math.ceil(Math.max(ax,bx,cx)));
   const y0=Math.max(0,Math.floor(Math.min(ay,by,cy))),y1=Math.min(H-1,Math.ceil(Math.max(ay,by,cy)));
   if(x1<x0||y1<y0)continue;
   const area=(bx-ax)*(cy-ay)-(by-ay)*(cx-ax);if(Math.abs(area)<.005)continue;
   const sign=((e[0]-v[k])*v[k+3]+(e[1]-v[k+1])*v[k+4]+(e[2]-v[k+2])*v[k+5])>0?1:-1;
   const nx=v[k+3]*sign,ny=v[k+4]*sign,nz=v[k+5]*sign;
   const sun=Math.max(0,(-.62*nx+ny+.54*nz)*.771);
   const A=.47+.109*ny,ix=(cy-ay)/area,iy=(ax-cx)/area,jx=(ay-by)/area,jy=(bx-ax)/area;
   const az=xy[2],bz=xy[5],cz=xy[8];
   for(let y=y0;y<=y1;y++){
    let m=ix*(x0+.5-ax)+iy*(y+.5-ay),n=jx*(x0+.5-ax)+jy*(y+.5-ay);
    for(let x=x0,at=y*W+x;x<=x1;x++,at++,m+=ix,n+=jx){
     if(m<0||n<0||m+n>1)continue;
     const a=az*(1-m-n),b=bz*m,c=cz*n,q=a+b+c;if(q<=depth[at])continue;
     depth[at]=q;
     const d=1/q,h=(v[k+1]*a+v[k+10]*b+v[k+19]*c)*d;
     const sx=(v[k]*a+v[k+9]*b+v[k+18]*c)*d+.62*h;
     const sz=(v[k+2]*a+v[k+11]*b+v[k+20]*c)*d-.54*h;
     const ext=Math.max(Math.abs(sx),Math.abs(sz)),close=ext<6.98;
     const size=close?512:1024,units=close?14:side;
     const loc=Math.floor((sz/units+.5)*size)*size+Math.floor((sx/units+.5)*size);
     const lit=overlay||ext>=units/2||(close?small:map)[loc]-h<units/size*(1.9-sun);
     const light=lit?sun:0,fog=clamp((d-.86*dist)/345,0,.86);
     const at4=4*at,t=(1-fog)*255;
     out[at4]=(v[k+6]%2)*t*(A+.61*light)+200*fog;
     out[at4+1]=v[k+7]*t*(A+.02+.56*light)+217*fog;
     out[at4+2]=v[k+8]*t*(A+.07+.48*light)+219*fog;
     if(visibility){
       const gx=Math.round(42+(sx-.62*h)*.5),gy=Math.round(25+(sz+.54*h)*.5);
       const state=gx<0||gx>84||gy<0||gy>50?0:visibility[gy*85+gx];
       if(state===0){out[at4]=18;out[at4+1]=31;out[at4+2]=36}
       else if(state===1){
         const luma=.09*out[at4]+.15*out[at4+1]+.04*out[at4+2];
         for(let j=0;j<3;j++)out[at4+j]=luma+.15*out[at4+j]+6*j;
       }
     }
     if(overlay)out[at4+3]=255;
    }
   }
  }
  ctx.putImageData(img,0,0)
 }
 return {draw,prepare,setStyle,setFog}
}
