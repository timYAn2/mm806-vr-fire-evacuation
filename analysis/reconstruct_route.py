"""Rebuild one evacuation attempt from its CSV log alone.

Outputs, next to --out (default: analysis/output/<session_id>):
  <session>_route.png   floor plan with the reconstructed path, decisions and route errors
  <session>_route.md    step-by-step narrative (time since alarm, node, event)

Usage:
    python analysis/reconstruct_route.py data/sim_python/FIX_F02_front_then_back_nomap.csv
"""
from __future__ import annotations

import argparse
import sys
from pathlib import Path

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt  # noqa: E402
from matplotlib.patches import Rectangle  # noqa: E402

sys.path.insert(0, str(Path(__file__).resolve().parent))
from session_metrics import ROOT, compute, load_layout, read_session  # noqa: E402

# Reference palette (dataviz skill): one series -> slot 1; route errors -> status "critical";
# fire -> status "serious". Text stays in text tokens, never series colour.
SURFACE = "#fcfcfb"
TEXT_PRIMARY = "#0b0b0b"
TEXT_SECONDARY = "#52514e"
GRID = "#e1e0d9"
WALL = "#52514e"
PATH = "#2a78d6"
CRITICAL = "#d03b3b"
SERIOUS = "#ec835a"
GOOD = "#0ca30c"

EVENT_TEXT = {
    "ALARM_START": "Alarm starts at {to}",
    "ARRIVE_NODE": "Moved {frm} -> {to} ({label})",
    "DECISION": "Decision at {frm}: took the {value} branch",
    "TELEPORT_REFUSED": "Tried {frm} -> {to}: refused ({value})",
    "ROUTE_ERROR": "ROUTE ERROR: {value} ({obj})",
    "DOOR_OPEN": "Opened {obj}",
    "DOOR_CLOSE": "Closed {obj}",
    "DOOR_TOUCH": "Checked closed door {obj} ({value})",
    "DOOR_INTERACT_REFUSED": "Door {obj} not usable ({value})",
    "MAP_OPEN": "Opened map",
    "MAP_CLOSE": "Closed map after {value} s ({obj})",
    "MAP_REQUEST_DENIED": "Map requested but not available in this condition",
    "SESSION_END": "Session ended: {value}",
}


def narrative(rows, layout) -> list[str]:
    labels = {n["id"]: n["label"] for n in layout["nodes"]}
    out = []
    for r in rows:
        if r["phase"] == "tutorial" and r["event"] != "SESSION_START":
            continue
        tmpl = EVENT_TEXT.get(r["event"])
        if not tmpl:
            continue
        text = tmpl.format(frm=r["from_node"], to=r["to_node"], value=r["value"], obj=r["object_id"],
                           label=labels.get(r["to_node"], ""))
        t = r["t_alarm_s"] or "-"
        out.append(f"| {t} | {r['event']} | {text} |")
    return out


def draw(rows, layout, metrics, png_path: Path):
    nodes = {n["id"]: n for n in layout["nodes"]}
    fig, ax = plt.subplots(figsize=(7.2, 7.2), dpi=160)
    fig.patch.set_facecolor(SURFACE)
    ax.set_facecolor(SURFACE)

    for room in layout["rooms"]:
        ax.add_patch(Rectangle((room["x1"], room["z1"]), room["x2"] - room["x1"], room["z2"] - room["z1"],
                               facecolor="#efeee9", edgecolor="none", zorder=0))
        ax.text((room["x1"] + room["x2"]) / 2, room["z2"] - 0.35, room["name"], ha="center", va="top",
                fontsize=7, color=TEXT_SECONDARY, zorder=1)
    for w in layout["walls"]:
        ax.plot([w["x1"], w["x2"]], [w["z1"], w["z2"]], color=WALL, lw=2.2, solid_capstyle="butt", zorder=2)
    for d in layout["doors"]:
        if d["axis"] == "x":
            xs, zs = [d["hinge_x"], d["hinge_x"] + d["width"]], [d["hinge_z"]] * 2
        else:
            xs, zs = [d["hinge_x"]] * 2, [d["hinge_z"], d["hinge_z"] + d["width"]]
        ax.plot(xs, zs, color=WALL, lw=1, ls=(0, (2, 2)), zorder=2)
        ax.text(sum(xs) / 2, sum(zs) / 2 + (0.25 if d["axis"] == "x" else 0), d["label"].replace(" (practice)", ""),
                fontsize=6, color=TEXT_SECONDARY, ha="center", va="bottom", zorder=3)

    # potential teleport graph (recessive)
    for e in layout["edges"]:
        a, b = nodes[e["a"]], nodes[e["b"]]
        ax.plot([a["x"], b["x"]], [a["z"], b["z"]], color=GRID, lw=1, zorder=1)
    for n in nodes.values():
        ax.plot(n["x"], n["z"], "o", ms=4, color="#c3c2b7", zorder=3)
        ax.text(n["x"] + 0.18, n["z"] - 0.18, n["id"], fontsize=5.5, color=TEXT_SECONDARY, zorder=3, va="top")

    for f in layout["fires"]:
        ax.plot(f["x"], f["z"], marker="^", ms=12, color=SERIOUS, zorder=4)
        ax.text(f["x"], f["z"] - 0.55, "Fire", fontsize=7, color=TEXT_PRIMARY, ha="center", va="top", zorder=5)

    # reconstructed path
    alarm = next(r for r in rows if r["event"] == "ALARM_START")
    seq = [alarm["to_node"]] + metrics["evac_path"]
    xs = [nodes[n]["x"] for n in seq]
    zs = [nodes[n]["z"] for n in seq]
    ax.plot(xs, zs, color=PATH, lw=2, zorder=6, solid_joinstyle="round")
    arrivals = [r for r in rows if r["phase"] == "evacuation" and r["event"] == "ARRIVE_NODE"]
    by_node: dict[str, list[str]] = {}
    for i, r in enumerate(arrivals, start=1):
        by_node.setdefault(r["to_node"], []).append(f"{i}: {float(r['t_alarm_s']):.1f}s")
    for node_id, labels in by_node.items():
        n = nodes[node_id]
        ax.plot(n["x"], n["z"], "o", ms=8, color=PATH, markeredgecolor=SURFACE, markeredgewidth=2, zorder=7)
        ax.text(n["x"] - 0.2, n["z"] + 0.22, "\n".join(labels), fontsize=6,
                color=TEXT_PRIMARY, ha="right", va="bottom", zorder=8, linespacing=1.1)

    errors = [r for r in rows if r["event"] == "ROUTE_ERROR"]
    legend_lines, seen_at = [], {}
    for k, r in enumerate(errors, start=1):
        n = nodes[r["to_node"]] if r["value"] == "wrong_branch" else nodes[r["from_node"]]
        tgt = nodes[r["to_node"]]
        if r["value"] == "blocked_attempt":
            ax.annotate("", xy=(tgt["x"], tgt["z"]), xytext=(n["x"], n["z"]),
                        arrowprops=dict(arrowstyle="-|>", color=CRITICAL, lw=1.5, ls="--"), zorder=6)
        ax.plot(n["x"], n["z"], marker="X", ms=11, color=CRITICAL, markeredgecolor=SURFACE, zorder=9)
        offset = seen_at.get(n["id"], 0)
        seen_at[n["id"]] = offset + 1
        ax.text(n["x"] + 0.25, n["z"] - 0.3 - 0.4 * offset, f"E{k}", fontsize=7, color=TEXT_PRIMARY,
                fontweight="bold", va="top", zorder=9)
        what = ("tried to pass the fire" if r["value"] != "wrong_branch"
                else "entered dead end" if "dead_end" in r["object_id"] else "entered fire-side branch")
        legend_lines.append(f"E{k}  {float(r['t_alarm_s']):.1f}s  {what} ({r['object_id']})")
    if legend_lines:
        ax.text(12.8, -5.2, "Route errors\n" + "\n".join(legend_lines), fontsize=6.5, color=TEXT_PRIMARY,
                ha="right", va="bottom", zorder=9, linespacing=1.3, multialignment="left",
                bbox=dict(boxstyle="round,pad=0.4", facecolor=SURFACE, edgecolor=GRID))

    s = nodes[layout["start_node"]]
    ax.text(s["x"], s["z"] - 0.45, "Start", fontsize=7, color=TEXT_PRIMARY, ha="center", va="top", zorder=8)
    a = nodes[layout["assembly_node"]]
    ax.plot(a["x"], a["z"], marker="s", ms=10, color=GOOD, zorder=5)
    ax.text(a["x"], a["z"] - 0.5, "Assembly point", fontsize=7, color=TEXT_PRIMARY, ha="center", va="top")

    title = (f"{metrics['session_id']}  |  condition: {metrics['condition']}  |  end: {metrics['end_reason']}"
             f"  |  route errors: {metrics['route_errors']}")
    ax.set_title(title, fontsize=8, color=TEXT_PRIMARY, loc="left")
    ax.set_aspect("equal")
    ax.set_xlim(-4, 13)
    ax.set_ylim(-5.5, 12)
    ax.set_xlabel("x (m)", fontsize=7, color=TEXT_SECONDARY)
    ax.set_ylabel("z (m)", fontsize=7, color=TEXT_SECONDARY)
    ax.tick_params(labelsize=6, colors=TEXT_SECONDARY)
    for sp in ax.spines.values():
        sp.set_color(GRID)
    fig.tight_layout()
    fig.savefig(png_path, facecolor=SURFACE)
    plt.close(fig)


def reconstruct(csv_path: Path, out_dir: Path | None = None) -> dict:
    layout = load_layout()
    rows = read_session(csv_path)
    metrics = compute(rows, layout)
    out_dir = out_dir or (ROOT / "analysis/output")
    out_dir.mkdir(parents=True, exist_ok=True)
    stem = metrics["session_id"]
    png = out_dir / f"{stem}_route.png"
    md = out_dir / f"{stem}_route.md"
    draw(rows, layout, metrics, png)
    lines = [
        f"# Route reconstruction: {stem}",
        "",
        f"- Source log: `{csv_path}`",
        f"- Condition: **{metrics['condition']}**, scenario `{metrics['scenario_id']}`",
        f"- Outcome: **{metrics['end_reason']}** after {metrics['duration_alarm_s']} s from alarm",
        f"- Path after alarm: {' > '.join(metrics['evac_path']) or '(no movement)'}",
        f"- First decision at junction: {metrics['first_decision'] or '(none)'}",
        f"- Route errors (recomputed): {metrics['route_errors']} "
        f"(wrong-branch entries {metrics['wrong_branch_entries']}, blocked attempts {metrics['blocked_attempts']}); "
        f"logged ROUTE_ERROR rows: {metrics['route_errors_logged']} "
        f"-> {'consistent' if metrics['route_error_consistent'] else 'INCONSISTENT'}",
        f"- Map during evacuation: opened {metrics['map_opens_evac']}x, {metrics['map_open_time_evac_s']} s total",
        "",
        "| t since alarm (s) | event | reconstruction |",
        "| --- | --- | --- |",
        *narrative(rows, layout),
        "",
    ]
    md.write_text("\n".join(lines), encoding="utf-8")
    metrics["png"], metrics["md"] = str(png), str(md)
    return metrics


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("csv", nargs="+", type=Path)
    ap.add_argument("--out", type=Path, default=None)
    args = ap.parse_args()
    for p in args.csv:
        m = reconstruct(p, args.out)
        print(f"{m['session_id']}: {m['end_reason']}, errors={m['route_errors']}, "
              f"path={'>'.join(m['evac_path'])}\n  -> {m['png']}\n  -> {m['md']}")


if __name__ == "__main__":
    main()
