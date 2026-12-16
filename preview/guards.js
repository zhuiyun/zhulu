function buildGuards(g, detail, east=false, roleOverride) {
  const high = detail === 2, low = detail === 0, PI = Math.PI;
  const battle=typeof g.bone==='function', mid=battle&&detail===1;
  let steel=east?'#6e7374':'#8996a6', edge=east?'#bc975e':'#bac6d1', plate=east?'#434748':'#657384', tempered=east?'#282d31':'#495767', mail='#30363c';
  const gold='#c29952', goldHi='#e3c584', leather='#4b3026', trim='#976936', sole='#211e1e';
  const wool='#202630', navy=east?'#66231f':'#17273c', silk=east?'#853532':'#29425e', gap='#11171c';
  let heavy=false,light=false,line=false,rider=false,archer=false,pike=false,crew=false;
  const bronze='#b88146';
  const ranks = [
    [0,1,.18], [-1.69,.58,.35], [1.69,.55,-.08],
    [-3.27,-.89,.41], [-.92,-1.03,.02], [1,-.92,.31], [3.22,-.79,-.25],
    [-2.44,-2.85,.28], [.05,-2.85,.14]
  ];
  const norm=(a,b,c)=>{const m=Math.hypot(a,b,c)||1;return [a/m,b/m,c/m]};
  const diff=(a,b)=>a.map((x,i)=>x-b[i]);
  const mix=(a,b,k)=>a.map((x,i)=>x+(b[i]-x)*k);
  const rod=(a,b,r,c,s=5)=>g.beam(a,b,r,c,s);
  const bone=id=>g.bone?.(id);
  const rivet=(p,r=.006,c=gold)=>g.ball(...p,r,r,r,c,5,3);
  // Smooth parametric sheets. Tangents are evaluated across the seam for closed sections.
  function skin(rows,cols,P,C,closed=false) {
    let grid=Array.from({length:rows+1},(_,j)=>Array.from({length:cols+1},(_,k)=>P(j,k/cols)));
    const normals=(high||(mid&&(closed||cols>=8))) && g.smoothTri && grid.map((ring,j)=>ring.map((v,k)=>{
      const a=diff(ring[k===cols?(closed?1:cols):k+1],ring[k===0?(closed?cols-1:0):k-1]);
      const b=diff(grid[Math.min(rows,j+1)][k],grid[Math.max(0,j-1)][k]);
      return norm(a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0]);
    }));
    for(let j=0;j<rows;j++)for(let k=0;k<cols;k++){
      let a=grid[j][k],b=grid[j][k+1],c=grid[j+1][k+1],d=grid[j+1][k];
      const col=typeof C==='function'?C(j,k):C;
      if(!normals){g.quad(a,b,c,d,col);continue}
      const A=normals[j][k],B=normals[j][k+1],D=normals[j+1][k],E=normals[j+1][k+1];
      g.smoothTri(a,b,c,A,B,E,col);g.smoothTri(a,c,d,A,E,D,col);
    }
  }
  // Horizontal cross sections: height, half width, half depth, horizontal offset, depth offset.
  function loft(R,C,n=14,ridge=0){
    skin(R.length-1,high?n:low?4:6,(j,u)=>{
      const [y,w,d,x=0,z=0]=R[j],a=2*PI*u,v=Math.cos(a);
      return [x+w*Math.sin(a),y,z+d*v+ridge*Math.pow(Math.max(0,v),32)];
    },Array.isArray(C)?j=>C[j]:C,true);
  }
  function sleeve(a,b,R,c,n=10){
    const [x,y,z]=norm(...diff(b,a)),k=norm(y,-x,0),m=[-z*k[1],z*k[0],x*k[1]-y*k[0]];
    skin(R.length-1,high?n:5,(j,u)=>{
      const [t,r]=R[j],p=mix(a,b,t),w=u*PI*2;
      return p.map((d,l)=>d+r*(Math.cos(w)*k[l]+Math.sin(w)*m[l]));
    },Array.isArray(c)?j=>c[j]:c,true);
  }
  // Beaten-gold double-wing heraldry pressed against a curved field.
  // Repeating gilded cloud scrolls and annular sun on the Eastern standard.
  function sunDisc(P){
    for(let i=0;i<12;i++){
      const a=i*PI/6,rad=(v,r)=>P(Math.sin(a+v)*r,Math.cos(a+v)*r);
      g.quad(rad(0,.89),rad(.524,.89),rad(.524,.83),rad(0,.83),goldHi);
      g.quad(rad(0,.76),rad(.25,.50),rad(.19,.364),rad(-.06,.51),i%2?gold:goldHi);
      g.tri(rad(0,.35),rad(.524,.35),P(0,0),gold);
    }
  }
  function eastHelm(chief,i){
    // Neck curtain, including the flared double hem and side lacing.
    const curtain=(t,v)=>{
      const a=.76+v*(2*PI-1.52);
      return [(0.117+.066*t)*Math.sin(a),1.768-.224*t-.033*t*(1-Math.cos(a)),
              (.129+.059*t)*Math.cos(a)-.012*t];
    };
    const curtainColor=j=>[trim,tempered,plate,tempered,plate,tempered,trim][j];
    if(high)skin(7,36,(j,v)=>curtain([0,.11,.27,.44,.61,.78,.94,1][j],v),curtainColor);
    else skin(3,5,(j,v)=>curtain([0,.4,.92,1][j],v),j=>[tempered,plate,trim][j]);
    if(high) for(let k=0;k<=18;k++){
      const u=k/18;
      for(let j=1;j<=5;j++){
        const a=curtain(.11+(j-1)*.166,u),b=curtain(.11+j*.166,u);
        rod(a,b,.00165,leather,3);
        if(k%2===0)rivet(a,.0032,trim);
      }
    }
    // Low arched cheek pieces and relief mask, with two angled eye openings.
    loft([[1.570,.043,.065,0,.041],[1.602,.086,.088,0,.032],
      [1.654,.104,.103,0,.022],[1.694,.113,.115,0,.009],
      [1.733,.114,.119],[1.769,.114,.126]], [trim,tempered,plate,gap,tempered],20,.008);
    for(const s of [-1,1]){
      const cheek=(x,y,z)=>[s*x,y,z];
      g.quad(cheek(.011,1.702,.136),cheek(.085,1.724,.10),
        cheek(.098,1.644,.084),cheek(.015,1.602,.126),chief?trim:plate);
      g.quad(cheek(.009,1.728,.145),cheek(.09,1.748,.099),
        cheek(.084,1.736,.108),cheek(.013,1.716,.145),gold);
      g.tri(cheek(.012,1.719,.140),cheek(.088,1.737,.104),cheek(.013,1.702,.137),gap);
      g.tri(cheek(0,1.742,.14),cheek(.027,1.666,.142),cheek(0,1.662,.17),s>0?gold:trim);
      if(high){
        rod(cheek(.034,1.67,.138),cheek(.083,1.645,.099),.005,trim);
        for(let j=0;j<4;j++){
          const x=.008+j*.011;
          rod(cheek(x,1.649,.139-x*.26),cheek(x*.83,1.605,.129-x*.23),.0033,gap,4);
        }
        for(const a of [.22,.55,1.07,1.62,2.22,2.68]){
          const p=(r,y)=>[Math.sin(s*a)*r,y,Math.cos(a)*r];
          rod(p(.122,1.762),p(.097,1.819),.0035,trim);
          rod(p(.097,1.819),p(.045,1.857),.0035,trim);
        }
      }
    }
    loft([[1.732,.122,.123],[1.746,.144,.151],[1.756,.144,.151],
      [1.767,.12,.123],[1.813,.101,.103],[1.847,.069,.07],[1.865,.033,.036],[1.868,.001,.001]],
      [tempered,gold,trim,plate,plate,tempered,gold],24);
    g.cyl(0,1.888,0,.039,.017,.07,gold,high?12:4);
    // Vermilion horsehair tassel. Fine ribbons break up the silhouette.
    bone(21);
    const strands=high?(chief?28:14):4;
    const k=chief?1:.67;
    for(let j=0;j<strands;j++){
      const a=j*2.4,dx=.07*Math.sin(a),dz=.072*Math.cos(a),l=k*(.22+.07*Math.sin(j*2.1));
      skin(high?9:4,1,(r,u)=>{
        const t=r/(high?9:4),w=(u-.5)*.036*(1-t*t);
        return [t*(dx-.115*k*t)+w,1.918+k*(.106*Math.sin(t*PI)-.171*t*t)+.057*Math.cos(a)*t,
          -l*t+dz*Math.sin(PI*t)+w*.63];
      },['#862019','#a93426','#c14429','#701e19'][j%4]);
    }
    bone(1);
    if(high){
      g.ball(0,1.754,.15,.018,.021,.008,goldHi,10,4);
      g.ball(0,1.755,.157,.010,.014,.005,'#6f201c',10,4);
    }
  }
  // Slightly offset rows of lacquered lamellae bound by bronze edging.
  function lames(P,rows,cols){
    const shade=['#404345','#4d5050','#424847','#535450'];
    if(light){skin(3,high?14:6,(r,u)=>P(r/3,u),j=>[leather,silk,navy][j]);return}
    if(mid){
      skin(4,6,(r,u)=>P(r/4,u),j=>shade[j%4]);
      for(const r of [.25,.5,.75])skin(1,6,(j,u)=>{
        const p=P(r+.025*j,u);p[2]+=.006;return p;
      },trim);
      return;
    }
    if(!high){skin(3,4,(r,u)=>P(r/3,u),j=>shade[j%4]);return}
    for(let j=0;j<rows;j++)for(let i=0;i<cols;i++){
      const Q=(x,y,z=0)=>{
        const p=P((j+y)/rows,(i+x)/cols);p[2]+=z;return p;
      };
      const tint=shade[(i+3*j)%4];
      g.quad(Q(.022,.15),Q(.978,.15),Q(.978,.996),Q(.022,.996),tint);
      g.quad(Q(.022,.15),Q(.12,.012),Q(.88,.012),Q(.978,.15),j%3===0?trim:tempered);
      for(const x of [.2,.75]){
        g.quad(Q(x-.05,.61,.002),Q(x+.06,.61,.002),Q(x+.14,.89,.002),Q(x+.03,.89,.002),gold);
      }
      g.tri(Q(.15,.22,.002),Q(.5,.44,.002),Q(.85,.22,.002),plate);
    }
  }
  function eastBody(chief){
    const apron=(t,u)=>{
      const a=(u-.5)*2.89;
      return [Math.sin(a)*(.285-t*.093),.644+.411*t+.042*a*a,
        Math.cos(a)*(.274-.098*t)+.028];
    };
    const chest=(t,u)=>{
      const a=(u-.5)*2.72;
      const w=Math.sin(t*PI*.86);
      return [Math.sin(a)*(.177+.055*w),1.105+.398*t-.026*a*a*t,
        Math.cos(a)*(.146+.042*w)+.022];
    };
    bone(2);lames(apron,8,17);
    bone(0);lames(chest,8,16);
    for(const P of [apron,chest]){
      bone(P===apron?2:0);
      for(const v of [0,.965])skin(1,high?28:8,(j,u)=>{
        const p=P(v+.027*j,u);p[2]+=.004;return p;
      },trim);
    }
    const bib=(t,u)=>[(u-.5)*.136,.603+.451*t+.025*Math.abs(u-.5),.318-.096*t];
    bone(2);skin(1,4,bib,navy);
    if(high){
      for(const x of [0,.92])skin(1,2,(j,u)=>{let p=bib(j,x+.07*u);p[2]+=.005;return p},gold);
      sunDisc((x,y)=>[x*.065,.691+.061*y,.306-y*.013]);
      bone(0);
      for(let s of [-1,1]){
        rod([s*.136,1.52,.141],[s*.028,1.355,.217],.024,leather,8);
        rod([s*.133,1.515,.161],[s*.028,1.355,.235],.003,goldHi);
      }
    }
    // Raised convex brass mirror, inset red core and radial bronze bosses.
    bone(0);
    g.ball(0,1.345,.214,.119,.12,.029,trim,high?24:8,high?12:4);
    if(mid&&(!light||archer)){
      g.ball(0,1.345,.228,.092,.092,.028,tempered,8,3);
      sunDisc((x,y)=>[x*.077,1.345+y*.077,.259-.005*(x*x+y*y)]);
    }
    if(high&&(!light||archer)){
      g.ball(0,1.345,.228,.103,.103,.028,chief?gold:steel,24,10);
      g.ball(0,1.345,.247,.064,.064,.014,trim,16,8);
      sunDisc((x,y)=>[x*.066,1.345+y*.066,.263-.005*(x*x+y*y)]);
      for(let i=0;i<16;i++){
        const a=i*PI/8;
        rivet([.109*Math.cos(a),1.345+.109*Math.sin(a),.229],.005,goldHi);
      }
      bone(2);
      for(let j=0;j<7;j++){
        const a=(j-3)*.33;
        g.box(.181*Math.sin(a),1.079,.178*Math.cos(a)+.033,.042,.041,.009,j===3?goldHi:trim,a);
      }
    }
  }
  function eastShield(){
    const point=(u,r,z=0)=>[r*Math.cos(u),r*Math.sin(u),.053-.189*r+z];
    const count=high?40:mid?16:8;
    for(let k=0;k<count;k++){
      const a=k*2*PI/count,b=(k+1)*2*PI/count;
      g.tri(point(a,0),point(a,.207),point(b,.207),k%2?'#562723':'#642d24');
      g.quad(point(a,.207),point(b,.207),point(b,.226),point(a,.226),gold);
      g.quad(point(a,.226),point(b,.226),point(b,.226,-.028),point(a,.226,-.028),trim);
      g.tri(point(a,0,-.031),point(a,.226,-.028),point(b,.226,-.028),leather);
      if(high){
        if(k%2===0)rivet(point(a,.216,.002),.006,goldHi);
        g.quad(point(a,.167,.002),point(b,.167,.002),point(b,.172,.002),point(a,.172,.002),gold);
      }
    }
    if(!high)for(let k=0;k<8;k++){
      const a=k*PI/4;
      g.tri(point(a,.165,.006),point(a-.33,.061,.006),point(a+.33,.061,.006),gold);
    }
    if(high){
      sunDisc((x,y)=>[x*.17,y*.17,.064-.031*Math.hypot(x,y)]);
      g.ball(0,0,.064,.038,.038,.02,trim,16,7);
    }
  }
  function arms(P){
    if(east)return sunDisc(P);
    for(const s of [-1,1]){
      let mark=(x,y)=>P(x*s,y);
      const wing=[[.03,.16],[.31,.39],[.94,.72],[.74,.31],[.37,.14],[.12,-.18]];
      for(let j=1;j<wing.length-1;j++)g.tri(mark(...wing[0]),mark(...wing[j]),mark(...wing[j+1]),j%2?gold:goldHi);
      for(let j=0;j<3;j++){
        let a=.30+j*.185,b=.12+j*.088;
        g.quad(mark(a,b),mark(a+.18,b+.086),mark(a+.055,b-.287),mark(a-.07,b-.34),j%2?gold:goldHi);
      }
      g.tri(mark(0,.55),mark(.17,.14),mark(0,-.78),s>0?gold:goldHi);
      g.tri(mark(0,.45),mark(.32,.68),mark(.12,.37),gold);
      g.tri(mark(0,-.36),mark(.24,-.8),mark(.05,-.66),gold);
    }
  }
  function plume(chief){
    const count=high?(chief?18:8):4;
    g.cyl(0,1.854,-.044,.027,.024,.058,gold,8);
    bone(21);
    for(let f=0;f<count;f++){
      let j=f*2.39996,dx=Math.cos(j)*.079,dz=Math.sin(j)*.09;
      let K=chief?1:.56,N=high?12:5;
      const feather=(t,v)=>{
        const w=K*(.002+.019*Math.sin(PI*t))*(v-.5)*2;
        return [K*(-.194*t*t+dx*t)+w,1.865+K*((.182+dz*.6)*Math.sin(3.42*t)+w*.45),-.04+K*(-.265*t*t+dz*t)-w*.43];
      };
      const colors=chief?['#7c1f21','#a3352c','#5f1820','#b64c39','#70252a']:['#2c4059','#394859','#485369'];
      skin(N,2,(j,v)=>feather(j/N,v),(k,v)=>colors[(f+v)%colors.length]);
    }
  }
  function helm(chief,i){
    if(east)return eastHelm(chief,i);
    const band=chief?gold:edge;
    loft([[1.574,.067,.076],[1.607,.103,.101],[1.69,.119,.126],
      [1.733,.124,.13],[1.781,.111,.12],[1.821,.083,.092],
      [1.842,.047,.055],[1.85,.001,.002]], [tempered,plate,tempered,steel,steel,steel,edge],28);
    // Brow and projecting visor on either side of the recessed eye line.
    const visor=[
      [1.589,.061,.066,.056],[1.603,.079,.08,.06],[1.649,.102,.102,.071],
      [1.683,.113,.114,.078],[1.704,.116,.123,.041],[1.709,.117,.126,.032],
      [1.714,.114,.118,.019],[1.725,.116,.119,.018],[1.729,.12,.132,.024],
      [1.737,.124,.131,.029],[1.752,.122,.131,.022],[1.782,.111,.117,.01]
    ];
    const surface=(j,t)=>{
      const [y,w,d,e]=visor[j],a=t*1.51,c=Math.cos(a);
      return [w*Math.sin(a),y+Math.abs(t)*.009,d*c+e*Math.pow(c,3)+.006*Math.pow(c,18)];
    };
    skin(visor.length-1,high?28:8,(j,u)=>surface(j,u*2-1),
      j=>[band,plate,steel,steel,edge,gap,gap,gap,band,steel,plate][j]);
    if(high||mid){
      for(const s of [-1,1]){
        for(const [cx,cy,cz] of [[.119,1.731,.03],[.112,1.718,.027]]){
          g.ball(s*cx,cy,cz,.009,.013,.013,band,mid?4:8,mid?2:4);
        }
        for(let j=0;j<2;j++) for(let k=0;k<5;k++){
          const point=(u,v)=>mix(surface(2-j,s*u),surface(3-j,s*u),v).map((x,q)=>x+[s*.002,0,.003][q]);
          const u=.108+k*.094+j*.036;
          g.quad(point(u,.23),point(u+.036,.26),point(u+.036,.72),point(u,.69),gap);
        }
        const seam=[[0,1.738,.166],[0,1.774,.137],[0,1.816,.108],[0,1.843,.063],[0,1.855,-.03]];
        for(let j=0;j<seam.length-1;j++){
          const p=seam[j],q=seam[j+1],off=([x,y,z])=>[s*.01,y-.004,z-.006];
          g.quad(p,q,off(q),off(p),s>0?band:plate);
        }
      }
      rod([0,1.708,.166],[0,1.734,.167],.006,band);
    }
    if(chief||i===7||rider)plume(chief||rider);
  }
  function mantle(i,chief){
    const rows=high?16:4,cols=high?52:12;
    const drape=(v,u)=>{
      const x=u*2-1,w=Math.sin(u*44+.37*Math.sin(4*v))*Math.pow(.3+v*.65,.8);
      return [x*(.232+(light?.035:.167)*v)+.078*v*v*(i%2?1:-1),1.531-v*(rider?.57:light?.706:chief?1.293:1.171)+.082*x*x*v-.019*w*v,
        -.113-(rider?.56:.216)*v+.057*x*x+.041*w+.013*Math.sin(v*10+x)];
    };
    skin(rows,cols,(j,u)=>drape(j/rows,u),navy);
    if(line||heavy)for(const side of [-1,1])skin(rows,1,(j,u)=>{
      const p=drape(j/rows,.5+side*(line?.205+.078*u:.46+.028*u));
      p[2]-=mid?.031:.008;return p;
    },line?bronze:gold);
    if(!high)skin(1,6,(j,u)=>{const p=drape(.949+j*.021,u);p[2]-=.009;return p},chief?gold:trim);
    if(high){
      for(const t of [.966,.984])skin(1,cols,(j,u)=>{
        let p=drape(t+j*(t===.966?.005:.01),u);p[2]-=.003;return p;
      },chief?gold:trim);
      for(const t of [0,1])skin(16,1,(j,u)=>{
        let p=drape(j/16,t+(t?-1:1)*u*.012);p[2]-=.003;return p;
      },gold);
      arms((x,y)=>{const a=drape(.405-.155*y,.5+.263*x);a[2]-=.03;return a});
    }
  }
  function shield(chief,angle,h){
    g.group(.325,1.014+h,.341,angle,()=>{
      if(line)for(const s of [-1,1]){
        const p=(x,y)=>[x*s,y,east?.059-.188*Math.hypot(x,y):.03];
        const h=east?.145:.15;
        g.quad(p(.096,-h),p(.129,-h+.04),p(.129,h),p(.096,h+.016),bronze);
      }
      if(light){
        const n=low?8:high?24:12;
        const point=(a,r,z)=>[Math.cos(a)*r,Math.sin(a)*r,z];
        for(let k=0;k<n;k++){
          const a=k*2*PI/n,b=(k+1)*2*PI/n;
          g.tri(point(a,.16,0),point(b,.16,0),[0,0,.04],k%2?navy:silk);
          g.quad(point(a,.16,0),point(b,.16,0),point(b,.177,-.003),point(a,.177,-.003),trim);
        }
        g.ball(0,0,.037,.049,.049,.022,bronze,low?4:8,low?2:4);
        return;
      }
      if(low){
        const point=a=>[.202*Math.cos(a),(east?.21:.255)*Math.sin(a),0];
        for(let k=0;k<8;k++)g.tri([0,0,.046],point(k*PI/4),point((k+1)*PI/4),k%2?navy:trim);
        return;
      }
      if(east)return eastShield();
      const surface=(x,y,z=0)=>[x*.191,y*.262,.024*(1-x*x)+z];
      const sides=[[-.94,.74],[-.48,.90],[0,.968],[.48,.90],[.94,.74],[.92,.22],[.78,-.25],[.53,-.63],[0,-1.08],[-.53,-.63],[-.78,-.25],[-.92,.22]];
      for(let j=0;j<sides.length;j++){
        const a=sides[j],b=sides[(j+1)%sides.length],at=(v,t,z)=>surface(v[0]*t,v[1]*t,z);
        g.tri(surface(0,0),at(a,1,0),at(b,1,0),j<2||j>7?navy:silk);
        g.quad(at(a,1,0),at(b,1,0),at(b,1,-.023),at(a,1,-.023),leather);
        g.tri(at(a,1,-.023),at(b,1,-.023),[0,0,-.041],leather);
        if(!low)g.quad(at(a,1,.003),at(b,1,.003),at(b,.925,.005),at(a,.925,.005),chief?gold:steel);
        if(high){
          g.quad(at(a,.89,.004),at(b,.89,.004),at(b,.871,.005),at(a,.871,.005),gold);
          rivet(at(a,.96,.006),.0048,chief?trim:edge);
        }
      }
      if(!low)arms((x,y)=>surface(x*.78,y*.64+.064,.008));
    });
  }
  function leg(s,step,width,offset,chief){
    const x=s*width,z=step*s,kn=s*(width-.014);
    const L=chief?gold:edge;
    const id=s<0?3:7;
    if(low){
      const k=[kn,.507,z*.92];
      bone(id);rod([.096*s,.953+offset,0],k,.082,tempered,3);
      bone(id+1);rod(k,[x,.108,z],.068,plate,3);
      bone(id+2);g.box(x,.068,z+.045,.124,.136,.23,leather);
      return;
    }
    bone(id+2);
    g.group(x,0,z,s*(.08+Math.abs(step)),()=>{
      loft([[-.006,.069,.151,0,.056],[.024,.071,.147,0,.056],[.067,.069,.148,0,.057],
        [.094,.068,.112,0,.017],[.141,.061,.078,0,-.006],[.211,.066,.069]], [sole,leather,leather,leather,mail],12);
      if(high){
        // Individual articulated toe bands follow a rounded last.
        if(!east)for(let j=0;j<5;j++){
          const point=(t,u)=>{
            const a=(u-.5)*PI,q=(j+t)*.026;
            return [.071*Math.sin(a)*(1-.14*q),.028+(.087-q*.331)*Math.cos(a),.058+q+.016*Math.cos(a)];
          };
          skin(1,12,(_,u)=>point(_*1.1,u),j%2?plate:steel);
          skin(1,12,(k,u)=>{let p=point(.97+k*.09,u);p[1]+=.0019;return p},edge);
        }
      }
    });
    bone(id+1);
    loft([[.12,.063,.073,x,z],[.18,.058,.061,x,z],[.28,.063,.078,mix([x],[kn],.5)[0],z*.94],
      [.391,.082,.093,kn,z*.89-.009],[.451,.075,.082,kn,z*.91],[.489,.07,.075,kn,z*.91]],
      [tempered,plate,steel,plate,mail],16,.009);
    const knee=[kn,.507,z*.92];
    bone(id);
    sleeve(knee,[s*.098,.971+offset,0],[[0,.069],[.16,.084],[.51,.098],[.93,.109],[1,.1]],
      [mail,steel,plate,mail],16);
    bone(id+3);
    loft([[.448,.068,.082,kn,z*.92+.007],[.458,.080,.088,kn,z*.92+.007],
      [.506,.087,.103,kn,z*.92+.014],[.553,.082,.093,kn,z*.92+.008],[.565,.073,.081,kn,z*.92+.004]],
      [L,plate,steel,edge],16,.01);
    if(high){
      bone(id+1);
      for(const y of [.169,.415]){
        const w=y<.2?.064:.083;
        loft([[y,w,w+.014,kn,z*.93],[y+.011,w,w+.014,kn,z*.93]],leather);
        rivet([kn+s*w,y+.005,z*.93]);
      }
      bone(id+3);
      for(const y of [.459,.548])rivet([kn+s*.058,y,z*.92+.075],.006,L);
      bone(id+1);
      rod([x,.179,z+.072],[kn,.408,z*.91+.091],.003,edge);
      rod([kn,.407,z*.91+.091],[kn,.448,z*.92+.094],.003,edge);
      // Overlapping tassets, angled away from the belt.
      bone(id);
      if(!east)for(let j=0;j<4;j++){
        const y=.773+j*.056+offset;
        const plateAt=(v,u)=>{
          let a=(u-.5)*2.6;
          return [s*(.118+.091*Math.sin(a)),y+v*.074+.021*a*a,
             .057+.107*Math.cos(a)+step*s*.36-j*.004+(1-v)*.014];
        };
        skin(2,14,(k,u)=>plateAt(k/2,u),plate);
        skin(1,14,(k,u)=>plateAt(k*.09,u),L);
        for(const u of [.12,.88])rivet(plateAt(.25,u),.005);
      }
    }
  }
  // A rounded theatrical prop. The hand and all its ornaments share bone 13.
  function stageProp(C,D){
    bone(13);
    rod(C,D,.044,leather,low?4:7);
    g.group(...D,.52,()=>{
      const jewel=east?'#168579':'#29518b', n=low?4:high?12:6;
      g.cyl(0,-.014,0,.022,.022,.193,east?'#802d21':'#35282a',n);
      g.ball(0,-.109,0,.035,.036,.036,gold,n,high?6:3);
      // The fingers overlap the palm behind the ornament.
      g.ball(-.013,0,-.012,.044,.056,.043,leather,n,high?6:3);
      if(!low){
        for(let j=0;j<4;j++){
          const y=.033-j*.022;
          g.ball(-.003,y,.023,.043,.013,.019,j%2?plate:tempered,high?9:5,high?4:2);
        }
        rod([.032,.043,-.018],[.028,.015,.04],.015,leather,5);
      }
      // Indigo fluting or jade inlay, finished with a domed silver cap.
      const profile=east?[[.081,.047],[.155,.042],[.59,.032],[.831,.031],[.865,.026],[.878,.013],[.88,0]]:
        [[.081,.055],[.175,.047],[.59,.041],[.831,.028],[.865,.024],[.878,.013],[.88,0]];
      const facet=(j,s,t)=>{
        const [y,w]=profile[j];
        return [s*w,y,t*w*(.385-.365*Math.abs(s))];
      };
      for(const side of [-1,1])for(const face of [-1,1]){
        const p=(j,r)=>facet(j,side*r,face);
        for(let j=0;j<profile.length-1;j++){
          if(low&&(j===1||j===2))continue;
          const k=low&&j===0?3:j+1;
          const color=side*face>0?'#98a3af':'#74808c';
          if(low)g.quad(p(j,0),p(k,0),p(k,1),p(j,1),color);
          else{
            g.quad(p(j,0),p(k,0),p(k,.76),p(j,.76),color);
            g.quad(p(j,.76),p(k,.76),p(k,1),p(j,1),'#b7c5d2');
          }
        }
        const crest=(u,v)=>[side*u,v,face*.019];
        if(!low){
          g.tri(crest(0,.135),crest(.014,.185),crest(0,.36),heavy?gold:jewel);
          g.tri(crest(.014,.128),crest(.032,.13),crest(.022,.207),gold);
        }
        const w=east?.108:.132,h=east?.115:.054;
        g.quad(crest(0,.074),crest(w,h),crest(w*.82,h+.025),crest(0,.115),heavy?goldHi:bronze);
        if(!low)g.tri(crest(.014,.101),crest(w*.72,h+.012),crest(w*.44,h+.043),gold);
      }
      for(const s of [-1,1]){
        g.ball(0,.102,s*.018,.027,.032,.013,jewel,n,high?6:3);
        if(!low)g.ball(s*(east?.095:.115),east?.121:.07,0,.017,.018,.025,gold,n,3);
      }
      if(high){
        g.cyl(0,.073,0,.028,.039,.021,goldHi,n);
        g.cyl(0,-.079,0,.029,.025,.016,trim,n);
        for(const s of [-1,1])g.ball(0,-.109,s*.032,.017,.018,.006,jewel,n,4);
      }
    });
  }
  function arm(s,i,chief,banner,dh) {
    const prop=battle&&s<0&&!banner;
    const bent=!prop&&(i===2||i===5),hip=!prop&&(i===4||i===8);
    const A=[s*.226,1.467,-.008],B=[s*(hip&&s<0?.362:.285),s<0&&bent?1.194:1.166,.011];
    const C=prop?[-.312,1.104,.263]:s>0?[.294,1.057+dh,.249]:banner?[-.402,1.264,.239]:
      bent?[-.117,1.308,.202]:hip?[-.226,1.031,.136]:[-.303,.924,.094];
    const D=prop?[-.318,1.089,.329]:s>0?[.302,1.044+dh,.295]:banner?[-.402,1.321,.236]:
      bent?[-.064,1.337,.211]:hip?[-.162,1.016,.152]:[-.3,.851,.106];
    const id=s<0?11:14;
    if(prop&&!archer&&!pike&&!crew)stageProp(C,D);
    bone(id);
    if(low){
      rod(A,B,.077,plate,3);bone(id+1);rod(B,C,.057,steel,3);
      if(crew||archer||pike||rider&&s>0){bone(id+2);rod(C,D,.048,leather,3)}
      return
    }
    sleeve(A,B,[[0,.079],[.36,.078],[.75,.063],[1,.057]],[navy,steel,mail],12);
    bone(id+1);
    sleeve(B,C,[[0,.063],[.23,.07],[.71,.052],[.96,.044],[1,.046]],[tempered,steel,plate,edge],12);
    g.ball(...B,.066,.065,.065,mail,high?10:5,high?6:2);
    loft([[B[1]-.059,.048,.051,B[0]],[B[1],.077,.072,B[0]],[B[1]+.058,.061,.063,B[0]]],
         [plate,steel],10);
    const rim=chief?gold:edge;
    if(crew){
      bone(id);
      sleeve(A,B,[[0,.083],[.43,.087],[.66,.077],[.702,.086],[.8,.084],[.83,.068]],
        [navy,silk,trim,'#b8996b',leather],12);
      bone(id+1);
      sleeve(B,C,[[0,.07],[.29,.076],[.35,.065],[.89,.054],[1,.052]],
        [leather,trim,'#65452e',leather],12);
    }else if(high){
      // Flared articulated spaulders wrapped around the upper arm.
      bone(id);
      for(let j=0;j<3;j++){
        const y=1.314+j*.041,x=s*(.268-j*.009);
        loft([[y,.084,.098,x],[y+.007,.085,.099,x],[y+.067,.080,.095,x-.011*s]],
          [rim,plate],16);
        rivet([x+s*.05,y+.018,.081],.005);
      }
      bone(id+1);
      sleeve(B,C,[[.08,.071],[.15,.075],[.2,.074]],[leather,rim],12);
      sleeve(B,C,[[.79,.064],[.84,.063],[1,.054]],[rim,tempered],12);
      rivet([B[0]+s*.078,B[1],.011],.009);
    }
    bone(id);
    if(heavy)loft([[1.341,.113,.137,s*.265],[1.361,.114,.138,s*.265],[1.426,.108,.127,s*.245]],
      [goldHi,plate],14);
    loft([[1.424,.107,.128,s*.245],[1.438,.11,.129,s*.245],[1.496,.099,.124,s*.228],
      [1.545,.072,.09,s*.208],[1.566,.033,.053,s*.187],[1.571,.005,.006,s*.185]],
      [rim,plate,steel,steel,edge],20);
    if(east&&!crew){
      const guard=(v,u)=>{const a=(u-.5)*3.08; return [s*(.281+.11*Math.sin(a)-v*.05),1.284+.22*v+.032*a*a,.145*Math.cos(a)]};
      lames(guard,4,6);
      skin(1,high?12:5,(j,u)=>{const p=guard(.12*j,u);p[2]+=.003;return p},gold);
    }
    if(prop&&!archer&&!pike&&!crew)return;
    if(crew){
      bone(id+2);
      sleeve(C,D,[[0,.042],[.7,.054],[1,.047]],leather);
      if(!high){g.ball(...D,.048,.061,.028,leather,6,3);return}
      for(let f=0;f<4;f++){
        const x=D[0]+(f-1.5)*.021;
        const a=[x,D[1]+.015,D[2]],b=[x,D[1]+.05,D[2]+.022];
        const c=[x+(f-1.5)*.003,D[1]+.091-.01*Math.abs(f-1),D[2]+.024];
        sleeve(a,b,[[0,.015],[1,.012]],leather,7);
        sleeve(b,c,[[0,.012],[.85,.01],[1,.004]],'#745139',7)
      }
      rod([D[0]-.036*s,D[1]-.012,D[2]-.009],[D[0]-.064*s,D[1]+.032,D[2]+.019],.014,leather,7);
      return
    }
    if(high) {
      for(const u of [-.66,0,.66])rivet([s*.245+.106*Math.sin(u),1.451,.125*Math.cos(u)],.005,rim);
      // Gauntlet palm and individually curled fingers.
      bone(id+2);
      sleeve(C,D,[[0,.043],[.58,.051],[1,.046]],[leather,plate],10);
      const down=s<0&&!banner&&!bent&&!hip;
      const palm=down?[0,-.063,.008]:[0,-.005,.031];
      const sideways=s<0&&(bent||hip);
      for(let f=0;f<4;f++){
        const df=(f-1.5)*.021;
        const p=[D[0]+(down?df:0),D[1]+(down?0:df),D[2]];
        const q=[p[0]+(sideways?.024:0),p[1]+palm[1]*.55,p[2]+palm[2]-.005*Math.abs(f-1)];
        const r=[q[0]+(down?.009:-s*.031),q[1]+palm[1]*.34,q[2]+(down?.018:-.006)];
        sleeve(p,q,[[0,.012],[.8,.011],[1,.009]],[plate,leather],6);
        sleeve(q,r,[[0,.01],[.8,.009],[1,.002]],[tempered,leather],6);
      }
      rod([C[0]-s*.026,C[1]+.01,C[2]],[D[0]-s*.041,D[1]+.016,D[2]+.024],.015,leather);
    }else {bone(id+2);rod(C,D,.048,leather,5)}
  }
  function body(chief,i,dh) {
    const rim=chief?gold:edge;
    if(!crew){bone(18);mantle(i,chief)}
    bone(2);
    loft([[.704,.238,.173],[.723,.238,.175],[.915,.207,.164],[1.105,.164,.125]],
       [trim,navy,mail],18);
    if(high){
      for(let j=0;j<4;j++){
        const y=.948+j*.033,x=.21-j*.009,d=.176-j*.008;
        loft([[y,x,d],[y+.006,x,d],[y+.049,x-.011,d-.011]], [tempered,plate],20);
      }
      // Mail links sit in offset rows over the dark backing.
      for(let row=0;row<6;row++)for(let col=0;col<32;col++){
        let a=(col-15.5+(row%2)*.5)*.086,y=.844+row*.016,
          x=(.224-.0027*row)*Math.sin(a),z=(.174-.0022*row)*Math.cos(a);
        g.tri([x-.005,y+.007,z],[x+.005,y+.007,z],[x,y-.002,z+.003],tempered);
      }
    }
    bone(0);
    loft([[1.046,.188,.146],[1.092,.173,.131],[1.153,.158,.119],
         [1.229,.184,.143,0,.003],[1.324,.215,.165,0,.013],
         [1.382,.227,.163,0,.013],[1.457,.22,.137],[1.51,.177,.116],[1.535,.1,.082]],
         [plate,steel,plate,steel,steel,steel,plate,tempered],26,.012);
    bone(2);
    loft([[1.054,.194,.16],[1.1,.184,.15]],leather,20,.01);
    if(!high)g.box(0,1.077,.174,.079,.049,.01,gold);
    if(high){
      g.box(0,1.077,.174,.079,.049,.01,gold);
      g.box(0,1.077,.18,.059,.032,.009,leather);
      g.box(0,1.077,.189,.055,.006,.005,trim);
      for(let s of [-1,1]){
        bone(2);
        for(let k=0;k<4;k++){
          let a=.353+k*.267;
          rivet([s*.191*Math.sin(a),1.076,.157*Math.cos(a)],.005,gold);
        }
        bone(0);
        rod([s*.138,1.491,.1],[s*.058,1.438,.157],.009,leather);
        g.ball(s*.145,1.488,.104,.028,.028,.011,gold,10,5);
        g.ball(s*.145,1.488,.115,.016,.016,.006,navy,10,5);
      }
      for(let k=0;k<3;k++){
        let points=[[0,1.119,.14],[0,1.228,.16],[0,1.342,.194],[0,1.439,.16]];
        rod(points[k],points[k+1],.0035,chief?gold:edge);
      }
      if(chief&&!east) arms((x,y)=>[x*.062,1.362+.064*y,.196-.013*x*x-.017*Math.max(y,0)]);
    }
    bone(0);
    loft([[1.447,.158,.143],[1.461,.156,.144],[1.514,.114,.112],
      [1.557,.1,.093],[1.607,.092,.088]], [rim,plate,steel,mail],18,.004);
    if(high)for(let j=0;j<2;j++){
      const y=1.54+j*.023;
      loft([[y,.117-j*.008,.109-j*.008],[y+.007,.117-j*.008,.109-j*.008],[y+.027,.1-j*.004,.094-j*.006]],
        [rim,plate],18);
    }
    if(east&&!crew)eastBody(chief);
    if(line){
      bone(0);
      for(const s of [-1,1]){
        const seam=east?[[1.115,.134],[1.285,.175],[1.425,.174],[1.475,.153]]:
          [[1.115,.116],[1.285,.164],[1.39,.175],[1.475,.126]];
        skin(3,1,(j,u)=>[s*(.082+.036*u),seam[j][0],seam[j][1]-.016*u],bronze);
      }
    }
    arm(1,i,chief,i===7,dh);arm(-1,i,chief,i===7,dh);
  }
  function standard(){
    bone(19);
    rod([-.402,.05,.239],[-.402,3.36,.239],.018,leather,10);
    g.cyl(-.402,3.39,.239,.042,.009,.138,gold,8);
    bone(20);
    const cloth=(u,v)=>[-.405-u*1.27,3.31-.810*v-.149*u+.056*Math.sin(u*7.85),.236+.127*Math.sin(u*8.5)+.045*v*u];
    const cols=high?54:low?5:14;
    if(low)skin(1,cols,(j,u)=>cloth(u,j),navy);
    else skin(6,cols,(j,u)=>cloth(u,[0,.02,.04,.5,.96,.98,1][j]),j=>[gold,silk,navy,navy,silk,gold][j]);
    if(high)for(const u of [.03,.96]){
      skin(14,1,(j,t)=>{let p=cloth(u+.01*t,j/14);p[2]+=.003;return p},gold);
    }
    // A sewn field follows the folds of the banner.
    if(!high&&!low){
      const field=(x,y)=>{let p=cloth(.5+.23*x,.5-.348*y);p[2]+=.035;return p};
      arms(field);
    }
    if(east){
      if(high)for(let r=0;r<4;r++) {
        const L=.88+r*.08,R=.91+r*.08;
        for(let j=0;j<30;j++){
          const at=(k,f)=>{let t=(j+k)*PI/15;let p=cloth(.5+.223*f*Math.cos(t),.505+.332*f*Math.sin(t));p[2]+=.004;return p};
          g.quad(at(0,L),at(0,R),at(1,R),at(1,L),r%2?gold:goldHi);
        }
      }
      if(high)for(let j=0;j<12;j++){
        const v=j*PI/6,crestPoint=(r,t)=>{let p=cloth(.5+r*.18*Math.cos(v+t),.5+r*.271*Math.sin(v+t));p[2]+=.01;return p};
        g.quad(crestPoint(.21,0),crestPoint(.61,.1),crestPoint(1,.431),crestPoint(.52,.29),gold);
      }
      return;
    }
    const shape=[[.102,.8],[.162,.322],[.85,.63],[.734,.25],[.30,.08],[.66,.086],
                 [.52,-.16],[.307,-.149],[.11,-.044],[.237,-.58],[.105,-.46],[0,-.76]];
    if(high){
      const inside=(x,y)=>{
        let hit=false;
        for(let i=0,j=shape.length-1;i<shape.length;j=i++){
          const [a,b]=shape[i],[c,d]=shape[j];
          if((b>y)!=(d>y)&&x<(c-a)*(y-b)/(d-b)+a)hit=!hit;
        }
        return hit;
      };
      const p=(x,y)=>{let a=cloth(.50+x*.315,.48-y*.49);a[2]+=.003;return a};
      for(let j=0;j<48;j++)for(let k=0;k<68;k++){
        const x=k/34-1,y=j/24-1;
        if(inside(Math.abs(x+.0147),y+.0208))
          g.quad(p(x,y),p(x+1/34,y),p(x+1/34,y+1/24),p(x,y+1/24),gold);
      }
    }
  }
  function crewDress(){
    // Quilted cap, neck wrap, broad leather braces and a belted apron.
    bone(1);
    loft([[1.552,.102,.103],[1.639,.11,.134],[1.694,.123,.133],
      [1.723,.124,.13],[1.736,.132,.146],[1.768,.137,.15],
      [1.809,.116,.124],[1.842,.064,.068],[1.851,.005,.005]],
      [silk,navy,gap,trim,east?leather:navy,silk,navy,silk],22);
    if(east){
      loft([[1.745,.201,.196],[1.753,.204,.199],[1.808,.091,.093],[1.841,.038,.034]],
        [trim,'#7f5e3e',leather],22);
      g.ball(0,1.861,.003,.029,.024,.03,navy,8,4)
    }else{
      loft([[1.709,.135,.143,0,-.008],[1.754,.138,.142],[1.771,.126,.123]],
        ['#97744d',leather],20);
      g.ball(.076,1.737,.116,.02,.02,.009,bronze,7,3)
    }
    if(high)for(const s of [-1,1]){
      g.ball(s*.048,1.705,.124,.029,.009,.008,trim,8,4);
      g.ball(s*.051,1.703,.13,.009,.009,.004,gap,6,4);
      for(let k=0;k<3;k++)skin(1,12,(j,u)=>{
        const a=(u-.5)*2.61;
        return [.122*Math.sin(a),1.61+k*.026+.011*j+s*a*.019,.152*Math.cos(a)]
      },k%2?silk:navy)
    }
    bone(0);
    loft([[1.469,.192,.15],[1.514,.169,.157],[1.58,.116,.132]],
      [navy,'#bd9b69'],20);
    for(const s of [-1,1]){
      const path=[[.122,1.096,.116],[.114,1.285,.159],[.115,1.438,.153],
        [.148,1.534,.069],[.143,1.541,-.072],[.117,1.409,-.15],[.028,1.258,-.16],[.149,1.091,-.099]];
      skin(7,1,(j,u)=>[s*(path[j][0]+.051*(u-.5)),path[j][1],path[j][2]],leather);
      for(const z of [-.153,.167])g.box(s*.115,1.416,z,.063,.032,.013,bronze)
    }
    bone(2);
    const panel=(j,u)=>[.173*(u-.5)*2,.664+j*.132+.038*Math.abs(2*u-1),
      .209-j*.011+.012*Math.sin(16*u)-.053*(u-.5)**2];
    skin(3,high?14:6,panel,j=>j===2?leather:'#6c4b32');
    g.box(.199,1.014,-.076,.114,.169,.136,leather,.18);
    g.box(.202,1.058,-.078,.124,.032,.148,trim,.18);
    if(high)for(const s of [-1,1])rivet([.256,1.031,-.076+.043*s],.007,bronze)
  }
  // Silhouettes for the three additional companies. These keep the same
  // shoulder, wrist and helmet bind points as the original guard meshes.
  function scoutHood(){
    bone(1);
    loft([[1.54,.128,.104],[1.64,.127,.136],[1.689,.125,.145],[1.728,.13,.144],
      [1.77,.125,.137],[1.83,.095,.107],[1.873,.006,.009,0,-.044]],
      [navy,silk,gap,tempered,leather,navy],24);
    if(east){
      g.cyl(0,1.817,0,.248,.024,.163,tempered,high?30:10);
      g.cyl(0,1.736,0,.249,.246,.014,bronze,high?30:10);
      g.ball(0,1.91,0,.026,.035,.026,gold,high?12:5,high?6:3);
      if(high)for(let j=0;j<15;j++){
        const a=j*PI*2/15,point=(r,u)=>[r*Math.sin(a+u),1.92-.73*r,r*Math.cos(a+u)];
        g.quad(point(.031,0),point(.237,0),point(.237,.026),point(.031,.048),j%3?trim:gold);
        rivet(point(.218,.014),.0048,bronze)
      }
    }else{
      const hood=(v,u)=>{
        const a=.67+u*4.945,r=.158-.025*v+.008*Math.cos(a*13);
        return [r*Math.sin(a),1.53+.284*v,r*Math.cos(a)-.015]
      };
      skin(4,high?28:9,(j,u)=>hood(j/4,u),j=>[silk,navy,navy,leather][j]);
      loft([[1.732,.138,.18],[1.776,.146,.16],[1.833,.116,.118,0,-.029],
        [1.864,.081,.084,0,-.066],[1.879,.005,.011,0,-.131]],[trim,navy,silk,navy],22);
    }
    for(const s of [-1,1]){
      const q=(j,u)=>[s*(.014+.085*u),1.694+j*.013+.009*u,.146-.044*u*u];
      skin(1,5,q,j=>leather);
      if(high)g.ball(.046*s,1.705,.139,.005,.006,.004,'#977966',6,3)
    }
    if(high){
      for(let j=0;j<6;j++)skin(2,14,(k,u)=>{
        const a=(u-.5)*2.43,r=.153+.005*Math.sin(PI*k*.5)+.013*Math.sin(5*u+j*.8);
        return [Math.sin(a)*.12,1.591+j*.014+.009*k+.013*a*a-.008*Math.sin(3*u+1.1*j),
          r*Math.cos(a)+.014]
      },j===5?trim:j%2?silk:navy);
      loft([[1.72,.139,.151],[1.73,.141,.152]],trim,24)
    }
    bone(0);
    loft([[1.446,.204,.173],[1.49,.215,.173],[1.562,.134,.132],[1.588,.125,.124]],
      [trim,navy,silk],24);
    const a=[.175,1.022,-.242],b=[-.215,1.528,-.244];
    sleeve(a,b,[[0,.05],[.11,.07],[.79,.079],[.82,.08],[.97,.086],[1,.087]],
      [trim,leather,gold,leather,bronze],18);
    for(let j=0;j<(high?7:4);j++){
      const v=j*2.4,x=.045*Math.sin(v),z=.043*Math.cos(v);
      const tip=[-.344+x,1.706+.028*Math.sin(j*3.72),-.23+z];
      rod([b[0]+x,b[1]-.03,b[2]+z],tip,.0068,trim,4);
      for(const s of [-1,1])g.tri(tip,[tip[0]+s*.026,tip[1]-.028,tip[2]+s*.015],
        [tip[0]+.046,tip[1]-.074,tip[2]],s>0?goldHi:silk)
    }
    const band=[[.152,1.08,.101],[.1,1.21,.142],[-.029,1.33,.191],[-.141,1.464,.123],[-.153,1.522,.067]];
    skin(4,2,(j,u)=>{const a=band[j];return [a[0]+.047*u,a[1]+u*.017,a[2]+.006]},leather);
    g.box(-.059,1.388,.18,.06,.047,.025,bronze)
  }
  function bow(off,grip){
    bone(16);
    g.group(.302,1.044+off+grip,.295,0,()=>{
      const p=(s,v)=>[0,s*.696*v,.106*Math.sin(v*PI*1.51)-.092*v+.024*Math.sin(v*PI*2)];
      const n=low?4:high?28:9;
      for(const s of [-1,1]){
        skin(n,low?3:high?10:6,(j,u)=>{
          const v=j/n,pt=p(s,v),a=2*PI*u,w=.024-.012*v+.005*Math.sin(PI*v);
          return [w*Math.sin(a),pt[1],pt[2]+w*Math.cos(a)]
        },(j,k)=>j===0||j===n-1?gold:k===1?bronze:east?'#962e21':'#6c422a',true);
        if(high)for(const v of [.13,.16,.21,.78,.835,.89]){
          const a=p(s,v),b=p(s,v+.014);
          rod(a,b,.027-.012*v+.005*Math.sin(PI*v),v===.16?silk:goldHi,10)
        }
      }
      if(!low)g.cyl(0,0,0,.032,.032,.164,leather,high?12:6)
    });
    // Two independently animated ribbons share their centre with the cue.
    for(const id of [19,20]){
      bone(id);rod([0,0,0],[0,1,0],low?.007:.0039,'#d0bb92',low?3:4)
    }
    bone(17);rod([0,0,0],[0,.67,0],.0085,'#ae8155',low?3:5);
    for(const s of [-1,1])g.tri([0,0,0],[.024*s,.013,.009*s],[0,.129,0],s>0?silk:goldHi);
    if(!low)g.ball(0,.689,0,.017,.039,.017,edge,6,4)
  }
  function pennon(){
    bone(17);
    const n=low?5:high?14:7;
    g.cyl(0,.009,0,.022,.019,2.508,east?'#8b3824':'#694326',n);
    g.cyl(0,1.276,0,.037,.026,.124,gold,n);
    if(!low){
      for(const v of [-1.21,-1.145,-.57,-.11,.13,.793,.942])
        g.cyl(0,v,0,.025,.025,.023,bronze,n);
      g.ball(0,-1.246,0,.027,.04,.027,edge,n,4);
    }
    const R=[[1.306,.025],[1.366,.055],[1.435,.043],[1.563,.015],[1.584,.002]];
    for(const s of [-1,1])for(const face of [-1,1]){
      skin(4,1,(j,u)=>[s*R[j][1]*u,R[j][0],face*(1-u)*R[j][1]*.37],
        j=>j===0?bronze:s===face?'#cedbea':'#8a9dae')
    }
    for(let k=0;k<2;k++)skin(low?3:high?15:6,2,(j,u)=>{
      const v=j/(low?3:high?15:6);
      return [.025+(.19+.058*k)*v+.053*Math.sin(PI*v),
        1.278-.077*k-.292*v-.061*u*(1-v*v),.046*Math.sin(8*v+k*.9)+.022*k]
    },(j,l)=>k===0&&l===1?gold:k?navy:silk)
  }
  ranks.forEach(([x,z,yaw],i)=>g.person(x,z,yaw,()=>{
    if(battle){
      const role=roleOverride??Math.floor(i/3);
      rider=role===3;archer=role===4;pike=role===5;crew=role===8;
      heavy=role===0||rider;light=role===1||archer||crew;line=role===2||pike;
      [steel,edge,plate,tempered,mail]=heavy?
        [east?'#7b8190':'#97a5bb',gold,east?'#473937':'#435777','#353946','#32383e']:
        light?['#815b42',trim,silk,leather,navy]:
        [east?'#646f79':'#748699',bronze,east?'#3f3939':'#34435a','#29323a','#272932'];
    }
    const chief=i===0,off=chief?0:-.032-.022*(i%3);
    const step=[.096,-.054,.115,-.096,.049,-.126,.043,-.058,.075][i],dh=.032*Math.sin(i*4.3);
    for(let s of [-1,1])leg(s,step,.133+.011*(i%3),off,chief);
    g.group(0,off,0,0,()=>{
      bone(0);
      if(low){
        loft([[.73,.225,.15],[1.13,.176,.13],[1.53,.255,.142]],[navy,plate]);
        if(line)for(const s of [-1,1])g.box(.074*s,1.32,.12,.034,.38,.018,bronze);
        if(heavy)g.cyl(0,1.49,0,.246,.226,.061,gold,6);
        bone(1);
        g.cyl(0,1.705,0,.118,.089,.256,steel,4);
        bone(18);
        const hem=rider?.968:archer?.795:.49,z=rider?-.684:-.225;
        if(!crew)g.quad([-.24,1.53,-.083],[.24,1.53,-.083],[.32,hem,z],[-.32,hem,z],navy);
        if(archer||pike||rider){
          bone(1);
          g.cyl(0,1.746,0,archer?.217:.158,.068,archer?.122:.074,east?bronze:silk,5);
          if(rider||pike){
            bone(21);
            g.tri([-.056,1.806,0],[.052,1.998,-.138],[0,1.704,-.37],silk)
          }
          bone(0);
          g.cyl(0,1.452,0,.23,.179,.135,silk,5)
        }
        arm(1,i,chief,i===7,dh);arm(-1,i,chief,i===7,dh);
      }else{
        body(chief,i,dh);
        bone(1);
        if(crew)crewDress();
        else if(archer)scoutHood();
        else g.group(0,0,.012,[.046,-.226,.286,-.03,-.164,.212,-.085,.165,.026][i],()=>helm(chief,i));
      }
      bone(17);
      if(!rider&&!archer&&!pike&&!crew)shield(chief,i%2?.143:-.208,dh);
      if(i===7)standard();
      bone(0);
    });
    if(archer)bow(off,dh);
    if(pike)pennon();
    bone(0);
  }));
}
