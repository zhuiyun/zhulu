// Visual attendants only. Their poses come from the vehicle's existing frame
// and travel phase, so a saved game or a camera cut needs no extra state.
function convoyCrew(u,t,index,out){
  const side=index?1:-1,covered=u.role===7;
  const walk=u.walk||0,fall=u.fall||0,yaw=(u.yaw||0)+.17*fall*fall;
  const {sin,cos}=Math,c=cos(yaw),s=sin(yaw);
  const ease=x=>x<=0?0:x>=1?1:x*x*(3-2*x);
  const phase=u.swing||0,step=u.stride||0;
  const push=ease((phase-.25)/.25)*(1-ease((phase-.52)/.47));
  const shift=.06*(u.hurt||0)*cos(t*16)-.081*push;
  const offset=side*(index?.561:.584);
  const rear=(covered?-2.296:-2.287)+(index?.023:-.017)-.051*push;
  const aide={
    role:8,slot:5,id:(u.id||0)*2+index,east:u.east,
    x:u.x+c*offset+s*rear,z:u.z-s*offset+c*rear,yaw,walk,fall,
    stride:step+(index?2.61:.175),hitSide:side,
    ready:index?.84:.93,crewSide:side,covered,push,
    railX:offset,railZ:shift-rear,railY:.017*walk*sin(3*step)
  };
  return soldierPose(aide,t,out)
}
