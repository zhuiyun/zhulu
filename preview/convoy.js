// The travelling set pieces use the same 22-matrix palette as infantry.
// Each silhouette has a faction-specific crest, painted fabric and weathering.
function buildConvoy(g,detail,east,role){
 const far=!detail,near=detail===2,ram=role===7;
 const {sin,cos}=Math,wood=east?'#724327':'#684631',edge='#ae7a46',dark='#39291f',
   steel='#4e5961',rim='#303339',ochre='#cca766',cloth=east?'#932a22':'#214572',light=east?'#bb4b2a':'#416590';
 const put=g.box,rod=(a,b,r,c,n=4)=>g.beam(a,b,r,c,n);
 const stud=(x,y,z)=>{if(near)g.ball(x,y,z,.032,.032,.032,ochre,6,3)};
 function wheel(x,z,index){
  g.bone(index);
  const s=Math.sign(x),y=.56,n=near?28:far?9:14;
  const at=(k,r,off)=>[x+s*off,y+r*sin(k*TAU/n),z+r*cos(k*TAU/n)];
  if(far)rod([x-.085,y,z],[x+.085,y,z],.55,wood,n);
  for(let i=0;i<n;i++){
   g.quad(at(i,.56,-.1),at(i,.56,.1),at(i+1,.56,.1),at(i+1,.56,-.1),rim);
   for(const t of far?[1]:[-1,1]){
    g.quad(at(i,.56,t*.101),at(i,.515,t*.101),at(i+1,.515,t*.101),at(i+1,.56,t*.101),steel);
    g.quad(at(i,.514,t*.102),at(i,.423,t*.102),at(i+1,.423,t*.102),at(i+1,.514,t*.102),i%4===0?edge:wood);
   }
   if(!far)g.quad(at(i,.423,-.1),at(i,.423,.1),at(i+1,.423,.1),at(i+1,.423,-.1),dark);
   if(near&&i%2===0)stud(...at(i,.477,.106))
  }
  for(let j=0;j<4;j++)rod(at(j*n/8,.45,far?.086:0),at(j*n/8+n/2,.45,far?.086:0),.044,edge);
  rod([x-s*.25,y,z],[x+s*.155,y,z],.135,rim,far?5:10);
  rod([x+s*.145,y,z],[x+s*.192,y,z],.094,ochre,far?5:10)
 }
 function clothPanel(s,x,y,z,w,h){
  const p=(u,v)=>[s*(x+.074*v+.028*sin(u*13)),y-h*v,z+(u-.5)*w];
  const n=far?2:10;
  for(let i=0;i<n;i++){
   const a=i/n,b=(i+1)/n;
   const end=k=>east?1-.06*cos(k*12.56):1-Math.abs(k-.5)*.42;
   g.quad(p(a,0),p(b,0),p(b,end(b)),p(a,end(a)),i===0||i===n-1?light:cloth);
   if(!far)g.quad(p(a,end(a)),p(b,end(b)),p(b,end(b)+.024),p(a,end(a)+.024),ochre)
  }
  const emblem=(a,r)=>[s*(x+.11),y-h*.47+sin(a)*h*.25*r,z+cos(a)*w*.295*r];
  for(let j=0;j<(east?10:4);j++){
   const a=j*TAU/(east?10:4),b=a+TAU/(east?10:4);
   g.quad(emblem(a,.42),emblem(a,1),emblem(b,.42),emblem(b,.28),ochre)
  }
 }
 g.bone(0);
 for(const s of [-1,1]){
  put(.78*s,.70,0,.21,.28,3.72,wood);
  put(.78*s,.825,0,.226,.052,3.73,edge);
  for(const v of [-1,1]){
   put(.78*s,.71,v*1.76,.234,.316,.14,rim);
   put(.78*s,.71,v*1.50,.228,.31,.09,steel);
   stud(.898*s,.72,v*1.76)
  }
  rod([-1.22,.56,s*1.18],[1.22,.56,s*1.18],.104,dark);
  put(0,.76,1.68*s,1.46,.19,.17,edge)
 }
 const boards=far?1:14;
 for(let k=0;k<boards;k++)put(0,.885,3.29*((k+.5)/boards-.5),1.66,.11,3.25/boards,k%3?wood:'#785337');
 if(ram){
  for(const s of [-1,1]){
   for(const z of [-1.48,0,1.48]){
    put(.72*s,1.365,z,.138,1.22,.146,wood);
    put(.72*s,1.86,z,.158,.17,.16,steel);
    if(!far)rod([.72*s,.90,z],[.72*s,1.88,z-Math.sign(z||1)*1.32],.06,edge)
   }
   const pt=(t,z,dy=0)=>[s*t*1.13,2.66-.71*t+dy,z];
   const n=far?2:13;
   for(let i=0;i<n;i++){
    const a=i*3.86/n-1.93,b=(i+1)*3.86/n-1.93;
    g.quad(pt(0,a),pt(1,a),pt(1,b),pt(0,b),i%4===1?'#57463a':'#695346');
    if(!far)rod(pt(0,a,.024),pt(1,a,.024),.026,i%3===0?steel:edge);
   }
   for(const v of [-1,0,1]){
    rod(pt(0,v*1.92,.05),pt(1.02,v*1.92,.05),.077,v?rim:steel,4);
    if(near)for(let j=1;j<6;j++)stud(...pt(j/6,v*1.92,.115))
   }
   put(s*1.08,1.94,0,.14,.145,3.99,wood);
   for(const z of [-1.22,0,1.22])clothPanel(s,.85,1.96,z,1.11,.88)
  }
  put(0,2.68,0,.16,.11,4.1,steel);
  g.bone(5);
  rod([0,1.415,-1.55],[0,1.415,1.99],.245,wood,far?7:14);
  for(const z of [-1.47,-.63,.55,1.56,1.86])rod([0,1.415,z],[0,1.415,z+.109],.27,steel,far?6:14);
  g.ball(0,1.415,2.038,.298,.292,.28,steel,far?5:14,far?3:9);
  if(!far)for(const s of [-1,1]){
   g.ball(s*.213,1.54,2.06,.12,.115,.14,ochre,8,4);
   rod([s*.21,1.44,1.7],[s*.21,1.54,2.12],.044,ochre)
  }
 }else{
  for(const s of [-1,1]){
   for(const v of [-1,1]){
    rod([s*.76,.89,v*1.43],[s*.56,2.61,.1],.123,wood);
    if(!far)rod([s*.854,.93,v*1.38],[s*.66,2.535,.1],.032,edge,4);
    put(s*.76,.97,v*1.37,.30,.192,.28,rim);
    for(const z of [1.34,-1.34])stud(s*.913,.982,z)
   }
   put(s*.54,2.5,.1,.285,.375,.32,rim);
   rod([s*.6,2.54,.1],[s*.784,2.54,.1],.14,ochre,8);
   clothPanel(s,.827,1.92,.035,.82,.90);
   if(!far)for(const z of [-1.33,1.25])g.ball(s*.42,1.06,z,.182,.186,.184,'#746954',7,4);
  }
  g.bone(5);
  put(0,2.54,-.35,.216,.226,3.46,edge);
  put(0,2.54,.934,.71,.59,.8,wood);
  for(const z of [.62,1.236,-1.76,-1.28,-.3,.20])put(0,2.54,z,z>.5?.75:.245,z>.5?.61:.24,.089,rim);
  g.ball(0,2.545,-1.95,.32,.13,.32,steel,far?6:14,far?3:6);
  g.bone(6);
  g.ball(0,2.72,-1.95,.22,.216,.22,'#655c50',far?5:12,far?3:7)
 }
 for(const s of [-1,1])for(const v of [-1,1])wheel(s*1.018,v*1.18,1+(s>0?1:0)+(v>0?2:0));
 g.bone(0)
}
function convoyPose(u,t,out){
 const {sin,cos}=Math,crash=u.fall||0,drop=crash*crash,turn=u.yaw+.17*drop;
 const c=cos(turn),s=sin(turn),f=u.swing||0;
 const smooth=x=>{x=clamp(x,0,1);return x*x*(3-2*x)};
 const push=smooth((f-.25)/.25)*(1-smooth((f-.52)/.47));
 const hit=.06*(u.hurt||0)*cos(t*16)-.081*push;
 const base=.017*(u.walk||0)*sin(3*u.stride)-drop*.84;
 function part(i,pitch,y=0,z=0,slide=0,scale=1){
  const r=cos(pitch)*scale,q=sin(pitch)*scale,j=i*16;
  const a=y-y*r+z*q,b=z-z*r-y*q+hit+slide;
  out[j]=c*scale;out[j+1]=0;out[j+2]=-s*scale;out[j+3]=0;
  out[j+4]=s*q;out[j+5]=r;out[j+6]=c*q;out[j+7]=0;
  out[j+8]=s*r;out[j+9]=-q;out[j+10]=c*r;out[j+11]=0;
  out[j+12]=u.x+s*b;out[j+13]=base+a;out[j+14]=u.z+c*b;out[j+15]=1
 }
 part(0,.21*drop);
 for(let i=1;i<=4;i++)part(i,u.roll??u.stride,.56,i<3?-1.18:1.18);
 if(u.role===7)part(5,-.29*drop,1.415,0,push*.64-.145*sin(f*TAU));
 else{
  const toss=smooth((f-.34)/.166)*(1-smooth((f-.56)/.43));
  const pitch=.228+.074*sin(f*TAU)-.32*drop+1.43*toss+.061*push*sin(32*f);
  part(5,pitch,2.54,.1);
  part(6,pitch,2.54,.1,0,f<=.5?1:Math.max(.0001,smooth((f-.88)/.12)))
 }
 return out
}
