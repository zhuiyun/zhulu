"""Validate every exported take, including the actual Ogg decode and loop seam statistics."""
from pathlib import Path
import subprocess,sys,hashlib
import numpy as np
from catalog import ITEMS, LOOPS

def inspect(folder):
    seen=set();duration=0;size=0;seams=[];peaks=[];means=[]
    for cat,k,n in ITEMS:
        for i in range(n):
            key=f'{k}{i}'
            path=folder/(key+'.ogg')
            size+=path.stat().st_size
            raw=subprocess.check_output(['ffmpeg','-v','error','-i',str(path),'-ac','1','-ar','24000','-f','f32le','pipe:1'])
            y=np.frombuffer(raw,'<f4')
            h=hashlib.sha256(raw).digest()
            if h in seen:raise ValueError('Duplicate '+key)
            seen.add(h)
            peak=max(abs(y.min()),abs(y.max()));rms=np.sqrt((y*y).mean())
            peaks.append((peak,key));means.append((rms,key))
            if not (.03<peak<1 and .004<rms<.26 and np.isfinite(y).all() and len(y)>1100):raise ValueError((key,peak,rms))
            if k in LOOPS:
                if len(y)<3*24000:raise ValueError('Short loop '+key)
                seam=abs(y[0]-y[-1]);score=seam/np.sqrt(np.mean(np.diff(y)**2))
                seams.append((float(score),key,float(seam)))
            duration+=len(y)/24000
    print(f'{len(seen)} distinct decodes, {len(seams)} loops, {duration:.2f}s, {size/1048576:.2f} MiB')
    print('Peak',max(peaks),'RMS',min(means),max(means),'largest loop seam ratios',sorted(seams)[-5:])
if __name__=='__main__':inspect(Path(sys.argv[1] if len(sys.argv)>1 else 'out'))
