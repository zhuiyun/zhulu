// 22 column-major matrices, each mapping bind-pose vertices directly into world space.
// 0 chest, 1 helmet, 2 pelvis, 3..10 legs, 11..17 arms and shield, 18..21 garments.
function soldierPose(u,t,out) {
  const {sin,cos,PI,hypot,min,max,sqrt,abs}=Math;
  const ease=x=>{x=min(1,max(0,x));return x*x*(3-2*x)};
  const ramp=(x,l,r)=>ease((x-l)/(r-l));
  const arc=(x,l,m,n,r)=>ramp(x,l,m)*(1-ramp(x,n,r));
  const i=u.slot??0,dh=i?-.032-.022*(i%3):0;
  const step=[.096,-.054,.115,-.096,.049,-.126,.043,-.058,.075][i];
  const hip=.971+dh,width=.133+.011*(i%3);
  const archer=u.role===4,rider=u.role===3,pike=u.role===5;
  const style=u.style||0,shield=archer||pike||!rider&&style===2,wide=!shield&&style===1;
  const a=u.stride||0, yaw=u.yaw||0,cy=cos(yaw),sy=sin(yaw);
  const fall=u.fall||0,side=u.hitSide||((u.id??0)%2?1:-1);
  const alive=1-ramp(fall,0,.31);
  const f=u.swing||0,hurt=u.hurt||0;
  const block=(u.block||0)*alive,dodge=(u.dodge||0)*alive;
  const intent=max(u.ready||0,block,dodge,arc(f,0,.17,.78,1));
  const ready=intent*alive,walk=(u.walk||0)*alive;
  const beat=t*(1.82+.047*((u.id||0)%5))+(u.id||0)*2.37;
  const breathe=sin(beat)*alive,cycle=cos(a)*walk;
  const crew=u.role===8?alive:0,bracing=crew*(u.push||0);
  // Anticipation, foot plant, action and follow-through have distinct timing.
  const draw=archer?arc(f,.046,.374,.58,.94)*alive:0;
  const wind=arc(f,.016,.235,.267,.451)*alive*(archer?.15:1);
  const stride=arc(f,.126,.448,.646,.976)*alive*(archer||rider?0:1);
  const drive=arc(f,.216,.488,.546,.914)*alive*(archer?0:rider?.36:1);
  const reach=arc(f,.28,.511,.58,.914)*alive*(archer?0:rider?.72:1);
  const through=arc(f,.495,.636,.657,.949)*alive*(archer?.18:1);
  const stop=(u.parry?1:0)*arc(f,.5,.585,.595,.858)*alive;
  const recoil=arc(hurt,.026,.76,.83,1)*alive;
  const snap=arc(hurt,.21,.62,.73,1)*alive;
  const squash=arc(hurt,0,.34,.49,.81)*alive;
  const stagger=arc(fall,0,.118,.194,.39);
  const knees=ramp(fall,.134,.544),collapse=ramp(fall,.393,.821);
  const land=ramp(fall,.543,.86),settle=ramp(fall,.69,.985);
  const bounce=arc(fall,.816,.873,.883,.971);
  const release=arc(fall,.1,.308,.421,.663);
  const fadeFeet=ramp(fall,0,.145);
  const shift=.017*ready-.048*wind+(shield?.208:.169)*drive+.033*through
    -.081*stop-.052*block-.111*recoil-.08*dodge-.106*stagger-.154*knees-.37*collapse-.024*draw+
    crew*.05-.029*bracing;
  const sway=.025*walk*sin(a)+.004*breathe+.012*ready*sin(beat*.71)
    +(shield?1:-1)*(.066*drive-.048*wind)+side*(.129*dodge+.061*recoil+.113*release+.233*collapse);
  const twistDir=shield?-1:1;
  const hipTurn=-.075*ready-.056*cycle+twistDir*(-.087*wind+.195*drive+.075*through-.097*stop)
    -.107*block+side*(.061*recoil+.068*dodge-.369*collapse)-.243*draw;
  const hipTilt=.042*ready+.07*drive-.06*recoil-.16*stagger-.34*knees-.886*collapse+.099*bounce;
  const hipRoll=.024*cycle-.062*side*(recoil+dodge)-.152*side*collapse;
  const drop=(.061+.038*cos(2*a))*walk+(.092-.041*walk)*ready+.047*wind+
    .055*drive+.027*through+.058*block+.092*dodge+.064*squash+.006*(1-breathe)*alive+
    crew*(.067-.027*walk)+.043*bracing;

  // Local pivot rotation in Y-X-Z order, multiplied directly into the palette.
  // No temporary matrices, joint objects, or per-frame hierarchy allocations.
  function joint(id,parent,px,py,pz,rx=0,ry=0,rz=0,tx=0,ty=0,tz=0){
    const a=cos(rx),b=sin(rx),c=cos(ry),d=sin(ry),e=cos(rz),f=sin(rz);
    const xx=c*e+d*b*f,xy=a*f,xz=-d*e+c*b*f;
    const yx=-c*f+d*b*e,yy=a*e,yz=d*f+c*b*e;
    const zx=d*a,zy=-b,zz=c*a;
    const m=id*16,p=parent*16;
    for(let j=0;j<3;j++){
      const X=parent<0?+(j===0):out[p+j];
      const Y=parent<0?+(j===1):out[p+4+j];
      const Z=parent<0?+(j===2):out[p+8+j];
      const ax=X*xx+Y*xy+Z*xz,ay=X*yx+Y*yy+Z*yz,az=X*zx+Y*zy+Z*zz;
      out[m+j]=ax;out[m+4+j]=ay;out[m+8+j]=az;
      out[m+12+j]=(parent<0?0:out[p+12+j])+(X-ax)*px+(Y-ay)*py+(Z-az)*pz+X*tx+Y*ty+Z*tz;
    }
    out[m+3]=out[m+7]=out[m+11]=0;out[m+15]=1;
  }

  // Rigid shortest-arc alignment of a bind segment to the two joint locations.
  // Both endpoints are given in the character's forward frame, before world yaw.
  function align(id,x,y,z, ax,ay,az, px,py,pz, bx,by,bz) {
    const A=hypot(ax,ay,az),B=hypot(bx,by,bz);
    let X=ay*bz-az*by,Y=az*bx-ax*bz,Z=ax*by-ay*bx,W=A*B+ax*bx+ay*by+az*bz;
    let l=hypot(X,Y,Z,W);
    if(l<1e-10){X=-ay;Y=ax;Z=W=0;l=hypot(X,Y)||1}
    X/=l;Y/=l;Z/=l;W/=l;
    const m=id*16;
    for(let k=0;k<3;k++){
      const r=k===0?1-2*(Y*Y+Z*Z):k===1?2*(X*Y-Z*W):2*(X*Z+Y*W);
      const s=k===0?2*(X*Y+Z*W):k===1?1-2*(X*X+Z*Z):2*(Y*Z-X*W);
      const t=k===0?2*(X*Z-Y*W):k===1?2*(Y*Z+X*W):1-2*(X*X+Y*Y);
      out[m+k*4]=cy*r+sy*t;
      out[m+k*4+1]=s;
      out[m+k*4+2]=cy*t-sy*r;
      out[m+k*4+3]=0;
    }
    out[m+12]=u.x+cy*px+sy*pz-out[m]*x-out[m+4]*y-out[m+8]*z;
    out[m+13]=py-out[m+1]*x-out[m+5]*y-out[m+9]*z;
    out[m+14]=u.z+cy*pz-sy*px-out[m+2]*x-out[m+6]*y-out[m+10]*z;
    out[m+15]=1;
  }

  // Plant the feet first. A full walking cycle advances 1.36 m. The swing
  // curve matches the ground velocity at both toe-off and heel strike.
  let height=(hip-drop)*(1-fadeFeet)+(hip-.105-.023*stagger-.271*knees-(hip-.588)*collapse+.024*bounce)*fadeFeet;
  const ca=cos(hipTurn),sa=sin(hipTurn),ct=cos(hipTilt),st=sin(hipTilt);
  const rr=sin(hipRoll),cr=cos(hipRoll);
  // Blend the walk into a planted stance before handing off the airborne foot.
  const travelLift=(walk+(max(0,2*walk-1)-walk)*arc(f,.01,.12,.974,1))*(1-ramp(fall,0,.061));
  const hipX=.098*(ca*cr+sa*st*rr),hipY=.098*ct*rr,hipZ=.098*(-sa*cr+ca*st*rr);
  for(let s=-1;s<=1;s+=2){
    const j=s<0?3:7,b=(j+2)*16;
    const front=s===(shield?1:-1),trailing=s===side;
    const footPhase=a/(2*PI)+(s<0?.5:0);
    const p=footPhase-Math.floor(footPhase),v=max(0,p*2-1),air=sin(PI*v);
    const path=p<.5?.34-p*1.36:-.34+.68*(ease(v)-v*(1-v)*(1-2*v));
    const lift=front&&!archer&&!rider?(arc(f,.128,.248,.27,.426)+arc(f,.653,.774,.806,.971))*(1-ease(walk*2))*(1-ramp(fall,0,.061)):0;
    const stepOut=front?stride*(shield?.202:.541):0;
    const skid=trailing?arc(fall,.061,.179,.198,.37):arc(fall,.56,.659,.704,.802);
    let tx=s*(width+.041*ready+.029*stride)*(1-walk)+s*.121*walk;
    let tz=(s*step*(1-ready)+s*.173*ready+stepOut)*(1-walk)+path*walk;
    let toe=(.379*sin(PI*v*1.66)-.044)*air*travelLift+.106*lift*(f<.5?1:-1);
    let heel=.116*air*travelLift+.073*lift;
    // A last recovery step, then a heel slide as the hips lose height.
    tx+=(s*(width+.041)-tx)*fadeFeet+s*(trailing?.155:.033)*release+.103*side*settle;
    tz+=(s*.173-tz)*fadeFeet;
    tz+=(trailing?(-.315-s*.173)*ramp(fall,.067,.359):0);
    tz+=(trailing?.224:-s*.173+.063)*ramp(fall,.495,.887);
    toe+=.118*skid-(trailing?.41:.86)*settle;
    heel+=.089*skid;
    const ty=.156*cos(toe)+max(.207*sin(toe),-.095*sin(toe))+heel;
    const footTurn=s*(.076*ready-.105*walk+.174*settle);
    joint(j+2,-1,s*width,.15,s*step,toe,yaw+footTurn,0,
      u.x+cy*tx+sy*tz-s*width,ty-.15,u.z+cy*tz-sy*tx-s*step);
    // Temporarily store the ankle in the homogeneous padding of its matrix.
    out[b+3]=tx;out[b+7]=ty;out[b+11]=tz;
    const dx=tx-sway-s*hipX,dz=tz-shift-s*hipZ;
    const upper=hypot(width-.112,hip-.507,step*.92),lower=hypot(.014,.357,step*.08);
    const limit=upper+lower-.001;
    height=min(height,ty-s*hipY+sqrt(max(0,limit*limit-dx*dx-dz*dz)));
  }
  joint(2,-1,0,hip,0,hipTilt,yaw+hipTurn,hipRoll,
    u.x+cy*sway+sy*shift,height-hip,u.z-sy*sway+cy*shift);
  for(let s=-1;s<=1;s+=2){
    const leg=s<0?3:7,b=(leg+2)*16,x=s*.098,z=s*step,k=s*(width-.014);
    const hx=sway+s*hipX,hy=height+s*hipY,hz=shift+s*hipZ;
    const dx=out[b+3]-hx,dy=out[b+7]-hy,dz=out[b+11]-hz;
    out[b+3]=out[b+7]=out[b+11]=0;
    // Intersect the upper/lower limb spheres and choose a knee pole in
    // the plane of the foot, rotating the pole up as the figure settles.
    const len=max(.001,hypot(dx,dy,dz)),U=hypot(k-x,hip-.507,z*.92),L=hypot(.014,.357,z*.08);
    const along=(U*U-L*L+len*len)/(2*len),bend=sqrt(max(0,U*U-along*along));
    const qx=s*(.1+.157*ready+.287*collapse),qy=.94*collapse,qz=1-.817*collapse;
    const proj=(qx*dx+qy*dy+qz*dz)/(len*len);
    const px=qx-proj*dx,py=qy-proj*dy,pz=qz-proj*dz;
    const mul=bend/(hypot(px,py,pz)||1);
    const vx=dx*along/len+px*mul,vy=dy*along/len+py*mul,vz=dz*along/len+pz*mul;
    align(leg,x,hip,0,k-x,.507-hip,z*.92,hx,hy,hz,vx,vy,vz);
    align(leg+1,k,.507,z*.92,s*.014,-.357,z*.08,hx+vx,hy+vy,hz+vz,dx-vx,dy-vy,dz-vz);
    align(leg+3,k,.507,z*.92,s*width-x,.15-hip,z,hx+vx,hy+vy,hz+vz,dx,dy,dz);
  }

  // The belt follows the pelvis. At the waist the chest can turn independently,
  // with a delayed turn through the shoulders, then a shorter head reaction.
  const pitch=.075*walk+.10*ready+.01*breathe-.068*wind+(.135+.044*shield)*reach+
    .04*through-.121*stop-.16*recoil+.067*squash+.076*dodge+.037*block-
    .316*stagger+.206*release-(rider?.276:1.726)*land+.102*bounce-.104*draw+(rider?.054*walk*sin(2*a):0)+
    crew*(.27+.048*walk-.017*(u.crewSide||0))-.043*bracing;
  const twist=.081*cycle-.08*ready+twistDir*(-(wide?.512:.279)*wind+
    (wide?.64:shield?.35:.38)*reach+(wide?.275:.082)*through-.224*stop)-
    .235*block+side*(.203*recoil+.167*dodge+.105*stagger-.383*collapse)-.676*draw;
  const lean=-.025*walk*sin(a)+twistDir*(.067*reach-.047*wind)-
    side*(.155*recoil+.267*dodge+.19*release+.183*collapse)+.042*block-(rider?.142*reach:0);
  const lift=.005*breathe;
  joint(0,-1,0,hip+.097,0,pitch,yaw+twist,lean,
    u.x+cy*sway+sy*shift+.097*out[36],height-hip+.097*(out[37]-1)+lift,
    u.z-sy*sway+cy*shift+.097*out[38]);
  joint(1,0,0,1.567+dh,.012,
    -.66*pitch*alive+.044*ready+.024*breathe-.142*snap+.099*squash-.153*stagger+.26*release+.132*settle-.074*bounce,
    -.711*twist*alive+.068*alive*sin(beat*.68)*(1-ready)+side*(.11*snap-.304*settle)+.175*draw-
    crew*side*(.165+.082*sin(beat*.74)),
    -.55*lean*alive-.092*side*(snap+stagger)-.13*side*land);

  poseArms(u,t,out,joint,align);
  joint(18,0,0,1.522+dh,-.108,.127*walk+.029*sin(beat*1.7)*alive+.085*drive-.095*pitch,
    .047*sin(beat*1.06)*alive-.291*twist*alive,.049*walk*sin(a-.75)-.061*side*release);
  if(!archer){
    joint(19,13,-.402,1.321+dh,.236,.084*cycle-.055*reach+.11*land,0,.02*breathe);
    joint(20,19,-.402,2.913+dh,.239,0,(.113*sin(beat*1.73)+.082*walk*sin(a))*alive,.025*breathe)
  }
  joint(21,1,0,1.85+dh,0,.093*sin(beat*1.88)*alive+.148*through+.106*walk*sin(2*a-.8)-.174*recoil,
    .124*sin(beat*1.38)*alive,-.085*side*(snap+stagger));
  return out;
}
