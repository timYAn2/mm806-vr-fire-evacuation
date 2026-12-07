# Study analysis summary

> **SIMULATED / SCRIPTED DATA - software verification only. Not participant results.**

- Session files read: 4; excluded: 0; analysed: 4
- Inconsistent logs (recomputed vs logged route errors): 0

| | Map allowed | No map |
| --- | --- | --- |
| n (analysed) | 2 | 2 |
| Route errors, raw values | 0, 0 | 1, 2 |
| Route errors, mean (SD) | 0.00 (0.00) | 1.50 (0.71) |
| Route errors, median | 0.0 | 1.5 |
| Arrived / n | 1 / 2 | 1 / 2 |
| Timeout | 0 | 1 |
| Quit | 1 | 0 |
| Time to assembly point, completers only (median s) | 14.3 | 16.9 |
| First choice at junction = fire side | 0 / 2 | 2 / 2 |
| Opened map at least once | 2 / 2 | 0 / 2 |

- Primary outcome, mean difference (map - no map): **-1.50** route errors, bootstrap 95% CI [-2.00, -1.00]
- Cliff's delta (map vs no map): -1.00 (negative = fewer errors with map)
- Permutation test on the mean difference, two-sided: p = 0.338
- Completion rate denominators are all analysed sessions in the group; timeouts and quits are listed separately.
- Time is reported for completers only and must be read together with the completion rate.
