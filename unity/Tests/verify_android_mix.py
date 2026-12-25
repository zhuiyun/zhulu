"""Verify the post-mix PR capture and build a VFR gameplay clip from its own clock."""
from array import array
import csv
import json
import math
from pathlib import Path
import subprocess
import sys
import wave


def convert(raw):
    name, hz, channels = raw.stem.rsplit('-', 2)
    hz, channels = int(hz), int(channels)
    if channels not in (1, 2) or not 8000 <= hz <= 192000:
        raise ValueError(f'{name}: bad PCM format {hz=} {channels=}')
    data = array('f')
    data.frombytes(raw.read_bytes())
    if sys.byteorder != 'little':
        data.byteswap()
    if not data or len(data) % channels or not all(map(math.isfinite, data)):
        raise ValueError(f'{name}: invalid PCM')
    peak = max(map(abs, data))
    rms = math.sqrt(math.fsum(x*x for x in data) / len(data))
    # Keep the raw file if the argument is invalid. Never normalize a capture.
    dest = raw.with_name(name + '.wav')
    pcm = array('h', (round(32767 * max(-1., min(1., x))) for x in data))
    if sys.byteorder != 'little':
        pcm.byteswap()
    with wave.open(str(dest), 'wb') as out:
        out.setparams((channels, 2, hz, 0, 'NONE', 'not compressed'))
        out.writeframes(pcm.tobytes())
    result = dict(rate=hz, channels=channels, seconds=len(data)/(hz*channels),
                  peak=peak, rms=rms, clipped=sum(abs(x) >= 1 for x in data))
    if not result['clipped']:
        raw.unlink()
    return name, result


def video(folder, name, stats):
    # C# records the cumulative number of interleaved samples at each readback.
    # No generated frames or prerecorded soundtrack. Skip the first partial frame.
    shots = sorted((int(p.stem.rsplit('-', 1)[1]), p.name)
                   for p in folder.glob(name + '-*.jpg'))
    if len(shots) < 2:
        raise ValueError('Missing gameplay video frames')
    scale = stats['channels'] * stats['rate']
    start = shots[0][0]/scale
    end = stats['seconds']
    lines = ['ffconcat version 1.0']
    for index, (samples, file) in enumerate(shots):
        stop = shots[index+1][0]/scale if index+1 < len(shots) else end
        lines += ['file ' + file, f'duration {stop-samples/scale:.7f}']
    lines.append('file ' + shots[-1][1])
    recipe = folder / (name + '.ffconcat')
    recipe.write_text('\n'.join(lines) + '\n')
    subprocess.run(['ffmpeg', '-loglevel', 'error', '-y', '-f', 'concat',
                    '-i', recipe.name, '-ss', f'{start:.7f}', '-i', name+'.wav',
                    '-c:v', 'libx264', '-preset', 'veryfast', '-pix_fmt', 'yuv420p',
                    '-fps_mode', 'vfr', '-c:a', 'aac', '-b:a', '160k',
                    '-movflags', '+faststart', name+'.mp4'], cwd=folder, check=True)
    recipe.unlink()
    for _, file in shots:
        (folder/file).unlink()


def verify(folder):
    failures, stats, channels = [], {}, {}
    for raw in sorted(folder.glob('*.f32')):
        try:
            name, result = convert(raw)
            stats[name] = result
            print('ANDROID_MIX', name, result, flush=True)
            if result['rms'] < .00001 or result['clipped'] or result['seconds'] < .1:
                failures.append(name + ': silent, clipped or truncated')
        except (ValueError, OSError) as err:
            failures.append(str(err))
    required = {'home', 'farmer', 'harvest', 'construction', 'field', 'spectator', 'battle'}
    if required - stats.keys():
        failures.append(f'Missing {sorted(required-stats.keys())}')
    if 'harvest' in stats:
        try:
            video(folder, 'harvest', stats['harvest'])
        except (ValueError, OSError, subprocess.CalledProcessError) as err:
            failures.append(str(err))
    voices = set()
    featured = set()
    with (folder/'events.tsv').open(encoding='utf-8-sig') as events:
        for event in csv.DictReader(events, delimiter='\t'):
            if not float(event['gain']) > 0:
                continue
            bus, take = event['bus'], event['window']
            if event['asset'].startswith('ZhuluComic/'):
                bank = event['asset'].split('/')[1]
                if take == 'comic-'+bank and bus == ('report' if bank == 'announcer' else 'voice'):
                    featured.add(bank)
            if take.startswith('sample') and bus == 'voice':
                voices.add(event['asset'].rsplit('/', 1)[0])
            totals = channels.setdefault(take, {})
            totals[bus] = totals.get(bus, 0)+1
            if take in ('battle', 'spectator') and bus == 'report':
                failures.append('player report in spectator mode')
    for index in range(35):
        name = f'sample{index:02d}'
        if name not in stats or not channels.get(name, {}).get('voice'):
            failures.append('Missing individual voice ' + name)
    for bank in ('farmer','medic','announcer'):
        if bank not in featured or 'comic-'+bank not in stats:
            failures.append(f'Missing playable comic recording for {bank}')
    if len(voices) != 35:
        failures.append(f'Expected 35 voice banks, got {len(voices)}')
    if not any('music' in buses for buses in channels.values()):
        failures.append('No music playback')
    for key, takes in [('voice', ['farmer', 'harvest']), ('work', ['harvest']),
                       ('build', ['construction'])]:
        if not any(channels.get(take, {}).get(key) for take in takes):
            failures.append('Missing '+key+' in '+str(takes))
    report = dict(signal=stats, event_counts=channels, errors=failures)
    (folder/'report.json').write_text(json.dumps(report, indent=2)+'\n')
    print(json.dumps(report))
    if failures:
        raise SystemExit('Audio QA failed: ' + '; '.join(failures))


if __name__ == '__main__':
    verify(Path(sys.argv[1]))
