"""Frame-time summary from <session>_frames.csv files (written by the Unity runtime during evacuation).

Reports per file: frames, median and P95 frame time, share of frames over the 16.7 ms (60 fps) budget,
and the nodes where long frames (> 2x budget) happened. Writes perf_summary.csv and prints a table.

Usage:
    python analysis/perf_summary.py data/unity_playmode --out analysis/output/perf
Label the device and conditions yourself: editor runs are NOT phone performance.
"""
from __future__ import annotations

import argparse
import csv
from collections import Counter
from pathlib import Path

import numpy as np

BUDGET_MS = 1000.0 / 60.0


def summarise(path: Path) -> dict:
    with open(path, newline="", encoding="utf-8") as f:
        rows = list(csv.DictReader(f))
    dt = np.array([float(r["dt_ms"]) for r in rows])
    if len(dt) > 30:
        dt_use, rows_use = dt[5:], rows[5:]   # drop the first frames after the alarm (particle prewarm / audio start)
    else:
        dt_use, rows_use = dt, rows
    long_nodes = Counter(r["node"] for r, d in zip(rows_use, dt_use) if d > 2 * BUDGET_MS)
    return {
        "session_id": rows[0]["session_id"] if rows else path.stem,
        "platform": rows[0].get("platform", "") if rows else "",
        "stereo": rows[0].get("stereo", "") if rows else "",
        "frames": int(len(dt_use)),
        "median_ms": round(float(np.median(dt_use)), 2) if len(dt_use) else None,
        "p95_ms": round(float(np.percentile(dt_use, 95)), 2) if len(dt_use) else None,
        "max_ms": round(float(dt_use.max()), 2) if len(dt_use) else None,
        "over_budget_pct": round(float((dt_use > BUDGET_MS).mean() * 100), 2) if len(dt_use) else None,
        "long_frame_nodes": ";".join(f"{n}:{c}" for n, c in long_nodes.most_common()),
    }


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("folder", type=Path)
    ap.add_argument("--out", type=Path, required=True)
    args = ap.parse_args()
    files = sorted(args.folder.glob("*_frames.csv"))
    if not files:
        raise SystemExit(f"no *_frames.csv in {args.folder}")
    res = [summarise(p) for p in files]
    args.out.mkdir(parents=True, exist_ok=True)
    with open(args.out / "perf_summary.csv", "w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, fieldnames=list(res[0].keys()), lineterminator="\n")
        w.writeheader()
        w.writerows(res)
    print(f"budget {BUDGET_MS:.1f} ms (60 fps)")
    print("| session | platform | stereo | frames | median ms | P95 ms | max ms | % > budget | long frames at |")
    print("| --- | --- | --- | --- | --- | --- | --- | --- | --- |")
    for r in res:
        print(f"| {r['session_id']} | {r['platform']} | {r['stereo']} | {r['frames']} | {r['median_ms']} | {r['p95_ms']} | "
              f"{r['max_ms']} | {r['over_budget_pct']} | {r['long_frame_nodes'] or '-'} |")


if __name__ == "__main__":
    main()
