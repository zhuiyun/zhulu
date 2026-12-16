// The trade road between the two gates is level throughout the playable area.
function buildArena(g,level,frontier=false){
  let seed=816;
  const random=()=>((seed=Math.imul(seed,1664525)+1013904223>>>0)/4294967296);
  const {sin,cos,abs,min,max,round}=Math;
  const mix=(a,b,t)=>a.map((v,i)=>v+(b[i]-v)*clamp(t,0,1));
  const hex=v=>'#'+v.map(n=>clamp(round(n),0,255).toString(16).padStart(2,'0')).join('');
  function gate(side){
    const east=side<0,scale=frontier?.89:.54,base=east?-17.2:-15;
    const b=modelBuilder(36000),group=b.group;
    let nested=false;
    // Keep the gate, its skyline and two street-side stalls from each district.
    b.group=(x,y,z,yaw,draw)=>{
      if(nested)return group(x,y,z,yaw,draw);
      if(z>-14){
        if(frontier||x!==-13||z>1)return;
        x=side*18.5;
        z=base+(z<-7?5.8:10.9)/scale;
        yaw=-side*Math.PI/2;
      }else if(x===-13||x===13)return;
      nested=true;group(x,y,z,yaw,draw);nested=false;
    };
    (east?buildEast:buildTown)(b,level);
    const data=b.finish(),colors=new Map();
    const point=i=>frontier?[scale*data[i],scale*data[i+1],(data[i+2]-base)*scale]:
      [side*max(0,6+side*scale*data[i]),data[i+1]*scale,-12.2+(data[i+2]-base)*scale];
    const normal=i=>[data[i+3],data[i+4],data[i+5]];
    for(let i=0;i<data.length;i+=27){
      const a=point(i),p=point(i+9),q=point(i+18);
      if(!a[0]&&!p[0]&&!q[0])continue;
      const mat=Math.floor(data[i+6]/2);
      const key=(round(255*(data[i+6]-mat*2))<<16)|(round(data[i+7]*255)<<8)|round(data[i+8]*255);
      if(!colors.has(key))colors.set(key,'#'+key.toString(16).padStart(6,'0'));
      g.material(mat);
      g.smoothTri(a,p,q,normal(i),normal(i+9),normal(i+18),colors.get(key));
    }
  }
  if(frontier){
   for(const s of [-1,1])g.group(s*48,0,-3,-s*Math.PI/2,()=>gate(s));
   return
  }
  gate(-1);gate(1);
  // Two tracks fan out from the river crossing. Grassy shoulders give way
  // to compacted ochre earth, with worn stones showing through the dust.
  const bed=(x,z)=>min(abs(abs(x)-max(0,2-z*.41))-1.6,abs(z+.22*sin(x*.54))-2.6);
  const rough=(x,z)=>.25*sin(2.3*x+z)+.36*sin(z*2.8-x)+.29*cos(x*4.35+z*3);
  const step=level?.56:.91;
  const grid=(x,z)=>[x+(random()-.5)*step*.7,-.019+random()*.006,z+(random()-.5)*step*.7];
  g.material(7);
  let prev=[];
  for(let j=0;j<=Math.ceil(39/step);j++){
    const row=[];
    for(let i=0;i<=Math.ceil(56/step);i++){
      const x=i*step-28,z=j*step-26;
      row.push(grid(x,z));
      if(!i||!j)continue;
      const m=rough(x,z),a=bed(x,z)+m;
      const soil=mix([165,141,108],[123,105,79],.43+.24*cos(.89*x+z)+.23*sin(z*1.8)+m*.28);
      const grass=mix([94,104,55],[145,136,77],.49+.25*sin(x*1.6+z*.2)+m*.3);
      const tint=hex(mix(soil,grass,a*.56+.17));
      g.quad(prev[i-1],row[i-1],row[i],prev[i],diffuse(tint,.94+random()*.11));
    }
    prev=row;
  }
  g.material(1);
  const paving=['#998973','#a79a85','#9d907c','#928671','#b1a18b','#998e7c','#847b70'];
  for(let j=-24;j<=24;j++){
    const z=j*.49;
    for(let x=-17+random()*.7;x<17;){
      const w=.48+random()*.64,c=x+w*.5;
      x+=w+.025;
      const r=bed(c,z)+rough(c,z)*.68;
      if(r>0||random()<.1+.65*max(0,1+r)+.3*max(0,cos(1.2*c+z)+sin(.65*z)))continue;
      const y=-.008+random()*.007,v=z+.034*sin(c*1.3);
      const p=(dx,dz,h=0)=>[c+dx*w,y+h,v+dz];
      const chip=.025+random()*.102;
      const a=p(-.49+chip,-.224),b=p(.48,-.213),d=p(.49,.211-chip),e=p(.49-chip,.22),f=p(-.48,.207),h=p(-.48,-.22+chip);
      const t=paving[Math.floor(random()*paving.length)];
      g.quad(a,h,f,b,t);g.quad(f,e,d,b,t);
      if(level){
        g.quad(f,e,p(.5-chip,.239,-.012),p(-.49,.23,-.012),diffuse(t,.62));
        g.quad(a,b,p(.495,-.23,-.012),p(-.49+chip,-.24,-.012),diffuse(t,1.12));
      }
    }
  }
  g.material(7);
  for(let i=0;i<(level?4900:1600);i++){
    const x=random()*28-14,z=random()*20-10;
    const s=.011+random()**3*.068,y=.001+random()*.003;
    const tint=bed(x,z)+rough(x,z)>.7?'#88834b':random()<.66?'#8b765d':'#baaa88';
    g.tri([x-s,y,z],[x+s,y,z+s*.53],[x+s*.51,y,z-s*.53],diffuse(tint,.8+random()*.38));
  }
  // River bank and distant ridges frame the arena when the camera swings.
  g.material(6);
  g.quad([-75,-1.12,12],[-75,-1.12,36],[75,-1.12,36],[75,-1.12,12],'#457779');
  g.material(1);
  for(let i=-28;i<28;i++){
    g.quad([i,-.03,12],[i,-1.6,14],[i+1,-1.6,14],[i+1,-.03,12],'#665e49');
    g.ball(i,-.46,12.72,.7,.37+random()*.34,.83,'#827e68',5,3);
  }
  for(let j=0;j<4;j++){
    let last;
    for(let i=0;i<=80;i++){
      const a=i*Math.PI/40,r=40+13*j,h=5+4.2*j+sin(8*a+j)*3.2+random()*6;
      const point=(t,y)=>[sin(a)*t,y,cos(a)*t];
      const top=point(r,h),base=point(25+9*j,-2);
      if(last)g.quad(last[0],last[1],top,base,diffuse(['#59674d','#627368','#819088','#94a5a4'][j],.92+random()*.16));
      last=[base,top];
    }
  }
  for(const s of [-1,1]){
    for(let i=0;i<6;i++)buildTree(g,s*(19+random()*3),0,-18+i*4.8,5+random()*5,0,82+i+s*14);
    buildTree(g,s*14.5,0,4.6,4.2+random(),0,5+s);
    for(const x of [2.35,9.9]){
      const z=-9.54;
      g.material(2);g.cyl(s*x,1.95,z,.065,.042,3.9,'#654734');
      g.beam([s*x-.48,3.65,z],[s*x+.48,3.65,z],.044,'#a58555');
      g.material(4);
      const point=(i,j)=>[s*x+(i-4)*.098+sin(j*.37)*.12,3.64-j*.19+.029*sin(i*2+j*.5),z+.071*sin(i*1.44+j*.54)+j*.019];
      for(let i=0;i<8;i++)for(let j=0;j<11;j++){
        if(j===10&&i>1&&i<6)continue;
        g.quad(point(i,j),point(i+1,j),point(i+1,j+1),point(i,j+1),
          i===0||i===7||j===8||abs(i-3.5)+abs(j-4)<2?'#d3ae62':s<0?'#983622':'#244875');
      }
    }
  }
  buildTree(g,0,0,-10.75,3.05,level,74);
  g.material(5);
  for(let i=0;i<(level?1600:630);i++){
    const x=random()*34-17,z=random()*22-10;
    if((abs(x)<12.4&&abs(z)<9.4)||bed(x,z)<.3)continue;
    const h=.08+random()*.26;
    for(let j=0;j<5;j++){
      const u=x+random()*.22,v=z+random()*.18;
      g.tri([u,-.021,v],[u+.044,-.021,v+.021],[u+.24*(random()-.5),h*random(),v+.13*sin(j)],random()<.5?'#84853e':'#616c35');
    }
    if(random()<.1)g.ball(x+.08,h*.58,z+.06,.046,.034,.045,random()<.6?'#e1b656':'#e8d8ac',4,2);
  }
  g.material(0);
}
