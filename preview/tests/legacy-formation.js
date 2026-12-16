// Historical preview only. These helpers never ship with the current game.
// Keep the town and the animated figures in two independently refreshed layers.
// A bone occupies the same attribute as the material index of a static mesh.
function guardMeshes(detail,east,role,slot){
 const g=modelBuilder((detail===1?24000:180000)/(slot==null?1:8)),person=g.person;
 let n=0;
 g.person=(_x,_z,_yaw,draw)=>{if(slot==null||n++===slot)person(0,0,0,draw)};
 g.bone=g.material;
 buildGuards(g,detail,east,role);
 const data=g.finish();
 if(slot!=null)data.people[slot]=data.people[0];
 return data
}
function skinMesh(u,level,kind){
 if(!kind&&(u.role<6||u.role===8))return guardMeshes(level,u.east,u.role,u.slot);
 const g=modelBuilder(level===2?12000:level?3000:900);g.bone=g.material;
 g.person(0,0,0,()=>{
  if(kind==='gate')buildOutpost(g,level,u.east);
  else if(kind==='mount')buildHorse(g,level,u.east,u.id%3);
  else if(kind==='flight'){
   if(u.role===6)g.ball(0,0,0,.228,.218,.235,'#63584a',9,6);
   else{
    g.beam([0,0,-.43],[0,0,.43],level?.014:.028,'#4c3824',4);
    g.tri([0,.056,-.495],[0,0,-.25],[0,-.056,-.495],'#efe5be');
    g.tri([.06,0,-.495],[0,0,-.25],[-.06,0,-.495],u.east?'#933e28':'#39608a')
   }
  }else buildConvoy(g,level,u.east,u.role)
 });
 const result=g.finish();result.people[u.slot]=result.people[0];return result
}
