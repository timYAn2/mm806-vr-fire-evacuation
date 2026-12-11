"""Run every scripted fixture through the Python reference session, write one CSV per
session, then re-read each CSV and check the recomputed metrics against the fixture's
expected values.

Usage:
    python tools/run_fixtures.py            # writes data/sim_python/*.csv, exits 1 on any failure
"""
from __future__ import annotations

import csv
import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
sys.path.insert(0, str(ROOT / "analysis"))

from evac_core import CSV_HEADER, Layout, run_fixture  # noqa: E402
from session_metrics import compute, load_layout, read_session  # noqa: E402

FIXTURES = ROOT / "UnityProject/Assets/MM806/Tests/Fixtures"
LAYOUT = ROOT / "UnityProject/Assets/MM806/Resources/house_layout.json"
OUT = ROOT / "data/sim_python"
CHECK_KEYS = ["end_reason", "route_errors", "wrong_branch_entries", "blocked_attempts", "evac_path",
              "duration_alarm_s", "map_opens_evac", "map_open_time_evac_s", "refused_door_closed",
              "refused_not_adjacent", "refused_tutorial_area", "refused_blocked"]


def write_csv(path: Path, rows: list[dict]):
    with open(path, "w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, fieldnames=CSV_HEADER, lineterminator="\n")
        w.writeheader()
        w.writerows(rows)


def main() -> int:
    OUT.mkdir(parents=True, exist_ok=True)
    layout = Layout.load(LAYOUT)
    layout_raw = load_layout(LAYOUT)
    failures = 0
    for fx_path in sorted(FIXTURES.glob("F*.json")):
        fx = json.loads(fx_path.read_text(encoding="utf-8"))
        rows: list[dict] = []
        session = run_fixture(layout, fx, rows.append)
        csv_path = OUT / f"FIX_{fx['name']}.csv"
        write_csv(csv_path, rows)

        metrics = compute(read_session(csv_path), layout_raw)
        problems = []
        for k in CHECK_KEYS:
            if metrics[k] != fx["expected"][k]:
                problems.append(f"{k}: got {metrics[k]!r}, expected {fx['expected'][k]!r}")
        if not metrics["route_error_consistent"]:
            problems.append("logged ROUTE_ERROR rows disagree with recomputed count")
        if session.route_errors != metrics["route_errors"]:
            problems.append("in-memory route error counter disagrees with log")
        status = "PASS" if not problems else "FAIL"
        failures += bool(problems)
        print(f"[{status}] {fx['name']}: end={metrics['end_reason']} errors={metrics['route_errors']} "
              f"t={metrics['duration_alarm_s']} path={'>'.join(metrics['evac_path'])}  -> {csv_path.relative_to(ROOT)}")
        for p in problems:
            print("        " + p)
    print(f"{failures} failure(s)")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main())
