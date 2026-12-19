"""Build a labelled listening copy from 35 finished, compressed in-game cues."""
import csv
from pathlib import Path
import sys
import numpy as np
import soundfile as sf
from book import BOOK

ROLE_LABELS='盾卫 长枪兵 弓手 骑兵 冲车操作员 投石车操作员 军医 农民 虎皮寨主 山贼弓手 女匪首 蒙面劫匪 守城统领 持盾枪兵 行商 采药女 渔翁 樵夫 女猎人 游方谋士'.split()
def stamp(sample):
    sec,ms=divmod(sample//24,1000)
    return f'00:{sec//60:02d}:{sec%60:02d},{ms:03d}'
def main(source,stem):
    with BOOK.open(encoding='utf8') as f:
        rows=list(csv.DictReader(f,delimiter='\t'))
    roles=list(dict.fromkeys(r['role'] for r in rows))
    entries=[r for r in rows if r['path'].endswith('/select_01')]
    if len(entries)!=35:
        raise ValueError(len(entries))
    parts=[]
    subtitles=[]
    total=0
    current=None
    for i,row in enumerate(entries,1):
        who=row['role']
        sample,rate=sf.read(source/(row['path']+'.ogg'))
        if rate!=24000:
            raise ValueError(rate)
        pause=14400 if current!=who else 6500
        parts.append(np.zeros(pause))
        total+=pause
        parts.append(sample)
        name=ROLE_LABELS[roles.index(who)]
        pos=row['path'].split('/')[0][-2:]
        subtitles.extend([str(i), f'{stamp(total)} --> {stamp(total+len(sample))}', f'{name} {pos} · {row["text"]}', ''])
        total+=len(sample)
        current=who
    sf.write(stem.with_suffix('.wav'),np.concatenate(parts),24000)
    stem.with_suffix('.srt').write_text('\n'.join(subtitles),encoding='utf8')
if __name__=='__main__':
    main(Path(sys.argv[1]),Path(sys.argv[2]))
