"""Block-randomised between-subjects allocation (blocks of 4: two 'map', two 'nomap').

    python tools/make_allocation.py --n 24 --seed 806 > study/allocation.csv

The facilitator reads the next unused row, selects that condition on the briefing panel, and writes the
session id shown on the end screen into the PRIVATE log in data/raw_participants/ (git-ignored).
Re-running with the same seed reproduces the list; record the seed in the report.
"""
import argparse
import random
import sys

ap = argparse.ArgumentParser()
ap.add_argument("--n", type=int, default=24)
ap.add_argument("--seed", type=int, default=806)
a = ap.parse_args()
rng = random.Random(a.seed)
rows = []
while len(rows) < a.n:
    block = ["map", "map", "nomap", "nomap"]
    rng.shuffle(block)
    rows.extend(block)
w = sys.stdout
w.write("participant_code,condition,briefing_button,seed\n")
for i, c in enumerate(rows[: a.n], start=1):
    w.write(f"P{i:02d},{c},{'Condition A' if c == 'map' else 'Condition B'},{a.seed}\n")
