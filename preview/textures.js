// Periodic height field. The red and green channels carry tangent-space slopes.
function surfaceNoise(){
 const N=512,count=N*N,field=new Float32Array(count),tex=new Uint8Array(count*4);
 let rnd=1204;
 function sample(){rnd=Math.imul(1664525,rnd)+1013904223|0;return rnd/4294967296}
 for(let freq=4;freq<=512;freq*=2){
  const tile=Float32Array.from({length:freq*freq},sample),amp=1.04*Math.pow(freq/4,-.52),f=freq/N;
  for(let j=0;j<N;j++){
   const iy=Math.floor(j*f),i=iy*freq,k=(iy+1)%freq*freq;
   let v=j*f-iy;v=v*v*(3-2*v);
   for(let x=0;x<N;x++){
    const s=Math.floor(x*f),r=(s+1)%freq;
    let u=x*f-s;u=u*u*(3-2*u);
    field[j*N+x]+=((tile[i+s]*(1-u)+tile[i+r]*u)*(1-v)+(tile[k+s]*(1-u)+tile[k+r]*u)*v)*amp;
   }
  }
 }
 for(let j=0;j<N;j++)for(let x=0;x<N;x++){
  const o=j*N+x;
  tex[o*4]=clamp(127+(field[o]-field[j*N+(x+1)%N])*1750,0,255);
  tex[o*4+1]=clamp(127+(field[o]-field[(o+N)%count])*1750,0,255);
  tex[o*4+2]=clamp(127+field[o]*178,0,255);
  tex[o*4+3]=127+sample()*250
 }
 return tex
}
// Integrate horizon angles along eight rays for contact shadows across the square.
function groundShade(data,size,width){
 const h=sunMap(data,size,width,0,0),pixels=new Uint8Array(size*size);
 const metre=width/size,steps=[1,3,8,21,52];
 for(let z=0;z<size;z++)for(let x=0;x<size;x++){
  const ii=z*size+x;
  let total=0;
  for(let j=-1;j<=1;j++)for(let i=-1;i<=1;i++){
   if(!j&&!i)continue;
   let slope=0;
   for(const step of steps){
    const xx=x+step*i,zz=z+step*j;
    if(xx<0||xx>=size||zz<0||zz>=size)break;
    slope=Math.max(slope,(h[zz*size+xx]-.035)/(step*metre)*(.94-.012*step))
   }
   total+=slope/(1+slope)
  }
  pixels[ii]=clamp(255-total*30,0,255)
 }
 return pixels
}
// A texel per playable cell, padded to a power of two. Red controls dirt,
// green the forest floor, blue exposed stone, alpha the river/shallows.
// Reading the same map used by pathfinding keeps the crossings in sync.
function fordSurfaceWeights(t,dry){
 const pixels=new Uint8Array(128*64*4);
 for(let y=0;y<=50;y++)for(let x=0;x<=84;x++){
   const i=(128*y+x)*4,ground=FordMap.terrain(x,y,t);
   pixels[i]=ground==='road'||ground==='bridge'?255:ground==='mud'?182:ground==='ford'?191:dry?96:0;
   pixels[i+1]=ground==='forest'?232:ground==='mud'?90:0;
   pixels[i+2]=ground==='cliff'?255:ground==='slope'?(dry?160:51):0;
   pixels[i+3]=ground==='water'?255:ground==='ford'?102:0;
 }
 return pixels;
}
