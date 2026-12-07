# Study analysis summary

> **SIMULATED / FIXTURE DATA - pipeline test only. Not participant results.**

- Session files read: 20; excluded: 0; analysed: 20
- Inconsistent logs (recomputed vs logged route errors): 0

| | Map allowed | No map |
| --- | --- | --- |
| n (analysed) | 10 | 10 |
| Route errors, raw values | 0, 0, 0, 0, 0, 1, 1, 1, 2, 3 | 0, 0, 0, 0, 1, 1, 4, 5, 7, 8 |
| Route errors, mean (SD) | 0.80 (1.03) | 2.60 (3.13) |
| Route errors, median | 0.5 | 1.0 |
| Arrived / n | 10 / 10 | 10 / 10 |
| Timeout | 0 | 0 |
| Quit | 0 | 0 |
| Time to assembly point, completers only (median s) | 36.9 | 33.0 |
| First choice at junction = fire side | 5 / 10 | 6 / 10 |
| Opened map at least once | 7 / 10 | 0 / 10 |

- Primary outcome, mean difference (map - no map): **-1.80** route errors, bootstrap 95% CI [-3.90, 0.10]
- Cliff's delta (map vs no map): -0.26 (negative = fewer errors with map)
- Permutation test on the mean difference, two-sided: p = 0.135
- Completion rate denominators are all analysed sessions in the group; timeouts and quits are listed separately.
- Time is reported for completers only and must be read together with the completion rate.
