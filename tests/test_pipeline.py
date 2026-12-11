"""Software checks for the log -> metrics -> figure pipeline (no Unity needed).

    python -m unittest discover -s tests -v
"""
from __future__ import annotations

import csv
import json
import re
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
sys.path.insert(0, str(ROOT / "analysis"))

from evac_core import CSV_HEADER, Layout, run_fixture  # noqa: E402
from session_metrics import compute, load_layout, read_session  # noqa: E402
from reconstruct_route import reconstruct  # noqa: E402

LAYOUT_PATH = ROOT / "UnityProject/Assets/MM806/Resources/house_layout.json"
FIXTURES = sorted((ROOT / "UnityProject/Assets/MM806/Tests/Fixtures").glob("F*.json"))


def run_to_csv(fx: dict, folder: Path, sid: str | None = None) -> Path:
    rows: list[dict] = []
    run_fixture(Layout.load(LAYOUT_PATH), fx, rows.append, sid)
    path = folder / f"{rows[0]['session_id']}.csv"
    with open(path, "w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, fieldnames=CSV_HEADER, lineterminator="\n")
        w.writeheader()
        w.writerows(rows)
    return path


class PipelineTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.dir = Path(self.tmp.name)
        self.layout = load_layout(LAYOUT_PATH)

    def tearDown(self):
        self.tmp.cleanup()

    def test_csv_columns_match_csharp_contract(self):
        src = (ROOT / "UnityProject/Assets/MM806/Core/EventLog.cs").read_text(encoding="utf-8")
        block = src[src.index("Columns ="):src.index("};", src.index("Columns ="))]
        cs_cols = re.findall(r'"([a-z_]+)"', block)
        self.assertEqual(cs_cols, CSV_HEADER)

    def test_layout_references(self):
        ids = {n["id"] for n in self.layout["nodes"]}
        for e in self.layout["edges"]:
            self.assertIn(e["a"], ids)
            self.assertIn(e["b"], ids)
        self.assertTrue(any(e["blocked"] for e in self.layout["edges"]), "scenario needs one blocked route")

    def test_every_fixture_reconstructs_from_log_alone(self):
        for fx_path in FIXTURES:
            fx = json.loads(fx_path.read_text(encoding="utf-8"))
            with self.subTest(fx=fx["name"]):
                path = run_to_csv(fx, self.dir)
                m = compute(read_session(path), self.layout)
                for k, v in fx["expected"].items():
                    self.assertEqual(m[k], v, k)
                self.assertTrue(m["route_error_consistent"])

    def test_route_choice_matches_the_actions_that_were_taken(self):
        """The path rebuilt from the CSV equals the teleports the actor actually completed."""
        fx = json.loads((FIXTURES[1]).read_text(encoding="utf-8"))  # F02, the one with a wrong turn
        path = run_to_csv(fx, self.dir)
        m = reconstruct(path, self.dir)
        alarm_t = next(a["t"] for a in fx["actions"] if a["type"] == "alarm")
        refused = {(21.0, "N07"), (22.0, "N07")}  # blocked by fire
        taken = [a["arg"] for a in fx["actions"]
                 if a["type"] == "teleport" and a["t"] > alarm_t and (a["t"], a["arg"]) not in refused]
        self.assertEqual(m["evac_path"], taken)
        self.assertEqual([d[2] for d in m["decisions"]], ["front", "kitchen", "back"])
        self.assertTrue(Path(m["png"]).exists())
        self.assertIn("ROUTE ERROR: wrong_branch", Path(m["md"]).read_text(encoding="utf-8"))

    def test_conditions_differ_only_in_map_permission(self):
        fx = json.loads(FIXTURES[0].read_text(encoding="utf-8"))  # F01 uses the map
        a = compute(read_session(run_to_csv(fx, self.dir, "A")), self.layout)
        fx_nomap = dict(fx, condition="nomap")
        b_path = run_to_csv(fx_nomap, self.dir, "B")
        b = compute(read_session(b_path), self.layout)
        self.assertEqual(a["evac_path"], b["evac_path"])
        self.assertEqual(a["route_errors"], b["route_errors"])
        self.assertEqual(a["duration_alarm_s"], b["duration_alarm_s"])
        self.assertEqual(b["map_opens_evac"], 0)
        denied = [r for r in read_session(b_path) if r["event"] == "MAP_REQUEST_DENIED"]
        self.assertEqual(len(denied), 2)  # one practice request + one evacuation request

    def test_truncated_log_is_reported_not_guessed(self):
        fx = json.loads(FIXTURES[1].read_text(encoding="utf-8"))
        path = run_to_csv(fx, self.dir)
        lines = path.read_text(encoding="utf-8").splitlines()
        path.write_text("\n".join(lines[:15]) + "\n", encoding="utf-8")  # headset removed mid-run
        m = compute(read_session(path), self.layout)
        self.assertEqual(m["end_reason"], "incomplete_log")
        self.assertFalse(m["completed"])

    def test_runtime_door_touch_is_never_a_route_error(self):
        fx = json.loads((FIXTURES[0]).read_text(encoding="utf-8"))
        path = run_to_csv(fx, self.dir)
        before = compute(read_session(path), self.layout)
        rows = read_session(path)
        i = next(k for k, r in enumerate(rows) if r["event"] == "ALARM_START")
        touch = dict(rows[i], event="DOOR_TOUCH", object_id="D_KL", value="hot=1", route_error="0")
        rows.insert(i + 1, touch)
        for k, r in enumerate(rows, start=1):
            r["seq"] = str(k)
        with open(path, "w", newline="", encoding="utf-8") as f:
            w = csv.DictWriter(f, fieldnames=CSV_HEADER, lineterminator="\n")
            w.writeheader()
            w.writerows(rows)
        after = compute(read_session(path), self.layout)
        self.assertEqual(after["route_errors"], before["route_errors"])
        self.assertEqual(after["evac_path"], before["evac_path"])

    def test_route_overlay_uses_trace_or_node_fallback(self):
        import route_overlay
        for fx_path in FIXTURES:
            run_to_csv(json.loads(fx_path.read_text(encoding="utf-8")), self.dir)
        f01 = next(self.dir.glob("FIX_F01*.csv"))
        sid = f01.stem
        with open(self.dir / f"{sid}_trace.csv", "w", newline="", encoding="utf-8") as f:
            f.write("session_id,t_s,phase,node,x,z,yaw_deg\n")
            for k, (x, z) in enumerate([(9.5, 6.5), (8.0, 7.0), (6.0, 6.7), (2.6, 6.3)]):
                f.write(f"{sid},{13 + k * 0.2:.3f},evacuation,N0{k},{x},{z},270\n")
        layout = load_layout(LAYOUT_PATH)
        csvs, _ = route_overlay.collect_csvs([self.dir])
        self.assertFalse(any(p.stem.endswith("_trace") for p in csvs))
        routes = {r["id"]: r for r in (route_overlay.session_route(p, layout) for p in csvs) if r}
        self.assertEqual(routes[sid]["source"], "trace")
        self.assertEqual(len(routes[sid]["points"]), 4)
        f02 = routes["FIX_F02_front_then_back_nomap"]
        self.assertEqual(f02["source"], "nodes")
        self.assertEqual(len(f02["points"]), 1 + 13)  # alarm node + every arrival
        out = self.dir / "overlay.png"
        self.assertEqual(route_overlay.main([str(self.dir), "--out", str(out)]), 0)
        self.assertTrue(out.exists())


if __name__ == "__main__":
    unittest.main()
