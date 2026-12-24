"""Regression checks for Android campaign and GLB texture staging."""
import base64
import copy
import importlib.util
import json
from pathlib import Path
import struct
import tempfile
import unittest

spec = importlib.util.spec_from_file_location("stage", Path(__file__).parents[1] / "Tools/prepare_android_textures.py")
stage = importlib.util.module_from_spec(spec)
spec.loader.exec_module(stage)
PNG = base64.b64decode("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aX1kAAAAASUVORK5CYII=")


def fixture(path, mixed=False, samplers=False):
    prefix = b"geometry-animation-skin-data!"
    payload = prefix + PNG
    data = {"asset": {"version": "2.0"}, "buffers": [{"byteLength": len(payload)}],
            "bufferViews": [{"buffer": 0, "byteOffset": len(prefix), "byteLength": len(PNG)}],
            "images": [{"bufferView": 0, "mimeType": "image/png"}],
            "textures": [{"source": 0}],
            "accessors": [{"bufferView": 0, "componentType": 5121, "count": 1, "type": "SCALAR"}],
            "skins": [{"joints": [0]}], "animations": [{"name": "Walk", "channels": []}],
            "nodes": [{"name": "Farmer", "rotation": [0, 0, 0, 1]}],
            "materials": [{"pbrMetallicRoughness": {"baseColorFactor": [1, .5, .25, .75],
                           "baseColorTexture": {"index": 0, "texCoord": 1,
                               "extensions": {"KHR_texture_transform": {"offset": [.1, .2]}}}},
                           "alphaMode": "BLEND", "doubleSided": True}]}
    if mixed:
        data["materials"][0]["normalTexture"] = {"index": 0, "scale": .7}
    if samplers:
        data["samplers"] = [{"wrapS": 33071}, {"wrapS": 10497}]
        data["textures"] = [{"source": 0, "sampler": 0}, {"source": 0, "sampler": 1}]
        data["materials"].append({"pbrMetallicRoughness": {"baseColorTexture": {"index": 1}}})
    payload += b"\0" * (-len(payload) % 4)
    tail = struct.pack("<II", len(payload), 0x004E4942) + payload
    path.parent.mkdir(parents=True, exist_ok=True)
    stage.write_glb(path, data, tail)
    return data, tail


class AndroidTexturesTest(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.project = Path(self.temp.name)
        self.model = self.project / "Assets/Art/Units/farmer.glb"

    def test_pixels_geometry_animation_and_materials_survive(self):
        source, binary = fixture(self.model)
        records = {}
        result = stage.convert_model(self.model, self.project, records)
        after, tail = stage.read_glb(self.model)
        self.assertEqual(binary, tail)
        for key in ("accessors", "skins", "animations", "nodes", "materials"):
            self.assertEqual(source[key], after[key])
        self.assertEqual((self.model.parent / after["images"][0]["uri"]).read_bytes(), PNG)
        self.assertEqual(len(result["uses"]), 1)

    def test_shared_pixels_deduplicate_across_models(self):
        fixture(self.model)
        second = self.model.with_name("soldier.glb")
        second.write_bytes(self.model.read_bytes())
        records = {}
        stage.convert_model(self.model, self.project, records)
        stage.convert_model(second, self.project, records)
        self.assertEqual(len(records), 1)

    def test_color_and_normal_uses_do_not_share_color_space(self):
        fixture(self.model, mixed=True)
        records = {}
        stage.convert_model(self.model, self.project, records)
        doc, _ = stage.read_glb(self.model)
        material = doc["materials"][0]
        color = material["pbrMetallicRoughness"]["baseColorTexture"]["index"]
        normal = material["normalTexture"]["index"]
        self.assertNotEqual(color, normal)
        self.assertEqual({x["role"] for x in records.values()}, {"srgb", "normal"})
        self.assertEqual(material["normalTexture"]["scale"], .7)

    def test_sampler_variants_remain_separate(self):
        fixture(self.model, samplers=True)
        records = {}
        stage.convert_model(self.model, self.project, records)
        self.assertEqual(len(records), 2)
        self.assertEqual({x["wrapS"] for x in records.values()}, {33071, 10497})

    def test_stage_does_not_modify_original_or_copy_library(self):
        fixture(self.model)
        before = self.model.read_bytes()
        for folder in ("Packages", "ProjectSettings", "Library"):
            (self.project / folder).mkdir()
        output = self.project.parent / (self.project.name + "-staged")
        self.addCleanup(lambda: __import__("shutil").rmtree(output, ignore_errors=True))
        stage.stage_project(self.project, output)
        self.assertEqual(before, self.model.read_bytes())
        self.assertFalse((output / "Library").exists())
        with self.assertRaises(ValueError):
            stage.stage_project(self.project, self.project)
        with self.assertRaises(ValueError):
            stage.stage_project(self.project, output)

    def test_only_empire_world_is_staged_with_its_metadata_and_shared_models(self):
        source = self.project / "source"
        output = self.project / "android"
        for directory in ("Packages", "ProjectSettings", "Assets/Resources/Other"):
            (source / directory).mkdir(parents=True)
        root = Path("Assets/Resources/ZhuluWorld")
        (source / root / "Stream").mkdir(parents=True)
        kept = {root / "Stream/Model_Road.bytes", root / "WorldMap.shader",
                root / "CampaignPlots.bytes", root / "Stream/CampaignOverview.bytes",
                Path("Assets/Resources/Other/Map0.bytes")}
        for model in ("base", "Avenue", "Village", "Distant", "Canopy", "Ridges", "Bridges", "Herbs"):
            kept.add(root / f"Stream/CampaignModel_{model}.bytes")
        for tile in range(16):
            for kind in ("CampaignGround", "CampaignProps"):
                kept.add(root / f"Stream/{kind}4_{tile}.bytes")
        excluded = set()
        for world in range(5):
            group = kept if world == 4 else excluded
            for prefix in ("Map", "Card", "Stream/Overview", "Stream/Roads"):
                group.add(root / f"{prefix}{world}.bytes")
            for tile in range(16):
                for kind in ("Tile", "Relief"):
                    group.add(root / f"Stream/{kind}{world}_{tile}.bytes")
        payloads = {Path(str(path) + suffix): (str(path) + suffix).encode()
                    for path in kept | excluded for suffix in ("", ".meta")}
        for path, payload in payloads.items():
            (source / path).write_bytes(payload)
        stage.stage_project(source, output)
        for path, payload in payloads.items():
            self.assertEqual((source / path).read_bytes(), payload, path)
            if Path(str(path).removesuffix(".meta")) in kept:
                self.assertEqual((output / path).read_bytes(), payload, path)
            else:
                self.assertFalse((output / path).exists(), path)

    def test_bad_buffer_rejected(self):
        doc, tail = fixture(self.model)
        doc["bufferViews"][0]["byteOffset"] = 100000
        stage.write_glb(self.model, doc, tail)
        with self.assertRaises(ValueError):
            stage.convert_model(self.model, self.project, {})

    def test_external_file_cannot_escape_assets(self):
        doc, tail = fixture(self.model)
        doc["images"] = [{"uri": "../../../../secret.png"}]
        stage.write_glb(self.model, doc, tail)
        with self.assertRaises(ValueError):
            stage.convert_model(self.model, self.project, {})


if __name__ == "__main__":
    unittest.main()
