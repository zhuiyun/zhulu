// East and west streets frame a clear path through the gate to the clock.
function buildTown(g, detail) {
  const near = detail >= 2, mid = detail >= 1, pi = Math.PI;
  const stone = '#938b7e', edge = '#cbbca3', base = '#6d675d', timber = '#503d30';
  const oak = '#866143', dark = '#322c26', brass = '#b08b49', glass = '#605c4d';
  const blue = '#344d6a', slate = '#37424b', ivory = '#e7dab9';
  const mat = id=>g.material?.(id);
  const orb = (x,y,z,w,h,d,c,n=6,m=3)=>g.ball(x,y,z,w,h,d,c,n,m);
  const rand = n=>{const t=Math.sin(n*48.4721+23.86)*15736.425;return t-Math.floor(t)};
  const box = (...p) => g.box(...p), post = (...p) => g.cyl(...p);
  const line = (p,q,r,c) => g.beam(p,q,r,c,4);
  const panel = (x,y,z,w,h,c) => box(x,y,z,w,h,.065,c);
  const band = (y,w,d,c,h=.15) => box(0,y,0,w,h,d,c);
  const patch=(x,y,z,w,h,c)=>g.quad([x-w/2,y-h/2,z],[x+w/2,y-h/2,z],[x+w/2,y+h/2,z],[x-w/2,y+h/2,z],c);
  const stonePalette=['#ada692','#898479','#a69c89','#aba18d','#989286','#988e7b','#b4a897'];
  const masonry=(x,y,z,cols,rows,w,h)=>{
    for(let j=0;j<rows;j++) for(let i=0;i<cols;i++){
      const a=i+(j%2)*.5;
      if(a+.99<=cols)patch(x+(a+.5)*w,y+(j+.5)*h,z,w-.042,h-.032,stonePalette[(j*3+i*i+j*i)%7]);
    }
  };
  function flag(x,y,z) {
    mat(2);
    post(x,y+1.15,z,.045,.03,2.55,oak);
    post(x,y+2.46,z,.11,.025,.26,brass);
    mat(4);
    const p=(i,j)=>[x+i*.15,y+2.28-j+.07*Math.sin(i*.76+j)-.016*i,z+.24*Math.sin(i*.53+j*.32)];
    for(let i=0;i<14;i++){
      g.quad(p(i,0),p(i+1,0),p(i+1,.88),p(i,.88),blue);
      g.quad(p(i,.88),p(i+1,.88),p(i+1,.94),p(i,.94),brass);
    }
    mat(1);
  }
  function pennant(x,y,z) {
    mat(4);
    panel(x,y,z,1.14,2.24,blue);
    g.tri([x-.57,y-1.1,z],[x+.57,y-1.1,z],[x,y-1.68,z],blue);
    panel(x,y+1.12,z,1.44,.11,brass);
    g.quad([x,y+.58,z+.045],[x+.33,y,z+.045],[x,y-.58,z+.045],[x-.33,y,z+.045],brass);
    for(const s of [-1,1]){
      patch(x+s*.49,y,z+.043,.034,2.18,brass);
      line([x+s*.49,y-1.08,z+.042],[x,y-1.56,z+.042],.024,brass);
      patch(x+s*.27,y+.48,z+.046,.075,.19,ivory);
    }
    patch(x,y+.71,z+.045,.11,.24,ivory);
    mat(1);
  }
  // Lead seams follow the taper. Each band slightly overhangs the last.
  function spire(y,r,h){
    mat(3);
    const n=near?24:mid?16:12, steps=near?21:mid?13:5;
    const radius=t=>r*(.03+.81*(1-t)+.16*Math.pow(1-t,10));
    const shades=['#424c54','#394550','#3e4750','#414b55','#3c4651'];
    post(0,y-.07,0,r*.94,r+.06,.14,'#2a3135',n);
    for(let i=0;i<steps;i++){
      const l=radius(i/steps),u=radius((i+1)/steps);
      post(0,y+(i+.5)*h/steps,0,l+.04,u,h/steps,shades[i%5],n);
    }
    if(mid)for(let i=0;i<8;i++){
      const a=i*pi/4,p=t=>[(radius(t)+.035)*Math.cos(a),y+h*t,(radius(t)+.035)*Math.sin(a)];
      for(const [a,b] of [[0,.08],[.08,.25],[.25,1]])line(p(a),p(b),.031,'#646869');
    }
    post(0,y+h+.08,0,r*.059,.049,.46,brass);
    mat(1);
  }
  // The arch has an open underside and a separate ring of voussoirs.
  mat(1);
  g.group(0,0,-15,0,()=>{
    const n=mid?16:8, at=(t,r,z)=>[Math.cos(t)*r,2.65+Math.sin(t)*r,z];
    for(let i=0;i<n;i++){
      const a=i*pi/n,b=(i+1)*pi/n;
      for(const z of [-1.48,1.48]){
        const p=at(a,3,z),q=at(b,3,z);
        g.quad(p,q,[q[0],7.1,z],[p[0],7.1,z],stone);
      }
      g.quad(at(a,3,1.48),at(b,3,1.48),at(b,3,-1.48),at(a,3,-1.48),base);
      const za=mid?1.66+.024*(i%3):1.51;
      g.quad(at(a,3,za),at(b,3,za),at(b,3.53,za),at(a,3.53,za),i%2?edge:'#c5baa3');
      if(mid){
        g.quad(at(a,3,za),at(b,3,za),at(b,3,1.48),at(a,3,1.48),base);
        g.quad(at(a,3.53,za),at(b,3.53,za),at(b,3.53,1.48),at(a,3.53,1.48),edge);
        g.quad(at(a,3,za+.002),at(a+.009,3,za+.002),at(a+.009,3.53,za+.002),at(a,3.53,za+.002),base);
      }
    }
    box(0,7.07,0,6.3,.25,3.36,edge);
    panel(0,5.98,1.82,.57,.81,ivory);
    if(mid){
      masonry(-3.24,6.22,1.495,8,2,.81,.32);
      box(0,6.85,1.5,6.31,.14,.43,base);
      post(0,5.98,1.90,.14,.09,.38,brass,6);
      for(let i=-3;i<=3;i++)box(i*.78,6.58,1.65,.28,.39,.38,edge);
    }
    for(const s of [-1,1]){
      box(5*s,3.55,0,4,7.1,2.96,stone);
      box(14*s,2.52,0,15,5.04,2.5,stone);
      box(14*s,.58,0,15.2,1.17,2.93,base);
      box(14*s,4.93,0,15.3,.39,2.93,edge);
      if(mid){
        for(let i=0;i<6;i++)box(s*3.26,.22+.445*i,1.51,.52,.417,.22,edge);
        for(let i=0;i<9;i++)box(s*(7.8+1.5*i),5.49,1.05,.85,.79,.58,stone);
      }
      if(mid){
        mat(2);
        for(let i=0;i<10;i++)box(s*2.985,1.61,-1.2+i*.27,.105,3.22,.257,i%2?'#624a35':'#73583d');
        for(const y of [.27,1.48,2.83])box(s*2.918,y,0,.06,.115,2.65,dark);
        mat(1);
        masonry(s<0?-19:7,1.18,1.268,12,8,1,.44);
        for(let i=0;i<8;i++)box(s*(8.5+i*1.35),4.50,1.36,.38,.55,.31,edge);
      }
      for(const x of [5.1,20.6])g.group(s*x,0,0,0,()=>{
        const h=x<10?10.2:8.2,r=x<10?2.03:1.78,k=mid?12:8;
        post(0,h/2,0,r+.1,r,h,stone,k);
        post(0,.7,0,r+.44,r+.1,1.4,base,k);
        post(0,h-.47,0,r,r+.42,.85,edge,k);
        post(0,h+.4,0,r+.33,r+.33,.9,stone,k);
        const sh=x<10?6.49:5.72;
        spire(h+.91,r+.66,sh);
        if(mid){
          for(let i=-4;i<4;i++){
            const a=i*pi/6,b=a+pi/6;
            const pt=(u,y)=>{
              const R=r+.12-.1*y/h;
              return [R*((1-u)*Math.sin(a)+u*Math.sin(b)),y,R*((1-u)*Math.cos(a)+u*Math.cos(b))];
            };
            for(let j=0;j<Math.floor((h-2.26)/.45);j++){
              const lo=1.42+j*.45,hi=lo+.412,split=j%2?2:1;
              for(let q=0;q<split;q++){
                const u=q/split+.017,v=(q+1)/split-.017;
                g.quad(pt(u,lo),pt(v,lo),pt(v,hi),pt(u,hi),stonePalette[(i*i+3*j+q*2+i+7)%7]);
              }
            }
          }
          post(0,1.35,0,r+.23,r+.18,.18,edge,k);
          for(let i=0;i<k;i++)g.group(0,0,0,i*pi/6,()=>{
            box(0,h-.91,r+.072,.3,.58,.37,edge);
            box(0,h+.39,r+.31,.47,.48,.1,base);
          });
          for(let i=-2;i<=2;i++)g.group(0,0,0,i*pi/6,()=>{
            panel(0,h-2.3,r+.035,.29,1.15,dark);
            panel(0,h-2.94,r+.055,.52,.13,edge);
            panel(0,h-1.64,r+.055,.46,.11,edge);
            patch(0,h-2.3,r+.082,.06,.79,glass);
          });
          post(0,h-3.3,0,r+.12,r+.12,.18,edge,k);
          pennant(0,h-4.95,r+.12);
        }
        if(x<10)flag(0,h+.91+sh,0);
      });
    }
    for(let i=-2;i<=2;i++)box(i*1.3,7.57,1,.72,.91,.72,stone);
  });
  // Clock faces share the same dial but face different streets.
  g.group(-3,0,-22,0,()=>{
    box(0,7.6,0,5.7,15.2,5.7,'#c3b499');
    for(const h of [7.8,11,15])band(h,6.24,6.24,edge,.39);
    for(const yaw of [0,pi/2])g.group(0,0,0,yaw,()=>{
      if(mid){
        masonry(-2.27,7.95,2.872,6,17,.756,.4);
        masonry(-2.77,.04,2.871,6,16,.92,.48);
        for(const x of [-1.2,0,1.2]){
          panel(x,9.55,2.89,.81,1.77,edge);
          panel(x,9.55,2.94,.53,1.45,dark);
          panel(x,9.55,3.00,.23,1.12,glass);
        }
      }
      for(const x of [-2.5,2.5])box(x,11.1,2.9,.47,8,.3,edge);
      const circle=(a,r,z)=>[r*Math.sin(a),13+r*Math.cos(a),z];
      for(let i=0;i<24;i++){
        const a=i*pi/12,b=a+pi/12;
        g.tri([0,13,2.95],circle(a,1.49,2.95),circle(b,1.49,2.95),slate);
        g.quad(circle(a,1.49,2.95),circle(b,1.49,2.95),circle(b,1.62,2.95),circle(a,1.62,2.95),brass);
        if(mid&&i%2===0)line(circle(a,1.13,3),circle(a,1.37,3),.055,ivory);
      }
      for(const a of [-1.04,.94])line(circle(0,0,3.05),circle(a,a>0?1.15:.8,3.05),.083,brass);
      if(!mid)for(const x of [-1.2,0,1.2])panel(x,9.55,2.89,.48,1.44,dark);
    });
    mat(3);
    for(let i=0;i<4;i++)g.group(0,0,0,i*pi/2,()=>{
      g.quad([-3.5,15.2,3.5],[3.5,15.2,3.5],[1.19,18.7,1.19],[-1.19,18.7,1.19],slate);
      if(mid){
        line([3.5,15.2,3.5],[1.19,18.7,1.19],.056,'#807869');
        for(let j=0;j<13;j++){
          const u=3.51-j*2.31/13;
          box(0,15.2+j*3.5/13,u,2*u,.056,.062,'#263139');
        }
      }
    });
    mat(1);
    post(0,19.31,0,1.6,1.6,1.8,stone,8);
    if(mid)for(let i=0;i<8;i++)g.group(0,0,0,i*pi/4,()=>{
      panel(0,19.40,1.59,.56,1.22,dark);
      for(let j=0;j<5;j++)panel(0,19+j*.2,1.64,.59,.07,base);
    });
    spire(20.18,1.99,5.5);
    flag(0,25.66,0);
  });
  function windowFrame(x,y,z,fine,id) {
    mat(2);
    panel(x,y,z,.97,1.29,timber);
    panel(x,y,z+.055,.82,1.13,dark);
    if(!mid||!fine)return;
    mat(0);
    const sky=['#494943','#4c585c','#555751','#666963','#57564b','#907956'];
    for(let i=0;i<3;i++)for(let j=0;j<4;j++){
      const u=x+(i-1)*.26,v=y+(j-1.5)*.267;
      patch(u,v,z+.098,.232,.237,sky[(id*i+j+Math.abs(Math.floor(x*7)))%6]);
      if(near)patch(u,v+.099,z+.101,.211,.015,'#969b91');
    }
    mat(2);
    box(x,y-.69,z+.08,1.18,.09,.27,'#77634c');
    box(x,y+.69,z+.04,1.13,.08,.2,oak);
    if(!near&&id%2)return;
    for(const s of [-1,1]){
      const sx=x+s*.653;
      for(let j=0;j<3;j++)patch(sx+(j-1)*.096,y,z+.075,.091,1.20,['#645443','#4d594c','#6b5d4d'][id%3]);
      for(const j of [-1,1])patch(sx,y+j*.42,z+.10,.33,.059,dark);
    }
  }
  function barrel(x,z){
    mat(2);
    post(x,.247,z,.31,.384,.494,'#8d6c4a',12);
    post(x,.741,z,.384,.31,.494,'#8d6c4a',12);
    post(x,.991,z,.28,.28,.015,'#6b4e35',12);
    for(const h of [.09,.32,.665,.89]){
      const r=.324+.15*Math.min(h,.99-h);
      post(x,h,z,r,r,.042,'#463f36',12);
    }
  }
  function herbBox(x,y,z,id){
    mat(2);
    box(x,y,z,1.21,.19,.32,'#775035');
    patch(x,y+.02,z+.161,1.22,.024,'#4a3529');
    mat(5);
    const n=near?19:10;
    for(let i=0;i<n;i++){
      const u=x+1.13*(rand(i*7+id)-.5),v=z+(rand(1+i*2)-.5)*.28;
      const p=[u,y+.08,v],q=[u+.27*(rand(i)-.5),y+.17+.20*rand(id+i),v+.12];
      g.tri(p,[q[0]-.09,q[1]-.03,q[2]+.053],q,i%3?'#535c2c':'#747841');
      g.tri(p,[u-.09,y+.20,v+.15],[u+.04,y+.20,v+.19],'#6a7537');
      if(near&&i%3===0)orb(...q,.045,.037,.044,id%3?'#be6634':'#b3a980',5,3);
    }
    mat(2);
  }
  function counter(id,lots) {
    mat(2);
    for(const x of [.18,2.30])for(const z of [4.41,5.02])box(x,.45,z,.09,.91,.09,timber);
    for(let i=0;i<5;i++)box(1.24,.89,4.34+.184*i,2.4,.088,.178,i%2?'#806146':'#886344');
    box(1.24,.33,5.02,2.28,.106,.067,oak);
    box(1.24,.76,5.02,2.28,.106,.067,timber);
    // Slatted trays of bread, fruit, and wheel-thrown jars.
    for(let i=0;i<3;i++){
      const x=.48+i*.756,z=4.74;
      mat(2);
      for(const s of [-1,1]){
        box(x+s*.343,1.01,z,.032,.156,.63,oak);
        box(x,1.01,z+s*.32,.717,.156,.031,'#916a49');
        box(x,.966,z+s*.32,.73,.028,.035,timber);
      }
      mat(0);
      const kind=(i+id)%3;
      if(kind===0){
        for(let n=0;n<(lots?17:9);n++){
          const u=x-.22+n%3*.22+(n>8?.038:0),v=z-.192+Math.floor(n%9/3)*.19;
          const y=1.052+(n>8?.146:0)+.028*rand(id+n);
          orb(u,y,v,.109,.106,.11,['#8d3625','#9d452a','#bf8940','#61652c'][(id+n%2)%4],lots?7:5,4);
          if(lots)post(u,y+.097,v,.015,.008,.066,dark,4);
        }
      }else if(kind===1){
        for(let n=0;n<(lots?5:3);n++){
          const u=x+(n%3-1)*.212+(n>=3?.1:0),y=1.046+(n>=3?.135:0);
          orb(u,y,z,.113,.098,.286,n%2?'#af7434':'#bc894a',lots?9:6,4);
          if(lots)for(let j=-1;j<=1;j++)box(u,y+.092,z+j*.116,.103,.018,.029,'#e4bc80',-.34);
        }
      }else{
        for(let n=0;n<4;n++){
          const u=x+(n%2-.5)*.306,v=z+(n>1?.151:-.151),c=['#876042','#65634b','#9a684d','#70533c'][n];
          const h=1.106+.08*rand(id+n),sides=lots?9:6;
          post(u,(h+.94)*.5,v,.088,.136,h-.94,c,sides);
          post(u,h+.072,v,.136,.062,.144,c,sides);
          post(u,h+.18,v,.062,.077,.084,c,sides);
          post(u,h+.224,v,.055,.055,.008,'#3b3026',sides);
        }
      }
    }
    mat(2);
    if(lots){
      barrel(-2.03,4.77);
      post(-1.33,.305,4.81,.215,.312,.61,'#907259',12);
      post(-1.33,.62,4.81,.327,.327,.061,oak,12);
      orb(-1.33,.67,4.81,.297,.148,.297,'#c5a477',10,4);
      for(let i=0;i<22;i++){
        const a=i*2.4,r=.25*rand(i);
        orb(-1.33+r*Math.cos(a),.82-.12*r,4.81+r*Math.sin(a),.029,.019,.027,'#d2b778',4,3);
      }
    }
  }
  function shop(x,z,yaw,id) {
    const h=[5.22,6.06,5.62,5.19,5.13,6.25,5.62][id%7],rise=2.56+rand(id)*1.27;
    const zinc=id%5===1||id===10, w=3.03,d=3.12;
    const tiles=zinc?['#565859','#494f53','#62615e','#555a5e','#555654','#484e54','#586068']:
      ['#894b33','#874e37','#915d44','#844933','#a05f41','#925639','#79442e'];
    const roof=tiles[(id*5)%7],plaster=['#d2c2aa','#cbb996','#b2a48e','#caba9e','#c3b5a2'][id%5];
    g.group(x,0,z,yaw,()=>{
      mat(1);
      box(0,h/2,0,2*w,h,2*d,plaster);
      band(.34,6.24,6.43,base,.68);
      if(mid)for(const a of [0,pi/2,-pi/2])g.group(0,0,0,a,()=>{
        masonry(-3.1,.032,a?3.142:3.226,9,2,.69,.314);
      });
      mat(2);
      band(h-2.38,6.34,6.51,timber,.16);
      band(h,6.37,6.5,timber,.18);
      for(const s of [-1,1]){
        const y=h+rise;
        mat(1);
        g.tri([-w,h,s*d],[w,h,s*d],[0,y,s*d],plaster);
        mat(3);
        g.quad([0,y,-3.7],[0,y,3.7],[s*3.55,h-.35,3.7],[s*3.55,h-.35,-3.7],roof);
        mat(2);
        box(s*3.52,h-.4,0,.127,.177,7.52,timber);
        line([0,y,3.72],[s*3.56,h-.36,3.72],.096,timber);
        line([0,y,-3.72],[s*3.56,h-.36,-3.72],.096,timber);
        if(mid){
          for(const j of [-1,1])box(s*w,h*.5,j*d,.165,h,.165,timber);
          if(near||!zinc)for(let j=-5;j<=5;j++){
            line([s*2.99,h-.15,j*.64],[s*3.57,h-.518,j*.64],.069,timber);
            if(near)box(s*3.09,h-2.563,j*.567,.31,.207,.124,'#694b33');
          }
          mat(3);
          const tile=(t,v,d)=>[s*3.55*t,y-(rise+.35)*t+d,v];
          const rows=near?15:10, count=near?24:16, pitch=7.36/count;
          for(let i=0;i<rows;i++){
            const a=i/rows,b=(i+1)/rows;
            for(let j=0;j<=count;j++){
              const v=-3.68+(j-.5*(i%2))*pitch;
              const l=Math.max(-3.68,v+.009),u=Math.min(v+pitch-.008,3.68);
              if(u<l)continue;
              const color=Math.floor(rand(j*71+i*397+id*11)*11);
              g.quad(tile(a,l,.018),tile(b,l,.057),tile(b,u,.057),tile(a,u,.018),color<7?tiles[color]:roof);
            }
            g.quad(tile(b,-3.68,.013),tile(b,-3.68,.057),tile(b,3.68,.057),tile(b,3.68,.013),zinc?'#323e44':'#5b3528');
          }
          if(id%3!==0&&s===(id%2?-1:1)){
            g.group(s*2.24,h+rise*.36,id%4-1.4,s*pi/2,()=>{
              mat(2);
              box(0,.23,-.54,1.25,1.23,1.16,'#53433a');
              patch(0,.27,.06,.79,.81,'#272d2f');
              for(const dx of [-.19,.19])for(const dy of [.085,.45])patch(dx,dy,.073,.34,.326,'#646b67');
              g.tri([-.65,.84,.04],[.65,.84,.04],[0,1.34,.04],plaster);
              mat(3);
              for(const t of [-1,1]){
                g.quad([0,1.36,.22],[0,1.36,-1.64],[t*.8,.75,-1.64],[t*.8,.75,.22],roof);
                line([0,1.36,.22],[t*.8,.75,.22],.059,timber);
              }
            });
          }
        }
      }
      mat(3);
      line([0,h+rise+.016,-3.78],[0,h+rise+.016,3.78],.129,tiles[4]);
      mat(1);
      const cx=(id%2?1:-1)*(1.2+.7*rand(id+11)),cz=-1.24+.43*(id%5),top=h+rise+.48+rand(id)*.46;
      box(cx,top-1.45,cz,.616,2.9,.672,'#755442');
      box(cx,top,cz,.742,.162,.796,'#988270');
      if(mid){
        for(const u of [-.146,.146]){
          post(cx+u,top+.262,cz,.116,.091,.384,'#785744',8);
          post(cx+u,top+.46,cz,.117,.117,.08,'#4d4039',8);
        }
        for(let i=0;i<13;i++)patch(cx,top-.19-.165*i,cz+.34,.616,.023,'#998578');
      }
      for(const a of [0,pi/2,-pi/2])g.group(0,0,0,a,()=>{
        if(!near && a && (yaw?a===yaw:x*a>0))return;
        const f=a?w+.04:d+.04;
        for(const s of [-1,1]){
          windowFrame(s*1.64,h-1.2,f,near||!a,id);
          if(!mid)continue;
          panel(s*.84,h-1.17,f,.13,2.28,timber);
          if(near||!a)line([s*2.38,h-2.28,f],[s*3,h-.1,f],.081,timber);
          windowFrame(s*1.79,1.58,f,near||!a,id);
          if(!a&&(id%2===0||s<0))herbBox(s*1.64,h-2.01,f+.24,id);
          if(near||!a){
            panel(s*2.72,(h-1.68)*.5,f,.122,h-3.10,timber);
            line([s*2.69,.77,f],[s*2.2,1.19,f],.071,timber);
            if(id%2)line([s*.83,h-1.92,f],[s*1.28,h-2.36,f],.064,timber);
          }
        }
      });
      mat(2);
      panel(0,h+rise*.45,d+.05,.84,1.04,dark);
      panel(0,1.13,d+.08,1.36,2.26,timber);
      panel(0,1.06,d+.14,1.05,2.09,oak);
      if(!mid)return;
      box(0,.14,d+.46,1.63,.28,.78,stone);
      for(const s of [-1,1])line([s*2.67,h+.07,d+.08],[0,h+rise-.28,d+.08],.107,timber);
      if(mid){
        for(let i=-2;i<=2;i++)panel(i*.19,1.08,d+.18,.166,1.92,i%2?oak:'#8a5735');
        for(const y of [.39,1.78])panel(0,y,d+.22,.97,.09,dark);
        box(.32,1.14,d+.27,.12,.16,.11,brass);
        for(const s of [-1,1])panel(s*.76,h+rise*.3,d+.08,.13,rise*.63,timber);
        panel(0,h+rise*.45,d+.1,.61,.76,glass);
        panel(0,h+rise*.45,d+.15,.065,.76,timber);
        panel(0,h+rise*.45,d+.15,.61,.065,timber);
      }
      if(id%2===0){
        mat(4);
        const shade=['#5b6770','#984938','#795a40','#5c6c52'][(id/2)%4];
        for(let i=0;i<9;i++){
          const u=-2.7+i*.6,c=i%2?'#ccbc98':shade;
          g.quad([u,2.83,3.2],[u+.6,2.83,3.2],[u+.6,2.48,4.26],[u,2.48,4.26],c);
          g.quad([u,2.48,4.26],[u+.6,2.48,4.26],[u+.6,2.37,5.3],[u,2.37,5.3],c);
          patch(u+.3,2.24,5.3,.60,.28,c);
          g.quad([u,2.11,5.30],[u+.6,2.11,5.30],[u+.46,1.99,5.30],[u+.14,1.99,5.30],c);
        }
        mat(2);
        for(const s of [-1,1])post(s*2.58,1.2,5.19,.057,.038,2.44,oak,6);
        line([-2.65,2.34,5.19],[2.65,2.34,5.19],.065,timber);
        counter(id,near&&Math.abs(x)<19);
      }else{
        box(-1.06,2.88,3.94,.12,.13,1.66,dark);
        box(-1.06,2.23,4.37,.13,1.06,.94,timber);
        box(-1.06,2.27,4.37,.16,.72,.67,brass);
        barrel(2.35,4.08);
        if(near)barrel(1.44,4.22);
      }
      if(near&&yaw){
        box(-2.72,.48,4.16,.91,.96,.93,oak);
        for(const y of [.12,.84])box(-2.72,y,4.16,.98,.12,1,timber);
        line([-3.1,.14,4.65],[-2.32,.84,4.65],.072,timber);
      }
    });
  }
  for(const s of [-1,1]){
    for(let i=0;i<3;i++){
      shop(s<0?-13:14,-8.4+i*8.45,i===2?0:-s*pi/2,2*i+(s<0?0:1));
      shop(s*22.3,-7.65+i*8.4,0,5+i+(s<0?3:0));
    }
    shop(s*13,-23,0,13);
  }
  mat(0);
}
