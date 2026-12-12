"""Between-group analysis for the research question:
"In the same house evacuation task, does allowing a floor-plan map reduce route errors?"

Reads every session CSV in a folder, recomputes per-session metrics from raw events,
applies an optional exclusion list, and writes:
  sessions.csv            one row per session (all recomputed metrics)
  summary.md              n per group, raw distributions, effect size + CI, outcomes with denominators
  fig_route_errors.png    route errors per participant by condition (primary outcome)
  fig_outcomes.png        arrived / timeout / quit counts by condition

Usage:
    python analysis/analyze_study.py data/study_sessions --out analysis/output/study
    python analysis/analyze_study.py data/sim_python/cohort_SIMULATED --out analysis/output/pipeline_test
Optional: --exclude exclusions.csv  (columns: session_id,reason) - excluded sessions are reported, not dropped silently.

Statistics (small-sample friendly, no scipy needed): difference in mean route errors with a
percentile bootstrap 95% CI, Cliff's delta, and a two-sided permutation test on the mean difference.
"""
from __future__ import annotations

import argparse
import csv
import json
import sys
from pathlib import Path

import numpy as np
import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt  # noqa: E402

sys.path.insert(0, str(Path(__file__).resolve().parent))
from session_metrics import compute, load_layout, read_session  # noqa: E402

SURFACE, TEXT, TEXT2, GRID = "#fcfcfb", "#0b0b0b", "#52514e", "#e1e0d9"
COND_COLOR = {"map": "#2a78d6", "nomap": "#eb6834"}          # categorical slots 1, 2
COND_LABEL = {"map": "Map allowed", "nomap": "No map"}
OUTCOME_COLOR = {"arrived": "#0ca30c", "timeout": "#fab219", "quit": "#d03b3b"}  # status palette + labels


def cliffs_delta(a, b):
    a, b = np.asarray(a, float), np.asarray(b, float)
    if len(a) == 0 or len(b) == 0:
        return float("nan")
    gt = sum((x > y) for x in a for y in b)
    lt = sum((x < y) for x in a for y in b)
    return (gt - lt) / (len(a) * len(b))


def bootstrap_diff(a, b, rng, n=10000):
    a, b = np.asarray(a, float), np.asarray(b, float)
    if len(a) < 2 or len(b) < 2:
        return (float("nan"), float("nan"))
    d = [rng.choice(a, len(a)).mean() - rng.choice(b, len(b)).mean() for _ in range(n)]
    return (float(np.percentile(d, 2.5)), float(np.percentile(d, 97.5)))


def permutation_p(a, b, rng, n=10000):
    a, b = np.asarray(a, float), np.asarray(b, float)
    if len(a) == 0 or len(b) == 0:
        return float("nan")
    obs = abs(a.mean() - b.mean())
    pooled = np.concatenate([a, b])
    hits = 0
    for _ in range(n):
        rng.shuffle(pooled)
        if abs(pooled[:len(a)].mean() - pooled[len(a):].mean()) >= obs - 1e-12:
            hits += 1
    return (hits + 1) / (n + 1)


def style(ax):
    ax.set_facecolor(SURFACE)
    for side in ("top", "right"):
        ax.spines[side].set_visible(False)
    for side in ("left", "bottom"):
        ax.spines[side].set_color(GRID)
    ax.tick_params(colors=TEXT2, labelsize=8)
    ax.yaxis.grid(True, color=GRID, lw=0.6)
    ax.set_axisbelow(True)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("folder", type=Path)
    ap.add_argument("--out", type=Path, required=True)
    ap.add_argument("--exclude", type=Path, default=None)
    ap.add_argument("--seed", type=int, default=806)
    args = ap.parse_args()

    layout = load_layout()
    files = sorted(p for p in args.folder.glob("*.csv") if not p.name.endswith("_frames.csv"))
    if not files:
        sys.exit(f"no session CSVs in {args.folder}")
    excluded = {}
    if args.exclude:
        with open(args.exclude, newline="", encoding="utf-8") as f:
            excluded = {r["session_id"]: r["reason"] for r in csv.DictReader(f)}

    sessions = [compute(read_session(p), layout) for p in files]
    # SIM_ = simulated agent, FIX_ = scripted fixture, AUTO- = scripted Unity walkthrough: never participant data
    simulated = all(s["session_id"].startswith(("SIM_", "FIX_", "AUTO-")) for s in sessions)
    args.out.mkdir(parents=True, exist_ok=True)

    cols = ["session_id", "condition", "end_reason", "completed", "duration_alarm_s", "route_errors",
            "wrong_branch_entries", "blocked_attempts", "first_decision", "map_opens_evac",
            "map_open_time_evac_s", "stay_low_toggles_evac", "time_low_evac_s", "door_closed_behind",
            "route_error_consistent", "excluded"]
    with open(args.out / "sessions.csv", "w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, fieldnames=cols, extrasaction="ignore", lineterminator="\n")
        w.writeheader()
        for s in sessions:
            w.writerow({**s, "excluded": excluded.get(s["session_id"], "")})

    analysed = [s for s in sessions if s["session_id"] not in excluded and s["end_reason"] != "incomplete_log"]
    groups = {c: [s for s in analysed if s["condition"] == c] for c in ("map", "nomap")}
    rng = np.random.default_rng(args.seed)
    err = {c: [s["route_errors"] for s in g] for c, g in groups.items()}
    diff = (np.mean(err["map"]) - np.mean(err["nomap"])) if err["map"] and err["nomap"] else float("nan")
    ci = bootstrap_diff(err["map"], err["nomap"], rng)
    delta = cliffs_delta(err["map"], err["nomap"])
    p = permutation_p(err["map"], err["nomap"], rng)

    lines = ["# Study analysis summary", ""]
    if simulated:
        lines += ["> **SIMULATED / SCRIPTED DATA - software verification only. Not participant results.**", ""]
    lines += [f"- Session files read: {len(sessions)}; excluded: {len(excluded)}; analysed: {len(analysed)}",
              f"- Inconsistent logs (recomputed vs logged route errors): "
              f"{sum(not s['route_error_consistent'] for s in sessions)}", ""]
    if excluded:
        lines += ["| excluded session | reason |", "| --- | --- |"] + [f"| {k} | {v} |" for k, v in excluded.items()] + [""]
    lines += ["| | Map allowed | No map |", "| --- | --- | --- |"]

    def row(label, fn):
        lines.append(f"| {label} | {fn(groups['map'])} | {fn(groups['nomap'])} |")

    row("n (analysed)", lambda g: len(g))
    row("Route errors, raw values", lambda g: ", ".join(str(s["route_errors"]) for s in sorted(g, key=lambda s: s["route_errors"])) or "-")
    row("Route errors, mean (SD)", lambda g: f"{np.mean([s['route_errors'] for s in g]):.2f} ({np.std([s['route_errors'] for s in g], ddof=1):.2f})" if len(g) > 1 else "-")
    row("Route errors, median", lambda g: f"{np.median([s['route_errors'] for s in g]):.1f}" if g else "-")
    row("Arrived / n", lambda g: f"{sum(s['completed'] for s in g)} / {len(g)}")
    row("Timeout", lambda g: sum(s["end_reason"] == "timeout" for s in g))
    row("Quit", lambda g: sum(s["end_reason"] == "quit" for s in g))
    row("Time to assembly point, completers only (median s)",
        lambda g: f"{np.median([s['duration_alarm_s'] for s in g if s['completed']]):.1f}" if any(s["completed"] for s in g) else "-")
    row("First choice at J1 (hallway) = fire side", lambda g: f"{sum(s['first_decision'] == 'front' for s in g)} / {len(g)}")
    j2 = (layout.get("decision_nodes") or [None, None])[1:2]

    def first_at(sess, node):
        return next((d[2] for d in sess["decisions"] if d[0] == node), "")

    if j2:
        row("First choice at J2 (kitchen doors) = mudroom (correct)",
            lambda g: f"{sum(first_at(s, j2[0]) == 'back' for s in g)} / {sum(bool(first_at(s, j2[0])) for s in g)} reaching J2")
    row("Opened map at least once", lambda g: f"{sum(s['map_opens_evac'] > 0 for s in g)} / {len(g)}")
    # covariates (v4 runtime events, never scored): STAY LOW toggles cost dwell time
    row("Used STAY LOW during evacuation (covariate)", lambda g: f"{sum(s.get('stay_low_toggles_evac', 0) > 0 for s in g)} / {len(g)}")
    row("Mean time low (s, covariate)", lambda g: f"{(sum(s.get('time_low_evac_s', 0.0) for s in g) / len(g)) if g else 0:.1f}")
    lines += ["",
              f"- Primary outcome, mean difference (map - no map): **{diff:.2f}** route errors, "
              f"bootstrap 95% CI [{ci[0]:.2f}, {ci[1]:.2f}]",
              f"- Cliff's delta (map vs no map): {delta:.2f} (negative = fewer errors with map)",
              f"- Permutation test on the mean difference, two-sided: p = {p:.3f}",
              "- Completion rate denominators are all analysed sessions in the group; timeouts and quits are listed separately.",
              "- Time is reported for completers only and must be read together with the completion rate.",
              ""]
    (args.out / "summary.md").write_text("\n".join(lines), encoding="utf-8")

    stamp = "SIMULATED / SCRIPTED DATA - software test, not results" if simulated else ""

    # --- Figure 1: route errors per participant (primary outcome)
    fig, ax = plt.subplots(figsize=(4.6, 3.6), dpi=200)
    fig.patch.set_facecolor(SURFACE)
    style(ax)
    for i, c in enumerate(("map", "nomap")):
        vals = np.array(err[c], float)
        if len(vals) == 0:
            continue
        jitter = (rng.random(len(vals)) - 0.5) * 0.36
        ax.scatter(np.full(len(vals), i) + jitter, vals, s=36, color=COND_COLOR[c],
                   edgecolor=SURFACE, linewidth=1.2, zorder=3)
        med = np.median(vals)
        ax.plot([i - 0.25, i + 0.25], [med, med], color=TEXT, lw=2, zorder=4)
        ax.text(i + 0.28, med, f"median {med:g}", va="center", fontsize=7, color=TEXT2)
    ax.set_xticks([0, 1])
    ax.set_xticklabels([f"{COND_LABEL[c]}\n(n={len(err[c])})" for c in ("map", "nomap")], fontsize=8, color=TEXT)
    ax.set_ylabel("Route errors per participant", fontsize=8, color=TEXT2)
    ax.set_xlim(-0.6, 1.8)
    ax.set_title("Route errors by condition", fontsize=9, color=TEXT, loc="left")
    if stamp:
        fig.text(0.99, 0.985, stamp, ha="right", va="top", fontsize=6.5, color="#d03b3b")
    fig.tight_layout()
    fig.savefig(args.out / "fig_route_errors.png", facecolor=SURFACE)
    plt.close(fig)

    # --- Figure 2: outcomes with denominators
    fig, ax = plt.subplots(figsize=(4.6, 3.4), dpi=200)
    fig.patch.set_facecolor(SURFACE)
    style(ax)
    outcomes = ("arrived", "timeout", "quit")
    width = 0.24
    for k, o in enumerate(outcomes):
        vals = [sum(s["end_reason"] == o for s in groups[c]) for c in ("map", "nomap")]
        xs = np.arange(2) + (k - 1) * (width + 0.02)
        ax.bar(xs, vals, width=width, color=OUTCOME_COLOR[o], label=o, zorder=3)
        for x, v in zip(xs, vals):
            ax.text(x, v + 0.1, str(v), ha="center", va="bottom", fontsize=7, color=TEXT)
    ax.set_xticks(np.arange(2))
    ax.set_xticklabels([f"{COND_LABEL[c]}\n(n={len(groups[c])})" for c in ("map", "nomap")], fontsize=8, color=TEXT)
    ax.set_ylabel("Sessions", fontsize=8, color=TEXT2)
    ax.legend(frameon=False, fontsize=7, ncol=3, loc="upper center", bbox_to_anchor=(0.5, -0.18))
    ax.set_title("How each session ended", fontsize=9, color=TEXT, loc="left")
    if stamp:
        fig.text(0.99, 0.985, stamp, ha="right", va="top", fontsize=6.5, color="#d03b3b")
    fig.tight_layout()
    fig.savefig(args.out / "fig_outcomes.png", facecolor=SURFACE)
    plt.close(fig)

    print("\n".join(lines))
    print(json.dumps({"out": str(args.out)}, indent=2))


if __name__ == "__main__":
    main()
