#!/usr/bin/env python3
"""Assemble and verify the Apple silicon Mac test build on macOS."""
from pathlib import Path
import argparse
import hashlib
import os
import plistlib
import shutil
import tempfile
import subprocess
import sys

BUNDLE_ID = "com.zhuiyun.zhulu"
SLICES = {"arm64"}
# Both endian orders of 32/64-bit Mach-O and fat headers.
MAGIC = {bytes.fromhex(s) for s in (
    "feedface", "feedfacf", "cafebabe", "cafebabf",
    "cefaedfe", "cffaedfe", "bebafeca", "bfbafeca",
)}


def output(*args):
    return subprocess.check_output(args, text=True, stderr=subprocess.STDOUT).strip()


def require(condition, message):
    if not condition:
        raise ValueError(message)


def player(app):
    plist = app / "Contents/Info.plist"
    with plist.open("rb") as source:
        info = plistlib.load(source)
    require(info["CFBundleIdentifier"] == BUNDLE_ID, "unexpected Mac application ID")
    require(info["CFBundlePackageType"] == "APPL", "invalid application bundle")
    name = info["CFBundleExecutable"]
    require(Path(name).name == name, "invalid player name")
    exe = app / "Contents/MacOS" / name
    require(exe.is_file() and not exe.is_symlink(), "missing player")
    return plist, info, exe


def code_objects(app):
    for path in sorted(app.rglob("*"), key=lambda p: (-len(p.parts), str(p))):
        if path.is_symlink():
            continue
        if path.is_dir():
            if path.suffix in {".bundle", ".framework", ".app", ".xpc"}:
                yield path
        elif path.is_file():
            with path.open("rb") as f:
                header = f.read(4)
            if header in MAGIC and "Mach-O" in output("file", "-b", path):
                yield path


def check_slices(exe):
    slices = set(output("lipo", "-archs", exe).split())
    require(slices == SLICES, f"{exe} has unexpected slices {slices}")
    print(f"MAC_SLICES {exe.name} arm64")


def prepare_library(item):
    # A plug-in can still be shipped as a fat library in an ARM64 player.
    # Remove extra slices before signing, preserving executable permissions.
    slices = set(output("lipo", "-archs", item).split())
    require("arm64" in slices, f"no ARM64 code in {item}")
    if slices != SLICES:
        with tempfile.TemporaryDirectory(dir=item.parent) as work:
            target = Path(work) / item.name
            subprocess.run(["lipo", item, "-thin", "arm64", "-output", target], check=True)
            check_slices(target)
            shutil.copymode(item, target)
            target.replace(item)


def verify(app):
    _, info, exe = player(app)
    require(info.get("NSHighResolutionCapable"), "Retina disabled")
    require(info.get("NSLocalNetworkUsageDescription"), "missing local network explanation")
    require(os.access(exe, os.X_OK), "Mac executable bit is missing")
    check_slices(exe)
    # Validate the engine, helpers and plug-ins as well as the launcher.
    for item in code_objects(app):
        if item.is_file() and item != exe:
            check_slices(item)
    subprocess.run(["codesign", "--verify", "--strict", "--deep", "--verbose=2", app], check=True)
    signature = output("codesign", "--display", "--verbose=4", app)
    require("Signature=adhoc" in signature and "Authority=" not in signature, "expected only an ad hoc signature")
    print("MAC_SIGNATURE adhoc verified")


def package(app):
    plist, info, exe = player(app)
    info["CFBundleDisplayName"] = "逐鹿"
    info["NSLocalNetworkUsageDescription"] = "用于在同一局域网内查找、加入或主持逐鹿战局。"
    info["NSHighResolutionCapable"] = True
    with plist.open("wb") as dest:
        plistlib.dump(info, dest, sort_keys=False)
    exe.chmod(0o755)
    check_slices(exe)
    # Sign nested code first. Do not load an identity, sign with Developer ID,
    # modify the keychain or request a network timestamp.
    for item in code_objects(app):
        if item == exe:
            continue
        if item.is_file():
            prepare_library(item)
        subprocess.run(["codesign", "--force", "--sign", "-", "--timestamp=none", item], check=True)
    subprocess.run(["codesign", "--force", "--sign", "-", "--timestamp=none", app], check=True)
    verify(app)
    archive = app.parent / "Zhulu-macOS-arm64.zip"
    subprocess.run(["ditto", "-c", "-k", "--sequesterRsrc", "--keepParent", app, archive], check=True)
    digest = hashlib.sha256()
    with archive.open("rb") as data:
        for chunk in iter(lambda: data.read(1024 * 1024), b""):
            digest.update(chunk)
    record = f"{digest.hexdigest()}  {archive.name}\n"
    archive.with_suffix(".zip.sha256").write_text(record, encoding="utf-8")
    print(record, end="")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("app", type=Path)
    parser.add_argument("--verify-only", action="store_true")
    args = parser.parse_args()
    require(sys.platform == "darwin", "run with macOS command line tools")
    (verify if args.verify_only else package)(args.app.resolve())
