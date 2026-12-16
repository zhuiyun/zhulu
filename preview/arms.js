// The two action curves describe the hand in the moving character frame.
// Time, local wrist position, pitch and yaw. Interpolate continuously through
// the middle keys, then let the elbow solver enforce the proportions of the mesh.
const gestureKeys=[
 [[0,-.34,1.17,.34,.32,-.21],[.17,-.47,1.43,.20,-.05,-.36],
  [.285,-.42,1.65,.04,-.88,-.21],[.38,-.36,1.74,.29,-.24,.13],
  [.45,-.30,1.57,.55,.61,.21],[.50,-.22,1.31,.65,1.55,.25],
  [.565,-.115,1.06,.68,2.03,.49],[.69,-.19,.98,.51,2.24,.78],
  [.83,-.39,1.05,.37,1.38,.14],[1,-.34,1.17,.34,.32,-.21]],
 [[0,-.34,1.17,.34,.32,-.21],[.17,-.57,1.27,.05,1.24,-1.42],
  [.31,-.64,1.38,-.09,1.82,-1.98],[.39,-.66,1.38,.28,1.41,-1.05],
  [.46,-.47,1.32,.57,1.33,-.26],[.50,-.30,1.21,.68,1.46,.32],
  [.6,.015,1.08,.65,1.88,1.1],[.695,.035,1.00,.51,1.94,1.42],
  [.84,-.30,1.09,.43,1.23,.27],[1,-.34,1.17,.34,.32,-.21]]
];
function poseArms(u,t,out,joint,align){
 const {sin,cos,hypot,sqrt,max,min}=Math;
 const off=u.slot?-.032-.022*(u.slot%3):0,grip=.032*sin(u.slot*4.3);
 const yaw=u.yaw||0,cy=cos(yaw),sy=sin(yaw);
 const ease=x=>{x=min(1,max(0,x));return x*x*(3-2*x)};
 const ramp=(a,b,x)=>ease((x-a)/(b-a)),mix=(a,b,s)=>a+(b-a)*s;
 const beat=t*(1.82+.047*(u.id%5))+u.id*2.37,fall=u.fall||0;
 const ready=u.ready||0,w=u.walk||0,f=u.swing||0,kind=u.style||0;
 const shield=kind===2,covered=!!u.parry,block=u.block||0;
 const recoil=sin(Math.PI*(u.hurt||0)),dodge=u.dodge||0;
 const swing=cos(u.stride||0)*w,breath=sin(beat);
 const wind=ramp(.02,.28,f)*(1-ramp(.3,.48,f));
 const forward=ramp(.29,.495,f)*(1-ramp(.54,.88,f));
 const check=covered?ramp(.492,.56,f)*(1-ramp(.58,.84,f)):0;
 const motion=ramp(0,.14,f)*(1-ramp(.83,1,f));
 const get=(keys,p)=>{
  let k=1;
  while(k<keys.length-1&&p>keys[k][0])k++;
  const a=keys[k-1],b=keys[k],prev=keys[max(0,k-2)],next=keys[min(keys.length-1,k+1)];
  const d=b[0]-a[0],q=(p-a[0])/d,h=q*q*(3-2*q);
  const v=[];
  for(let j=1;j<=5;j++){
   const m=(b[j]-prev[j])/(b[0]-prev[0]),n=(next[j]-a[j])/(next[0]-a[0]);
   v.push(mix(a[j],b[j],h)+d*q*(1-q)*(m*(1-q)-n*q))
  }
  return v
 };
 // The arm is a pair of rigid segments. Solve from the shoulder position
 // after spine rotation. The pole follows the outer elbow, not a fixed axis.
 function arm(s,x,y,z,pitch,turn,roll){
  const flag=s<0&&u.slot===7,idx=s<0?11:14;
  const ax=.226*s,ay=1.467+off,az=-.008;
  const bx=s*.285,by=1.166+off,bz=.011;
  const cx=s>0?.294:flag?-.402:-.312,cz=s>0?.249:flag?.239:.263;
  const hy=s>0?1.057+grip:flag?1.264:1.104;
  const dy=hy+off;
  const xx=out[0]*ax+out[4]*ay+out[8]*az+out[12]-u.x;
  const yy=out[1]*ax+out[5]*ay+out[9]*az+out[13];
  const zz=out[2]*ax+out[6]*ay+out[10]*az+out[14]-u.z;
  const X=cy*xx-sy*zz,Z=sy*xx+cy*zz;
  const drop=ramp(.082,.79,fall),lean=ramp(.13,.36,fall)*(1-ramp(.43,.8,fall));
  x=mix(x+.12*lean*s,X+s*.418,drop);
  y=mix(y+off+.007*breath+.085*lean,.119+.026*s,drop);
  z=mix(z,Z+.16,drop);
  pitch=mix(pitch,flag?-1.45:1.54,drop);
  turn=mix(turn,s*1.17,drop);roll=mix(roll,0,drop);
  let dx=x-X,dY=y-yy,dz=z-Z;
  const upper=hypot(ax-bx,ay-by,az-bz),lower=hypot(bx-cx,by-dy,bz-cz);
  const d=max(.0001,hypot(dx,dY,dz)),len=max(.158,min(upper+lower-.001,d));
  dx/=d;dY/=d;dz/=d;
  const mid=(upper*upper-lower*lower+len*len)/(2*len),alt=sqrt(max(0,upper*upper-mid*mid));
  const lifted=u.role===4&&s<0?motion:0;
  const tx=s*(.41+.45*wind+.41*lifted),ty=-1+1.38*lifted,tz=-.34-.33*lifted;
  const along=tx*dx+ty*dY+tz*dz;
  const px=tx-along*dx,py=ty-along*dY,pz=tz-along*dz;
  const h=alt/(hypot(px,py,pz)||1);
  const ex=dx*mid+px*h,ey=dY*mid+py*h,ez=dz*mid+pz*h;
  align(idx,ax,ay,az,bx-ax,by-ay,bz-az,X,yy,Z,ex,ey,ez);
  align(idx+1,bx,by,bz,cx-bx,dy-by,cz-bz,X+ex,yy+ey,Z+ez,dx*len-ex,dY*len-ey,dz*len-ez);
  x=X+dx*len;y=yy+dY*len;z=Z+dz*len;
  joint(idx+2,-1,cx,dy,cz,pitch,yaw+turn,roll,
   u.x+cy*x+sy*z-cx,y-dy,u.z-sy*x+cy*z-cz);
 }
 // Additional companies reuse the two-link solution. Compute prop endpoints
 // from the final palm transforms so a clamped wrist never opens a visible gap.
 function palm(id,h=0,z=0){
  const m=id*16,left=id===16;
  const x=left?.302:-.318,y=(left?1.044+grip:1.089)+off+h,b=(left?.295:.329)+z;
  const X=out[m]*x+out[m+4]*y+out[m+8]*b+out[m+12]-u.x;
  const Z=out[m+2]*x+out[m+6]*y+out[m+10]*b+out[m+14]-u.z;
  return [cy*X-sy*Z,out[m+1]*x+out[m+5]*y+out[m+9]*b+out[m+13],sy*X+cy*Z]
 }
 function span(id,p,q,elastic=false){
  const x=q[0]-p[0],y=q[1]-p[1],z=q[2]-p[2];
  align(id,0,0,0,0,1,0,p[0],p[1],p[2],x,y,z);
  if(elastic){
   const length=hypot(x,y,z);
   for(let i=4;i<=6;i++)out[16*id+i]*=length
  }
 }
 if(u.role===8){
  const side=u.crewSide||1;
  for(const s of [-1,1]){
   const outer=s===side,post=outer&&u.covered;
   const x=side*(outer?(post?.72:.783):.382)-(u.railX??side*.56);
   const y=(post?1.219+.049*side:outer?.792:.769)+(u.railY||0);
   const z=(u.railZ??2.29)-(post?1.586:outer?1.896:1.799);
   arm(s,x-(s>0?.008:-.006),y-off+(s>0?.013:.015)-.007*breath,
     z-(s>0?.046:.066),0,0,0)
  }
  joint(17,16,0,0,0);
  return
 }
 if(u.role===3){
  const arc=ramp(.11,.355,f)*(1-ramp(.37,.586,f));
  const sweep=ramp(.33,.609,f)*(1-ramp(.674,.974,f));
  const gallop=sin((u.stride||0)*2-.47)*w;
  arm(1,.092,1.278+.018*gallop-.045*recoil,.304,.006,-.044,.08);
  arm(-1,-.374-.195*arc-.06*sweep,1.251+.478*arc-.196*sweep+.027*gallop,
    .232-.173*arc+.422*forward-.09*check,.176-.846*arc+2.131*sweep+.05*gallop,
    -.523-.398*arc+.758*sweep,.157-.176*arc);
  joint(17,16,0,0,0);
  return
 }
 if(u.role===4){
  const raise=ramp(.009,.295,f)*(1-ramp(.644,.975,f));
  const draw=ramp(.151,.447,f)*(1-ramp(.5,.588,f));
  const loose=ramp(.487,.573,f)*(1-ramp(.675,.944,f));
  const bob=.05*swing*(1-motion);
  arm(1,.341-.214*raise,1.11+.351*raise+.033*draw-.052*recoil,
    .287+.267*raise+.068*draw-.113*recoil-bob,
    .384*(1-raise)-.057*loose,.147*(1-raise),-.672+.579*raise+.047*swing);
  arm(-1,-.283+.334*raise-.131*draw-.318*loose,
    1.071+.376*raise+.045*draw+.057*loose+.061*ready*(1-raise),
    .18+.167*raise-.226*draw-.33*loose+bob,-.116-.144*draw,.122-.288*draw-.38*loose,.121*motion);
  const z=.106*sin(1.51*Math.PI)-.092;
  const top=palm(16,.696,z),bottom=palm(16,-.696,z);
  const start=palm(16,0,z),hand=palm(13);
  const pull=ramp(.175,.31,f)*(1-ramp(.50,.54,f))*(1-ramp(0,.2,fall));
  const node=start.map((v,j)=>mix(v,hand[j],pull));
  node[2]+=.018*sin((f-.54)*116)*ramp(.54,.557,f)*(1-ramp(.568,.65,f));
  span(19,node,top,true);span(20,node,bottom,true);
  span(17,node,palm(16,.021,0));
  if(f<.24||f>.5||fall>.08)out.fill(0,17*16,17*16+12);
  return
 }
 if(u.role===5){
  const thrust=ramp(.254,.497,f)*(1-ramp(.567,.89,f));
  const carry=max(ready,motion);
  const rock=.048*swing*(1-motion);
  arm(1,-.131+.019*carry-.038*thrust,1.419-.085*carry-.103*thrust-.082*recoil+rock,
    .29+.122*carry+.344*thrust-.105*wind-.079*check,-.19-.172*thrust,-.28,.07);
  arm(-1,-.207-.092*carry+.111*thrust,.994+.042*carry+.131*thrust+.044*wind+rock,
    .214-.156*carry+.285*thrust-.127*wind-.077*check,-.49+.23*thrust,.115,-.09);
  const p=palm(16),q=palm(13);
  span(17,p,p.map((v,j)=>2*v-q[j]));
  return
 }
 if(u.slot===7){
  arm(-1,-.424,.063*swing+1.262-.107*ready,.242+.065*swing,-.049*w,.034*breath,0)
 }else{
  let x=-.353-.047*ready,y=1.016+ready*.16+.054*swing,z=.191+.16*ready+.126*swing;
  let pitch=1.97-1.61*ready+.19*swing+.02*breath,turn=-.42+.22*ready;
  if(shield){x-=.105*forward;y+=.104*wind;z-=.194*forward;pitch-=.63*forward}
  else if(f>0){
   const v=get(gestureKeys[kind],f);
   const vary=(u.variation??.5)-.5;
   x=mix(x,v[0]-.135*check+.08*wind*vary,motion);
   y=mix(y,v[1]+.238*check+.13*vary*wind,motion);
   z=mix(z,v[2]-.236*check+.48*forward*((u.gap||1.5)-1.49),motion);
   pitch=mix(pitch,v[3]-.91*check+.20*vary*wind,motion);
   turn=mix(turn,v[4]-(kind?.95:.38)*check,motion)
  }
  arm(-1,x-.05*recoil,y-.145*recoil-.086*dodge,z-.165*block-.16*dodge,
    pitch+.50*recoil,turn-.16*recoil,.041*sin(beat))
 }
 const push=shield?forward:0,back=shield?0:forward;
 const x=.316-.118*ready-.165*block+.194*back-.168*push+.04*recoil;
 const y=1.032+.17*ready+grip+.157*block+.058*wind+.025*push+.071*recoil-.081*dodge;
 const z=.25+.144*ready-.08*swing+.041*block+.542*push-.187*back-.132*check-.142*recoil-.093*wind;
 arm(1,x,y,z,-.055-.167*block+.084*push,.135-.19*ready+.22*back,-.043+.052*breath);
 const bindYaw=u.slot%2?.143:-.208;
 joint(17,16,.302,1.044+grip+off,.295,-.07*ready+.116*push,
  -.97*bindYaw+.355*back+.083*push-.115*block,.123*recoil);
}
