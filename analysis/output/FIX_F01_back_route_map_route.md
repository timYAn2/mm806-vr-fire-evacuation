# Route reconstruction: FIX_F01_back_route_map

- Source log: `data/sim_python/FIX_F01_back_route_map.csv`
- Condition: **map**, scenario `house01_fire_living`
- Outcome: **arrived** after 21.0 s from alarm
- Path after alarm: N02 > N03 > N08 > N10 > N11 > N12 > N13 > N14
- First decision at junction: back
- Route errors (recomputed): 0 (wrong-branch entries 0, blocked attempts 0); logged ROUTE_ERROR rows: 0 -> consistent
- Map during evacuation: opened 1x, 4.0 s total

| t since alarm (s) | event | reconstruction |
| --- | --- | --- |
| 0.000 | ALARM_START | Alarm starts at N01 |
| 2.000 | ARRIVE_NODE | Moved N01 -> N02 (Bedroom door) |
| 3.500 | DOOR_OPEN | Opened D_BED |
| 5.000 | ARRIVE_NODE | Moved N02 -> N03 (Hallway junction) |
| 6.000 | MAP_OPEN | Opened map |
| 10.000 | MAP_CLOSE | Closed map after 4.000 s (user) |
| 11.500 | DECISION | Decision at N03: took the back branch |
| 11.500 | ARRIVE_NODE | Moved N03 -> N08 (Kitchen) |
| 12.500 | TELEPORT_REFUSED | Tried N08 -> N10: refused (door_closed) |
| 13.500 | DOOR_OPEN | Opened D_BACK |
| 15.000 | ARRIVE_NODE | Moved N08 -> N10 (Back step) |
| 16.500 | ARRIVE_NODE | Moved N10 -> N11 (Backyard) |
| 18.000 | ARRIVE_NODE | Moved N11 -> N12 (West side path) |
| 19.500 | ARRIVE_NODE | Moved N12 -> N13 (West side, front corner) |
| 21.000 | ARRIVE_NODE | Moved N13 -> N14 (Assembly point) |
| 21.000 | SESSION_END | Session ended: arrived |
