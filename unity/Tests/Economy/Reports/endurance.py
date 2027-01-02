"""Selected long scenarios. The first 24 hours must match the holdout records."""
from itertools import groupby
from statistics import median
from pathlib import Path
import sys

from paired import reserve
from summarize import csvout, load

SEEDS = (614, 65535)
DAY = 86400
SAMPLES = DAY // 300


def days(folder, seed, version, duration=7):
    path = folder / f"week{version}{seed}.csv"
    compare = ("verifybase" if version == "base" else
               ("verifyrts1" if seed == 614 else "verifyrts2"))
    original = (r for r in load(folder / (compare + ".csv")) if r["seed"] == seed)
    prev = set(range(72))
    leaders, arrears = set(), set()
    peak = 0
    n = 0
    # Keep only one sample per iteration. Observations cover the initial 72 seats.
    for t, records in groupby(load(path), key=lambda row: row["t"]):
        if t > DAY * duration:
            break
        assert t == n * 300
        n += 1
        sample = []
        for r in records:
            assert r["seed"] == seed
            if t <= DAY:
                assert r == next(original), (path, t)
            if r["side"] < 72 and not r["minor"]:
                sample.append(r)
        seats = {r["side"] for r in sample}
        assert seats and seats <= prev and len(sample) == len(seats) and (t > 0 or seats == prev)
        prev = seats
        if not t:
            continue
        sites = sorted((r["sites"] for r in sample), reverse=True)
        peak = max(peak, sites[0])
        leaders.update(r["side"] for r in sample if r["sites"] == sites[0])
        arrears.update(r["side"] for r in sample if max(r["carry"],r["payDebt"]) >= 100)
        if t % DAY == 0:
            sums = lambda k: sum(r[k] for r in sample)
            yield dict(seed=seed, group=version, day=t//DAY, t=t, alive=len(seats),
                       top=sites[0], peak=peak, leadersWithTies=len(leaders),
                       top3pct=round(100*sum(sites[:3])/sum(sites), 3),
                       maxArmy=max(r["troops"] for r in sample),
                       food=median(r["food"] for r in sample), coins=median(r["coins"] for r in sample),
                       reserve=sum(map(reserve, sample)), inDebt=sum(max(r["carry"],r["payDebt"]) >= 100 for r in sample),
                       seatsInDebtToday=len(arrears), disconnected=sum(r["isolated"] > 0 for r in sample)
                       if version == "rts" else "", tradedLotsActive=sums("bought") if version == "rts" else "")
            leaders.clear()
            arrears.clear()
            peak = 0
    assert n == SAMPLES * duration + 1
    assert next(original, None) is None


def report(folder, duration=7):
    return [r for seed in SEEDS for v in ("base", "rts") for r in days(folder, seed, v, duration)]


if __name__ == "__main__":
    directory = Path(sys.argv[1])
    csvout(report(directory), directory / "week-summary.csv")
