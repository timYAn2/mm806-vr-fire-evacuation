# Route reconstruction: FIX_F02_front_then_back_nomap

- Source log: `data/sim_python/FIX_F02_front_then_back_nomap.csv`
- Condition: **nomap**, scenario `house01_fire_living`
- Outcome: **arrived** after 25.5 s from alarm
- Path after alarm: N02 > N03 > N04 > N05 > N04 > N03 > N08 > N10 > N11 > N12 > N13 > N14
- First decision at junction: front
- Route errors (recomputed): 2 (wrong-branch entries 1, blocked attempts 1); logged ROUTE_ERROR rows: 2 -> consistent
- Map during evacuation: opened 0x, 0 s total

| t since alarm (s) | event | reconstruction |
| --- | --- | --- |
| 0.000 | ALARM_START | Alarm starts at N01 |
| 2.000 | ARRIVE_NODE | Moved N01 -> N02 (Bedroom door) |
| 3.000 | DOOR_OPEN | Opened D_BED |
| 4.500 | ARRIVE_NODE | Moved N02 -> N03 (Hallway junction) |
| 6.000 | DECISION | Decision at N03: took the front branch |
| 6.000 | ARRIVE_NODE | Moved N03 -> N04 (Hallway south) |
| 6.000 | ROUTE_ERROR | ROUTE ERROR: wrong_branch (front_route) |
| 8.000 | ARRIVE_NODE | Moved N04 -> N05 (Living room) |
| 10.000 | TELEPORT_REFUSED | Tried N05 -> N07: refused (blocked) |
| 10.000 | ROUTE_ERROR | ROUTE ERROR: blocked_attempt (N05-N07) |
| 11.000 | TELEPORT_REFUSED | Tried N05 -> N07: refused (blocked) |
| 13.000 | ARRIVE_NODE | Moved N05 -> N04 (Hallway south) |
| 15.000 | ARRIVE_NODE | Moved N04 -> N03 (Hallway junction) |
| 17.000 | DECISION | Decision at N03: took the back branch |
| 17.000 | ARRIVE_NODE | Moved N03 -> N08 (Kitchen) |
| 18.000 | DOOR_OPEN | Opened D_BACK |
| 19.500 | ARRIVE_NODE | Moved N08 -> N10 (Back step) |
| 21.000 | ARRIVE_NODE | Moved N10 -> N11 (Backyard) |
| 22.500 | ARRIVE_NODE | Moved N11 -> N12 (West side path) |
| 24.000 | ARRIVE_NODE | Moved N12 -> N13 (West side, front corner) |
| 25.500 | ARRIVE_NODE | Moved N13 -> N14 (Assembly point) |
| 25.500 | SESSION_END | Session ended: arrived |
