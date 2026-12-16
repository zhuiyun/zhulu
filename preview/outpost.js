// +Z faces the plain. All timber, eaves and cloth are modelled in gate space.
// 0 frame, 1..10 planks, 11..14 fractured ends, 15/16 bindings, 17/18 flags,
// 19 carved lintel panel, 20/21 loose chips. The flanks persist after the breach.
function buildOutpost(g,level,east){
  const {sin,cos,PI,abs}=Math,near=level===2,far=!level;
  const oak=east?'#784631':'#795439',beam=east?'#61321f':'#573f2a';
  const light='#a0764c',cut='#bb8b54',dark='#35261f',iron='#474d52',steel='#63707c';
  const gold='#c59b54',rim='#9c703d',cloth=east?'#862d22':'#243e60',dye=east?'#a5442a':'#375985';
  const slate=east?['#334646','#415854','#4c625a','#394c49']:['#4f4940','#585146','#61564b','#534c45'];
  const trim=east?rim:steel;
  const wood=east?['#905239','#784029','#884b32','#743d2d']:['#855a39','#755033','#956d4a','#896445'];
  const box=g.box,rod=(a,b,r,c,n=4)=>g.beam(a,b,r,c,n);
  const bolt=(x,y,z,r=.049)=>{if(near)g.ball(x,y,z,r,r,r*.51,gold,6,3)};
  function emblem(P){
    if(east){
      const v=(a,r)=>P(sin(a)*r,cos(a)*r);
      for(let i=0;i<16;i++){
        const a=PI*i/8;
        g.quad(v(a,1),v(a+.394,1),v(a+.394,.87),v(a,.87),gold);
        if(i%2)g.quad(v(a,.78),v(a+.38,.54),v(a+.56,.27),v(a+.07,.44),gold);
        g.tri(v(a,.27),v(a+.394,.27),P(0,0),gold)
      }
    }else{
      for(const s of [-1,1]){
        const v=(x,y)=>P(s*x,y);
        g.tri(v(0,.72),v(.21,.18),v(0,-.98),gold);
        g.quad(v(.05,.18),v(.99,.83),v(.85,.31),v(.11,-.019),gold);
        for(let i=0;i<3;i++)g.tri(v(.18+.21*i,.11+.087*i),v(.47+.21*i,.24+.087*i),v(.16+.13*i,-.48+.16*i),gold);
        g.tri(v(.09,-.43),v(.38,-.74),v(.15,-.65),gold)
      }
    }
  }
  // The hipped slate roofs curve up at the eaves. The other side has
  // steep timber gables with projecting ridge beams above a shingle field.
  function roof(x,y,z,w,d,h,cap=false){
    const corner=(i,t)=>{
      const ax=i===0||i===3?-1:1,az=i<2?1:-1;
      const shrink=east?Math.min(w,d)*.92:0;
      return [x+ax*(w-shrink*t),y+t*h+ (east?.16*(1-t)**4:0),z+az*d*(1-t)]
    };
    for(let i=0;i<4;i++){
      const P=(u,v)=>{
        const a=corner(i,v),b=corner((i+1)%4,v);
        return [a[0]+u*(b[0]-a[0]),a[1]-(east?.19*sin(u*PI)*(1-v)**3:0),a[2]+u*(b[2]-a[2])]
      };
      if(!east&&i%2){g.tri(P(0,0),P(1,0),P(0,1),oak);continue}
      const n=near?(cap?40:17):far?4:8,m=near?(cap?4:7):far?1:3;
      for(let k=0;k<n;k++){
        const u=k/n,b=(k+1)/n;
        const A=P(u,0),B=P(b,0);
        g.quad(A,B,[B[0],B[1]-.128,B[2]],[A[0],A[1]-.128,A[2]],east?oak:dark);
        for(let j=0;j<m;j++){
          const v=j/m,q=(j+1)/m;
          const tone=Math.floor(17*sin(k*17.714+j*4.61)+37)%4;
          g.quad(P(u,v),P(b,v),P(b,q),P(u,q),slate[tone]);
          if(near&&east&&k%2===0){
            const a=P(u,v),z=P(u,q);
            a[1]+=.023;z[1]+=.023;
            g.quad(a,z,P(u+.006,q),P(u+.006,v),slate[1]);
            g.quad(a,z,P(u-.006,q),P(u-.006,v),slate[2])
          }
        }
      }
      if(!far)rod(P(0,0),P(0,1),.064,east?slate[2]:beam,5)
    }
    const W=w-(east?Math.min(w,d)*.92:0);
    box(x,y+h,z,2*W+.38,.146,.17,east?slate[1]:beam);
    if(!far)for(const s of [-1,1]){
      box(x+s*(W+.124),y+h+.03,z,.09,.207,.212,east?gold:iron);
      if(east)rod([x+s*W,y+h+.09,z],[x+s*(W+.24),y+h+.28,z],.052,trim,5)
    }
  }
  function flag(s){
    const x=5.37*s,z=-1.48,y=7.46,n=near?21:far?4:10;
    g.bone(0);
    g.cyl(x,6.73,z,.048,.036,1.91,beam,far?4:7);
    g.cyl(x,7.69,z,.085,.021,.175,gold,5);
    g.bone(s<0?17:18);
    const P=(u,v)=>[x+s*(1.97*u-(east?.29*(1-abs(2*v-1)):.36*abs(2*v-1))*u**5),
      y-1.027*v-.13*u+.082*sin(6*u-.61*v),z+.147*sin(8.2*u+.44*v)*u+.078*u];
    const V=far?[0,1]:[0,.058,.94,1];
    for(let k=0;k<n;k++)for(let j=1;j<V.length;j++){
      const a=k/n,b=(k+1)/n;
      g.quad(P(a,V[j-1]),P(b,V[j-1]),P(b,V[j]),P(a,V[j]),
        j!==2&&!far?rim:k%4===0?dye:cloth)
    }
    if(!far)emblem((a,b)=>{const v=P(.427+a*.201,.5-b*.338);v[2]+=.023;return v});
    g.bone(0)
  }
  function flank(s){
    const x=5.41*s;
    // Heavy corner uprights, exposed joinery and an offset stone footing.
    for(const a of [-1,1]){
      const X=x+1.369*a;
      for(const z of [-2.39,-.286]){
        box(X,2.385,z,.388,4.87,.402,beam);
        box(X,.262,z,.57,.596,.59,'#676056');
        for(const h of far?[3.27]:[.66,2.91,3.29,4.622]){
          box(X,h,z,.432,.156,.445,iron);
          bolt(X,h,z+.227)
        }
      }
      box(X,3.145,-1.34,.242,.302,2.47,oak);
      if(!far)for(let i=0;i<6;i++)box(X,1.586,-2.116+i*.316,.21,2.81,.31,wood[(i+1)%4])
    }
    for(const z of [-2.32,-.34]){
      box(x,3.127,z,3.04,.304,.35,oak);
      box(x,4.744,z,3.332,.189,.344,east?cloth:beam);
      if(!far)for(const a of [-1,1]){
        rod([x+1.31*a,4.111,z],[x+.764*a,4.69,z],.074,oak);
        rod([x+1.337*a,2.29,z],[x+.722*a,3.03,z],.115,oak)
      }
    }
    box(x,3.29,-1.333,3.257,.178,2.586,dark);
    for(let k=0;k<8;k++){
      const X=x+(k-3.5)*.302,h=2.906+.095*cos(k*18.23);
      box(X,h*.5,-.463,.295,h,.211,wood[k%4]);
      if(!far){
        const top=[X,h+.206,-.465];
        for(const z of [-.57,-.356])g.tri([X-.147,h,z],[X+.147,h,z],top,light);
        box(X,3.66,-.2,.218,.622,.113,k%2?beam:oak)
      }
    }
    for(const y of [.646,2.473,3.951])box(x,y,-.159,2.531,.142,.155,beam);
    if(!far)for(let j=0;j<2;j++)for(let k=0;k<5;k++){
      const X=x+(k-2)*.552;
      box(X,.106+.241*j,-.116,.537,.222,.294,['#746e62','#817565','#685e53'][(k+2*j)%3],.029*sin(4*k))
    }
    box(x,3.291,.01,1.088,1.411,.059,cloth);
    for(const a of [-1,1]){
      box(x+.482*a,3.291,.05,.049,1.411,.021,rim);
      g.tri([x+.54*a,2.59,.04],[x,2.59,.04],[x+(east?.54:0)*a,2.311,.04],cloth)
    }
    if(!far)emblem((a,b)=>[x+a*.388,3.271+b*.421,.068]);
    roof(x,4.91,-1.365,1.901,1.746,east?.948:1.203);
    flag(s)
  }
  g.bone(0);
  for(const s of [-1,1])flank(s);
  box(0,4.633,-.39,8.439,.361,.619,beam);
  box(0,4.817,-.107,8.55,.192,.254,oak);
  box(0,4.482,-.106,8.024,.092,.228,trim);
  if(!far)for(let j=-6;j<=6;j++){
    const x=.595*j;
    box(x,4.95,-.56,.144,.171,1.692,wood[Math.abs(j)%4]);
    box(x,4.952,.259,.157,.198,.094,east?rim:steel);
    bolt(x,4.632,-.061)
  }
  roof(0,5.119,-.615,4.05,1.014,east?.39:.497,true);
  g.bone(19);
  box(0,4.75,.172,1.594,.712,.152,cloth);
  for(const s of [-1,1]){
    box(.763*s,4.75,.253,.057,.702,.028,gold);
    box(0,4.75+.317*s,.253,1.581,.053,.031,gold)
  }
  emblem((x,y)=>[x*.393,4.75+y*.267,.278]);

  // The four inner boards have matching, irregular break lines on both
  // pieces. No detached geometry is visible before the first impact.
  for(let k=0;k<10;k++){
    const x=(k-4.5)*.753,split=k>=3&&k<=6,n=split?5:1;
    const cutY=j=>2.223+.243*sin(7*k+3*j)+.18*cos(2*k+2*j);
    for(let top=0;top<=(split?1:0);top++){
      g.bone(top?8+k:1+k);
      const P=(j,t,z)=>[x+.743*(j/n-.5),t?(split&&!top?cutY(j):4.47):(top?cutY(j):.031),z];
      for(let j=0;j<n;j++){
        for(const z of [-.256,-.022])g.quad(P(j,0,z),P(j+1,0,z),P(j+1,1,z),P(j,1,z),wood[(k*7)%4]);
        for(const t of [0,1])g.quad(P(j,t,-.256),P(j+1,t,-.256),P(j+1,t,-.022),P(j,t,-.022),cut)
      }
      for(const j of [0,n])g.quad(P(j,0,-.256),P(j,0,-.022),P(j,1,-.022),P(j,1,-.256),dark);
      if(!far)for(let j=0;j<(near?9:2);j++){
        const a=x+.328*sin(12.31*(k+1)+5*j),y=(top?2.96:.241)+.69*(1+sin(5*k+2*j))*.48;
        g.tri([a,y,-.018],[a+.018,y+.058,-.018],[a+.011,y+.676,-.018],j%3?beam:light)
      }
    }
  }
  for(const s of [-1,1]){
    g.bone(s<0?15:16);
    for(const y of [.397,1.697,3.062,4.094]){
      box(1.912*s,y,.015,3.693,.15,.085,iron);
      if(!far)box(1.912*s,y+.062,.069,3.684,.021,.021,steel);
      for(let k=0;k<5;k++)bolt(s*(.368+k*.756),y,.067)
    }
    rod([s*3.519,.506,-.345],[s*.117,3.975,-.345],.128,beam,4);
    box(s*.117,2.226,.087,.145,4.26,.103,beam);
    box(s*.555,2.416,.055,.409,.486,.102,iron);
    g.ball(s*.555,2.424,.112,.124,.124,.092,gold,far?4:8,far?2:4);
    if(!far){
      const p=a=>[s*.555+.151*sin(a),2.266+.18*cos(a),.196];
      for(let k=0;k<12;k++)rod(p(PI*k/6),p(PI*(k+1)/6),.031,rim,near?6:3)
    }
    g.bone(s<0?20:21);
    for(let k=0;k<4;k++){
      const x=s*(.233+.226*k),y=1.697+.28*k;
      g.tri([x,y,-.014],[x+.068*s,y+.294,-.014],[x-.051*s,y+.575,-.016],k%2?beam:light)
    }
  }
  g.bone(0)
}

function outpostPose(gate,clock,out){
  const {sin,cos,PI,min,max,abs}=Math;
  const side=gate.east?1:-1,turn=side*PI*.5;
  const clamp01=x=>max(0,min(1,x)),ease=v=>{v=clamp01(v);return v*v*(3-2*v)};
  const f=clamp01(gate.fall||0);
  const damage=clamp01(1-gate.hp/(gate.maxHp||1));
  const shake=(gate.hurt||0)*cos(clock*38)*(1-f);
  // Rotation about a local pivot followed by a translation in gate space.
  function bone(id,x=0,y=0,z=0,pitch=0,yaw=0,roll=0,dx=0,dy=0,dz=0){
    const a=cos(pitch),b=sin(pitch),c=cos(turn+yaw),d=sin(turn+yaw),e=cos(roll),h=sin(roll);
    const m=id*16;
    out[m]=c*e+d*b*h;out[m+1]=a*h;out[m+2]=-d*e+c*b*h;out[m+3]=0;
    out[m+4]=d*b*e-c*h;out[m+5]=a*e;out[m+6]=d*h+c*b*e;out[m+7]=0;
    out[m+8]=d*a;out[m+9]=-b;out[m+10]=c*a;out[m+11]=0;
    out[m+12]=gate.x+side*(z+dz)-out[m]*x-out[m+4]*y-out[m+8]*z;
    out[m+13]=y+dy-out[m+1]*x-out[m+5]*y-out[m+9]*z;
    out[m+14]=gate.z-side*(x+dx)-out[m+2]*x-out[m+6]*y-out[m+10]*z;
    out[m+15]=1
  }
  bone(0);
  for(let j=0;j<10;j++){
    const x=(j-4.5)*.753,s=Math.sign(x),q=sin(73.6*j+.75);
    const crack=damage*damage*(1-abs(x)*.197);
    const p=clamp01((f-.077*abs(x)-.053*(1+q))/.615);
    const bounce=max(0,sin((p-.78)*PI/.22))*(p>.78?1:0);
    const weight=clamp01(p/.78)**1.83;
    const tilt=-.047*crack*(1+q)+.016*shake;
    bone(1+j,x,.045,-.139,tilt*(1-weight)-PI*.5*weight+.056*bounce,
      -s*(.355+q*.25)*weight,-s*(.016*crack+.153*weight)+.012*q*shake,
      s*(.126*crack+.104*weight),(.123+.016*q)*weight+.079*bounce,-.062*crack-.046*shake);
    if(j>=3&&j<=6){
      const h=clamp01((f-.014*(j-3))/.726),a=ease(h);
      bone(8+j,x,2.22,-.139,-.117*crack-.054*shake-(PI*.5-.117)*a,
        -.64*s*a-.056*q*crack,-s*(.033*crack+.373*a),
        s*(.102*crack+.78*a),-.073*crack-(1.935+.17*q)*h*h+.15*sin(PI*h),
        -.071*shake-.142*crack-(1.21+.41*q)*a)
    }
  }
  for(const s of [-1,1]){
    const h=clamp01((f-.073-.023*s)/.543),p=ease(h*h);
    bone(s<0?15:16,1.92*s,.22,0,
      -(1-p)*(.051*damage**2+.022*shake)-1.554*p,-s*.174*p,
      -s*(.025*damage+.12*p),.187*s*p,.055*p+.108*sin(PI*h),-.061*shake-.12*p);
    const flutter=clock*(1.8+.21*s)+s;
    bone(s<0?17:18,5.37*s,7.46,-1.48,
      .046*cos(flutter*1.31),s*(.211*sin(flutter)+.083*cos(2.7*flutter)),s*.035*sin(1.84*flutter));
    const r=clamp01((f-.034*(s+1))/.813);
    bone(s<0?20:21,.58*s,2.175,0,4.747*r,s*4*r,s*2.77*r,
      s*(1.523*r+.112*damage**4),1.074*sin(PI*r)-2.096*r*r,-1.241*r-.055*shake)
  }
  const slip=ease((damage-.536)/.464),panel=ease((f-.306)/.665);
  bone(19,0,4.75,.172,-.042*slip-1.526*panel,.431*panel,.009*shake+.11*slip+.41*panel,
    -.381*panel,-.064*slip-4.416*panel*panel,-.585*panel);
  return out
}
