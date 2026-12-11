"""Before/after frame-time comparison focused on the alarm-onset hitch.

Each <session>_frames.csv starts at ALARM_START, so its first frames are exactly the moment the fire,
smoke and alarm appear. For every file this reports the worst frame in the first 10 frames (alarm onset),
the median and P95 of the rest, and the number of frames over 50 ms. Screenshot captures in scripted
walkthroughs also cause long frames, so read "frames > 50 ms" with that in mind.

Usage:
    python analysis/perf_compare.py --before <dir> --after <dir> --out analysis/output/perf_compare.csv
Editor runs on a desktop are NOT phone performance; label them as such.
"""
from __future__ import annotations

import argparse
import csv
from pathlib import Path

import numpy as np


def summarise(path: Path) -> dict:
    with open(path, newline="", encoding="utf-8") as f:
        dt = np.array([float(r["dt_ms"]) for r in csv.DictReader(f)])
    onset, rest = dt[:10], dt[10:] if len(dt) > 10 else dt
    return {
        "file": path.name,
        "frames": len(dt),
        "alarm_onset_max_ms": round(float(onset.max()), 1),
        "median_ms": round(float(np.median(rest)), 2),
        "p95_ms": round(float(np.percentile(rest, 95)), 2),
        "frames_over_50ms": int((rest > 50).sum()),
    }


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--before", required=True)
    ap.add_argument("--after", required=True)
    ap.add_argument("--out", required=True)
    a = ap.parse_args()
    rows = []
    for label, d in (("before", a.before), ("after", a.after)):
        for p in sorted(Path(d).glob("*_frames.csv")):
            r = summarise(p)
            r["run"] = label
            rows.append(r)
    out = Path(a.out)
    out.parent.mkdir(parents=True, exist_ok=True)
    keys = ["run", "file", "frames", "alarm_onset_max_ms", "median_ms", "p95_ms", "frames_over_50ms"]
    with open(out, "w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, fieldnames=keys)
        w.writeheader()
        w.writerows(rows)
    print(f"{'run':7} {'onset max':>10} {'median':>8} {'P95':>8} {'>50ms':>6}  file")
    for r in rows:
        print(f"{r['run']:7} {r['alarm_onset_max_ms']:>10} {r['median_ms']:>8} {r['p95_ms']:>8} {r['frames_over_50ms']:>6}  {r['file']}")
    for label in ("before", "after"):
        sel = [r["alarm_onset_max_ms"] for r in rows if r["run"] == label]
        if sel:
            print(f"{label}: worst alarm-onset frame across rounds = {max(sel)} ms (mean {np.mean(sel):.1f} ms)")
    print("NOTE: desktop editor measurements, not phone performance.")


if __name__ == "__main__":
    main()
