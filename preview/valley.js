// A forked deciduous tree. The outer twigs and leaf sprays follow the same
// scaffold across all three LODs, so the silhouette survives a zoom change.
function buildTree(g,x,y,z,height,level,seed){
  const {cos,sin}=Math;
  let state=(seed>>>0)||831;
  const random=()=>((state=Math.imul(state,1664525)+1013904223>>>0)/4294967296);
  const H=height, angle=random()*6.28, lean=.022+random()*.054;
  const node=t=>[x+lean*H*t*cos(angle),y+H*t,z+lean*H*t*sin(angle)];
  const bark=['#493e32','#584739','#544534'][Math.floor(random()*3)];
  const foliage=[['#384b2c','#4c6232','#607440','#76884c','#899654'],
    ['#334832','#405b39','#526d40','#667c4b','#748d52'],
    ['#44542e','#566836','#6b7d3d','#819249','#929c54']][Math.floor(random()*3)];
  const arms=[];
  for(let i=0;i<8;i++){
    const a=angle+i*2.4+random()*.31, t=i/7;
    const base=node(.24+t*.36),r=(.235-.14*t)*(.76+.4*random());
    const off=(v,d,h)=>[base[0]+H*d*cos(v),y+h*H,base[2]+H*d*sin(v)];
    const h=.49+t*.36+random()*.044;
    const elbow=off(a+.36,r*.51,h-.122);
    arms.push([base,elbow,off(a,r,h),off(a+.91,r*.94,h-.058),a]);
  }
  if(g.material)g.material(2);
  g.cyl(x,y+H*.17,z,H*.038,H*.02,H*.4,bark,5);
  g.beam(node(.32),node(.72),.014*H,bark,4);
  for(const [b,k,p,s] of arms){
    if(level===0)g.beam(b,p,H*.011,bark,3);
    else{
      g.beam(b,k,H*.016,bark,4);
      g.beam(k,p,H*.0085,bark,3);
      g.beam(k,s,H*.006,bark,3);
    }
  }
  if(g.material)g.material(9);
  function leafMass([X,Y,Z],r,shade,n){
    const hi=[X+r*.19,Y+r*.93,Z-r*.14],lo=[X-r*.08,Y-r*.86,Z+r*.2];
    const ring=Array.from({length:n},(_,j)=>{
      const a=j*6.283/n+angle,rad=r*(.77+.47*random());
      return [X+rad*cos(a),Y+r*(random()-.46)*.61,Z+rad*sin(a)];
    });
    for(let j=0;j<n;j++){
      const a=ring[j],b=ring[(j+1)%n];
      g.tri(hi,b,a,foliage[shade+(random()>.68?1:0)]);
      g.tri(a,b,lo,foliage[shade-1]);
    }
  }
  for(let j=0;j<arms.length;j++){
    const [b,k,p,s,a]=arms[j], shade=j<3?1:j<6?2:3;
    state=(seed+3919*j+941)>>>0;
    leafMass(p,H*(.147+.043*random()),shade,level?7:5);
    if(!level)continue;
    leafMass(s,H*.113,shade,6);
    for(let i=0;i<(level===2?6:1);i++){
      const r=H*(.105+random()*.082),q=a+i*2.39;
      const tip=[p[0]+r*cos(q),p[1]+H*(.19*random()-.085),p[2]+r*sin(q)];
      leafMass(tip,H*(.052+.042*random()),shade,5);
    }
  }
  if(g.material)g.material(0);
}

function buildValley(g,detail,east){
  const mat=i=>{if(g.material)g.material(i)};
  const {abs,min,max,sin,cos,PI}=Math, far=!detail, water=-2.5;
  let seed=2718;
  const rnd=()=>((seed=seed*16807%2147483647)/2147483647);
  const pick=a=>a[Math.floor(rnd()*a.length)];
  const fade=t=>{t=max(0,min(1,t));return t*t*(3-2*t)};
  const river=x=>32+4*sin(x/14)+11*sin(x/34)*fade((abs(x)-23)/32);
  const branch=z=>-53+10*sin(z/18)+7*cos(z/10);
  const shore=(x,z)=>min(abs(z-river(x))-7-1.7*sin(x/11),
    z<river(x)?abs(x-branch(z))-4.7:100);
  const grass=['#778057','#727e50','#798353','#7b8659','#808758'];
  const pines=['#253e31','#2d4638','#385442','#42604a','#516848'];
  function hash(x,z){
    let a=Math.imul(x,885973)^Math.imul(z,16777619);
    a=Math.imul(a^a>>>16,0x45d9f3b);
    return ((a^a>>>16)>>>0)/2147483648-1;
  }
  function noise(x,z,s){
    x/=s;z/=s;
    const a=Math.floor(x),b=Math.floor(z),u=fade(x-a),v=fade(z-b);
    return (hash(a,b)*(1-u)+hash(a+1,b)*u)*(1-v)+(hash(a,b+1)*(1-u)+hash(a+1,b+1)*u)*v;
  }
  function terrain(x,z){
    if(abs(x)<=27&&z>=-29&&z<=20)return 0;
    const d=shore(x,z),r=max(abs(x)-57,-z-47,z-58);
    // A low saddle behind the town with ridges framing both valley sides.
    const high=fade((abs(x-12*sin(.025*z))-20)/95);
    const ridge=1-abs(noise(x*.83+19,z+13,37));
    const relief=11*noise(x,z,43)+5*noise(x,z,16)+1.7*noise(x,z,6)+.4*noise(x,z,2.7);
    const h=fade(r/67)*(5+high*(10+19*ridge)+(.46+.54*high)*relief)+
      fade((r-67)/92)*(11+30*high+relief);
    const rise=fade((r+1)/24)*(1.7+noise(x,z,31)+.6*noise(x,z,12));
    const bank=fade((d+2.5+noise(x,z,5)*.75)/6.2);
    const terrace=(1-fade((abs(x)-24)/6))*fade((z-44)/2)*(1-fade((z-58)/5));
    return (-4.2*(1-bank)+(h+rise)*fade((d-2)/39))*(1-terrace);
  }
  // Keep the same edge vertices on every detail level around the town.
  function axis(start,steps){
    const a=[start];
    for(const [end,n] of steps){
      for(let i=1;i<=n;i++)a.push(start+(end-start)*i/n);
      start=end;
    }
    return a;
  }
  const n=[24,18,11][detail],m=[16,12,8][detail];
  const xs=axis(-260,[[-110,n],[-69,m],[-27,22],[27,24],[69,22],[110,m],[260,n]]);
  const zs=axis(-260,[[-110,n],[-38,m*2],[-29,4],[20,20],[46,20],[76,12],[110,m],[260,n]]);
  const grid=xs.map(x=>zs.map(z=>{
    const p=[x,terrain(x,z),z],eps=abs(x)>70||abs(z)>70?2.8:1.25;
    const tx=terrain(x-eps,z)-terrain(x+eps,z),tz=terrain(x,z-eps)-terrain(x,z+eps);
    const d=Math.hypot(tx,2*eps,tz);
    p.normal=[tx/d,2*eps/d,tz/d];
    return p;
  }));
  function land(a,b,c){
    const x=(a[0]+b[0]+c[0])/3,z=(a[2]+b[2]+c[2])/3;
    seed=(Math.imul(Math.round(100*x),73856093)^Math.imul(Math.round(100*z),19349663))>>>1||1;
    const h=(a[1]+b[1]+c[1])/3,d=shore(x,z);
    const slope=(a.normal[1]+b.normal[1]+c.normal[1])/3;
    const patch=noise(x,z,14)+.4*noise(x,z,5);
    let color=grass[max(0,min(4,Math.floor(2.5+patch*2)))];
    mat(5);
    if(h>48+6*patch){color='#dbdfd9';mat(7)}
    else if(h>35+patch*8||slope<.81){color=patch>0?'#74766a':'#77776d';mat(7)}
    else if(h>13+patch*5)color='#667554';
    else if(d<1.5){color='#918d71';mat(7)}
    else if(d<3)color='#85845f';
    if(g.smoothTri)g.smoothTri(a,b,c,a.normal,b.normal,c.normal,color);
    else g.tri(a,b,c,color);
    if(min(a[1],b[1],c[1])<water){
      const wet=v=>[v[0],water,v[2]];
      mat(6);g.tri(wet(a),wet(b),wet(c),d< -1.3?'#366869':'#466f69');
    }
  }
  for(let i=1;i<xs.length;i++)for(let j=1;j<zs.length;j++){
    const a=grid[i-1][j-1],b=grid[i-1][j],c=grid[i][j],d=grid[i][j-1];
    if(a[0]>=-27 && c[0]<=27 && a[2]>=-29 && c[2]<=20)continue;
    land(a,b,c);land(a,c,d);
  }
  const rim=[[-27,0,-29],[27,0,-29],[27,0,20],[-27,0,20]];
  rim.forEach((p,i)=>{
    const q=rim[(i+1)%4];
    g.quad(p,q,[q[0],-.08,q[2]],[p[0],-.08,p[2]],'#857752');
  });
  // Barycentric placement keeps tree trunks, stones and roads on the actual mesh.
  function ground(x,z){
    const i=xs.findIndex(t=>t>x)-1,j=zs.findIndex(t=>t>z)-1;
    const a=grid[i][j][1],b=grid[i][j+1][1],c=grid[i+1][j+1][1],d=grid[i+1][j][1];
    const u=(x-xs[i])/(xs[i+1]-xs[i]),v=(z-zs[j])/(zs[j+1]-zs[j]);
    return a+(u>v?(d-a)*u+(c-d)*v:(c-b)*u+(b-a)*v);
  }
  mat(0);seed=676;
  for(let i=0;i<340;i++){
    const x=180*rnd()-90,z=river(x)+10*rnd()-5,y=water+.025;
    const l=.25+rnd()*1.7,t=(river(x+1)-river(x))*.6;
    if(abs(x)<3||shore(x,z)>-1.6)continue;
    g.tri([x,y,z],[x+l,y,z+l*t],[x+.24,y,z+.038],pick(['#6a9690','#58887e','#8bb0a9']));
  }
  // Three stone arches. Each voussoir follows the curve of its opening.
  mat(1);
  const stone=['#968979','#9c907f','#998d7b','#9c917e'];
  const rise=z=>.78*sin((z-20)*PI/24);
  for(let arch=0;arch<3;arch++){
    const origin=20+arch*8;
    for(let i=0;i<10;i++){
      const z=origin+i*.8,w=z+.8,h=rise(z),k=rise(w);
      const p=-2.8+2.64*sin(i*PI/10)**.65,q=-2.8+2.64*sin((i+1)*PI/10)**.65;
      g.quad([-2.7,h,z],[-2.7,k,w],[2.7,k,w],[2.7,h,z],pick(stone));
      g.quad([-2.7,p,z],[2.7,p,z],[2.7,q,w],[-2.7,q,w],'#716956');
      for(const s of [-1,1]){
        const x=s*2.7;
        g.quad([x,p,z],[x,q,w],[x,k,w],[x,h,z],pick(stone));
        g.box(s*2.47,(h+k)/2+.28,z+.4,.46,.65,.79,pick(stone));
        g.box(s*2.47,(h+k)/2+.68,z+.4,.54,.15,.81,'#d4c39e');
      }
    }
  }
  for(let i=0;i<=3;i++){
    const z=20+i*8,h=rise(z);
    g.box(0,(h-4.4)/2,z,5.58,h+4.2,1.18,'#9e9179');
    for(const s of [-1,1]){
      g.box(s*2.5,h+.47,z,.77,1.14,.8,'#968a75');
      g.box(s*2.5,h+1.1,z,.95,.21,.94,'#d8c59e');
    }
  }
  // Fields and the path to the southern hamlet.
  function strip(x,z,w,d,c,y=.048){
    g.quad([x-w/2,y,z-d/2],[x-w/2,y,z+d/2],[x+w/2,y,z+d/2],[x+w/2,y,z-d/2],c);
  }
  function field(x,z,w,d,c){
    mat(5);strip(x,z,w,d,'#896d4d',.06);
    for(let i=.18;i<w-.35;i+=.66)
      g.box(x-w/2+i,.16,z,.53,.24,d-.28,c);
  }
  const gold='#b19959',hay='#bfab74',grain='#87934e';
  field(38,-20,14,10,hay);field(50,-20,8,11,grain);
  field(40,-6,18,8,gold);field(37,6,11,12,grain);field(49,7,11,12,hay);
  field(-15,52.6,18,9,gold);field(13,52.6,17,9,grain);
  mat(7);strip(42,-12,30,2,'#ad9a70');
  strip(56,-22,2,18,'#caba83');
  strip(56,-5.05,2,11.9,'#caba83');
  strip(42,-.8,26,1.5,'#cab878');
  function fence(x,z,n){
    mat(2);
    for(let i=0;i<=n;i++)g.box(x+i*1.8,.44,z,.13,1,.13,'#765236');
    for(const y of [.3,.72])g.box(x+n*.9,y,z-.065,n*1.8,.1,.08,'#956a43');
  }
  fence(31,-13.9,7);fence(31,-10.2,9);fence(31,12.3,6);
  fence(-24,47.5,9);fence(5,47.5,8);
  mat(7);
  for(let z=44;z<86;z+=2){
    const a=(x,w)=>[x,ground(x,w)+.08,w];
    g.quad(a(-1.8,z),a(-1.8,z+2),a(1.8,z+2),a(1.8,z),'#cbb579');
  }
  function trail(nodes){
    for(let k=1;k<nodes.length;k++){
      const [x,z]=nodes[k-1],[u,w]=nodes[k],length=Math.hypot(x-u,z-w);
      const n=Math.ceil(length/.8);
      for(let i=0;i<n;i++){
        const vertex=(j,s)=>{
          const a=x+(u-x)*j/n+s*(z-w)/length,b=z+(w-z)*j/n+s*(u-x)/length;
          return [a,ground(a,b)+.052,b];
        };
        g.quad(vertex(i,-.84),vertex(i,.84),vertex(i+1,.84),vertex(i+1,-.84),'#a69675');
      }
    }
  }
  trail([[-27,-12],[-32,-12],[-37,-19],[-36,-31],[-29,-40],[-21,-46],[-6,-44],[7,-48],[25,-44],[39,-35],[56,-31]]);
  trail([[-22,-46],[-24,-59],[-22,-72],[-28,-84]]);
  trail([[0,59],[-6,62],[-13,68]]);
  trail([[0,64],[5,67],[14,66]]);
  // Drooping asymmetric branches arranged in a spiral around the leader.
  function fir(x,y,z,h,key,close){
    let state=key;
    const next=()=>((state=Math.imul(1664525,state)+1013904223>>>0)/4294967296);
    mat(2);g.cyl(x,y+.38*h,z,.021*h,.003*h,.86*h,'#4a392a',3);
    mat(5);
    const count=close?25:15,rotation=next()*6.28,spread=.17+next()*.095;
    for(let j=0;j<count;j++){
      const t=j/count,a=rotation+j*2.4+next()*.38;
      const r=h*spread*(1-.8*t)*(.68+.42*next()),dx=r*cos(a),dz=r*sin(a);
      const bottom=y+h*(.14+.74*t),v=h*(.18-.078*t);
      const top=[x,bottom+v,z],back=[x,bottom-.036*h,z];
      const tip=[x+dx,bottom-v*.31,z+dz];
      const side=k=>[x+dx*.54+dz*k,bottom+v*.09,z+dz*.54-dx*k];
      const l=side(-.55),s=side(.62);
      const col=pines[min(4,Math.floor(t*3+next()*2))];
      g.tri(top,l,tip,col);g.tri(top,tip,s,col);
      g.tri(l,back,tip,pines[0]);g.tri(tip,back,s,pines[1]);
      if(close){
        g.tri(l,top,[x+.81*dx-.41*dz,bottom-v*.4,z+.81*dz+.41*dx],col);
        g.tri(top,s,[x+.8*dx+.52*dz,bottom-v*.28,z+.8*dz-.52*dx],col);
      }
    }
  }
  mat(7);seed=685;
  for(let i=0;i<126;i++){
    const x=116*rnd()-58,z=river(x)+pick([-1,1])*(7+1.7*sin(x/11)+rnd()*1.4);
    const y=ground(x,z),r=.13+.63*rnd();
    if(abs(x)>4&&z>20&&y>water-.5){
      mat(7);g.ball(x,y,z,r,r*.69,r*.75,'#807e70',5,3);
      mat(5);
      for(let k=0;k<9;k++){
        const px=x+r*(rnd()-.5)*3,pz=z+r*(rnd()-.5)*3;
        const py=ground(px,pz);
        g.tri([px-.038,py-.04,pz],[px+.038,py-.04,pz],[px+.12*rnd(),py+.22+rnd()*.54,pz+.05],pick(grass));
      }
    }
  }
  const groups=[24,[98,52,20][detail]];
  const occupied=new Set();
  for(let band=0;band<2;band++){
    seed=715+band;
    for(let i=0;i<groups[band];i++){
      const cx=(rnd()-.5)*(band?295:119),cz=(rnd()-.5)*(band?290:122);
      for(let j=0;j<13;j++){
        const x=cx+(rnd()-.5)*22,z=cz+(rnd()-.5)*21;
        if((abs(x)<30&&z>-32&&z<24)||abs(x)<5||shore(x,z)<2.7)continue;
        if((x>28&&x<59&&z>-27&&z<16)||(abs(x)<30&&z>45&&z<77))continue;
        const y=ground(x,z);
        const cell=Math.floor(x/2.55)*1000+Math.floor(z/2.55);
        if(occupied.has(cell)||y>27||(band&&max(abs(x),abs(z))<65))continue;
        occupied.add(cell);
        const key=1001+band*13000+i*17+j;
        if(!band&&rnd()<.22)buildTree(g,x,y-.18,z,4.9+rnd()*3,0,key);
        else fir(x,y-.12,z,4+rnd()*5.7,key,!band&&detail!==2);
      }
    }
  }
  for(const [x,z] of [[-30,15],[29,16],[29,-27],[-25,-32],[18,23],[-18,22]])
    buildTree(g,x,ground(x,z)-.17,z,5,detail>0?1:0,x*347+z);
  // Banks gather dense, uneven groups of low shrubs below the taller canopy.
  seed=28149;
  for(let i=0;i<37;i++){
    const sx=rnd()*185-92,s=rnd()<.5?1:-1;
    for(let j=0;j<7;j++){
      const x=sx+8*rnd()-4,z=river(x)+s*(8.8+1.7*sin(x/11)+rnd()*3.6);
      if(abs(x)<5||(abs(x)<28&&z<23)||shore(x,z)<1.6)continue;
      const y=ground(x,z),h=.38+rnd()*1.4;
      if(y<water+.4||y>3)continue;
      mat(5);
      const col=pick(['#495739','#5f733f','#68763b','#4c6635']);
      for(let t=0;t<3;t++){
        const dx=h*(rnd()-.5)*1.33,dz=h*(rnd()-.5);
        g.ball(x+dx,y+h*.33,z+dz,h*.47,h*(.26+rnd()*.31),h*.44,col,4,2);
      }
      if(j===0&&abs(x)>20&&h>1)buildTree(g,x,y-.12,z,h*3.25,0,613+i);
    }
  }
  for(let j=0;j<(far?140:55);j++){
    const x=(rnd()-.5)*96,z=-47-rnd()*40;
    if(abs(x)<9||shore(x,z)<2.5||abs(x+24)<3)continue;
    fir(x,ground(x,z)-.16,z,4+6*rnd(),j+456,false);
  }
  if(far)for(const [x,z] of [[-8,60],[6,64],[-9,67],[7,71],[-32,-47],[-24,-52],[-39,-53],[52,-33],[48,-41],[59,-35]]){
    const y=ground(x,z);
    mat(1);g.box(x,y+.54,z,5,4,4,'#c8b595');
    const a=[x-2.9,y+2.5,z-2.4],b=[x-2.9,y+2.5,z+2.4],c=[x+2.9,y+2.5,z+2.4],d=[x+2.9,y+2.5,z-2.4];
    const p=[x-2.9,y+4.4,z],q=[x+2.9,y+4.4,z];
    g.tri(a,b,p,'#dcc99e');g.tri(c,d,q,'#dcc99e');
    mat(3);g.quad(a,p,q,d,east?'#45484b':'#884e37');g.quad(b,c,q,p,east?'#555957':'#91543b');
    mat(2);
    g.box(x,y+1,z+2.02,1.1,2,.1,'#654532');
    g.box(x+1.55,y+1.49,z+2.02,.73,.99,.1,'#3e4340');
    g.box(x-1.55,y+1.49,z+2.02,.73,.99,.1,'#3e4340');
  }
  mat(0);
}
