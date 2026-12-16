// Song-inspired gatehouse, street-side tea houses and tiled market galleries.
function buildEast(g, level) {
  const mid=level>0, near=level===2, pi=Math.PI;
  const {sin,cos,abs,min,max}=Math;
  const {box,cyl,quad,tri,group,ball}=g;
  const mat=i=>g.material(i);
  const red='#893326', vermilion='#a1402a', beam='#4c2921', elm='#67432c';
  const gold='#cda561', blue='#276160', black='#252829', coal='#313737';
  const ivory='#c9b99c', white='#d8c9ac', ash='#7a807e', grey='#666b6c';
  const tiles=['#42494a','#484e4e','#3e4546','#4d5150','#434a49','#535857'];
  const brick=['#737774','#646a69','#6e7374','#7a7b76','#757973','#7e8078'];
  const line=(a,b,r,c,n=4)=>g.beam(a,b,r,c,n);
  const panel=(x,y,z,w,h,c)=>quad([x-w/2,y-h/2,z],[x+w/2,y-h/2,z],[x+w/2,y+h/2,z],[x-w/2,y+h/2,z],c);
  const band=(y,w,d,h,c)=>box(0,y,0,w,h,d,c);
  // The hip seams use the same parameterisation on the adjoining faces.
  // Height drops rapidly off the ridge, then curls up at the four corners.
  function roof(y,W,D,H,R,quality,finial=true){
    mat(3);
    const main=quality>=3, rows=quality?[0,4,6,7,10][quality]:3;
    const ratio=quality?[1,1.55,2.6,2.85,4.2][quality]:.65;
    function point(side,u,t,dy=0){
      const edge=R*(1-t)+W*t;
      const h=y+dy+H*((1-t)**1.72+.27*abs(u)**4*t**2+.038*t);
      const p=side<2?[u*edge,h,D*t]:[edge,h,u*D*t];
      if(side%2){p[0]*=-1;p[2]*=-1}
      return p;
    }
    for(let f=0;f<4;f++){
      const count=max(6,2*Math.ceil((f<2?W:D)*ratio));
      const p=(u,t,dy=0)=>point(f,u,t,dy);
      for(let i=0;i<count;i++){
        const l=i*2/count-1,r=(i+1)*2/count-1;
        for(let j=0;j<rows;j++){
          const a=j/rows,b=(j+1)/rows;
          const tone=quality?tiles[(i*7+(i%3)*j+f+Math.floor(j*.34))%6]:tiles[2];
          quad(p(l,a),p(r,a),p(r,b),p(l,b),tone);
          if(quality>1){
            // Raised semicylindrical covers between adjacent channels.
            const u=l+(r-l)*.56,dx=(r-l)*.245;
            quad(p(u-dx,a,.008),p(u,a,.07),p(u,b,.07),p(u-dx,b,.008),'#565b57');
            quad(p(u,a,.07),p(u+dx,a,.008),p(u+dx,b,.008),p(u,b,.07),'#343b3b');
          }
        }
        quad(p(l,1),p(r,1),p(r,1,-.17),p(l,1,-.17),coal);
        quad(p(l,1,-.17),p(r,1,-.17),p(r,.7,-.33),p(l,.7,-.33),beam);
        if(quality){
          quad(p(l,1,-.18),p(r,1,-.18),p(r,1,-.21),p(l,1,-.21),gold);
          if(main && f===0){
            const a=p((l+r)/2,1,-.045);
            line(a,[a[0],a[1],a[2]+.065],.087,'#62645b');
          }
        }
      }
    }
    for(const side of [-1,1])for(const k of [-1,1]){
      const p=t=>point(k>0?0:1,side,t,.07);
      for(let j=0;j<rows;j++){
        const a=p(j/rows),b=p((j+1)/rows);
        if(quality)line(a,b,main?.131:.088,'#62645c');
        else quad(a,b,[b[0],b[1]-.2,b[2]],[a[0],a[1]-.2,a[2]],coal);
      }
      const a=p(1),top=[a[0]+k*side*.32,a[1]+(main?.53:.31),a[2]+k*.25];
      line(a,top,main?.105:.071,coal);
      if(main){
        for(const t of [.75,.83,.91]){
          const q=p(t);cyl(q[0],q[1]+.16,q[2],.15,.082,.34,'#646458',5);
          ball(q[0],q[1]+.36,q[2],.132,.11,.12,'#857450',5,3);
        }
        const b=[a[0],a[1]-.57,a[2]];
        line(a,b,.016,beam);cyl(b[0],b[1],b[2],.13,.059,.22,gold,7);
      }
    }
    if(R>.1){
      band(y+H+.09,2*R+.44,.37,.27,coal);
      if(finial)for(const k of [-1,1]){
        const a=[R*k,y+H+.15,0], b=[(R+.4)*k,y+H+.36,0];
        line(a,b,.18,coal);line(b,[(R+.47)*k,y+H+.72,0],.139,coal);
        if(main)line(b,[(R+.18)*k,y+H+.86,0],.11,'#78715f');
      }
    }
    mat(2);
  }
  function bracket(x,y,z,detailed){
    box(x,y-.37,z,.43,.32,.45,red);
    box(x,y-.21,z+.09,.93,.14,.56,blue);
    if(!detailed)return;
    for(const s of [-1,1]){
      box(x+s*.34,y-.126,z+.13,.17,.154,.43,gold);
      box(x+s*.4,y+.019,z+.22,.51,.15,.51,red);
    }
    box(x,y-.081,z+.34,.23,.32,.82,blue);
    box(x,y+.045,z+.58,.86,.13,.24,vermilion);
  }
  function lantern(x,y,z,r,fine){
    mat(4);
    const c='#aa281b',b='#ce4526';
    ball(x,y,z,r,r*1.23,r,b,fine?12:6,fine?8:4);
    if(!mid){mat(2);return}
    for(const k of [-1,1]){
      cyl(x,y+k*r*1.11,z,r*.53,r*.53,r*.21,beam,8);
      cyl(x,y+k*r*1.04,z,r*.58,r*.58,r*.069,gold,8);
    }
    cyl(x,y+1.54*r,z,.018,.02,.7*r,beam,4);
    cyl(x,y-r*1.62,z,r*.11,r*.057,r*.8,c,6);
    if(fine)for(let j=-2;j<=2;j++){
      const t=j*.34;
      cyl(x,y+r*t,z,r*Math.sqrt(1-(t/1.23)**2)*1.014,r*Math.sqrt(1-(t/1.23)**2)*1.014,.014,c,12);
    }
    mat(2);
  }
  function lattice(x,y,z,w,h,fine){
    panel(x,y,z,w,h,black);
    const n=fine?7:4;
    for(let i=0;i<n;i++)panel(x-w/2+(i+.5)*w/n,y,z+.014,w/n-.044,h-.089,'#907b59');
    for(const k of [-1,1]){
      panel(x,y+k*h*.29,z+.03,w,.058,beam);
      if(fine){
        box(x+k*w*.5,y,z+.02,.058,h+.07,.082,beam);
        box(x,y+k*h*.50,z+.02,w+.1,.079,.139,elm);
      }
    }
  }
  function wall(x,y,z,w,h){
    if(!mid)return;
    const nx=Math.ceil(w/.87),ny=Math.ceil(h/.36),dx=w/nx,dy=h/ny;
    for(let j=0;j<ny;j++)for(let i=0;i<=nx;i++){
      const a=max(0,(i-j%2*.5)*dx),b=min(w,(i+1-j%2*.5)*dx);
      if(b>a)panel(x+(a+b)*.5,y+(j+.5)*dy,z,b-a-.016,dy-.018,brick[(i*31+j*23+i*j)%6]);
    }
  }
  function hall(y,w,d,h,n){
    mat(2);
    band(y+h/2,w*2-.72,d*2-.74,h,red);
    band(y+.14,2*w+.48,2*d+.51,.27,beam);
    band(y+h-.31,2*w+.6,2*d+.6,.37,blue);
    band(y+h-.55,2*w+.68,2*d+.68,.11,gold);
    for(const k of [-1,1])group(0,y,0,k>0?0:pi,()=>{
      for(let j=0;j<=n;j++){
        const x=w*(2*j/n-1);
        cyl(x,h*.5,d,.21,.175,h,vermilion,mid?8:5);
        if(mid)bracket(x,h,d,k>0);
        if(j<n){
          if(mid)lattice(x+w/n,h*.48,d-.33,2*w/n-.5,h-.96,k>0);
          else panel(x+w/n,h*.48,d-.33,2*w/n-.5,h-.96,black);
        }
      }
    });
    for(const k of [-1,1])group(0,y,0,k*pi/2,()=>{
      for(let j=-1;j<=1;j++){
        panel(j*d*.56,h*.48,w-.29,d*.52,h-.98,black);
        if(mid)lattice(j*d*.56,h*.48,w-.265,d*.48,h-1.06,false);
      }
    });
  }
  // Brushwork is part of the boards, so the characters retain perspective.
  const glyph={
    临:['12 18','31 39','61 44','52 92','63 74','45 95 99 49 45','75 79'],
    川:['21 26 18 09','51 58','91 99'],
    城:['12 18','04 24','08 27','29 34 94','34 36 56 58 48','61 74 78 99 98','85 79','81 92'],
    茶:['12 92','31 33','71 73','53 35 06','53 75 96','26 86','54 59 49','37 19','77 99'],
    酒:['11 22','04 15','18 26','31 91','51 54 45','71 75 85','33 93 99 39 33','36 96','38 98'],
    米:['51 59','12 34','82 64','05 95','55 28 09','55 78 99']
  };
  function letter(c,x,y,z,size){
    const p=t=>[x+(Number(t[0])-4.5)*size/10,y+(5-Number(t[1]))*size/10,z];
    for(const stroke of glyph[c]){
      const a=stroke.split(' ').map(p);
      for(let i=1;i<a.length;i++){
        const A=a[i-1],B=a[i],dx=B[0]-A[0],dy=B[1]-A[1];
        const r=.043*size/Math.hypot(dx,dy);
        const edge=(a,k)=>[a[0]-dy*r*k,a[1]+dx*r*k,z];
        quad(edge(A,1),edge(B,.78),edge(B,-.78),edge(A,-1),'#e7bf70');
      }
    }
  }
  function sign(x,y,z,text,size){
    mat(2);
    const w=text.length*size*1.12+.29;
    box(x,y,z,w,size*1.37,.1,gold);
    box(x,y,z+.036,w-.08,size*1.37-.08,.095,'#20312e');
    for(let j=0;j<text.length;j++)letter(text[j],x+((text.length-1)*.5-j)*size*1.12,y,z+.09,size);
  }
  // Main tunnel and parapets. The back of the arch remains open.
  group(0,0,-17.2,0,()=>{
    mat(1);
    for(const s of [-1,1]){
      box(14.75*s,4,0,23.5,8,5.3,grey);
      box(14.75*s,.36,0,23.5,.72,5.54,'#5b5e58');
      wall(s<0?-26.5:3,.73,2.66,23.5,7.02);
      for(let i=0;i<10;i++)box(s*(10+1.7*i),8.47,2.31,1.04,.92,.62,ash);
      for(let i=0;i<9;i++)box(3.29*s,.16+i*.326,2.738,.57,.31,.16,ash);
    }
    const n=mid?25:13;
    const arc=(j,r,z)=>[r*cos(j*pi/n),2.92+r*sin(j*pi/n),z];
    for(let j=0;j<n;j++){
      for(const z of [2.65,-2.65]){
        const a=arc(j,3,z),b=arc(j+1,3,z);
        quad(a,b,[b[0],8,z],[a[0],8,z],grey);
      }
      quad(arc(j,3,-2.65),arc(j+1,3,-2.65),arc(j+1,3,2.65),arc(j,3,2.65),'#4e4a42');
      quad(arc(j,3,2.8),arc(j+.98,3,2.8),arc(j+.98,3.56,2.8),arc(j,3.56,2.8),j%2?ash:'#a8a399');
      quad(arc(j,3,2.8),arc(j+1,3,2.8),arc(j+1,3,2.65),arc(j,3,2.65),ash);
    }
    band(7.88,53.28,5.81,.25,'#969287');
    band(8.1,18.95,7.32,.43,grey);
    band(8.37,19.26,7.67,.17,ivory);
    hall(8.44,8.49,3.13,3.29,7);
    roof(11.72,10.77,4.94,2.74,6.15,near?4:mid?3:0);
    band(12.68,12.65,4.71,1.46,beam);
    band(13.06,13.28,5.23,.24,blue);
    hall(13.28,6.46,2.40,2.88,5);
    roof(16.18,8.67,4.27,3.59,4.57,near?4:mid?3:0);
    sign(0,10.41,3.44,'临川城',.96);
    for(const k of [-1,1]){
      lantern(k*6.02,10.55,4.12,.45,near);
      lantern(k*3.61,10.55,4.12,.45,near);
      for(const x of [12,18,24]){
        mat(2);cyl(k*x,10.05,2.36,.067,.057,4.18,beam,6);
        mat(4);
        const p=(j,dy)=>[k*x+j*.182,11.87+dy-.11*sin(j*.44),2.36+.16*sin(j*.76+dy)];
        for(let j=0;j<10;j++){
          quad(p(j,0),p(j+1,0),p(j+1,-1.16),p(j,-1.16),red);
          quad(p(j,-1.16),p(j+1,-1.16),p(j+1,-1.23),p(j,-1.23),gold);
        }
      }
      if(mid){
        mat(2);
        box(2.926*k,1.57,0,.13,3.15,4.96,red);
        for(let i=0;i<8;i++)for(let j=0;j<5;j++)
          ball(2.84*k,.32+j*.57,-2.18+i*.62,.052,.073,.073,gold,5,3);
        for(let j=0;j<10;j++)box(k*(.45+j*.89),8.94,3.59,.116,1.14,.121,red);
        box(k*4.45,9.35,3.59,8.9,.12,.16,beam);
      }
    }
  });
  // A stepped pagoda marks the northern road beyond the city wall.
  group(-15,0,-24,0,()=>{
    for(let i=0;i<6;i++){
      const w=3.55-.34*i,h=3.6-i*.21,y=i*(4.1-(i-1)*.105);
      mat(1);band(y+h*.5,2*w,2*w,h+.97,i%2?'#b1a185':'#c5b697');
      mat(2);band(y+h-.24,w*2+.45,w*2+.45,.47,red);
      for(let k=0;k<4;k++)group(0,0,0,k*pi/2,()=>{
        for(let s=-1;s<=1;s++){
          panel(s*w*.63,y+h*.52,w+.02,w*.34,h*.5,'#312728');
          if(mid)box(s*w*.84,y+h*.52,w+.02,.123,h,.127,beam);
        }
      });
      roof(y+h,w+1.16,w+1.16,i===5?2.66:1.81,0,0,false);
    }
    mat(0);cyl(0,25,0,.098,.032,3.8,beam,6);
    for(let j=0;j<6;j++)cyl(0,24.6+j*.31,0,.51-j*.066,.39-j*.049,.18,gold,8);
    ball(0,26.85,0,.148,.17,.148,gold,8,4);
  });
  // Glazed jars, bamboo trays and small piles of fruit.
  function market(id,fine){
    mat(2);
    box(-.4,.46,4.66,3.63,.92,.86,'#5d3c28');
    box(-.4,.95,4.66,3.78,.112,1.04,elm);
    for(let i=0;i<11;i++)panel(-2+i*.32,.48,5.104,.303,.78,i%2?'#80573a':'#724e33');
    for(let i=0;i<3;i++){
      const u=-1.56+i*1.16;
      for(const s of [-1,1]){
        box(u+s*.54,1.08,4.68,.056,.15,.84,elm);
        box(u,1.08,4.68+s*.42,1.12,.15,.055,'#b08857');
      }
      mat(0);
      if(i===2){
        for(let j=0;j<4;j++){
          const x=u+(j%2-.5)*.43,z=4.69+(j<2?-.19:.19),c=['#688075','#9b8d78','#45575a','#885336'][j];
          cyl(x,1.14,z,.132,.17,.27,c,8);
          cyl(x,1.33,z,.17,.088,.116,c,8);
          cyl(x,1.416,z,.09,.104,.073,c,8);
          cyl(x,1.456,z,.074,.074,.008,black,8);
        }
      }else for(let j=0;j<(fine?22:8);j++){
        const a=j*2.4,r=.44*Math.sqrt((j+.1)/(fine?22:8));
        const c=[['#bc772a','#ce8d3e'],['#798436','#99a34a'],['#8d3224','#9d392b']][(id+i)%3][j%2];
        ball(u+r*cos(a),1.22-r*.21,4.66+r*.76*sin(a),.115,.107,.106,c,fine?7:5,fine?5:3);
      }
      mat(2);
    }
    for(const x of [1.94,2.56]){
      cyl(x,.42,4.76,.213,.356,.84,'#9e7846',11);
      cyl(x,.83,4.76,.386,.38,.083,'#593c25',11);
      ball(x,.866,4.76,.319,.138,.319,'#c8b78f',9,4);
    }
  }
  // Projecting trade banners read from both ends of the street.
  function banner(text,light){
    mat(2);
    line([2.94,3.52,3.76],[2.94,3.52,5.91],.044,beam,6);
    line([2.94,2.95,3.9],[2.94,3.53,5.12],.05,elm,6);
    ball(2.94,3.52,5.94,.093,.093,.093,gold,7,4);
    group(2.94,0,5.37,pi/2,()=>{
      mat(4);
      const p=(u,v)=>[u*.42,3.52-v*1.89,.039*sin(v*8+u)*v];
      for(let j=0;j<18;j++){
        const a=j/18,b=(j+1)/18;
        quad(p(-1,a),p(1,a),p(1,b),p(-1,b),[1,15].includes(j)?gold:light?'#952b1c':'#1f4246');
      }
      for(const s of [-1,1]){
        group(0,2.67,0,s<0?pi:0,()=>letter(text,0,0,.034,.68));
        for(let j=0;j<10;j++){
          const q=p(s*(j+.5)/10,1);
          line(q,[q[0],q[1]-.114-(j%3)*.03,q[2]],.012,gold,3);
        }
      }
    });
    mat(2);
  }
  function shop(x,z,yaw,id){
    const h=[5.71,6.12,5.17,5.84,6.24,5.57][id%6],w=3.1,d=2.88;
    const inner=abs(x)<17,focus=inner&&x<0&&z<3, fine=near&&inner;
    group(x,0,z,yaw,()=>{
      mat(1);
      band(h*.5,w*2,d*2,h,id%2?'#c3b59d':'#b3a48e');
      band(.26,6.38,6,.52,grey);
      box(0,.134,3.15,6.42,.268,.79,ash);
      mat(2);
      band(h-.19,6.57,6.31,.33,beam);
      band(3.15,6.48,6.14,.26,elm);
      for(const k of [-1,1]){
        for(const j of [-1,1])box(w*k,h*.5,d*j,.175,h,.17,beam);
        box(k*w,1.55,3.93,.18,3.1,.17,red);
        box(k*w,h*.5,0,.134,h,.17,beam);
        if(mid){
          group(0,0,0,k*pi/2,()=>{
            for(const side of [-1,1]){
              lattice(1.46*side,h-1.39,w+.04,1.52,1.57,false);
              lattice(1.46*side,1.72,w+.04,1.31,1.67,false);
            }
          });
          bracket(k*w,h,d,fine);
          bracket(k*w,3.08,3.76,false);
        }
      }
      for(let i=-1;i<=1;i++){
        const x=i*1.99;
        if(mid){
          lattice(x,(h+3.11)/2,d+.062,1.7,h-3.79,fine);
          if(i)lattice(x,1.69,d+.062,1.72,1.67,fine);
        }else panel(x,h-1.46,d+.062,1.49,1.51,black);
      }
      box(0,1.51,d+.06,1.61,2.56,.084,black);
      if(mid){
        for(let j=0;j<8;j++)panel((j-3.5)*.194,1.46,d+.11,.186,2.38,j%2?beam:elm);
        for(const k of [-1,1]){
          box(k*.854,1.5,d+.14,.11,2.48,.12,red);
          ball(k*.127,1.42,d+.16,.044,.047,.044,gold,6,3);
        }
      }
      roof(h,3.94,3.89,1.97+id%4*.17,2.51,mid?(fine?2:1):0);
      // Timber gallery. A shallow curved pent roof shelters the stalls.
      box(0,2.99,3.96,6.69,.23,.22,beam);
      mat(3);
      const columns=mid?24:8;
      const p=(i,t)=>[(i/columns-.5)*7,2.97+.58*(1-t)**2+.16*abs(2*i/columns-1)**4,2.92+t*1.86];
      for(let j=0;j<columns;j++){
        for(let k=0;k<3;k++)quad(p(j,k/3),p(j+1,k/3),p(j+1,(k+1)/3),p(j,(k+1)/3),tiles[j%6]);
        if(fine)for(let k=0;k<3;k++)line(p(j,k/3),p(j,(k+1)/3),.041,'#5b5b54');
      }
      mat(2);
      box(0,2.9,4.67,6.81,.18,.16,red);
      if(mid){
        const trade='茶酒米'[id%3];
        sign(0,2.58,4.812,trade,.48);
        for(const k of [-1,1])lantern(k*2.4,2.29,4.58,.318,fine);
        if(inner){
          if(id<4)banner(trade,id%2);
          // A second-floor gallery overlooking the avenue.
          box(0,3.59,3.37,6.53,.17,.98,elm);
          box(0,4.39,3.79,6.43,.085,.12,red);
          box(0,3.79,3.79,6.43,.087,.11,beam);
          for(let j=-12;j<=12;j++){
            const column=j%6===0;
            box(j*.265,4.025,3.79,column?.107:.048,column?.89:.63,.092,column?red:elm);
            if(column)cyl(j*.265,4.49,3.79,.085,.052,.068,gold,5);
          }
          for(const k of [-1,1]){
            box(k*3.18,4.39,3.37,.10,.087,.95,red);
            box(k*3.13,3.24,3.67,.17,.73,.18,beam);
          }
          mat(4);
          for(let i=0;i<5;i++){
            const x=-1.73+i*.7;
            panel(x+.315,2.14,3.28,.66,.98,id%2?'#405560':'#863827');
            panel(x+.315,1.76,3.298,.66,.046,ivory);
          }
          if(focus||id%3===2)market(id,near&&focus);
          else{
            mat(2);
            box(-2.19,.72,4.57,.99,.14,.45,elm);
            for(const s of [-1,1])box(-2.19+s*.42,.35,4.57,.12,.73,.39,beam);
          }
        }
      }
    });
  }
  for(const k of [-1,1]){
    for(let i=0;i<3;i++){
      shop(k<0?-13:14,-8.4+i*8.45,i===2?0:-k*pi/2,2*i+(k<0?0:1));
      shop(k*22.3,-7.65+i*8.4,0,7+i+(k<0?3:0));
    }
    if(k>0)shop(13,-24,0,13);
  }
  mat(0);
}
