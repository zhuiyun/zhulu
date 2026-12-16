// Static GLB 2.0 props embedded by build-battle.ps1. Only the active scene is
// read. No URL resolver, animation state, files or GPU readback are needed.
const FordProps = (() => {
  'use strict';
  const cache=new Map();
  // Local material overrides for Nature Kit. Match the valley grass and
  // exposed rock without modifying the source meshes or their normals.
  const terrainTones={
    tree_oak:{leafsGreen:['#526b38','#4b653b','#5c713d'],woodBark:['#765538']},
    tree_pine:{leafsDark:['#34513b','#3e5941','#354e35'],woodBarkDark:['#614731']},
    rock_large:{dirt:['#786b5b','#756b60','#756752'],grass:['#948d78','#938d7f','#948873']},
    rock_medium:{dirt:['#756958','#72685d','#716450'],grass:['#9a9381','#948c7a','#9a8f78'],_defaultMat:['#847c6b']},
    bridge_stone:{stone:['#ada893'],stoneDark:['#7a766c']},
    bridge_wood:{woodBark:['#775638'],wood:['#a98258'],stone:['#928d80']}
  };
  // City Kit Industrial 2.0 uses a 512 × 512 color atlas. These are the
  // original texels addressed by the three bundled meshes (512*y+x → RGB).
  // This keeps placement synchronous even when the game runs from a local file.
  const industrialColors={
    72048:0xffcf60,107376:0xffaa41,115056:0xffa23a,124784:0xff9832,137520:0x82879d,137584:0x525564,
    137648:0xbdc6ee,137712:0xf8f8fb,140592:0x81859b,143152:0x7f8399,144176:0x7f8398,144688:0x7e8298,
    144752:0x4f5261,144880:0xf1f1f6,145200:0x7e8298,146736:0x7d8197,146928:0xeeeef5,148272:0x7c8096,
    150832:0x7b7e94,150896:0x4c505e,151024:0xeaeaf2,153392:0x797d92,153456:0x4b4e5d,153584:0xe8e8f0,
    154928:0x797c91,154992:0x4b4e5c,158000:0x777a8f,158512:0x77798f,158576:0x494c5a,158640:0xa4abcd,
    164144:0x73768b,169264:0x717388,169392:0x969dbd,169456:0xd7d7e6,170288:0x707287,170352:0x454755,
    171312:0x6f7186,172336:0x6f7186,172848:0x6f7085,173040:0xd3d3e3,174384:0x6e6f84,174448:0x434653,
    175408:0x6d6f84,175600:0xd1d1e2,176048:0x8e95b2,176944:0x6c6e83,177008:0x424551,180016:0x6b6c81,
    180080:0x414350,182576:0x696a7f,183088:0x696a7f,183152:0x40424f,183600:0x69697e,183664:0x3f424e,
    183792:0xc8c8dc,184624:0x68697e,184688:0x3f424e,185648:0x67687d,185712:0x3f414d,185840:0xc6c6db,
    186160:0x67687d,186224:0x3e414d,187184:0x67677c,188720:0x66667b,188784:0x3d404c,190256:0x65657a,
    190320:0x3d3f4b,190384:0x7d829c,190448:0xc1c1d8,224048:0xa4c5ef,226608:0xa0c1ed,232240:0x97baea,
    237872:0x8eb3e7,251696:0x77a1df,252720:0x76a0de
  };
  const identity=[1,0,0,0, 0,1,0,0, 0,0,1,0, 0,0,0,1];
  const fail=()=>{throw Error('静态模型格式不受支持')};
  const mul=(a,b)=>b.map((v,i)=>{
    const col=i&~3,r=i&3;
    return a[r]*b[col]+a[4+r]*b[col+1]+a[8+r]*b[col+2]+a[12+r]*b[col+3];
  });
  function matrix(node){
    if(node.matrix)return node.matrix;
    const [x,y,z,w]=node.rotation||[0,0,0,1];
    const [i,j,k]=node.scale||[1,1,1];
    const [a,b,c]=node.translation||[0,0,0];
    return [
      i*(1-2*y*y-2*z*z), i*(2*x*y+2*w*z), i*(2*x*z-2*w*y),0,
      j*(2*x*y-2*w*z), j*(1-2*x*x-2*z*z), j*(2*y*z+2*w*x),0,
      k*(2*x*z+2*w*y), k*(2*y*z-2*w*x), k*(1-2*x*x-2*y*y),0,
      a,b,c,1
    ];
  }
  function decode(encoded){
    const bytes=atob(encoded), data=new DataView(new ArrayBuffer(bytes.length));
    for(let i=0;i<bytes.length;i++)data.setUint8(i,bytes.charCodeAt(i));
    const u32=i=>data.getUint32(i,true);
    if(u32(0)!==0x46546c67||u32(4)!==2||u32(8)!==bytes.length||u32(16)!==0x4e4f534a)fail();
    const jsonLength=u32(12),binary=28+jsonLength;
    if(u32(binary-4)!==0x004e4942||binary+u32(binary-8)>bytes.length)fail();
    const doc=JSON.parse(typeof TextDecoder==='undefined'?bytes.slice(20,20+jsonLength):
      new TextDecoder().decode(new Uint8Array(data.buffer,20,jsonLength)));
    if(doc.asset.version!=='2.0'||doc.buffers.length!==1||doc.buffers[0].uri)fail();
    const packed=new Map();
    function read(id){
      if(packed.has(id))return packed.get(id);
      const a=doc.accessors[id],v=doc.bufferViews[a.bufferView];
      const n={SCALAR:1,VEC2:2,VEC3:3,VEC4:4}[a.type];
      const format={5120:['getInt8',1,127],5121:['getUint8',1,255],5122:['getInt16',2,32767],
        5123:['getUint16',2,65535],5125:['getUint32',4,4294967295],5126:['getFloat32',4,1]}[a.componentType];
      if(!n||!format||a.sparse||v.buffer!==0||!Number.isSafeInteger(a.count)||a.count<1)fail();
      const [get,size,max]=format,stride=v.byteStride||size*n;
      const start=binary+(v.byteOffset||0)+(a.byteOffset||0);
      const end=binary+(v.byteOffset||0)+v.byteLength;
      if(start<binary||stride<size*n||start+(a.count-1)*stride+n*size>end||end>bytes.length)fail();
      const values=Array.from({length:a.count},(_,index)=>{
        const offset=start+index*stride;
        if(n===1)return data[get](offset,true);
        return Array.from({length:n},(_,j)=>{
          const value=data[get](offset+size*j,true);
          if(!Number.isFinite(value))fail();
          return a.normalized?Math.max(-1,value/max):value;
        });
      });
      packed.set(id,values);
      return values;
    }
    const parts=[],visited=new Set();
    const lo=[Infinity,Infinity,Infinity],hi=[-Infinity,-Infinity,-Infinity];
    let triangles=0;
    function visit(id,parent){
      if(visited.has(id))fail();
      visited.add(id);
      const node=doc.nodes[id],m=mul(parent,matrix(node));
      if(m.length!==16||m.some(v=>!Number.isFinite(v))||node.skin!=null)fail();
      const X=m.slice(0,3),Y=m.slice(4,7),Z=m.slice(8,11);
      // Inverse-transpose for normals, including non-uniform and negative scales.
      const A=cross(Y,Z),B=cross(Z,X),C=cross(X,Y);
      const winding=Math.sign(X.reduce((sum,x,j)=>sum+x*A[j],0));
      if(!winding)fail();
      if(node.mesh!=null)for(const p of doc.meshes[node.mesh].primitives){
        if((p.mode??4)!==4)fail();
        const attr=p.attributes,xyz=read(attr.POSITION);
        const positions=xyz.map(([x,y,z])=>[0,1,2].map(i=>X[i]*x+Y[i]*y+Z[i]*z+m[12+i]));
        const normals=attr.NORMAL==null?null:read(attr.NORMAL).map(([x,y,z])=>
          unit([0,1,2].map(i=>winding*(A[i]*x+B[i]*y+C[i]*z))));
        const indices=p.indices==null?xyz.map((_,i)=>i):read(p.indices);
        if(indices.length%3!==0)fail();
        const material=doc.materials?.[p.material]?.pbrMetallicRoughness;
        const rgba=material?.baseColorFactor||[1,1,1,1];
        const texture=material?.baseColorTexture;
        const attribute=attr.COLOR_0==null?null:read(attr.COLOR_0);
        let vertexColor=attribute;
        if(texture){
          const src=doc.images?.[doc.textures?.[texture.index]?.source]?.uri;
          if(src!=='Textures/colormap.png')fail();
          const transform=texture.extensions?.KHR_texture_transform;
          if(transform?.scale||transform?.offset||transform?.rotation)fail();
          const uv=read(attr['TEXCOORD_'+(transform?.texCoord??texture.texCoord??0)]);
          vertexColor=uv.map(([u,v],index)=>{
            const rgb=industrialColors[Math.floor(v*512)*512+Math.floor(u*512)];
            if(rgb==null)fail();
            return [16,8,0].map((bits,j)=>((rgb>>bits)&255)/255*(attribute?attribute[index][j]:1));
          });
        }
        const color=ids=>'#'+[0,1,2].map(i=>{
          const k=vertexColor?ids.reduce((v,j)=>v+vertexColor[j][i],0)/3:1;
          return Math.round(Math.max(0,Math.min(1,rgba[i]*k))*255).toString(16).padStart(2,'0');
        }).join('');
        const tint=vertexColor?null:color();
        const faces=[];
        for(let j=0;j<indices.length;j+=3){
          const ids=indices.slice(j,j+3);
          if(winding<0)[ids[1],ids[2]]=[ids[2],ids[1]];
          for(const index of ids){
            if(!Number.isInteger(index)||!positions[index]||normals&&!normals[index])fail();
            for(let k=0;k<3;k++){
              lo[k]=Math.min(lo[k],positions[index][k]);hi[k]=Math.max(hi[k],positions[index][k]);
            }
          }
          faces.push([ids[0],ids[1],ids[2],tint||color(ids)]);
        }
        triangles+=faces.length;
        parts.push({positions,normals,faces,materialName:doc.materials?.[p.material]?.name});
      }
      for(const child of node.children||[])visit(child,m);
    }
    for(const id of doc.scenes[doc.scene??0].nodes)visit(id,identity);
    if(!triangles||!lo.every(Number.isFinite)||!hi.every(Number.isFinite)||hi[1]<=lo[1])fail();
    const foot=[(lo[0]+hi[0])/2,lo[1],(lo[2]+hi[2])/2];
    const height=hi[1]-lo[1];
    for(const part of parts)for(const p of part.positions)for(let i=0;i<3;i++)p[i]=(p[i]-foot[i])/height;
    return parts;
  }
  function place(g,name,x,y,z,height,yaw=0){
    if(![x,y,z,height,yaw].every(Number.isFinite)||height<=0||typeof FordPropAssets==='undefined'
        ||!Object.prototype.hasOwnProperty.call(FordPropAssets,name))return false;
    if(!cache.has(name)){
      try {cache.set(name,decode(FordPropAssets[name]))}
      catch {cache.set(name,null)}
    }
    const parts=cache.get(name);
    if(!parts)return false;
    // Rebuilding a saved map or changing camera yaw keeps each tree's tint.
    const seed=(Math.imul(Math.round(x*32),73856093)^Math.imul(Math.round(z*32),19349663))>>>0;
    g.material(0);
    g.group(x,y,z,yaw,()=>{
      for(const {positions,normals,faces,materialName} of parts){
        const tones=terrainTones[name]?.[materialName];
        const tint=tones?.[seed%tones.length];
        const vertices=positions.map(p=>[p[0]*height,p[1]*height,p[2]*height]);
        for(const [i,j,k,sourceColor] of faces){
          const color=tint||sourceColor;
          if(normals)g.smoothTri(vertices[i],vertices[j],vertices[k],normals[i],normals[j],normals[k],color);
          else g.tri(vertices[i],vertices[j],vertices[k],color);
        }
      }
    });
    return true;
  }
  return {place};
})();
