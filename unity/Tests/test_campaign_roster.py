"""Keep the playable roster, sprite sheets, animation models and importer in sync."""
import json
from pathlib import Path
import re
import unittest

UNITY = Path(__file__).resolve().parents[1]
ASSETS = UNITY / 'Assets'


class CampaignRoster(unittest.TestCase):
    def test_campaign_only(self):
        roster = json.loads((UNITY.parent / 'preview/han2d/roster.json').read_text())
        self.assertEqual(len(roster), 29)
        ids = {entry['id'] for entry in roster}
        self.assertEqual(len(ids), 29)
        self.assertEqual({i for i in ids if not i.startswith('K_')}, {'C_farmer'})
        self.assertEqual(sum(item['group'] == '操作手' for item in roster), 7)
        atlas = ASSETS / 'Resources/Han2D'
        sprites = json.loads((atlas / 'atlas.json').read_text())['units']
        self.assertCountEqual(ids, (s['id'] for s in sprites))
        sheets = {f['sheet'] for s in sprites for f in s['frames']}
        self.assertEqual(sheets, {p.stem for p in atlas.glob('*.png')})
        models = {p.stem for p in (ASSETS / 'Resources/Han3D').glob('*.han3d')}
        self.assertTrue(ids <= models)
        self.assertEqual(len(models - ids), 28)
        binder = (ASSETS / 'Scripts/Editor/HanTroopAssets.cs').read_text()
        bound = re.findall(r'Bind\("([^"]+)","([^"]+)"', binder)
        self.assertCountEqual(('K_' + key for key, _ in bound), ids - {'C_farmer'})
        for _, source in bound:
            if '/' not in source:
                self.assertTrue((ASSETS / 'Art/HanUnits' / (source + '.glb')).exists(), source)
