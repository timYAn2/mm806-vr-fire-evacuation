"""Cross-check the Unity C# core against the Python reference.

Run MM806 > 2. Run Fixture Sessions in Unity (writes data/sim_unity/*.csv), then:
    python tools/run_fixtures.py
    python tools/compare_impl.py
Every fixture CSV must be byte-identical between the two implementations.
"""
from __future__ import annotations

import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def main() -> int:
    py_dir, cs_dir = ROOT / "data/sim_python", ROOT / "data/sim_unity"
    cs_files = sorted(cs_dir.glob("FIX_*.csv"))
    if not cs_files:
        print("No C# fixture output in data/sim_unity yet. Run 'MM806 > 2. Run Fixture Sessions' in Unity first.")
        return 2
    bad = 0
    for cs in cs_files:
        py = py_dir / cs.name
        if not py.exists():
            print(f"[MISSING] {cs.name} has no Python counterpart (run tools/run_fixtures.py)")
            bad += 1
            continue
        a, b = py.read_bytes(), cs.read_bytes()
        if a == b:
            print(f"[SAME] {cs.name}")
            continue
        bad += 1
        la, lb = a.decode().splitlines(), b.decode().splitlines()
        for i, (x, y) in enumerate(zip(la, lb)):
            if x != y:
                print(f"[DIFF] {cs.name} line {i + 1}\n   python: {x}\n   csharp: {y}")
                break
        else:
            print(f"[DIFF] {cs.name}: python {len(la)} lines, csharp {len(lb)} lines")
    print(f"{bad} difference(s)")
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())
