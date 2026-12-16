// Keep the central plain level for formations, with a continuous distant
// valley, orchards, bridge and the two cities outside the movement bounds.
function frontierModel(level){
 const landscape=modelBuilder(130000);
 buildValley(landscape,2);
 const outer=landscape.finish();
 for(let i=0;i<outer.length;i+=9){
  outer[i]*=-1.7;outer[i+1]*=1.35;outer[i+2]*=-1.62;
  outer[i+3]*=-.794;outer[i+5]*=-.833
 }
 const g=modelBuilder(85000);
 const {sin,cos,abs,max,min,floor}=Math;
 let seed=1705;
 const r=()=>((seed=Math.imul(seed,1664525)+1013904223>>>0)/4294967296);
 const pick=a=>a[floor(r()*a.length)];
 const path=x=>sin(x*.147)*1.29-.24+x*.047;
 const hill=(x,z)=>.36*sin(.69*x+.25*z)+.31*cos(.37*z-.26*x)+.5*cos(.34*x-.7*z)+.23*sin(1.65*z+x);
 const tracks=(x,z)=>min(abs(z-path(x))*.82,abs(x+6*sin(z*.14)+.08*z)*1.42,abs(abs(x)-24+z*.26+cos(z*.36))*1.4);
 const tint=(a,b,k)=>'#'+a.map((v,i)=>clamp(Math.round(v+clamp(k,0,1)*(b[i]-v)),0,255).toString(16).padStart(2,'0')).join('');
 const paint=(x,z)=>{
  const h=hill(x,z),a=tracks(x,z)+.7*h+.39*cos(2.4*x+z);
  const dry=.53+.24*cos(.39*x+.13*z)+.26*sin(.411*z)+.137*h;
  const grass=[99+41*dry,108+19*dry,61+13*dry];
  return diffuse(tint([155+h*14,130+h*12,96+h*10],grass,(a-1.83)*.58),.956+.094*r())
 };
 const nx=level?108:68,nz=level?91:57;
 let last;
 g.material(8);
 for(let j=0;j<=nz;j++){
  const row=[];
  for(let i=0;i<=nx;i++){
   const x=-46+92*i/nx,z=-32.44+79.5*j/nz;
   const u=x+(i&&i<nx?(r()-.5)*.74:0),w=z+(j&&j<nz?(r()-.5)*.74:0);
   row.push([u,-.029+.013*sin(u*.81+w*.38)+.005*r(),w]);
   if(i&&j)g.quad(last[i-1],row[i-1],row[i],last[i],paint(x-.4,z-.43))
  }
  last=row
 }
 g.material(7);
 // Impressions of old cart tracks wear through the clumps of dry grass.
 for(const dir of [-1,1])for(let k=0;k<3;k++)for(let i=0;i<225;i++){
  const x=i*.4-45,v=(t,d)=>[t,-.004,path(t)+dir*(.82+.14*sin(.52*t))+.09*d+.14*k];
  if(r()>.36)g.quad(v(x,0),v(x,1),v(x+.4,1),v(x+.4,0),pick(['#89724e','#ab8f69','#917c5f','#937859']))
 }
 for(let i=0;i<(level?18000:4600);i++){
  const x=r()*90-45,z=r()*70-32,h=hill(x,z),onRoad=tracks(x,z)<2.9+h*.64;
  if(onRoad){
   const a=.022+r()**4*.16;
   g.tri([x,.002,z],[x+a,.001,z+.54*a],[x-a,.001,z+.2*a],pick(['#856c4d','#735e49','#b4a183','#8b775e']));
   continue
  }
  const tall=(.052+r()*.15)*(.79+.21*h),q=pick(['#747f44','#979457','#626e3a','#89884d','#aaa15f']);
  for(let k=0;k<3;k++){
   const a=x+r()*.19,b=z+r()*.17;
   g.tri([a,-.028,b],[a+.038,-.028,b+.052],[a+(r()-.27)*.21,tall*(.47+r()*.68),b+.1*r()],q)
  }
 }
 buildArena(g,0,true);
 // Worn approaches are visible through the broken outer doors.
 g.material(1);
 for(const s of [-1,1])for(let i=0;i<18;i++)for(let j=0;j<20;j++){
  const z=-8.25+j*.55,h=.016+.006*cos(i*21+j*42);
  const x=(41.72+.67*i+.34*(j%2))*s;
  g.box(x,h-.035,z,.661,.07,.54,diffuse('#8e816f',.91+.073*sin(17*j+2.4*i)))
 }
 // Supply depots are off the road, on either side of the approaches.
 function camp(side,x,z,scale){
  const tarp=side<0?'#862f23':'#2b4564',dyed=side<0?'#ac4731':'#42577a';
  g.group(x,0,z,.18*r()-.09,()=>{
   const at=(i,h,s)=>[scale*s*1.83*sin(i*TAU/10),h*scale,scale*s*1.83*cos(i*TAU/10)];
   g.material(4);
   for(let i=0;i<10;i++){
    const cloth=i%2?'#beb290':'#dbcca4';
    g.quad(at(i,0,1),at(i+1,0,1),at(i+1,1.41,.84),at(i,1.41,.84),i===2?dyed:cloth);
    g.quad(at(i,1.41,.86),at(i+1,1.41,.86),at(i+1,1.61,.91),at(i,1.61,.91),tarp);
    g.tri(at(i,1.61,.91),at(i+1,1.61,.91),[0,2.98*scale,0],i%5?cloth:tarp);
    if(i%2===0)g.beam(at(i,1.59,.92),at(i,0,1.26),.015,'#725635',3)
   }
   g.cyl(0,2.94*scale,0,.044,.026,1.41*scale,'#604433',5);
   g.tri([0,3.64*scale,0],[0,3.13*scale,0],[1.02*scale,3.43*scale,.12],tarp)
  })
 }
 for(const s of [-1,1]){
  for(let j=0;j<7;j++){
   camp(s,s*(10+5.1*j),29.5+r()*2.5,.81+r()*.34);
   camp(s,s*(10+5.1*j),35.6+r()*3,.86+r()*.39)
  }
  for(let j=0;j<6;j++){
   camp(s,s*(13+5.33*j),-29.8+(r()-.5)*.56,.72+r()*.21);
   const x=s*(11.25+j*5.2),z=-28.5;
   g.material(2);g.cyl(x,2,z,.063,.043,4,'#59422b',6);
   g.material(4);
   for(let k=0;k<9;k++){
    const p=(i,h)=>[x+.19*i,3.94-h*1.07-.026*i+.067*sin(i),z+.19*sin(.98*i+.53*h)];
    g.quad(p(k,0),p(k+1,0),p(k+1,1),p(k,1),k===1||k===7?'#dabc79':s<0?'#a33022':'#284b70')
   }
  }
  for(let i=0;i<22;i++){
   const x=s*(5+r()*38),z=i<10?-30.64-r()*1.41:39+7*r();
   buildTree(g,x,-.08,z,3.4+r()*4,level?i<10?2:1:0,101+s*i*39)
  }
  for(let i=0;i<18;i++){
   const x=s*(43.63+r()*1.92),z=8.1+i*1.73;
   buildTree(g,x,-.06,z,3.1+r()*3.6,level?1:0,182-s*i*15)
  }
 }
 const inner=g.finish(),data=new Float32Array(outer.length+inner.length);
 data.set(outer);data.set(inner,outer.length);data.people=[];
 return data
}
