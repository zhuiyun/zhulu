"""Decode generated Oggs. Validate pitch-rate, lengths, waveform and loop edges."""
import csv,json,subprocess,sys,hashlib
from pathlib import Path
import numpy as np
from score import SCORES,CUES,sequence
def check(p,secs,loop):
    x=json.loads(subprocess.check_output(['ffprobe','-v','error','-show_entries',
      'stream=codec_name,sample_rate,duration,channels','-of','json',str(p)]))['streams'][0]
    assert x['codec_name']=='vorbis' and int(x['sample_rate'])==24000 and x['channels']==2,p
    assert abs(float(x['duration'])-secs)<.001,p
    pcm=np.frombuffer(subprocess.check_output(['ffmpeg','-v','error','-xerror','-i',str(p),'-f','f32le','-']),'<f4').reshape(-1,2)
    assert abs(len(pcm)-round(secs*24000))<=256,p
    peak=max(map(float,np.max(np.abs(pcm),axis=0)))
    rms=20*np.log10(np.std(pcm))
    wrap=np.max(np.abs(pcm[0]-pcm[-1]))
    low=np.min(np.std(pcm[:len(pcm)//24000*24000].reshape(-1,24000,2),axis=(1,2)))
    assert np.isfinite(pcm).all() and .15<peak<.97 and -26<rms<-14,(p,peak,rms)
    if loop:assert wrap<.04 and low>.0001,(p,wrap,low)
    return [p.stat().st_size,round(peak,5),round(float(rms),2),round(float(wrap),5),hashlib.sha256(p.read_bytes()).hexdigest()]
def main():
    root=Path(sys.argv[1] if len(sys.argv)>1 else 'out')
    rows=[]; hashes=set()
    for cue,bank in enumerate((SCORES,CUES)):
        for i in range(len(bank)):
            p=root/(('st' if cue else '')+f'{i+1:02}.ogg')
            name,sec,beat,events=sequence(i,cue)
            details=check(p,sec,not cue)
            assert details[-1] not in hashes
            hashes.add(details[-1])
            rows.append([p.name,name,round(sec,4),round(60/beat,3),len(events)]+details)
    w=csv.writer(sys.stdout)
    w.writerow(['id','title','seconds','bpm','events','bytes','peak','rms_dBFS','edge_delta','sha256'])
    w.writerows(rows)
if __name__=='__main__':main()
