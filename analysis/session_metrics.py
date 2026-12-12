"""Read one session CSV and recompute every metric from the raw events.

Route errors are recomputed independently from ARRIVE_NODE / TELEPORT_REFUSED rows
using the pre-registered rules in docs/data_dictionary.md, and then compared with
the ROUTE_ERROR rows the app wrote. A mismatch is reported as a consistency failure.

Usage:
    python analysis/session_metrics.py data/sim_python/FIX_F02_front_then_back_nomap.csv
"""
from __future__ import annotations

import csv
import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DEFAULT_LAYOUT = ROOT / "UnityProject/Assets/MM806/Resources/house_layout.json"
REQUIRED_COLUMNS = ["session_id", "condition", "scenario_id", "seq", "t_session_s", "t_alarm_s",
                    "phase", "event", "from_node", "to_node", "object_id", "value", "route_error"]


def load_layout(path: Path = DEFAULT_LAYOUT) -> dict:
    return json.loads(Path(path).read_text(encoding="utf-8"))


def read_session(path: Path) -> list[dict]:
    with open(path, newline="", encoding="utf-8") as f:
        reader = csv.DictReader(f)
        missing = [c for c in REQUIRED_COLUMNS if c not in (reader.fieldnames or [])]
        if missing:
            raise ValueError(f"{path}: missing columns {missing}")
        rows = list(reader)
    seqs = [int(r["seq"]) for r in rows]
    if seqs != list(range(1, len(rows) + 1)):
        raise ValueError(f"{path}: seq is not 1..n contiguous")
    if len({r["session_id"] for r in rows}) != 1:
        raise ValueError(f"{path}: more than one session_id in file")
    return rows


def _zone_of(layout: dict, node: str) -> str:
    for z in layout["zones"]:
        if z["type"] == "wrong_branch" and node in z["nodes"]:
            return z["id"]
    return ""


def compute(rows: list[dict], layout: dict) -> dict:
    evac = [r for r in rows if r["phase"] == "evacuation"]
    end = [r for r in rows if r["event"] == "SESSION_END"]
    alarm = [r for r in rows if r["event"] == "ALARM_START"]

    # --- path and independent route-error recomputation
    path, wrong_branch, blocked = [], 0, 0
    tried_this_dwell: set[tuple[str, str]] = set()
    current = alarm[0]["to_node"] if alarm else None
    for r in evac:
        if r["event"] == "ARRIVE_NODE":
            prev, nxt = r["from_node"], r["to_node"]
            path.append(nxt)
            z = _zone_of(layout, nxt)
            if z and _zone_of(layout, prev) != z:
                wrong_branch += 1
            tried_this_dwell.clear()
            current = nxt
        elif r["event"] == "TELEPORT_REFUSED" and r["value"] == "blocked":
            key = tuple(sorted((r["from_node"], r["to_node"])))
            if key not in tried_this_dwell:
                tried_this_dwell.add(key)
                blocked += 1
    logged_errors = sum(int(r["route_error"]) for r in rows)
    recomputed = wrong_branch + blocked

    refused = {}
    for r in evac + [r for r in rows if r["phase"] == "tutorial"]:
        if r["event"] == "TELEPORT_REFUSED":
            refused[r["value"]] = refused.get(r["value"], 0) + 1

    map_opens = sum(1 for r in evac if r["event"] == "MAP_OPEN")
    map_time = sum(float(r["value"]) for r in evac if r["event"] == "MAP_CLOSE")
    decisions = [(r["from_node"], r["to_node"], r["value"]) for r in evac if r["event"] == "DECISION"]

    end_reason = end[0]["value"] if end else "incomplete_log"
    duration = float(end[0]["t_alarm_s"]) if end and end[0]["t_alarm_s"] else None

    # STAY LOW (v4 runtime event): a covariate, never scored. Each toggle costs a 1.5 s dwell, so report
    # how often and how long participants stayed low during the evacuation next to the time measure.
    low_toggles, time_low, low_since = 0, 0.0, None
    for r in evac:
        if r["event"] != "STAY_LOW" or not r["t_alarm_s"]:
            continue
        low_toggles += 1
        t = float(r["t_alarm_s"])
        if r["value"] == "on" and low_since is None:
            low_since = t
        elif r["value"] == "off" and low_since is not None:
            time_low += t - low_since
            low_since = None
    if low_since is not None and duration is not None:
        time_low += max(0.0, duration - low_since)

    return {
        "session_id": rows[0]["session_id"],
        "condition": rows[0]["condition"],
        "scenario_id": rows[0]["scenario_id"],
        "end_reason": end_reason,
        "completed": end_reason == "arrived",
        "duration_alarm_s": duration,
        "route_errors": recomputed,
        "route_errors_logged": logged_errors,
        "route_error_consistent": recomputed == logged_errors,
        "wrong_branch_entries": wrong_branch,
        "blocked_attempts": blocked,
        "evac_path": path,
        "first_decision": decisions[0][2] if decisions else "",
        "decisions": decisions,
        "map_opens_evac": map_opens,
        "map_open_time_evac_s": round(map_time, 3),
        "refused_door_closed": refused.get("door_closed", 0),
        "refused_not_adjacent": refused.get("not_adjacent", 0),
        "refused_tutorial_area": refused.get("tutorial_area", 0),
        "refused_blocked": refused.get("blocked", 0),
        "door_events": sum(1 for r in evac if r["event"] in ("DOOR_OPEN", "DOOR_CLOSE")),
        "stay_low_toggles_evac": low_toggles,
        "time_low_evac_s": round(time_low, 3),
        "door_closed_behind": sum(1 for r in evac if r["event"] == "DOOR_CLOSED_BEHIND"),
    }


def main(argv: list[str]) -> int:
    if len(argv) < 2:
        print(__doc__)
        return 2
    layout = load_layout()
    for p in argv[1:]:
        m = compute(read_session(Path(p)), layout)
        print(json.dumps(m, indent=2))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
