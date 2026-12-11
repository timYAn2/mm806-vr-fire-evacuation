# Route reconstruction: FIX_F04_quit_map_open

- Source log: `data/sim_python/FIX_F04_quit_map_open.csv`
- Condition: **map**, scenario `house01_fire_living`
- Outcome: **quit** after 8.0 s from alarm
- Path after alarm: N02
- First decision at junction: (none)
- Route errors (recomputed): 0 (wrong-branch entries 0, blocked attempts 0); logged ROUTE_ERROR rows: 0 -> consistent
- Map during evacuation: opened 1x, 4.0 s total

| t since alarm (s) | event | reconstruction |
| --- | --- | --- |
| 0.000 | ALARM_START | Alarm starts at N01 |
| 2.000 | ARRIVE_NODE | Moved N01 -> N02 (Bedroom door) |
| 4.000 | MAP_OPEN | Opened map |
| 8.000 | MAP_CLOSE | Closed map after 4.000 s (session_end) |
| 8.000 | SESSION_END | Session ended: quit |
