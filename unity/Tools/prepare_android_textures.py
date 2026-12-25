#!/usr/bin/env python3
"""Stage the Wanli Shanhe campaign and shared GLB textures for Android and macOS.

Image bytes, geometry buffers, animation accessors and material parameters are
preserved. Unity's TextureImporter performs the platform compression afterwards.
Other campaign maps stay in the source project for editor and simulation tests.
"""
import argparse
import base64
import copy
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import struct
from urllib.parse import unquote


COLOR_SLOTS = {"baseColorTexture", "emissiveTexture", "diffuseTexture",
               "specularGlossinessTexture", "specularColorTexture", "sheenColorTexture"}
NORMAL_SLOTS = {"normalTexture", "clearcoatNormalTexture"}
DATA_SLOTS = {"metallicRoughnessTexture", "occlusionTexture", "clearcoatTexture",
              "clearcoatRoughnessTexture", "transmissionTexture", "thicknessTexture",
              "specularTexture", "sheenRoughnessTexture", "iridescenceTexture",
              "iridescenceThicknessTexture", "anisotropyTexture"}
TEXTURE_DIR = Path("Assets/Art/MobileTextures")
WORLD_DIR = Path("Assets/Resources/ZhuluWorld")


def read_glb(path):
    raw = path.read_bytes()
    if len(raw) < 28 or struct.unpack_from("<III", raw) != (0x46546C67, 2, len(raw)):
        raise ValueError(f"Invalid GLB: {path}")
    size, kind = struct.unpack_from("<II", raw, 12)
    if kind != 0x4E4F534A or size % 4 or 20 + size + 8 > len(raw):
        raise ValueError(f"Invalid JSON chunk: {path}")
    doc = json.loads(raw[20:20 + size])
    tail = raw[20 + size:]
    length, kind = struct.unpack_from("<II", tail)
    if kind != 0x004E4942 or length + 8 != len(tail):
        raise ValueError(f"Expected one binary chunk: {path}")
    return doc, tail


def write_glb(path, doc, tail):
    header = json.dumps(doc, ensure_ascii=False, separators=(",", ":")).encode()
    header += b" " * (-len(header) % 4)
    path.write_bytes(struct.pack("<IIIII", 0x46546C67, 2, 20 + len(header) + len(tail),
                                 len(header), 0x4E4F534A) + header + tail)


def texture_slots(node):
    if isinstance(node, dict):
        for key, value in node.items():
            if key.endswith("Texture") and isinstance(value, dict) and "index" in value:
                if key not in COLOR_SLOTS | NORMAL_SLOTS | DATA_SLOTS:
                    raise ValueError(f"Unknown material texture slot: {key}")
                role = "srgb" if key in COLOR_SLOTS else "normal" if key in NORMAL_SLOTS else "linear"
                yield value, role
            else:
                yield from texture_slots(value)
    elif isinstance(node, list):
        for value in node:
            yield from texture_slots(value)


def image_bytes(image, doc, tail, model, project):
    if "bufferView" in image:
        view = doc["bufferViews"][image["bufferView"]]
        start, length = view.get("byteOffset", 0), view["byteLength"]
        if view.get("buffer", 0) != 0 or start < 0 or length < 1 or start + length > len(tail) - 8:
            raise ValueError(f"Invalid image buffer: {model}")
        return tail[8 + start:8 + start + length]
    uri = image.get("uri", "")
    if uri.startswith("data:"):
        media, payload = uri.split(",", 1)
        if not media.endswith(";base64"):
            raise ValueError(f"Unsupported data URI: {model}")
        return base64.b64decode(payload, validate=True)
    path = (model.parent / unquote(uri)).resolve()
    if not uri or ":" in uri or not path.is_relative_to((project / "Assets").resolve()):
        raise ValueError(f"Non-project image URI in {model}")
    return path.read_bytes()


def image_extension(data):
    if data.startswith(b"\x89PNG\r\n\x1a\n"):
        return ".png"
    if data.startswith(b"\xff\xd8\xff"):
        return ".jpg"
    raise ValueError("Only PNG and JPEG GLB images are supported")


def sampler_settings(doc, texture):
    sampler = doc.get("samplers", [])[texture["sampler"]] if "sampler" in texture else {}
    # glTFast 6.9 defaults are bilinear / repeat. Keep different samplers apart:
    # the importer applies sampler state directly to the referenced Texture2D.
    return {"minFilter": sampler.get("minFilter", 9729),
            "magFilter": sampler.get("magFilter", 9729),
            "wrapS": sampler.get("wrapS", 10497), "wrapT": sampler.get("wrapT", 10497)}


def convert_model(model, project, records):
    original, tail = read_glb(model)
    if not original.get("images"):
        return None
    doc = copy.deepcopy(original)
    source_textures = original.get("textures", [])
    slots = list(texture_slots(doc.get("materials", [])))
    roles = {}
    for info, role in slots:
        if not 0 <= info["index"] < len(source_textures):
            raise ValueError(f"Invalid texture index: {model}")
        roles.setdefault(info["index"], set()).add(role)
    textures, images, remap = [], [], {}
    image_ids = {}
    uses = []
    for index, texture in enumerate(source_textures):
        if texture.get("extensions"):
            raise ValueError(f"Texture extension needs explicit support: {model}")
        source = original["images"][texture["source"]]
        data = image_bytes(source, original, tail, model, project)
        ext = image_extension(data)
        for role in sorted(roles.get(index, {"linear"})):
            settings = {"role": role, **sampler_settings(original, texture)}
            digest = hashlib.sha256(data + json.dumps(settings, sort_keys=True).encode()).hexdigest()
            name = f"{role}_{digest}{ext}"
            relative = TEXTURE_DIR / name
            destination = project / relative
            destination.parent.mkdir(parents=True, exist_ok=True)
            if not destination.exists():
                destination.write_bytes(data)
            elif destination.read_bytes() != data:
                raise ValueError(f"Texture content collision: {name}")
            record = {"file": relative.as_posix(), "bytes": len(data),
                      "sha256": hashlib.sha256(data).hexdigest(), **settings}
            records[name] = record
            if name not in image_ids:
                image_ids[name] = len(images)
                images.append({"uri": Path(os.path.relpath(destination, model.parent)).as_posix()})
            changed = copy.deepcopy(texture)
            changed["source"] = image_ids[name]
            remap[index, role] = len(textures)
            textures.append(changed)
            uses.append({"texture": index, "role": role, "file": relative.as_posix()})
    for info, role in slots:
        info["index"] = remap[info["index"], role]
    doc["textures"], doc["images"] = textures, images
    # Leaving the binary chunk intact avoids touching sparse/strided accessors,
    # skins, morph targets or unknown mesh extensions. Unreferenced image bytes
    # are source data, not Unity player assets; the build audit checks this.
    write_glb(model, doc, tail)
    after, after_tail = read_glb(model)
    if after_tail != tail:
        raise AssertionError(f"Binary payload changed: {model}")
    for key in original.keys() - {"images", "textures", "materials"}:
        if after[key] != original[key]:
            raise AssertionError(f"Model data changed ({key}): {model}")
    # All material values and UV transforms must survive index remapping.
    before_slots = list(texture_slots(original.get("materials", [])))
    after_slots = list(texture_slots(after.get("materials", [])))
    if len(before_slots) != len(after_slots):
        raise AssertionError("Material texture bindings changed")
    restored = copy.deepcopy(after.get("materials", []))
    for (before, _), (info, _) in zip(before_slots, texture_slots(restored)):
        info["index"] = before["index"]
    if restored != original.get("materials", []):
        raise AssertionError(f"Material properties changed: {model}")
    return {"file": model.relative_to(project).as_posix(), "uses": uses,
            "binary_sha256": hashlib.sha256(tail).hexdigest()}


def stage_project(source, output):
    source, output = source.resolve(), output.resolve()
    if source == output or output.is_relative_to(source) or source.is_relative_to(output):
        raise ValueError("The build copy must be separate from the source project")
    if output.exists():
        raise ValueError(f"Refusing to overwrite an existing build copy: {output}")
    for name in ("Assets", "Packages", "ProjectSettings"):
        if not (source / name).is_dir():
            raise ValueError(f"Missing Unity directory: {source / name}")
    # Unity includes every asset under Resources, even when no menu references it.
    # Restrict exclusions to the world pack and its associated Unity metadata.
    def skip_small_worlds(directory, names):
        if Path(directory) == source / WORLD_DIR:
            pattern = r"(?:Map|Card)[0-3]\.bytes(?:\.meta)?"
        elif Path(directory) == source / WORLD_DIR / "Stream":
            pattern = r"(?:(?:Overview|Roads)[0-3]|(?:Tile|Relief)[0-3]_\d+)\.bytes(?:\.meta)?"
        else:
            return ()
        return [name for name in names if re.fullmatch(pattern, name)]

    for name in ("Assets", "Packages", "ProjectSettings"):
        shutil.copytree(source / name, output / name, ignore=skip_small_worlds)
    if (output / TEXTURE_DIR).exists():
        raise ValueError("Source project already contains generated MobileTextures")
    records, models = {}, []
    for model in sorted((output / "Assets/Art").rglob("*.glb")):
        converted = convert_model(model, output, records)
        if converted:
            models.append(converted)
    manifest = {"version": 1, "models": models, "textures": sorted(records.values(), key=lambda x: x["file"])}
    folder = output / TEXTURE_DIR
    folder.mkdir(parents=True, exist_ok=True)
    (folder / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n")
    uses = sum(len(m["uses"]) for m in models)
    print(f"Staged {len(models)} models: {uses} texture uses -> {len(records)} shared texture assets")
    print("Original pixels, binary geometry, skins, animations and material parameters preserved")
    return manifest


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    stage_project(args.source, args.output)
