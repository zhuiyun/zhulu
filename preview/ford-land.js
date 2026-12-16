// Original terrain tiles, decimated offline. A two-metre model is placed on
// level cells only. The same triangle is used to pick and plant feet.
function fordLand(s){
 const dry=['ridge','plateau','oasis'].includes(s.map);
 const tiles=new Array(85*51);
 const t=s.tick;
 function eligible(x,y){
   if(x<=0||x>=84||y<=0||y>=50)return false;
   const k=FordMap.terrain(x,y,t);
   if(!['plain','road','forest','mud'].includes(k))return false;
   for(let a=x-1;a<=x+1;a++)for(let b=y-1;b<=y+1;b++)
     if(FordMap.height(a,b,t)!==0||FordMap.terrain(a,b,t)==='bridge')return false;
   return true;
 }
 for(let y=1;y<50;y++)for(let x=1;x<84;x++)if(eligible(x,y)){
   const k=FordMap.terrain(x,y,t);
   tiles[x+85*y]=FordRelief[k==='mud'||k==='road'?'dirt':dry?'sand':'grass'];
 }
 function stamp(g,x,y,color){
   const tile=tiles[x+y*85];
   if(!tile)return false;
   const {verts:v,indices:f}=tile;
   g.group(x*2-84,0,y*2-50,0,()=>{
     for(let i=0;i<f.length;i+=3)g.tri(v[f[i]],v[f[i+1]],v[f[i+2]],color);
   });
   return true;
 }
 function offset(x,y){
   const xi=Math.round(x),yi=Math.round(y);
   if(xi<1||yi<1||xi>83||yi>49)return 0;
   const tile=tiles[xi+85*yi];if(!tile)return 0;
   const {verts:v,indices:f}=tile;
   const X=2*(x-xi),Z=2*(y-yi);
   for(let i=0;i<f.length;i+=3){
     const a=v[f[i]],b=v[f[i+1]],c=v[f[i+2]];
     const bx=b[0]-a[0],bz=b[2]-a[2],cx=c[0]-a[0],cz=c[2]-a[2];
     const det=bx*cz-bz*cx;
     if(Math.abs(det)<1e-10)continue;
     const u=((X-a[0])*cz-(Z-a[2])*cx)/det;
     const w=(bx*(Z-a[2])-bz*(X-a[0]))/det;
     if(u>=-1e-6&&w>=-1e-6&&u+w<=1.000001)
       return a[1]+u*(b[1]-a[1])+w*(c[1]-a[1]);
   }
   return 0;
 }
 return {stamp,offset};
}
// Keep rocks inside the water tile. No shore decoration obstructs the bridge
// approaches or the seasonal ford. Rendering never changes pathfinding.
function fordShore(grove,t,seed){
 for(let y=1;y<50;y++){
   if([7,25,43].some(row=>Math.abs(row-y)<3)||Math.abs(y-35)<=4)continue;
   for(let x=1;x<84;x++){
     if(FordMap.terrain(x,y,t)!=='water')continue;
     const dx=FordMap.terrain(x-1,y,t)!=='water'?-1:FordMap.terrain(x+1,y,t)!=='water'?1:0;
     if(!dx)continue;
     const hash=(Math.imul((x+y*85)^seed,0x9e3779b9)>>>0);
     if(hash%7>2)continue;
     const h=.34+.41*((hash>>8)&255)/255;
     grove['mossy-boulder'].push([x*2-84+dx*.65,-.49-h*.23,y*2-50,h,(hash%113)*.2]);
   }
 }
}
