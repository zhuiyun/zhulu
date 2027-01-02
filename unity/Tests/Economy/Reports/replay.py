"""Replay paired campaigns and archived saves. All files, SDK and inputs are local."""
import argparse
import csv
from itertools import product
import os
from pathlib import Path
import subprocess
import sys
from tempfile import TemporaryDirectory

import diagnose
import endurance
import objectives
import paired
import pressure
import summarize

HISTORY = ("fff466aeb94b6cafc466ec228c063f4edfa80902",
           "67479de4b4c729d52b58726bf83bf2cf38a03d19",
           "d9eca6e48f9b08bcd1901332154512a87d9abc72")
SOURCES = "unity/Assets/Scripts/Simulation"
HERE = Path(__file__).resolve().parent


def baseline(repo, revision, temp):
    """Only read C# files from the specified local Git object. Never switch branches."""
    def read(*args):
        return subprocess.check_output(["git", "-C", repo, *args])

    target = temp / revision / "Realm"
    if target.is_dir():
        return target.parent
    files = read("ls-tree", "--name-only", "-z", revision + ":" + SOURCES + "/Realm").split(b"\0")
    target.mkdir(parents=True)
    for entry in files:
        name = entry.decode("utf-8")
        if name.endswith(".cs") and Path(name).name == name:
            (target / name).write_bytes(read("show", f"{revision}:{SOURCES}/Realm/{name}"))
    if not (target / "RealmState.cs").exists():
        raise ValueError("The baseline must include the Realm simulation sources")
    return target.parent


def compile_lab(project, source, dest, *props):
    subprocess.run(["dotnet", "build", project, "-c", "Release", "--nologo",
                    "--disable-build-servers", "-v:q", f"-p:SourceRoot={source}",
                    f"-p:BaseIntermediateOutputPath={dest}/obj/", "-o", dest, *props], check=True)
    return dest / (project.stem + ".dll")


def run(binary, *args, target=None):
    cmd = ["dotnet", binary, *map(str, args)]
    if target is None:
        subprocess.run(cmd, check=True)
    else:
        with target.open("xb") as stream:
            subprocess.run(cmd, check=True, stdout=stream)


def archive_test(repo, lab, temp):
    project = lab / "Archives" / "Save.csproj"
    samples = []
    for sha in HISTORY:
        old = compile_lab(project, baseline(repo, sha, temp), temp / ("source-" + sha))
        path = temp / (sha + ".json")
        run(old, path)
        samples.append(path)
    current = compile_lab(project, repo / SOURCES, temp / "load", "-p:Prototype=on")
    run(current, *samples)


def check_observations(folder):
    # Exact matrix order is also the index used by the offline, interactive report.
    grid = list(summarize.load(folder / "matchups.csv"))
    assert len(grid) == 28224
    smaller = attacks = defenses = ties = 0
    for row, expected in zip(grid, product(range(4), range(4), range(6, 13),
                                          range(6, 13), range(9), range(2), range(2))):
        assert tuple(row[k] for k in ("unit","guard","attack","defense","formation","rough","fort")) == expected
        a, d = row["aliveA"], row["aliveD"]
        assert not (a and d) and 0 <= a <= row["attack"] and 0 <= d <= row["defense"]
        if row["attack"] < row["defense"]:
            smaller += 1
            attacks += a > 0
            defenses += d > 0
            ties += not (a or d)
    print("Outnumbered attacker / attack held / defence held / both lost:",
          smaller, attacks, defenses, ties)
    assert smaller == attacks + defenses + ties == 12096
    for name, count in (("grid", 1818), ("forecast", 1080)):
        with (folder / (name + ".csv")).open(encoding="utf-8-sig", newline="") as stream:
            shares = [int(row["share"]) for row in csv.DictReader(stream)]
        assert len(shares) == count and set(shares) == {50}, (name, len(shares), set(shares))
    out = objectives.scenarios(folder)
    print("Verified", len(out), "time/route combinations and all fixed employment targets")
    return out


def analyze(folder, destination):
    reports = {
        "summary": summarize.reports(folder),
        "pressure": list(pressure.audit(folder)),
        "by-seed": list(diagnose.records(folder, ["base", "rts"])),
        "scale-summary": list(summarize.scales(folder)),
        "objectives": check_observations(folder),
    }
    if any(folder.glob("week*.csv")):
        reports["week-summary"] = endurance.report(folder)
    print("Old-rules match:", summarize.flagcheck(folder), "rows")
    for name, rows in reports.items():
        summarize.csvout(rows, destination / (name + ".csv"))
    paired.report(folder, destination=destination)


def replay(repo, temp, folder, archives, weeks):
    lab = repo / "unity/Tests/Economy"
    os.environ["ZHULU_ASSETS"] = str(repo / "unity/Assets/Resources/ZhuluWorld")
    os.environ["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1"
    project = lab / "EconomyLab.csproj"
    current = compile_lab(project, repo / SOURCES, temp / "lab")
    run(current, "test")
    if archives:
        archive_test(repo, lab, temp)
    old = compile_lab(project, baseline(repo, HISTORY[-1], temp), temp / "old", "-p:Baseline=true")
    run(old, 7200, 2718, target=temp / "legacy.csv")
    run(current, "off", 7200, 2718, target=folder / "off.csv")
    if (temp / "legacy.csv").read_bytes() != (folder / "off.csv").read_bytes():
        raise ValueError("Control run does not match the archived simulation")
    print("Legacy and control match at 7200s, seed 2718", flush=True)
    for name in ("grid", "forecast", "scale", "matchups", "tactics"):
        suffix = ".json" if name == "tactics" else ".csv"
        run(current, name, target=folder / (name + suffix))
    if folder == temp:
        check_observations(folder)
        return
    for prefix, (seeds, seconds) in summarize.GROUPS.items():
        for tag, model in (("base", old), ("rts", current)):
            run(model, seconds, *seeds, target=folder / (prefix + tag + ".csv"))
    run(old, 86400, *paired.SEEDS, target=folder / "verifybase.csv")
    for i in (0, 1):
        run(current, 86400, *paired.SEEDS[i::2], target=folder / f"verifyrts{i+1}.csv")
    if weeks:
        for s in endurance.SEEDS:
            for tag, model in (("base", old), ("rts", current)):
                run(model, 7*endurance.DAY, s, target=folder / f"week{tag}{s}.csv")
    analyze(folder, folder)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repo", type=Path, default=HERE.parents[3], help="root of zhulu repository")
    parser.add_argument("--archives", action="store_true", help="also generate and load 29, 11 and 10-slot saves")
    parser.add_argument("--weeks", action="store_true", help="with --full also extend two paired seeds to 168 hours")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--full", type=Path, metavar="NEW_DIRECTORY", help="generate 60 campaign runs and reports")
    mode.add_argument("--audit", type=Path, metavar="DATA", help="recompute and check the published tables, no .NET required")
    args = parser.parse_args()
    if args.weeks and not args.full:
        parser.error("Use --weeks together with --full NEW_DIRECTORY")
    if not __debug__:
        parser.error("Assertions are required. Run Python without -O.")
    with TemporaryDirectory(prefix="zhulu-economy-") as name:
        temp = Path(name).resolve()
        if args.audit:
            if args.archives:
                parser.error("Use --archives without --audit")
            analyze(args.audit, temp)
            for table in sorted(temp.glob("*.csv")):
                reference = (args.audit / table.name).read_text(encoding="utf-8-sig")
                assert reference == table.read_text(encoding="utf-8"), table.name
                print("Matched", table.name)
        else:
            repo = args.repo.resolve()
            if args.full:
                args.full.mkdir(parents=True, exist_ok=False)
            replay(repo, temp, args.full.resolve() if args.full else temp, args.archives, args.weeks)


if __name__ == "__main__":
    main()
