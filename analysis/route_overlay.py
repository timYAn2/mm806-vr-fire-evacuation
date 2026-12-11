"""Overlay every session's evacuation route on the floor plan, coloured by condition.

One panel per condition (map, nomap) plus a combined panel. The floor plan (walls, doors,
room names, fire, assembly point) is drawn from house_layout.json.

Route source per session, in order of preference:
  1. <session_id>_trace.csv next to the event CSV (5 Hz head position: x, z), evacuation phase only
  2. the node path rebuilt from the event CSV (ALARM_START node + ARRIVE_NODE rows -> node coordinates)

The figure is stamped "SIMULATED / SCRIPTED DATA" when any session id starts with AUTO-, FIX_ or
SIM_, or when an input folder name contains SIMULATED.

Usage:
    python analysis/route_overlay.py data/sim_python --out analysis/output/route_overlay_fixtures.png
    python analysis/route_overlay.py data/sim_python/cohort_SIMULATED --out analysis/output/route_overlay_SIMULATED.png
"""
from __future__ import annotations

import argparse
import csv
import sys
from pathlib import Path

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt  # noqa: E402
from matplotlib.lines import Line2D  # noqa: E402
from matplotlib.patches import Rectangle  # noqa: E402

sys.path.insert(0, str(Path(__file__).resolve().parent))
from session_metrics import DEFAULT_LAYOUT, compute, load_layout, read_session  # noqa: E402

SURFACE = "#fcfcfb"
TEXT_PRIMARY = "#0b0b0b"
TEXT_SECONDARY = "#52514e"
GRID = "#e1e0d9"
WALL = "#52514e"
ROOM = "#efeee9"
SERIOUS = "#ec835a"     # fire
GOOD = "#0ca30c"        # assembly point
CONDITION_COLOUR = {"map": "#2a78d6", "nomap": "#7b4fc9"}
CONDITION_LABEL = {"map": "Map available", "nomap": "No map"}
SIM_PREFIXES = ("AUTO-", "FIX_", "SIM_")


# ------------------------------------------------------------------------------- inputs
def collect_csvs(inputs: list[Path]) -> tuple[list[Path], bool]:
    """Event CSVs from files and folders (non-recursive); also returns whether a folder name says SIMULATED."""
    out, simulated_folder = [], False
    for p in inputs:
        if p.is_dir():
            simulated_folder |= "SIMULATED" in p.resolve().name.upper()
            out.extend(sorted(p.glob("*.csv")))
        else:
            simulated_folder |= "SIMULATED" in p.resolve().parent.name.upper()
            out.append(p)
    events = [p for p in out if not p.stem.endswith(("_frames", "_trace"))]
    return events, simulated_folder


def read_trace(path: Path) -> list[tuple[float, float]]:
    pts = []
    with open(path, newline="", encoding="utf-8") as f:
        for r in csv.DictReader(f):
            if r.get("phase") != "evacuation":
                continue
            try:
                pts.append((float(r["x"]), float(r["z"])))
            except (KeyError, ValueError):
                continue
    return pts


def session_route(csv_path: Path, layout: dict) -> dict | None:
    try:
        rows = read_session(csv_path)
    except (ValueError, KeyError) as exc:
        print(f"skip {csv_path.name}: {exc}", file=sys.stderr)
        return None
    if not any(r["event"] == "ALARM_START" for r in rows):
        return None   # tutorial-only / aborted before the alarm: no evacuation route
    m = compute(rows, layout)
    nodes = {n["id"]: n for n in layout["nodes"]}
    trace_path = csv_path.with_name(f"{m['session_id']}_trace.csv")
    pts, source = [], "nodes"
    if trace_path.exists():
        pts = read_trace(trace_path)
        source = "trace"
    if len(pts) < 2:
        alarm = next(r for r in rows if r["event"] == "ALARM_START")
        seq = [alarm["to_node"]] + m["evac_path"]
        pts = [(nodes[n]["x"], nodes[n]["z"]) for n in seq if n in nodes]
        source = "nodes"
    return {"id": m["session_id"], "condition": m["condition"], "end": m["end_reason"],
            "errors": m["route_errors"], "points": pts, "source": source}


# ------------------------------------------------------------------------------- drawing
def draw_plan(ax, layout: dict):
    for room in layout["rooms"]:
        ax.add_patch(Rectangle((room["x1"], room["z1"]), room["x2"] - room["x1"], room["z2"] - room["z1"],
                               facecolor=ROOM, edgecolor="none", zorder=0))
        tall = (room["z2"] - room["z1"]) > 2.5 * (room["x2"] - room["x1"])
        ax.text((room["x1"] + room["x2"]) / 2, (room["z1"] + room["z2"]) / 2 if tall else room["z2"] - 0.25,
                room["name"], ha="center", va="center" if tall else "top", rotation=90 if tall else 0,
                fontsize=6, color=TEXT_SECONDARY, zorder=1)
    for w in layout["walls"]:
        ax.plot([w["x1"], w["x2"]], [w["z1"], w["z2"]], color=WALL, lw=1.8, solid_capstyle="butt", zorder=2)
    for d in layout["doors"]:
        if d.get("tutorial"):
            continue
        if d["axis"] == "x":
            xs, zs = [d["hinge_x"], d["hinge_x"] + d["width"]], [d["hinge_z"]] * 2
        else:
            xs, zs = [d["hinge_x"]] * 2, [d["hinge_z"], d["hinge_z"] + d["width"]]
        ax.plot(xs, zs, color=WALL, lw=0.9, ls=(0, (2, 1.5)), zorder=2)
        ax.text(sum(xs) / 2 + (0 if d["axis"] == "x" else 0.1), sum(zs) / 2 + (0.1 if d["axis"] == "x" else 0),
                d["id"] + (" (hot)" if d.get("hot") else ""), fontsize=4.5, color=TEXT_SECONDARY,
                ha="center" if d["axis"] == "x" else "left", va="bottom" if d["axis"] == "x" else "center", zorder=3)
    for f in layout.get("fires", []):
        ax.plot(f["x"], f["z"], marker="^", ms=10, color=SERIOUS, zorder=4)
        ax.text(f["x"], f["z"] - 0.5, "Fire", fontsize=6, color=TEXT_PRIMARY, ha="center", va="top", zorder=5)
    nodes = {n["id"]: n for n in layout["nodes"]}
    s = nodes[layout["start_node"]]
    ax.plot(s["x"], s["z"], "o", ms=5, color=TEXT_SECONDARY, zorder=8)
    ax.text(s["x"], s["z"] - 0.35, "Start", fontsize=6, color=TEXT_PRIMARY, ha="center", va="top", zorder=8)
    a = nodes[layout["assembly_node"]]
    ax.plot(a["x"], a["z"], marker="s", ms=9, color=GOOD, zorder=5)
    ax.text(a["x"], a["z"] - 0.5, "Assembly point", fontsize=6, color=TEXT_PRIMARY, ha="center", va="top")
    for j, nid in enumerate(layout.get("decision_nodes", []), start=1):
        n = nodes[nid]
        ax.text(n["x"] + 0.2, n["z"] + 0.2, f"J{j}", fontsize=6, fontweight="bold", color=TEXT_PRIMARY, zorder=9)
    ax.set_aspect("equal")
    ax.set_xlim(-4, 13)
    ax.set_ylim(-5.5, 12)
    ax.set_xticks([])
    ax.set_yticks([])
    for sp in ax.spines.values():
        sp.set_color(GRID)


def draw_routes(ax, sessions: list[dict]):
    n = max(1, len(sessions))
    for i, s in enumerate(sessions):
        # small per-session offset so identical node paths stay distinguishable
        off = ((i % 7) - 3) * 0.06 if s["source"] == "nodes" else 0.0
        off2 = (((i // 7) % 5) - 2) * 0.06 if s["source"] == "nodes" else 0.0
        xs = [p[0] + off for p in s["points"]]
        zs = [p[1] + off2 for p in s["points"]]
        ax.plot(xs, zs, color=CONDITION_COLOUR.get(s["condition"], TEXT_SECONDARY),
                lw=1.4, alpha=max(0.25, min(0.8, 3.0 / n)), solid_joinstyle="round", zorder=6)
        if s["end"] != "arrived" and xs:
            ax.plot(xs[-1], zs[-1], marker="x", ms=6, color=CONDITION_COLOUR.get(s["condition"], TEXT_SECONDARY),
                    zorder=7)


def summary(sessions: list[dict]) -> str:
    if not sessions:
        return "n = 0"
    arrived = sum(s["end"] == "arrived" for s in sessions)
    mean_err = sum(s["errors"] for s in sessions) / len(sessions)
    traces = sum(s["source"] == "trace" for s in sessions)
    src = f", {traces} from trace" if traces else ", node paths"
    return f"n = {len(sessions)}, arrived {arrived}/{len(sessions)}, mean route errors {mean_err:.2f}{src}"


def render(sessions: list[dict], layout: dict, out: Path, simulated: bool):
    fig, axes = plt.subplots(1, 3, figsize=(15, 5.6), dpi=160)
    fig.patch.set_facecolor(SURFACE)
    groups = [("map", [s for s in sessions if s["condition"] == "map"]),
              ("nomap", [s for s in sessions if s["condition"] == "nomap"]),
              ("combined", sessions)]
    for ax, (key, group) in zip(axes, groups):
        ax.set_facecolor(SURFACE)
        draw_plan(ax, layout)
        draw_routes(ax, group)
        title = CONDITION_LABEL.get(key, "Both conditions")
        ax.set_title(f"{title}\n{summary(group)}", fontsize=8, color=TEXT_PRIMARY, loc="left")
    handles = [Line2D([0], [0], color=CONDITION_COLOUR[c], lw=2, label=CONDITION_LABEL[c]) for c in ("map", "nomap")]
    handles.append(Line2D([0], [0], marker="x", color=TEXT_SECONDARY, lw=0, label="did not arrive (last position)"))
    fig.legend(handles=handles, loc="lower center", ncol=3, fontsize=7, frameon=False)
    fig.suptitle(f"Evacuation routes ({layout.get('scenario_id', '')})", fontsize=10, color=TEXT_PRIMARY, x=0.01, ha="left")
    if simulated:
        fig.text(0.99, 0.985, "SIMULATED / SCRIPTED DATA - software verification only, not results",
                 ha="right", va="top", fontsize=9, fontweight="bold", color="#d03b3b")
    fig.tight_layout(rect=(0, 0.04, 1, 0.95))
    out.parent.mkdir(parents=True, exist_ok=True)
    fig.savefig(out, facecolor=SURFACE)
    plt.close(fig)


def main(argv: list[str] | None = None) -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("inputs", nargs="+", type=Path, help="session CSV files and/or folders of them")
    ap.add_argument("--out", type=Path, required=True, help="output PNG")
    ap.add_argument("--layout", type=Path, default=DEFAULT_LAYOUT)
    args = ap.parse_args(argv)
    layout = load_layout(args.layout)
    csvs, simulated = collect_csvs(args.inputs)
    sessions = [s for s in (session_route(p, layout) for p in csvs) if s]
    if not sessions:
        print("no sessions with an alarm found", file=sys.stderr)
        return 1
    simulated |= any(s["id"].startswith(SIM_PREFIXES) for s in sessions)
    render(sessions, layout, args.out, simulated)
    print(f"{len(sessions)} session(s) -> {args.out}" + ("  [SIMULATED / SCRIPTED]" if simulated else ""))
    return 0


if __name__ == "__main__":
    sys.exit(main())
