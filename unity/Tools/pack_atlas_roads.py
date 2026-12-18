"""Bake original Layouts/*.json road centre lines for streamed geometry."""
from pathlib import Path
import hashlib,gzip,json,struct,sys,math

out=Path(__file__).resolve().parents[1]/'Assets/Resources/ZhuluWorld/Stream'
def bake(i,layout):
    design=json.loads(layout.read_text(encoding='utf8'))['design']
    paths=[(0,0,p) for _,_,p,_ in design['roads']]
    for spot in design['spots']:
        paths.extend((*spot['p'],p) for _,p,_ in spot['a'])
    data=bytearray(struct.pack('<4sBH',b'ZWR1',i,len(paths)))
    for x,y,p in paths:
        assert len(p)>=2 and all(0<=u<=1200 and 0<=v<=800 for u,v in p)
        data.extend(struct.pack('<HHH',x,y,len(p)))
        for u,v in p:data.extend(struct.pack('<HH',u,v))
    dest=out/f'Roads{i}.bytes'
    packet=gzip.compress(bytes(data),mtime=0)
    assert len(packet)<131072
    dest.write_bytes(packet)
    meta=dest.with_suffix('.bytes.meta')
    if not meta.exists():
        meta.write_text('fileFormatVersion: 2\nguid: '+hashlib.md5(('zhulu/'+dest.name).encode()).hexdigest()+'\n')
    print(layout.name,len(design['roads']),len(paths),len(packet))
if __name__=='__main__':
    for i,name in enumerate(('01_Peak','02_Silk','03_Heart','04_Lake','05_Empire')):
        bake(i,Path(sys.argv[1])/(name+'.json'))
