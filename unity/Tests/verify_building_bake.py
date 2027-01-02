"""Rebuild campaign buildings, ridges and bridge geometry in temporary storage (requires NumPy)."""
from pathlib import Path
import shutil
import sys
import tempfile

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "Tools"))
import q_world
import q_buildings
import q_broad_bridges


def check():
    packs = ("base", "Village", "Distant")
    source = q_world.ROOT
    expected = {key: (v, f) for pack in packs for key, v, f in q_world.read(pack)}
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        for pattern in ("Model_*.bytes", "CampaignModel_*.bytes", "CampaignProps4_*.bytes"):
            for path in source.glob(pattern):
                shutil.copyfile(path, root / path.name)
        q_world.ROOT = q_buildings.ROOT = q_broad_bridges.ROOT = root
        try:
            original={k:(v,i) for k,v,i in q_world.read("Ridges")}
            q_world.build("Ridges")
            rebaked={k:(v,i) for k,v,i in q_world.read("Ridges")}
            assert len(rebaked)==30 and original.keys()==rebaked.keys()
            for key,(v,i) in rebaked.items():
                old,indices=original[key]
                np.testing.assert_array_equal(i,indices,err_msg=key)
                np.testing.assert_allclose(v['p'],old['p'],atol=1e-5,err_msg=key)
            q_buildings.bake_all()
            actual = {key: (v, f) for pack in packs for key, v, f in q_world.read(pack)}
            assert actual.keys() == expected.keys() and len(actual) == 103
            for key, (v, f) in actual.items():
                old, indices = expected[key]
                np.testing.assert_array_equal(f, indices, err_msg=key)
                np.testing.assert_allclose(v['p'], old['p'], atol=1e-5, err_msg=key)
            # Ships and the field meshes depend on the spring tool kit.
            q_world.crossings()
            q_world.build("Herbs")
            for pack in ("Bridges", "Herbs"):
                for key, v, f in q_world.read(pack):
                    assert np.isfinite(v['p']).all() and f.max() < len(v), key
        finally:
            q_world.ROOT = q_buildings.ROOT = q_broad_bridges.ROOT = source
    print("PASS regenerated 96 standard and 7 close building meshes, 30 ridge models, bridge decks, boats and fields")


if __name__ == "__main__":
    check()
