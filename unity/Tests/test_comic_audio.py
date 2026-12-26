"""Check the packaged recordings without relying on a workstation audio codec."""
from collections import Counter
import csv
from pathlib import Path
import struct
import unittest
import wave

PROJECT = Path(__file__).resolve().parents[1]
AUDIO = PROJECT/'Assets/Resources/ZhuluComic'
TOOLS = PROJECT/'Tools'


class ComicAudio(unittest.TestCase):
    def test_vorbis_dialogue(self):
        with (TOOLS/'voices/featured.tsv').open(encoding='utf-8') as src:
            takes = list(csv.DictReader(src, delimiter='\t'))
        self.assertEqual(Counter(row['role'] for row in takes),
                         {'farmer': 30, 'medic': 38, 'announcer': 35})
        self.assertEqual(len({(r['role'], r['event']) for r in takes}), 40)
        self.assertCountEqual((AUDIO/(row['path']+'.ogg') for row in takes), AUDIO.rglob('*.ogg'))
        guids = set()
        for row in takes:
            with self.subTest(path=row['path']):
                clip = AUDIO/(row['path']+'.ogg')
                self.assertEqual(clip.parent.name, row['role'])
                self.assertTrue(clip.stem.startswith(row['event']+'_'))
                self.assertTrue(row['text'].strip())
                meta = Path(str(clip)+'.meta').read_text(encoding='utf-8')
                guid, = (s.split()[1] for s in meta.splitlines() if s.startswith('guid:'))
                self.assertNotIn(guid, guids)
                guids.add(guid)
                raw = clip.read_bytes()
                pos = seq = 0
                while pos < len(raw):
                    magic, version, flags, samples, serial, index, _, count = struct.unpack_from(
                        '<4sBBQIIIB', raw, pos)
                    self.assertEqual((magic, version, index), (b'OggS', 0, seq))
                    start = pos+27+count
                    if not seq:
                        stream = serial
                        self.assertEqual(raw[start:start+7], b'\x01vorbis')
                        self.assertEqual(struct.unpack_from('<BI', raw, start+11), (1, 24000))
                    self.assertEqual(stream, serial)
                    pos = start + sum(raw[pos+27:start])
                    seq += 1
                self.assertEqual(pos, len(raw))
                self.assertTrue(flags & 4, 'Missing final Vorbis page')
                self.assertAlmostEqual(samples/24000, float(row['duration']), delta=.001)
                self.assertTrue(.35 < samples/24000 < 3.5)

    def test_instrument_sources(self):
        folder = TOOLS/'sound/instruments'
        self.assertCountEqual((p.stem for p in folder.glob('*.wav')),
                              'clap click double drop flutter knock pipa roll scoop'.split())
        signals = set()
        for path in folder.glob('*.wav'):
            with wave.open(str(path), 'rb') as src:
                self.assertEqual((src.getnchannels(), src.getsampwidth(), src.getframerate()),
                                 (1, 2, 24000))
                n = src.getnframes()
                self.assertTrue(2400 < n < 48000)
                data = src.readframes(n)
                self.assertEqual(len(data), n*2)
                self.assertTrue(any(data))
                self.assertNotIn(data, signals)
                signals.add(data)
