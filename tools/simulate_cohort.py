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


def simulate(layout: Layout, sid: str, condition: str, rng: random.Random, limit: float = 120.0) -> list[dict]:
    rows: list[dict] = []
    s = EvacuationSession(layout, sid, condition, limit, rows.append)
    t = 0.0
    s.begin(t)
    for step in ("look_around", "move", "door", "return", "ready"):
        t += rng.uniform(2, 6)
        s.tutorial_step(step, t)
    t += 2.0
    s.start_alarm(t)
    for _ in range(200):
        if s.ended:
            break
        t += rng.uniform(1.0, 3.5)
        if condition == "map" and not s.map_open and rng.random() < 0.08:
            s.set_map(True, t)
            t += rng.uniform(2, 8)
            s.set_map(False, t)
            continue
        options = [n for n in layout.neighbours(s.current) if s.can_teleport(n) in ("moved", "door_closed", "blocked")]
        target = None
        if s.current in layout.decision_nodes:
            target = "N04" if rng.random() < 0.45 else "N08"
        elif s.current == "N05":
            target = "N07" if rng.random() < 0.5 else "N04"
        else:
            # prefer moving away from where we came from, toward unexplored nodes
            forward = [n for n in options if n not in s_path(rows)[-2:]]
            target = rng.choice(forward or options)
        reason = s.can_teleport(target)
        if reason == "door_closed":
            edge = layout.edge_between(s.current, target)
            s.toggle_door(edge["door"], t)
            t += rng.uniform(0.5, 1.5)
        s.request_teleport(target, t)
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
