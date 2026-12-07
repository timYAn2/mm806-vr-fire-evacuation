# Data dictionary — session event log (v1)

One CSV file per session, written by `MM806.Core.CsvEventLogger` (Unity) or `tools/evac_core.py`
(Python reference). UTF-8, comma-separated, `\n` line endings, one header row. Every row is flushed
as soon as it happens, so a removed headset leaves a valid partial log (analysis reports it as
`incomplete_log`, never guesses the outcome).

File name: `<session_id>.csv` in `Application.persistentDataPath/MM806_sessions/`
(macOS editor: `~/Library/Application Support/<company>/<product>/MM806_sessions/`,
Android: `/sdcard/Android/data/<bundle id>/files/MM806_sessions/`).
Frame times for the same session go to `<session_id>_frames.csv` (see the end of this file).

Session ids are random (`S<UTC date-time>-<hex>`) and contain **no participant information**.
The link between a participant code and a session id, if any, is kept only in
`data/raw_participants/` (git-ignored).

## Columns

| column | type | meaning |
| --- | --- | --- |
| `session_id` | text | anonymous session id; `S…` = real session, `AUTO-S…` = automated Unity walkthrough, `FIX_*` = scripted fixture, `SIM_*` = simulated agent |
| `condition` | `map` / `nomap` | between-subjects condition; the only difference is map permission |
| `scenario_id` | text | house + fire layout (`house01_fire_living`) |
| `seq` | int | 1..n, contiguous within a file |
| `t_session_s` | seconds, 3 dp | time since `SESSION_START` |
| `t_alarm_s` | seconds, 3 dp, empty before alarm | time since `ALARM_START` |
| `phase` | `tutorial` / `evacuation` | phase in which the event happened (`SESSION_END` carries the phase it ended from) |
| `event` | text | see table below |
| `from_node` | node id | participant's node when the event happened (for moves: origin) |
| `to_node` | node id | destination / attempted destination |
| `object_id` | text | door id, zone id, blocked edge id, tutorial step, or map-close cause |
| `value` | text | event-specific value, see below |
| `route_error` | 0 / 1 | 1 only on `ROUTE_ERROR` rows; the sum over a file is the primary outcome |

## Events

| event | when | object_id | value |
| --- | --- | --- | --- |
| `SESSION_START` | facilitator chose a condition | | `time_limit_s=<s>` |
| `CONFIG` | right after start (Unity only) | `runtime` | app/Unity version, platform, device, stereo, dwell, volume |
| `TUTORIAL_STEP` | a tutorial step was completed | step id (`look_around`, `move`, `door`, `map`, `return`, `ready`) | |
| `ALARM_START` | alarm begins; participant is placed at the start node | | |
| `ARRIVE_NODE` | a teleport succeeded | | |
| `DECISION` | leaving a decision node (hallway junction) during evacuation; logged just before the `ARRIVE_NODE` | | route tag of the chosen node: `front` (fire side), `back`, `bedroom`, ... |
| `TELEPORT_REFUSED` | a teleport was not allowed | | `door_closed`, `blocked`, `not_adjacent`, `tutorial_area` |
| `ROUTE_ERROR` | see rules below | zone id or blocked edge id | `wrong_branch` / `blocked_attempt` |
| `DOOR_OPEN` / `DOOR_CLOSE` | door toggled | door id | |
| `DOOR_INTERACT_REFUSED` | door not usable from here | door id | `not_adjacent`, `tutorial_area`, `unknown_door` |
| `MAP_OPEN` | map shown | | |
| `MAP_CLOSE` | map hidden | cause: `user`, `alarm_start`, `session_end` | seconds the map was open |
| `MAP_REQUEST_DENIED` | map requested in the `nomap` condition (facilitator key) | | |
| `VOLUME_CHANGE` | alarm volume changed (Unity only) | `alarm` | new volume 0–1 |
| `SESSION_END` | session over | | `arrived`, `timeout`, `quit` |

## Pre-registered route-error rules

Defined before data collection and implemented identically in `EvacuationSession.cs` and
`evac_core.py`; `analysis/session_metrics.py` recomputes them from raw rows and flags any mismatch.

1. **wrong_branch** — during evacuation, arriving at a node of a `wrong_branch` zone
   (`front_route` = hallway south N04 + living room N05, the fire side) from a node outside that zone.
   Moving inside the zone adds nothing; leaving and re-entering counts again.
2. **blocked_attempt** — during evacuation, a teleport refused because the edge is blocked by fire
   (N05 → front door). Counted at most once per blocked edge per stay at a node; repeated attempts in the
   same stay stay visible as `TELEPORT_REFUSED` rows but are not counted again.
3. **Not route errors**: looking at, opening or closing doors; a teleport refused by a closed door;
   non-adjacent targets; anything in the tutorial.

## Outcomes derived per session (`analysis/session_metrics.py`)

| metric | definition |
| --- | --- |
| `route_errors` (primary) | wrong_branch + blocked_attempt, recomputed |
| `completed` | `SESSION_END` value is `arrived` |
| `duration_alarm_s` | `t_alarm_s` of `SESSION_END` (= time limit for timeouts) |
| `first_decision` | value of the first `DECISION` row |
| `map_opens_evac`, `map_open_time_evac_s` | `MAP_OPEN` count and summed `MAP_CLOSE` values in the evacuation phase |
| `refused_*` | counts of `TELEPORT_REFUSED` by reason |

Completion rate uses all analysed sessions in a group as the denominator; timeouts and quits are
reported separately; time is reported for completers only and always next to the completion rate.

## Frame-time file (`<session_id>_frames.csv`)

`session_id, frame, t_alarm_s, dt_ms, node, stereo, platform` — one row per rendered frame during the
evacuation phase (unscaled delta time). The end screen and Console report median and P95.
