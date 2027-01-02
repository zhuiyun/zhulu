#!/usr/bin/env python3
"""Launch the extracted Mac player on the runner's native CPU, with and without graphics."""
from pathlib import Path
import argparse
import ctypes
import os
import plistlib
import re
import struct
import subprocess


def check(condition, message):
    if not condition:
        raise RuntimeError(message)


def has_metal():
    metal = ctypes.CDLL("/System/Library/Frameworks/Metal.framework/Metal")
    new_device = metal.MTLCreateSystemDefaultDevice
    new_device.argtypes = []
    new_device.restype = ctypes.c_void_p
    return bool(new_device())


def validate(folder, mode, log):
    for marker in ("MAC_PACKETS meshes=224 ground=16 props=16", "MAC_AUDIO comic=103 banks=3",
                   "MAC_CAMPAIGN 2400x1600 powers=72 time=60 restored=campaignA",
                   f"MAC_PASS mode={mode}"):
        check(marker in log, f"{mode} did not report {marker}")
    for marker in ("MAC_FAIL", "NullReferenceException", "MissingMethodException", "DllNotFoundException",
                   "TypeLoadException", "IndexOutOfRangeException", "MissingReferenceException"):
        check(marker not in log, f"{mode} player reported {marker}")
    if mode != "metal":
        return
    check("graphics=Metal" in log, "unexpected graphics backend")
    check("MAC_CLOSE base faces=20512 " in log, "missing detailed palace mesh")
    check("MAC_UI compact=ok queue=ok back=ok hands=both" in log, "incomplete interface checks")
    check(re.search(r"MAC_PRESENTED selected=(?:[7-9]|[1-9][0-9]+) positions=ok", log), "selection preceded recruitment")
    check("MAC_PATH menu=ok patrol=ok recall=ok selection=kept" in log, "maneuver controls and selection")
    check("MAC_ENTRY home=ok lan=ok host=ok watch=ok back=ok" in log, "home and network navigation")
    check("MAC_TRAYS worker=left scout=right orders=ok continue=ok" in log, "incomplete command and resume checks")
    check("MAC_RADAR open=" in log and "terrain=420x280" in log, "radar or fog test missing")
    check("MAC_PLOT x=" in log and "visible=True px=" in log, "barracks preview was hidden")
    for shot in ("city", "district"):
        check(f"MAC_FIXED {shot} zoom=16 bearing=0 limit=84" in log, f"unexpected camera or faction cap in {shot}")
    check("MAC_FIXED encounter zoom=16 bearing=0 units=4" in log, "unexpected camera before combat")
    check("MAC_FACING bearing=0 facing=270 plot=retained" in log, "rotating the building moved the camera or plot")
    check("MAC_LINE visible=" in log and "order=ok" in log, "missing formation arrivals")
    for shot in ("city", "district-orbit", "army"):
        check(f"MAC_DEPOSITS {shot} labels=3 glyphs=6 " in log, f"missing resource names in {shot}")
    check("MAC_RECOVERY seconds=73 hold=ok confirm=ok save=ok" in log, "missing recovery checks")
    check("MAC_PLAN group=10 marks=2 undo=1 discard=ok paused=ok" in log, "missing paused route checks")
    check("MAC_ROUTE lead=10 marks=1,2 other=1 mark=3 blocked=3" in log, "missing separate route previews")
    check("MAC_MOTION fps=24 frames=408 rigs=4 " in log, "no continuous combat measurement")
    check("MAC_CONTACT rings=4 minInk=" in log, "missing selection at first contact")
    check("MAC_GUARD_TITLE capture=" in log, "missing capture-frame garrison title")
    check("MAC_OCCUPATION frame=" in log and "pick=ok idle=ok group=10 selected=ok status=ok" in log, "incomplete capture and garrison walk")
    check("MAC_COMMAND fps=24 frames=408 zoom=16 bearing=0 capture=240 label=clear pick=ok " in log,
          "incomplete north-up command recording or blocked garrison")
    for index in range(408):
        frame = folder / f"motion-{index:03d}.jpg"
        check(frame.stat().st_size > 15000, f"empty encounter frame {index}")
        fixed = folder / f"motion-command-{index:03d}.jpg"
        check(fixed.stat().st_size > 15000, f"empty command frame {index}")
    frames = {}
    for name in ("home", "home-settings", "home-help", "home-slots", "lan", "lan-view", "lan-host", "watch-setup", "watch-join",
                 "resume", "autosaves", "radar", "radar-fog", "layers", "worker", "scout", "orders", "district", "district-orbit", "command-approach", "approach", "formed", "combat", "strike", "exchange", "victory", "regroup", "occupation", "city", "keep-close", "stone-arch", "timber", "ridge", "peak", "snow", "snow-orbit", "cliff-face", "meadow", "corner", "corner-orbit", "orbit", "overview", "north", "return",
                 "setup", "build", "build-military", "camp-plot", "camp-rotate", "upgrade", "capital", "farmers", "recruit", "quantity", "rally-group", "recruit-two", "recruit-active", "queue", "house-left",
                 "build-defense", "ledger", "groups-new", "army-groups", "army", "members", "formation", "shield-line", "patrol", "recall", "groups", "quick-dispatch", "march-plan", "march-other", "march-blocked", "recovery", "recovery-hold", "recovery-discard", "pause", "settings", "help", "slots", "retire", "report"):
        check(f"MAC_FRAME {name} " in log, f"no frame marker for {name}")
        border = re.search(rf"MAC_BORDER {name} clear=(\d+)/(\d+)", log)
        check(border is not None, f"no edge samples for {name}")
        count, total = map(int, border.groups())
        check(name in ("home", "resume") or count * 100 < total, f"exposed camera background in {name}")
        png = (folder / (name + ".png")).read_bytes()
        check(png[:8] == b"\x89PNG\r\n\x1a\n" and len(png) > 15000, f"invalid screen capture {name}")
        frames[name] = struct.unpack(">II", png[16:24])
        check(total == frames[name][0] * frames[name][1], f"incomplete frame scan for {name}")
    check(frames["overview"] != frames["city"], f"window did not resize: {frames}")


def launch(exe, output, mode):
    folder = output / mode
    folder.mkdir(parents=True, exist_ok=True)
    log_file = folder / "player.log"
    flags = ["-batchmode", "-nographics"] if mode == "headless" else [
        "-force-metal", "-screen-fullscreen", "0", "-screen-width", "1280", "-screen-height", "720"]
    args = ["arch", "-arm64", exe, *flags, "-zhuluMacProbe", "-logFile", log_file]
    with (folder / "console.log").open("wb") as console:
        try:
            result = subprocess.run(args, env=dict(os.environ, ZHULU_MAC_PROBE_DIR=str(folder)),
                                    stdout=console, stderr=subprocess.STDOUT, timeout=180 if mode == "headless" else 480)
        finally:
            log = log_file.read_text(errors="replace") if log_file.exists() else ""
            print("\n".join(s for s in log.splitlines() if "MAC_" in s), flush=True)
            if "MAC_PASS" not in log:
                print(log[-4000:])
    check(result.returncode == 0, f"{mode} player exited with {result.returncode}")
    validate(folder, mode, log)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("app", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    native = os.uname().machine
    check(native == "arm64", f"unexpected runner architecture {native}")
    contents = args.app.resolve() / "Contents"
    with (contents / "Info.plist").open("rb") as plist:
        exe = contents / "MacOS" / plistlib.load(plist)["CFBundleExecutable"]
    output = args.output.resolve()
    launch(exe, output, "headless")
    metal = has_metal()
    status = f"MAC_GPU arch={native} metal={metal}"
    print(status)
    (output / "gpu.txt").write_text(status + "\n", encoding="utf-8")
    if metal:
        launch(exe, output, "metal")
    else:
        print("::notice::No Metal device on this runner. Only native player startup, assets and simulation verified.")


if __name__ == "__main__":
    main()
