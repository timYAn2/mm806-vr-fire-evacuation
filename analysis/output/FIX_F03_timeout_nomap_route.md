# Route reconstruction: FIX_F03_timeout_nomap

- Source log: `data/sim_python/FIX_F03_timeout_nomap.csv`
- Condition: **nomap**, scenario `house01_fire_living`
- Outcome: **timeout** after 120.0 s from alarm
- Path after alarm: N02 > N03 > N04 > N05 > N04 > N03 > N04
- First decision at junction: front
- Route errors (recomputed): 3 (wrong-branch entries 2, blocked attempts 1); logged ROUTE_ERROR rows: 3 -> consistent
- Map during evacuation: opened 0x, 0 s total

| t since alarm (s) | event | reconstruction |
| --- | --- | --- |
| 0.000 | ALARM_START | Alarm starts at N01 |
| 2.000 | ARRIVE_NODE | Moved N01 -> N02 (Bedroom door) |
| 3.000 | DOOR_OPEN | Opened D_BED |
| 5.000 | ARRIVE_NODE | Moved N02 -> N03 (Hallway junction) |
| 7.000 | DECISION | Decision at N03: took the front branch |
| 7.000 | ARRIVE_NODE | Moved N03 -> N04 (Hallway south) |
| 7.000 | ROUTE_ERROR | ROUTE ERROR: wrong_branch (front_route) |
| 9.000 | ARRIVE_NODE | Moved N04 -> N05 (Living room) |
| 11.000 | TELEPORT_REFUSED | Tried N05 -> N07: refused (blocked) |
| 11.000 | ROUTE_ERROR | ROUTE ERROR: blocked_attempt (N05-N07) |
| 38.000 | TELEPORT_REFUSED | Tried N05 -> N07: refused (blocked) |
| 43.000 | ARRIVE_NODE | Moved N05 -> N04 (Hallway south) |
| 45.000 | ARRIVE_NODE | Moved N04 -> N03 (Hallway junction) |
| 48.000 | DECISION | Decision at N03: took the front branch |
| 48.000 | ARRIVE_NODE | Moved N03 -> N04 (Hallway south) |
| 48.000 | ROUTE_ERROR | ROUTE ERROR: wrong_branch (front_route) |
| 120.000 | SESSION_END | Session ended: timeout |
