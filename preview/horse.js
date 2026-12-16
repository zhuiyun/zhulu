// Horse palette: trunk, neck, head, tail, four joints per limb and two reins.
// The two profiles are in [height, forward] coordinates, from shoulder/hip
// through elbow/stifle, carpus/hock and fetlock. Right side is negative X.
const horseLimbs=[
  [[1.224,.612],[.806,.435],[.497,.568],[.166,.586]],
  [[1.231,-.635],[.812,-.456],[.506,-.802],[.166,-.73]]
];

function buildHorse(g,detail,east,coat=0){
  const high=detail===2,low=!detail,{sin,cos,PI}=Math;
  const [base,shade,hair,streak,muzzle]=[
    ['#864831','#563226','#211c1c','#453129','#3a2823'],
    ['#3c302d','#282325','#181719','#362e2a','#292527'],
    ['#b8ad9a','#877f75','#514941','#8b8171','#675957']
  ][coat%3];
  const dark='#271c19',leather='#593421',brass='#bf8a45',gold='#e2ba74';
  const weave=east?'#882c24':'#244672',hem=east?'#531a19':'#16293e';
  const metal=east?'#474e57':'#74859b',iron=east?'#34383d':'#435160';
  const sides=low?5:high?18:8;
  const tube=(a,b,r,c)=>g.beam(a,b,r,c,high?7:4);
  const line=(pts,r,c)=>{for(let i=1;i<pts.length;i++)tube(pts[i-1],pts[i],r,c)};
  const stud=(a,r,c=gold)=>g.ball(...a,r,r,r,c,high?7:5,high?4:2);
  // Skin an ordered set of oblique sections. Neighbouring rings determine
  // the tangent, including on the more sharply angled jaw and croup.
  function surface(rows,n,color){
    const normal=rows.map((row,j)=>row.map((v,k)=>{
      const p=row[(k+1)%n],q=row[(k+n-1)%n];
      const a=rows[Math.min(j+1,rows.length-1)][k],b=rows[Math.max(0,j-1)][k];
      return unit(cross(sub(p,q),sub(a,b)));
    }));
    for(let j=1;j<rows.length;j++)for(let k=0;k<n;k++){
      const l=(k+1)%n,A=rows[j-1],B=rows[j],P=normal[j-1],Q=normal[j];
      const tint=typeof color==='function'?color(j-1,k):color;
      g.smoothTri(A[k],A[l],B[l],P[k],P[l],Q[l],tint);
      g.smoothTri(A[k],B[l],B[k],P[k],Q[l],Q[k],tint);
    }
  }
  // Each cross section specifies Z, Y, half-width, radius, tilt, lateral shift.
  function sweep(rings,color,n=sides){
    surface(rings.map(([z,y,w,r,t=0,x=0])=>Array.from({length:n},(_,k)=>{
      const a=2*PI*k/n,d=r*cos(a);
      return [x+w*sin(a),y+d*cos(t),z+d*sin(t)];
    })),n,color);
  }
  g.bone(0);
  const barrel=[[-1.011,1.19,.014,.033],[-.944,1.184,.217,.251],[-.787,1.181,.322,.344],
    [-.591,1.166,.355,.364],[-.39,1.136,.335,.34],[-.144,1.117,.353,.339],
    [.061,1.111,.366,.362],[.268,1.137,.349,.393],[.482,1.169,.313,.399],
    [.655,1.161,.306,.361],[.796,1.139,.246,.263],[.856,1.185,.126,.145],[.875,1.208,.01,.01]];
  sweep(low?[0,1,3,5,7,8,10,12].map(i=>barrel[i]):barrel,base,low?6:high?22:11);
  // A layered wool saddle cloth folds over the back on both sides.
  for(const s of [-1,1]){
    function cloth(u,v){
      const a=.24+v*1.92,z=-.705+.952*u;
      return [s*(.384+.013*sin(u*5*PI)) * sin(a),
        1.146+(.388+.045*(2*u-1)**2)*cos(a)+v*v*(.056*cos(2*PI*u)-.05),z+.03*v];
    }
    const cols=low?2:high?14:5,levels=low?3:high?10:5;
    for(let j=0;j<levels;j++)for(let i=0;i<cols;i++){
      const p=(u,v)=>cloth((i+u)/cols,(j+v)/levels);
      g.quad(p(0,0),p(1,0),p(1,1),p(0,1),j===levels-1?hem:weave);
      if(!low&&j===levels-1){
        const trim=(a,b)=>{const q=p(a,b);q[0]+=.004*s;return q};
        g.quad(trim(0,.92),trim(1,.92),trim(1,.69),trim(0,.69),brass);
      }
    }
    if(!low){
      const side=(y,z)=>[s*(.398-.14*(y-1.17)**2),y,z];
      const emblem=(u,v)=>side(1.218+v*.132,-.479+u*.133);
      for(let i=0;i<8;i++){
        const v=i*PI/4,f=(a,r)=>emblem(r*cos(a),r*sin(a));
        if(east)g.tri(f(v,.89),f(v+.31,.23),f(v-.31,.23),gold);
        else g.quad(f(v,i%2?.62:1),f(v+.39,.43),emblem(0,0),f(v-.39,.43),gold);
      }
      stud(emblem(0,0),.033,brass);
      line([[s*.242,1.52,-.102],side(1.34,.05),side(.944,.094)],.02,leather);
      const stirrup=(x,y)=>[s*.41+x,y,.117];
      line([stirrup(0,1.078),stirrup(-.089,.956),stirrup(-.09,.901),stirrup(.09,.901),stirrup(.089,.956),stirrup(0,1.078)],.012,brass);
      const collar=[[s*.18,1.53,.446],[s*.318,1.335,.618],[s*.289,1.082,.767],[s*.089,.99,.837],[0,.978,.841]];
      line(collar,.032,dark);
      if(high)for(const p of collar)stud([p[0]+s*.017,p[1],p[2]+.029],.019);
      if(high)for(let j=0;j<7;j++){
        const t=j/6,p=cloth(t,1);
        tube(p,[p[0]+s*.015,p[1]-.068,p[2]-.028],.009,j%2?brass:weave);
      }
      if(high)for(const v of [.78,.942])for(let j=0;j<18;j++){
        const trim=(a,w)=>{const p=cloth((j+a)/18,v+w*.012);p[0]+=.008*s;return p};
        g.quad(trim(0,0),trim(1,0),trim(1,1),trim(0,1),v>.8?brass:gold);
      }
    }
  }
  if(!low){
    sweep([[-.406,1.551,.228,.086],[-.31,1.528,.238,.072],[-.121,1.5,.193,.05],
      [.085,1.516,.176,.057],[.18,1.561,.202,.088],[.203,1.567,.175,.054]],leather);
    sweep([[-.419,1.565,.235,.045],[-.389,1.574,.226,.055]],brass);
    stud([0,.995,.865],.065,brass);
    for(const s of [-1,1]){
      // Chamfron colours continue over two banks of overlapping shoulder plates.
      const f=(u,v)=>[s*(.382-.087*u*u-.046*(v-.68)**2),1.39-.325*v-.028*u,.449+.353*u-.036*v];
      const n=high?7:3;
      for(let j=0;j<3;j++)for(let k=0;k<n;k++){
        const p=(a,b)=>f((k+a)/n,(j+b)/3);
        g.quad(p(0,0),p(1,0),p(1,.94),p(0,.94),j%2?iron:metal);
        g.quad(p(0,.94),p(1,.94),p(1,1),p(0,1),brass);
        if(high&&!(k%2))stud(p(.5,.79),.008);
      }
    }
  }
  g.bone(1);
  const neck=[[.492,1.21,.266,.33,-.69],[.613,1.371,.248,.315,-.72],[.69,1.486,.213,.304,-.77],
    [.765,1.594,.181,.266,-.808],[.83,1.696,.153,.235,-.78],[.91,1.779,.141,.19,-.73],
    [.993,1.837,.127,.143,-.65],[1.048,1.855,.055,.073,-.58]];
  sweep(low?[0,2,4,6,7].map(i=>neck[i]):neck,base);
  const mane=(t,s)=>[s*(.083+.156*t),2.024-.436*t+.083*sin(t*PI),.938-.644*t];
  for(let j=0,n=low?5:high?23:10;j<n;j++){
    const a=j/n,b=(j+1)/n,p=mane(a,0),q=mane(b,0);
    for(const s of [-1,1]){
      const tip=mane(a,s),r=mane(b,s);
      tip[1]-=.176;r[1]-=.176;
      g.quad(p,q,r,tip,hair);
      if(!low)g.tri(p,q,[r[0]+s*.042,r[1]-.059-.05*sin(j*1.4),r[2]-.095],j%3?hair:streak);
    }
  }
  if(!low)for(const s of [-1,1]){
    const f=(t,v)=>[s*(.246-.094*t+.017*sin(v*PI)),1.568+.286*t-.214*v,.455+.373*t+.269*v];
    for(let j=0,n=high?8:4;j<n;j++){
      const p=(t,v)=>f((j+t)/n,v);
      g.quad(p(0,0),p(.88,0),p(.88,1),p(0,1),j%2?iron:metal);
      g.quad(p(.88,0),p(1,0),p(1,1),p(.88,1),brass);
      if(high)stud(p(.65,.87),.012);
    }
  }
  g.bone(2);
  const head=[[.932,1.847,.051,.09,.57],[1.018,1.829,.135,.162,.63],[1.104,1.762,.163,.189,.688],
    [1.173,1.694,.136,.166,.724],[1.235,1.618,.109,.138,.743],[1.31,1.534,.094,.111,.751],
    [1.376,1.453,.102,.114,.792],[1.415,1.408,.109,.108,.837],[1.452,1.371,.082,.076,.868],
    [1.468,1.352,.026,.027,.87]];
  sweep(low?[0,1,2,5,7,9].map(i=>head[i]):head,j=>j>=(low?4:6)?muzzle:base);
  for(const s of [-1,1]){
    const ear=[s*.126,2.143,1.071];
    if(low){
      g.tri([s*.039,1.91,1.018],[s*.141,1.93,1.043],ear,shade);
      g.tri([s*.079,1.914,.96],[s*.141,1.93,1.043],ear,base);
    }else{
      sweep([[1.004,1.914,.045,.046,1.57,s*.082],[1.014,2.013,.045,.038,1.57,s*.096],
        [1.045,2.094,.028,.023,1.57,s*.116],[ear[2],ear[1],.002,.003,1.57,ear[0]]],base,high?10:5);
      g.tri([s*.074,1.994,1.052],[s*.131,2.002,1.044],[s*.121,2.112,1.067],shade);
      g.ball(s*.145,1.798,1.147,.029,.022,.032,'#181614',high?10:6,high?5:3);
      stud([s*.166,1.807,1.16],.006,'#e8d9bb');
      g.ball(s*.077,1.452,1.468,.019,.024,.033,'#221c1b',high?9:5,high?5:3);
      const strap=[[s*.113,1.958,1.021],[s*.173,1.758,1.064],[s*.142,1.639,1.181],[s*.107,1.424,1.401]];
      line(strap,.016,dark);
      line([[s*.098,1.398,1.326],[s*.115,1.51,1.354],[s*.069,1.548,1.419],[0,1.563,1.441]],.016,brass);
      stud(strap[1],.029);stud(strap[3],.024);
      if(high){
        line([[s*.096,1.401,1.424],[s*.066,1.373,1.488],[0,1.367,1.516]],.006,dark);
        line([[s*.159,1.821,1.119],[s*.17,1.828,1.15],[s*.154,1.818,1.184]],.008,shade);
        for(let i=0;i<7;i++){
          const a=i*PI*2/7,b=(i+1)*PI*2/7,p=q=>[s*.112,1.424+.035*cos(q),1.401+.035*sin(q)];
          tube(p(a),p(b),.006,brass);
        }
      }
    }
    const crest=[[0,1.956,1.122],[s*.128,1.879,1.152],[s*.104,1.852,1.238],[0,1.919,1.22]];
    g.quad(...crest,brass);
    g.quad(crest[3],crest[2],[s*.052,1.686,1.37],[0,1.621,1.41],metal);
  }
  if(!low)stud([0,1.877,1.26],.03,east?'#b5412b':'#d9a355');
  if(high)for(let i=0;i<13;i++){
    const x=(i-6)*.011;
    g.tri([x,2.016,.946],[x+.017,2.018,.963],[x+.014*sin(i),1.948+.008*sin(i*4),1.155-.12*Math.abs(x)],i%3?hair:streak);
  }
  g.bone(3);
  const tail=[[-.86,1.354,.046,.058,1.09],[-1.022,1.327,.081,.099,1.06],
    [-1.111,1.198,.098,.114,1.37],[-1.137,.941,.089,.108,1.48],
    [-1.174,.684,.071,.086,1.48],[-1.206,.467,.062,.062,1.45],[-1.259,.328,.012,.019,1.24]];
  sweep(low?[0,1,3,6].map(i=>tail[i]):tail,hair,low?4:high?12:7);
  if(!low)for(let i=0,n=high?19:6;i<n;i++){
    const x=.107*sin(i*2.36),z=.107*cos(i*2.36);
    const strand=t=>[x*(1-.42*t)+.027*sin(t*6+i),1.223-t*(.91+.085*sin(i)),-1.113+z*(1-.39*t)-.149*t*t];
    for(let j=0;j<4;j++){
      const a=strand(j/4),b=strand((j+1)/4);
      g.quad(a,[a[0]+.017,a[1],a[2]+.012],[b[0]+.012,b[1],b[2]+.011],b,i%3?hair:streak);
    }
  }
  for(let j=0;j<4;j++){
    const rear=j>>1,s=j%2?1:-1,x=s*.21,limb=horseLimbs[rear],id=4+j*4;
    const n=low?4:high?11:5;
    const bend=(i,t,r,d)=>[limb[i][1]*(1-t)+limb[i+1][1]*t,limb[i][0]*(1-t)+limb[i+1][0]*t,r,d,1.571,x];
    g.bone(id);
    const thigh=[bend(0,-.34,.082,.138),bend(0,.01,.142,.237),bend(0,.32,.14,.224),
      bend(0,.64,.132,.195),bend(0,.92,.112,.155),bend(0,1.10,.084,.109),bend(0,1.19,.017,.024)];
    if(rear){
      for(let i=1;i<6;i++){
        thigh[i][0]-=[0,.03,.07,.095,.068,.035][i];thigh[i][3]*=1.23;
      }
    }
    sweep(low?[thigh[0],thigh[2],thigh[4],thigh[5]]:thigh,base,n);
    g.bone(id+1);
    const arm=[bend(1,-.09,.054,.085),bend(1,.08,.093,rear?.157:.103),bend(1,.33,.083,rear?.142:.093),
      bend(1,.72,.053,.072),bend(1,.94,.055,.065),bend(1,1.02,.056,.066),bend(1,1.124,.028,.027)];
    arm[6][0]=limb[2][1];
    sweep(low?[arm[0],arm[1],arm[5]]:arm,base,n);
    g.bone(id+2);
    const shin=[bend(2,-.108,.029,.033),bend(2,.06,.054,.059),bend(2,.38,.036,.047),
      bend(2,.73,.034,.043),bend(2,.94,.047,.053),bend(2,1.038,.046,.046),bend(2,1.115,.029,.026)];
    const sock=(coat+j)%3===0?'#ddd3b9':shade;
    sweep(low?[shin[1],shin[5]]:shin,k=>k>2?sock:shade,n);
    if(!low){
      sweep([bend(2,.18,.054,.06),bend(2,.234,.054,.059),bend(2,.5,.047,.053),
        bend(2,.566,.046,.053)],k=>k===1?hem:brass,n);
    }
    g.bone(id+3);
    const z=limb[3][1];
    const hoof=[[z-.011,.197,.044,.048,1.571,x],[z+.021,.117,.05,.063,1.571,x],
      [z+.046,.088,.061,.066,1.571,x],[z+.065,.026,.074,.095,1.571,x],
      [z+.067,.004,.077,.096,1.571,x],[z+.068,.003,.001,.001,1.571,x]];
    sweep(low?[hoof[0],hoof[2],hoof[4]]:hoof,k=>k===0?sock:k>2?dark:'#3b3130',low?4:n);
  }
  // Each rein has its own deforming frame from the cheek to the rider's glove.
  for(const s of [-1,1]){
    g.bone(s<0?20:21);
    const p=(t,u)=>[s*.164*sin(PI*t),-.139*sin(PI*t)+u*.009,t];
    for(let j=0,n=low?2:high?19:6;j<n;j++){
      const a=j/n,b=(j+1)/n;
      g.quad(p(a,-1),p(a,1),p(b,1),p(b,-1),j===n-2?brass:dark);
    }
  }
}

const horseSeatFrame=new Float32Array(22*16);
const horseGloves=new WeakMap();
function horseEase(v){
  v=Math.max(0,Math.min(1,v));return v*v*(3-2*v);
}

// Multiply a local rotation and its pivot offset into a column-major palette.
// Source and target may alias; each row is consumed before it is overwritten.
function horseJoint(dst,id,src,parent,rx,ry,rz,x,y,z,X=x,Y=y,Z=z){
  const ca=Math.cos(rx),sa=Math.sin(rx),cb=Math.cos(ry),sb=Math.sin(ry),cc=Math.cos(rz),sc=Math.sin(rz);
  const m=id*16,p=parent*16;
  for(let j=0;j<3;j++){
    const a=src?src[p+j]:+(j===0),b=src?src[p+j+4]:+(j===1),c=src?src[p+j+8]:+(j===2);
    const h=a*cb-c*sb,w=a*sb+c*cb,q=b*ca+w*sa;
    const r=h*cc+q*sc,s=q*cc-h*sc,t=w*ca-b*sa;
    dst[m+j+12]=(src?src[p+j+12]:0)+a*X+b*Y+c*Z-r*x-s*y-t*z;
    dst[m+j]=r;dst[m+j+4]=s;dst[m+j+8]=t;
  }
  dst[m+3]=dst[m+7]=dst[m+11]=0;dst[m+15]=1;
}

// Slot 21 temporarily holds the yaw and roll shared by the whole animal.
// Vertical motion and pitch belong only to the sprung trunk, not planted feet.
function horseFrame(u,t,out){
  const a=u.stride||0,i=u.id||0,fall=u.fall||0;
  const w=(u.walk||0)*(1-horseEase(fall*4));
  const run=horseEase(((u.speed??w*5)-1.8)/2.7),gallop=run*w;
  const breath=Math.sin(t*1.89+2.61*i),sink=horseEase((fall-.08)/.7);
  const side=u.hitSide||(i%2?1:-1);
  const bounce=.055*gallop*Math.cos(a-5.09)-.021*(w-gallop)*Math.cos(4*a);
  const pitch=.012*breath*(1-w)+gallop*.066*Math.sin(a-1.84)+.012*w*Math.sin(2*a);
  const roll=1.53*horseEase((fall-.18)/.66),fold=horseEase((fall-.03)/.84);
  // Transfer support from the outer hooves to the flank as the legs tuck.
  const ground=Math.max(.531+.043*Math.sin(2*roll)+.016*(1-sink),
    (1.129-(.189+.066*side)*fold)*Math.cos(roll)+.288*Math.sin(roll));
  horseJoint(out,21,null,0,0,u.yaw||0,-side*roll,0,1.129,0,u.x,ground,u.z);
  horseJoint(out,0,out,21,pitch,0,.015*w*Math.sin(a),0,1.161,0,
    0,1.161+bounce+.005*breath-.056*(u.hurt||0),0);
  return run;
}

function horsePose(u,t,out){
  const {sin,cos,atan2,sqrt,hypot,PI,max,min}=Math;
  const a=u.stride||0,fall=u.fall||0,walk=(u.walk||0)*(1-horseEase(fall*4));
  const run=horseFrame(u,t,out),beat=t*1.82+(u.id||0)*2.64;
  const nod=.037*sin(beat)+walk*(.102*sin(a-.5)*run+.055*sin(2*a)*(1-run));
  horseJoint(out,1,out,0,nod+.29*horseEase(fall*2),.037*sin(.82*beat),0,0,1.275,.532);
  horseJoint(out,2,out,1,-nod*.57+.036*sin(beat*1.37)-.085*(u.hurt||0),.043*cos(beat),0,0,1.809,.995);
  horseJoint(out,3,out,0,.135+.4*walk+.066*sin(2*a)*walk,.115*sin(beat),.205*sin(beat*1.35)+.138*walk*sin(a),0,1.335,-.912);

  // A four-beat walk occupies two cycles per 4.4 m. At speed a hind foot,
  // diagonal pair and leading forefoot are followed by a suspension interval.
  // During stance both gaits advance the hoof exactly opposite ground speed.
  for(let j=0;j<4;j++){
    const rear=j>>1,s=(j%2?1:-1),x=s*.21,k=4+j*4;
    const [A,B,C,D]=horseLimbs[rear];
    let advance=0,lift=0,toe=0,fold=0;
    for(let fast=0;fast<2;fast++){
      const weight=walk*(fast?run:1-run);
      if(!weight)continue;
      const lead=(u.id||0)%2?j^1:j;
      const offset=fast?[.19,.379,0,.19][lead]:[.25,.75,0,.5][lead];
      const phase=a/(2*PI)*(fast?1:2)-offset,p=phase-Math.floor(phase);
      const duty=fast?.242:.526,stride=fast?4.4:2.2,half=.5*duty*stride;
      const v=max(0,(p-duty)/(1-duty)),arc=sin(PI*v),r=v*(1-v);
      const path=p<=duty?half-stride*p:-half+2*half*horseEase(v)
        -stride*(1-duty)*r*(1-2*v)/(1+15*r);
      advance+=weight*path;
      lift+=weight*arc*arc*(fast?(rear?.23:.273):.116);
      toe+=weight*arc*(.26+.56*cos(PI*v))*(fast?1:.6);
      fold+=weight*arc*(1-.58*(v-.5));
    }
    const settle=horseEase((fall-.03)/.84);
    const dz=D[1]+advance+s*.035*(1-walk)+settle*(rear?.18:-.18);
    const dy=.166*cos(toe)+max(.163*sin(toe),-.034*sin(toe))+lift+settle*(.19+.066*s);
    // Express the moving shoulder/hip in the ground frame using its inverse.
    const ax=out[0]*x+out[4]*A[0]+out[8]*A[1]+out[12]-out[348];
    const ay=out[1]*x+out[5]*A[0]+out[9]*A[1]+out[13]-out[349];
    const az=out[2]*x+out[6]*A[0]+out[10]*A[1]+out[14]-out[350];
    const y=ax*out[340]+ay*out[341]+az*out[342],z=ax*out[344]+ay*out[345]+az*out[346];
    const lower=hypot(C[0]-D[0],C[1]-D[1]);
    const slant=atan2(dz-z,y-dy)+(rear?.29:.075)+fold*(rear?.591:-1.18);
    const cy=dy+lower*cos(slant),cz=dz-lower*sin(slant);
    const front=hypot(B[0]-A[0],B[1]-A[1]),back=hypot(C[0]-B[0],C[1]-B[1]);
    const Y=cy-y,Z=cz-z,len=max(.001,hypot(Y,Z));
    const ext=max(1,len/(front+back-.001));
    const proj=((front*front-back*back)*ext*ext+len*len)/(2*len);
    const bend=sqrt(max(0,front*front*ext*ext-proj*proj))*(rear?1:-1);
    const by=y+(proj*Y+bend*Z)/len,bz=z+(proj*Z-bend*Y)/len;
    function limb(id,P,Q,h,b,H,B){
      const angle=atan2(B-b,H-h)-atan2(Q[1]-P[1],Q[0]-P[0]);
      horseJoint(out,id,out,21,angle,0,0,x,P[0],P[1],x,h,b);
      if(ext>1&&id<k+2){
        const m=16*id;
        for(let j=0;j<3;j++){
          const Y=out[m+4+j]*(ext-1),Z=out[m+8+j]*(ext-1);
          out[m+4+j]+=Y;out[m+8+j]+=Z;out[m+12+j]-=Y*P[0]+Z*P[1];
        }
      }
    }
    limb(k,A,B,y,z,by,bz);
    limb(k+1,B,C,by,bz,cy,cz);
    limb(k+2,C,D,cy,cz,dy,dz);
    horseJoint(out,k+3,out,21,toe,0,0,x,D[0],D[1],x,dy,dz);
  }

  // The rein's local Z spans precisely between its endpoints. Its own curved
  // cross-section supplies slack while the rider turns and the head nods.
  const hand=horseGloves.get(u);
  for(let s=-1;s<=1;s+=2){
    const m=(s<0?20:21)*16;
    for(let k=0;k<3;k++){
      const from=s*.109*out[32+k]+1.424*out[36+k]+1.401*out[40+k]+out[44+k];
      const to=hand?hand[k]:.1*out[k]+1.91*out[4+k]+.29*out[8+k]+out[12+k];
      out[m+k]=out[k];out[m+k+4]=out[k+4];out[m+k+8]=to-from;out[m+k+12]=from;
    }
    out[m+3]=out[m+7]=out[m+11]=0;out[m+15]=1;
  }
  return out;
}

// Keep the original torso gestures, but move their common pivot onto the
// saddle. The rider's two legs use a separate, fixed stirrup constraint.
function seatRider(u,t,out){
  const rig=horseSeatFrame;
  horseFrame(u,t,rig);
  const slot=u.slot??1,dh=slot?-.032-.022*(slot%3):0,hip=.971+dh;
  const width=.133+.011*(slot%3);
  const step=[.096,-.054,.115,-.096,.049,-.126,.043,-.058,.075][slot];
  const ride=(u.walk||0)*(1-horseEase(4*(u.fall||0))),a=u.stride||0;
  const rise=.043*ride*Math.sin(a+.61)**2;
  horseJoint(rig,1,rig,0,.072+ride*(.065+.043*Math.cos(a)),0,0,0,0,0,0,1.64+rise,-.1);
  horseJoint(rig,2,rig,1,0,-(u.yaw||0),0,out[12]+out[4]*hip,
    out[13]+out[5]*hip,out[14]+out[6]*hip,0,0,0);
  for(let j=0;j<22;j++){
    if(j>=2&&j<=10)continue;
    for(let p=16*j;p<16*j+16;p+=4){
      const x=out[p],y=out[p+1],z=out[p+2],w=out[p+3];
      for(let i=0;i<3;i++)out[p+i]=rig[32+i]*x+rig[36+i]*y+rig[40+i]*z+rig[44+i]*w;
    }
  }
  horseJoint(out,2,rig,0,.044,0,0,0,hip,0,0,1.64+rise,-.1);
  for(let s=-1;s<=1;s+=2){
    const id=s<0?3:7,x=s*width,z=s*step,k=s*(width-.014);
    const H=1.64+rise,K=1.39+rise*.5;
    // Rotate each bind axis onto its seated axis by the shortest arc.
    function fit(id,px,py,pz,bx,by,bz,tx,ty,tz,qx,qy,qz){
      let X=by*qz-bz*qy,Y=bz*qx-bx*qz,Z=bx*qy-by*qx;
      let W=Math.hypot(bx,by,bz)*Math.hypot(qx,qy,qz)+bx*qx+by*qy+bz*qz;
      const r=1/Math.hypot(X,Y,Z,W);X*=r;Y*=r;Z*=r;W*=r;
      const m=16*id;
      for(let i=0;i<3;i++){
        const a=rig[i],b=rig[i+4],c=rig[i+8];
        const l=a*(1-2*(Y*Y+Z*Z))+b*2*(X*Y+Z*W)+c*2*(X*Z-Y*W);
        const h=a*2*(X*Y-Z*W)+b*(1-2*(X*X+Z*Z))+c*2*(Y*Z+X*W);
        const v=a*2*(X*Z+Y*W)+b*2*(Y*Z-X*W)+c*(1-2*(X*X+Y*Y));
        out[m+i]=l;out[m+i+4]=h;out[m+i+8]=v;
        out[m+i+12]=rig[i+12]+tx*a+ty*b+tz*c-px*l-py*h-pz*v;
      }
      out[m+3]=out[m+7]=out[m+11]=0;out[m+15]=1;
    }
    fit(id,.098*s,hip,0,k-.098*s,.507-hip,.92*z,.126*s,H,-.1,.278*s,K-H,.226);
    fit(id+1,k,.507,z*.92,x-k,-.357,.08*z,.404*s,K,.126,.008*s,1.057-K,-.068);
    horseJoint(out,id+2,rig,0,-.061,s*.085,0,x,.15,z,.412*s,1.057,.058);
    horseJoint(out,id+3,rig,0,-.296,s*.316,0,k,.507,z*.92,.404*s,K,.126);
  }
  let hand=horseGloves.get(u);
  if(!hand){hand=new Float32Array(3);horseGloves.set(u,hand)}
  for(let i=0;i<3;i++)hand[i]=.302*out[256+i]+(1.044+.032*Math.sin(slot*4.3)+dh)*out[260+i]+
    .295*out[264+i]+out[268+i];
  return out;
}
