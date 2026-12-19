"""Bake game audio locally from the recording sheet. No inference service used."""
import argparse
import csv
import os
from pathlib import Path
import hashlib
import numpy as np
import soundfile as sf
from book import BOOK, ROOT, compile_book

RATE = 24000
OUT = ROOT.parent.parent / 'Assets/Resources/ZhuluVoices'

def engine(model):
    import sherpa_onnx as s
    cfg = s.OfflineTtsConfig(model=s.OfflineTtsModelConfig(
        kokoro=s.OfflineTtsKokoroModelConfig(
            model=str(model / 'model.onnx'), voices=str(model / 'voices.bin'),
            tokens=str(model / 'tokens.txt'), data_dir=str(model / 'espeak-ng-data'),
            lexicon=','.join(str(model / f) for f in ('lexicon-us-en.txt','lexicon-zh.txt'))),
        num_threads=min(3, os.cpu_count() or 1)))
    if not cfg.validate():
        raise ValueError('Missing or invalid Kokoro v1.1 model')
    return s.OfflineTts(cfg)

def checked(samples, key):
    x = np.asarray(samples, dtype=np.float32)
    if x.ndim != 1 or not 0.10*RATE <= x.size <= 8*RATE or not np.isfinite(x).all():
        raise ValueError('invalid samples '+key)
    if np.abs(x).max()<.003 or np.mean(x*x)<1e-7:
        raise ValueError('silent '+key)
    return x

def master(x, key):
    x = checked(x, key)
    x = x - x.mean()
    nz = np.flatnonzero(np.abs(x) > .012 * np.abs(x).max())
    x = x[max(0,nz[0]-480):nz[-1]+1200]
    ramp = np.linspace(0,1,min(120, x.size//4))
    x[:len(ramp)] *= ramp
    x[-len(ramp):] *= ramp[::-1]
    x *= min(.76/np.abs(x).max(), .119/np.sqrt(np.mean(x*x)))
    return checked(x,key)

# Pronunciation hints for polyphonic Han characters in the bundled Kokoro lexicon.
# The unchanged recording text is kept in lines.tsv for subtitles and review.
READINGS = {
    "何处": "何触", "末将": "末匠", "守将": "守匠", "重整": "崇整",
    "树倒": "树岛", "背好药篓": "杯好药篓", "背起柴": "杯起柴",
    "晒干": "晒甘", "放长": "放常", "扎紧": "匝紧", "扎成": "匝成",
    "趁空": "趁控", "空当": "控档", "绞盘转": "绞盘赚",
}

def pronunciation(text):
    if text == "着！":
        return "招！"
    for word,hint in READINGS.items():
        text = text.replace(word,hint)
    return text

def speak(tts, row, sid, speed):
    a = tts.generate(text=pronunciation(row["text"]), sid=sid, speed=speed)
    if a.sample_rate != RATE:
        raise ValueError('invalid model sample rate')
    return master(a.samples,row['path'])

def render(tts, row):
    sid = int(row['speaker'])
    speed = {'hurt':1.07,'attack':1.09,'fight':1.1,'spot':1.06,'idle':.96,
             'death':.9, 'alert':1.05, 'incoming':1.04}.get(row['event'],1.)
    if row['role']!='group':
        return speak(tts,row,sid,speed)
    # Different recorded speaker embeddings form the chorus. No pitch-shift copies.
    takes = [(delay, speak(tts,row,who,speed*scale)) for delay,who,scale in
             ((0,sid,1.),(773,69,.98),(1421,83,1.02),(2209,96,1.01))]
    mix = np.zeros(max(d+x.size for d,x in takes),np.float32)
    for d,x in takes:
        mix[d:d+x.size]+=x
    return master(mix,row['path'])

def main():
    cli = argparse.ArgumentParser()
    cli.add_argument('model', type=Path, nargs='?')
    cli.add_argument('--out',type=Path,default=OUT)
    cli.add_argument('--masters',type=Path)
    cli.add_argument('--check-only',action='store_true')
    cli.add_argument('--resume',action='store_true')
    cli.add_argument('--shard', type=int, default=0)
    cli.add_argument('--parts', type=int, default=1)
    args=cli.parse_args()
    if not 0 <= args.shard < args.parts:
        cli.error('invalid shard')
    if BOOK.read_text(encoding='utf8')!=compile_book()[0]:
        raise SystemExit('Regenerate recording sheet')
    with BOOK.open(encoding='utf8') as f:
        rows=list(csv.DictReader(f,delimiter='\t'))[args.shard::args.parts]
    if not args.check_only:
        tts=engine(args.model)
    seen=set()
    size=length=0
    for i,row in enumerate(rows,1):
        key=row['path']
        target=args.out/(key+'.ogg')
        if not args.check_only and not (args.resume and target.is_file()):
            x=render(tts,row)
            target.parent.mkdir(parents=True,exist_ok=True)
            if args.masters:
                wav=args.masters/(key+'.wav')
                wav.parent.mkdir(parents=True,exist_ok=True)
                sf.write(wav,x,RATE,subtype='PCM_24')
            sf.write(target,x,RATE,format='OGG',subtype='VORBIS',compression_level=.80)
        decoded,rate=sf.read(target, dtype='float32')
        x=checked(decoded,key)
        digest=hashlib.sha256(x.tobytes()).digest()
        if digest in seen or rate!=RATE or np.abs(x).max()>=.999:
            raise ValueError('duplicate, incorrect rate or clipped: '+key)
        seen.add(digest)
        length+=len(x)
        size+=target.stat().st_size
        if i%50==0:
            print(f'{i}/{len(rows)} clips, {size/1048576:.2f} MiB')
    if len(list(args.out.rglob('*.ogg')))!=len(rows):
        raise ValueError('unexpected stale clips in output')
    print(f'PASS {len(rows)} unique files, {length/RATE:.1f}s, {size/1048576:.2f} MiB')

if __name__=='__main__':
    main()
