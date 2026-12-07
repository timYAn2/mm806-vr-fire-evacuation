# Route reconstruction: FIX_F05_door_and_adjacency_rules

- Source log: `data/sim_python/FIX_F05_door_and_adjacency_rules.csv`
- Condition: **map**, scenario `house01_fire_living`
- Outcome: **quit** after 14.0 s from alarm
- Path after alarm: N02 > N03 > N02 > N03
- First decision at junction: bedroom
- Route errors (recomputed): 0 (wrong-branch entries 0, blocked attempts 0); logged ROUTE_ERROR rows: 0 -> consistent
- Map during evacuation: opened 1x, 2.0 s total

| t since alarm (s) | event | reconstruction |
| --- | --- | --- |
| 0.000 | ALARM_START | Alarm starts at N01 |
| 1.000 | TELEPORT_REFUSED | Tried N01 -> N03: refused (not_adjacent) |
| 2.000 | ARRIVE_NODE | Moved N01 -> N02 (Bedroom door) |
| 3.000 | TELEPORT_REFUSED | Tried N02 -> N03: refused (door_closed) |
| 4.000 | DOOR_OPEN | Opened D_BED |
| 5.000 | ARRIVE_NODE | Moved N02 -> N03 (Hallway junction) |
| 6.000 | TELEPORT_REFUSED | Tried N03 -> N10: refused (not_adjacent) |
| 7.000 | DECISION | Decision at N03: took the bedroom branch |
| 7.000 | ARRIVE_NODE | Moved N03 -> N02 (Bedroom door) |
| 8.000 | DOOR_CLOSE | Closed D_BED |
| 9.000 | TELEPORT_REFUSED | Tried N02 -> N03: refused (door_closed) |
| 10.000 | DOOR_OPEN | Opened D_BED |
| 11.000 | ARRIVE_NODE | Moved N02 -> N03 (Hallway junction) |
| 12.000 | MAP_OPEN | Opened map |
| 14.000 | MAP_CLOSE | Closed map after 2.000 s (session_end) |
| 14.000 | SESSION_END | Session ended: quit |
