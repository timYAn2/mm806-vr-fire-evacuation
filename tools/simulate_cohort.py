"""Generate a SIMULATED cohort of sessions to exercise the study analysis end to end.

The simulated agent behaves IDENTICALLY in both conditions (same branch probabilities,
same timing); the only difference is that map-condition agents sometimes open the map.
So these files contain no built-in map effect and must never be reported as results.
Every session id starts with "SIM_" and the analysis stamps figures as simulated.

Usage:
    python tools/simulate_cohort.py --n 20 --seed 806
"""
from __future__ import annotations

import argparse
import csv
import random
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
from evac_core import CSV_HEADER, Layout, EvacuationSession  # noqa: E402

LAYOUT = ROOT / "UnityProject/Assets/MM806/Resources/house_layout.json"


def choose(layout: Layout, s: EvacuationSession, prev: str | None, visited: set[str], tried_blocked: bool,
           rng: random.Random) -> str:
    """Route policy of the simulated agent. IDENTICAL for both conditions (no map effect)."""
    cur = s.current
    if cur == "N03":                                   # J1: kitchen (correct) vs hallway south (fire side)
        if "N04" in visited and "N08" not in visited:
            return "N08" if rng.random() < 0.85 else "N04"
        if "N08" in visited and prev == "N08":
            return "N04"                               # came back from the kitchen: try the other branch
        return "N04" if rng.random() < 0.4 else "N08"
    if cur == "N08":                                   # J2: three alike closed doors + back to J1
        weights = {"N09": 0.5, "N05": 0.2, "N15": 0.3, "N03": 0.05}
        for n in ("N05", "N15", "N03"):
            if n in visited:
                weights[n] *= 0.1                      # learned: that way was wrong
        if prev in weights:
            weights[prev] *= 0.05                      # do not bounce straight back
        nodes, w = zip(*weights.items())
        return rng.choices(nodes, weights=w)[0]
    if cur == "N05":                                   # living room: try the (blocked) front door once
        if not tried_blocked and rng.random() < 0.5:
            return "N07"
        return prev if prev in ("N04", "N08") else rng.choice(["N04", "N08"])
    if cur == "N04":
        if prev == "N05":
            return "N03"
        return "N05" if rng.random() < 0.7 else "N03"
    if cur == "N15":
        return "N08"
    options = [n for n in layout.neighbours(cur) if s.can_teleport(n) in ("moved", "door_closed", "blocked")]
    forward = [n for n in options if n != prev and n not in ("N00", "N01")]
    return rng.choice(forward or options)


def simulate(layout: Layout, sid: str, condition: str, rng: random.Random, limit: float | None = None) -> list[dict]:
    limit = float(layout.raw.get("default_time_limit_s", 150.0)) if limit is None else limit
    rows: list[dict] = []
    s = EvacuationSession(layout, sid, condition, limit, rows.append)
    t = 0.0
    s.begin(t)
    for step in ("look_around", "move", "door", "return", "ready"):
        t += rng.uniform(2, 6)
        s.tutorial_step(step, t)
    t += 2.0
    s.start_alarm(t)
    prev: str | None = None
    visited: set[str] = {s.current}
    tried_blocked = False
    for _ in range(300):
        if s.ended:
            break
        t += rng.uniform(1.0, 3.5)
        if condition == "map" and not s.map_open and rng.random() < 0.08:
            s.set_map(True, t)
            t += rng.uniform(2, 8)
            s.set_map(False, t)
            continue
        target = choose(layout, s, prev, visited, tried_blocked, rng)
        reason = s.can_teleport(target)
        if reason == "door_closed":
            edge = layout.edge_between(s.current, target)
            s.toggle_door(edge["door"], t)
            t += rng.uniform(0.5, 1.5)
        here = s.current
        res = s.request_teleport(target, t)
        if res.ok:
            prev, tried_blocked = here, False
            visited.add(target)
        elif res.reason == "blocked":
            tried_blocked = True
    s.advance(t + limit)
    return rows


def s_path(rows):
    return [r["to_node"] for r in rows if r["event"] == "ARRIVE_NODE"]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--n", type=int, default=20)
    ap.add_argument("--seed", type=int, default=806)
    ap.add_argument("--out", type=Path, default=ROOT / "data/sim_python/cohort_SIMULATED")
    args = ap.parse_args()
    rng = random.Random(args.seed)
    layout = Layout.load(LAYOUT)
    args.out.mkdir(parents=True, exist_ok=True)
    for old in args.out.glob("SIM_*.csv"):
        old.unlink()
    conditions = ["map", "nomap"] * (args.n // 2) + (["map"] if args.n % 2 else [])
    rng.shuffle(conditions)
    for i, cond in enumerate(conditions, start=1):
        sid = f"SIM_{i:03d}"
        rows = simulate(layout, sid, cond, rng)
        with open(args.out / f"{sid}.csv", "w", newline="", encoding="utf-8") as f:
            w = csv.DictWriter(f, fieldnames=CSV_HEADER, lineterminator="\n")
            w.writeheader()
            w.writerows(rows)
    print(f"wrote {len(conditions)} simulated sessions to {args.out.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
