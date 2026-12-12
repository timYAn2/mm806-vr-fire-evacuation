# v4 playability and research-rules review

Reviewer: read-only sub-agent, 2026-12-12. Scope: `pre-polish-v4` → HEAD `8fa3de8` (branch `claude/work`). Some docs had uncommitted edits during the review (README, decisions, perf_budget, progress_log); they were read, not judged. I did not run Unity. Line numbers refer to HEAD.

**Verdict:** no BLOCKER. The rules, graph, fixtures and logging core are unchanged. No new cue depends on the study condition. Four MAJOR items should be fixed or decided before the study: a heartbeat/cough audio leak onto the end screen, the power-cut order acting as a route cue at J1, the time cost of STAY LOW in the primary outcome, and phone performance.

## 1. Rules unchanged: PASS

| check | result |
| --- | --- |
| `git diff pre-polish-v4 -- Core Tests tools/evac_core.py Resources/house_layout.json` | empty |
| `git diff pre-polish-v4 -- data/sim_unity data/sim_python` (tracked fixture CSVs) | empty |
| `python3 tools/compare_impl.py` (run by me, reads existing CSVs) | 7 × `[SAME]`, 0 differences |
| `data/unity_playmode/walkthrough_report.txt` | 4/4 PASS (logs `AUTO-S20261212-1031..`). Runtime events appear: R1 `STAY_LOW=2 DOOR_CLOSED_BEHIND=1` |
| `tools/` / `Editor/` changes | sightline tool: 0.9 m eye height added and furniture boxes updated. Editor: camera tour menu and importer. Nothing touches the rule engine. |

Note: the tutorial step `low` is logged through the core path (`session.TutorialStep` → `TUTORIAL_STEP`, value `low`), not `LogRuntime`. This is documented in `docs/data_dictionary.md:42` and the fixtures are unaffected. It does make the tutorial longer for both groups, so tutorial durations cannot be compared with pre-v4 pilot data.

## 2. Are the new cues identical across conditions?

**Code gating: PASS.** `Hazards.cs` and `SceneLighting.cs` never read the condition. In `EvacuationGame.cs` the condition is read only in the old places: the tutorial `map` step (l.403), the map button (l.777) and the feedback map line (l.587). Every v4 addition is unconditional: STAY LOW and the `low` step (l.402, l.779), smoke layer, power cut, door-gap glow, muffling, body sounds, siren and "Call 911" (l.582). `MapPanel.cs` only gained a slide animation; the map content is unchanged.

**Route-revealing risk (honest assessment):**

- **MAJOR: the power-cut order matches the correct branch at J1.** `SceneLighting.cs:39-47`: Living room cuts at 20 s, Hallway at 40 s, every other room (Kitchen, Mudroom, Laundry) at 60 s. From J1 (N03, inside the Hallway), between 40 s and 60 s the hallway south branch (wrong, toward the fire) is dark and the kitchen (correct) is still lit. Point lights without shadows also shine through walls, so the lit kitchen spills toward the junction. Most first passes reach J1 before 40 s. Returning participants (after a wrong turn) and slow participants get a "go toward the light" cue. Slow participants are more likely to be in the no-map group. The effect is identical in code but not in exposure, so it can shrink the map effect on J1 corrections. *Fix (pick one):* (a) cut all non-fire rooms at the same time, e.g. Hallway at 60 s too; or (b) keep the timing and log `POWER_CUT` as a runtime event (`room`, t) so the analysis can tell whether a decision came before or after the cut. Then document it in D28. J2 is fine: Mudroom and Laundry both cut at 60 s.
- **Smoke layer: no discrimination (PASS).** Delays and floors follow distance to the fire (`Hazards.cs:231-246`). I computed them: Hallway vs Kitchen (J1) is 13.7 s / 1.62 m vs 13.8 s / 1.62 m. Mudroom vs Laundry (J2) is 19.1 s / 1.70 m for both.
- **MINOR: the back-door security light leaks indoors.** `Exterior.cs:258` places a point light at (1.2, 2.2, 9.55), range 5 m, no shadows. It lights the mudroom and the kitchen floor near `D_MUD` (about 3.2 m away) more than the floor near `D_LAUNDRY` (about 4.0 m). This is a faint "light on the exit side" cue at J2 after the 60 s cut. The porch light does the same on the fire side, so the effect is partly symmetric. *Fix:* range ≤ 2.5 m, or move the light to z ≥ 10.5.
- **Muffled fire audio and the door-gap glow** point at the fire, not the exit. They strengthen the existing hot-door cue (`D_KL`) equally for both groups. Acceptable.
- **Ceiling-effect risk (no map effect left):** low to moderate. Apart from the J1 power-cut item, nothing points directly to the back door. The bigger structural risk is that the no-map group spends more time in darkness and fog. That increases the map advantage, which arguably is the construct. Report it as a scenario property.

## 3. Fairness and readability

- **STAY LOW fog × 0.4 (`Hazards.cs:805`)** applies whenever the participant crouches, whether or not a smoke layer is overhead. The standing eye height is 1.45 m (`PlayerRig.cs:15`). Non-fire layers bottom out at 1.62–1.78 m, so a standing participant is "inside the layer" (× 1.25, l.804) only in the fire room. *MINOR:* the physics justification in `data_dictionary.md:50` ("below the smoke layer") is only half true. Correct the wording or gate the × 0.4 on `layerH < standing eye + 0.1`. Fog on the correct route is low (Kitchen N08 ≈ 0.078 density), so crouching mainly helps on wrong routes. Not unfair.
- **MAJOR: STAY LOW costs time in the primary outcome.** Each toggle needs a 1.5 s dwell (`EvacuationGame.cs:23`) plus a glance down, so crouch plus stand adds about 3–4 s to time-since-alarm. The tutorial teaches it, and use may differ by group (spare capacity with a map). The analysis ignores it: `analysis/session_metrics.py` has no STAY_LOW count, and `reconstruct_route.py:37` skips the event. *Fix:* add `stay_low_toggles` and `time_low_s` to `session_metrics.py` and the group table in `analyze_study.py`, and pre-state that they are covariates.
- **Power cut readability: PASS.** Markers use `Unlit/Color` / `Sprites/Default`, and the map and UI use the overlay shaders, so all are unaffected by lights. Doors keep moon and skybox ambient light, and the hot door gains its glow.
- **Reach when crouched (eye 0.9 m):** belt and panels follow the head (`Interactables.cs:340`), and the overlay draws with `ZTest Always`. The current node's marker is inactive, so its trigger box (0.7 m tall) does not swallow the downward gaze. `sightline_check.py` at 0.9 m: all door edges stay visible. The worst case is N08→N09 at 56/75 gaze rays and 21/25 disc samples (the bench blocks 13), against 61/75 standing. *MINOR:* acceptable, but the tool only checks door edges, and the walkthrough fires `onActivate` directly (`ScriptedWalkthrough.cs:89-95`). So nothing tests a physical gaze raycast while crouched. Do one manual check on the device: crouch at N03, N08 and N09, then use STAY LOW / MAP / EXIT and a door.
- **MINOR: the belt got wider.** It went from ±0.32 m to ±0.46 m (`EvacuationGame.cs:159-168`), with STAY LOW in the centre on the default 1.5 s dwell. Looking down at near floor markers (about 36–44°) can land on the belt (at about 40°) and crouch by accident. Watch for this in the pilot. Option: a 2 s dwell for STAY LOW.
- **`DOOR_CLOSED_BEHIND` (`EvacuationGame.cs:645-658`): logic is sound.** It fires only during evacuation, only for the last door edge actually passed, only from the far side (`CurrentNode != lastPassedFrom`), then clears. It is runtime-only and never scored. *MINOR semantics:* it slows the smoke layer of the room you are *in* (`Hazards.cs:638-642`). That fits when you move away from the fire (D_MUD). It is backwards for `D_BED`: closing it from the hallway protects the bedroom, yet the hallway layer slows. This is visual only, so a comment is enough.
- **Tutorial `low` step: PASS.** The button and the L key are locked until the step (l.685, l.779). The step completes only after crouching then standing (l.691-695). The walkthrough checks the step order (`ScriptedWalkthrough.cs:131-133`). *MINOR:* the L key also works in `AlarmPending` while the button is hidden (l.684 vs l.779).

## 4. Logging: PASS

- `STAY_LOW`, `DOOR_CLOSED_BEHIND`, `CONFIG quality=/move=` and `TUTORIAL_STEP low` are documented in `docs/data_dictionary.md:41-51`.
- I copied the 8 v4 walkthrough logs to the scratchpad and ran `session_metrics.py` on each, plus `analyze_study.py` and `reconstruct_route.py`. All ran without errors. Unknown events are skipped (`EVENT_TEXT.get`, event filters), and nothing parses `CONFIG`.
- Runtime events share the `seq` counter, so seq numbers in live logs differ from pre-v4 logs. Fixtures are unaffected. This was already true of `DOOR_TOUCH`.

## 5. 60 fps risk on an iPhone 12 in stereo

The evidence is from the desktop only (`docs/perf_budget.md`, `docs/screenshots/after_v4/tour_stats.txt`). Low tier: SetPass 268–686 (stereo J2 686 for both eyes, about 343 per eye; the budget is 150 draws per eye). Triangles: J1 290 k mono, assembly 500 k mono (budget 250 k per eye).

**MAJOR (unverified, high likelihood):** draw cost is 2–4× over budget, and the J1 and assembly views are over the triangle budget even on Low. Top risks and cheap fixes:

1. **Exterior rendered while indoors.** Windows have no holes (`HouseDetail.cs:584`), so the street, neighbour houses and the distant ring are invisible from most indoor nodes but still pass frustum culling. *Fix:* disable the Exterior root while the current node's `route` is not `outside` and the back and front doors are closed. Mirror this outside: hide interior detail at N11–N14. This is probably the single largest saving (assembly 500 k, J1 290 k).
2. **Eye render targets at full resolution with 2× MSAA** (`StereoCompositor.cs:38, 320-335`): renderScale 1 gives 2 × about 1266×1170 per frame. *Fix:* renderScale 0.75 on Low (about 44 % fewer pixels).
3. **Unbatched imported meshes.** 101/179 static renderers are not readable, so `StaticBatchingUtility` skips them (perf_budget). *Fix:* enable Read/Write in the importer, or merge them per material.
4. **Far clip 120 m** (`PlayerRig.cs:119`) with silhouettes and lamp posts at ±60 m. *Fix:* 40 m on Low.
5. **The fire light is `ForcePixel`** (`Hazards.cs:122`), so on Low it adds a forward-add pass for every renderer within 6 m regardless of `pixelLightCount = 1`. *Fix:* `LightRenderMode.Auto` on Low.
6. **Room-size transparent smoke sheets** (1 per room on Low) plus smoke cards cost fill-rate, about half the screen per eye once descended. *Fix:* enable only the layers of the current and adjacent rooms.
7. **GC: about 8.6 KB per frame, never 0** (tour_stats), against the 0 B goal. It may be editor overhead. Verify with a development build and the Profiler on the device.
8. **Load-time hitches:** procedural audio generation, the reflection probe render and 2K textures (about 108 MB ASTC). These hit startup, not frame time.

**Limits of the editor counters:** `Draw Calls`/`Batches` read 0 in play mode. SetPass sums all cameras, including the 6 point-shadow faces on High. Editor overhead and editor allocations are included. The Mac (M1-class) GPU says nothing about A14 tile-based fill-rate, thermal throttling or ASTC memory. The Game-view size sets the eye-texture size, not 2532×1170. Treat every number as relative (v3 vs v4, High vs Low) only.

## 6. Photosensitivity and volume: PASS, with notes

- Power cut: two dips to 15 % at 2 Hz, then dark (`SceneLighting.cs:226-228`). It is a darkening, never a bright flash, and limited to 2 flashes.
- Detector strobe: 1 Hz, 0.25 s duty, red point light with a 2.5 m range (`Hazards.cs:784`). It is a saturated red pulse for the whole evacuation, so keep it small, as it is now.
- Siren lights: alternate at 1.5 Hz, 14 m range, at x ≥ 22 m, well away from the viewer (`Hazards.cs:861-868`).
- Fire flicker: Perlin 2.3 Hz plus a 4.1 Hz component at about ±7.5 %. It is smooth and well below the threshold for a "flash".
- Red edge flash on a blocked move: edges only, 0.6 s, once. HUD banner: 1 Hz. No full-screen flash anywhere.
- Volume: every hazard source scales with `hazards.Volume`. Door sounds use `DoorView.SfxVolume`. *MINOR:* `SfxVolume` starts at 0.5 (`Interactables.cs:20`) but is reset to `0.5 × Volume` = 0.4 only after the first volume change (`EvacuationGame.cs:715`). Initialise it from `hazards.Volume` in Awake, or simply use `AudioListener.volume` as the master.

## 7. Bugs found by reading

- **MAJOR: heartbeat (and coughs) keep playing on the end screen.** `hazards.timeRemaining` is only written during evacuation (`EvacuationGame.cs:839`), and `running` stays true until Restart. `Quieten()` (l.552 → `Hazards.cs:716-722`) and `Arrived()` (l.666) call `heart.Stop()`. The next `Hazards.Update` sees `timeRemaining < 30` and restarts the heartbeat at full level (`Hazards.cs:821-826`). On a **timeout** (remaining ≈ 0) the heartbeat at pitch 1.25 loops through the whole "Call 911" / feedback page. The same happens for arrivals or quits with < 30 s left. Coughs also continue if the participant timed out in smoke (l.814-818), as do the glass and thud one-shots. *Fix:* in `Quieten()` set `timeRemaining = -1f` and a `quiet` flag that skips the body, heart and fire one-shot blocks. Alternatively, set `hazards.timeRemaining = -1` in the `SESSION_END` handler (l.520).
- **MINOR: duplicate glow entries per session.** `Hazards.StartAlarm` calls `lighting.Track()` for the fire glow every session (`Hazards.cs:631`), so the `SceneLighting.glows` list grows by one per session (duplicate billboard updates). Track once in `Build`.
- **MINOR: the Quality toggle is only partly live.** The triangle cap (`HouseBuilder.cs:146`) and the boot/plant/hydrant model swaps happen at build time. Switching to "Low (phone fallback)" on desktop changes only lights, shadows and the colour grade. On phones, Low also replaces the `rubber_boots` model, which is the mudroom cue, with a primitive. The cue therefore differs between tiers. Lock one tier for all study sessions (CONFIG logs it), and label the button accordingly.
- **MINOR: the occlusion ray hits any non-trigger collider** (`Hazards.cs:847`, mask `~0`), including belt and panel buttons and door leaves. A belt button between the head and a low fire source adds a "wall", so a fire in plain view can sound muffled. *Fix:* use a layer mask for walls and doors.
- **Restart: PASS.** `GoBriefing` (l.306-320) resets hazards (`StopAll`: layers, siren, heart, viewerLow, fog colour, gap strips), lights (`ResetLights`), crouch and button text, neighbour waving, smoke edge, and doors (instant, silent). `BeginSession` resets `lastPassedDoor`, `tutorialWasLow` and crouch. *MINOR:* `BeginSession` does not reset the STAY LOW button text. This only matters if it is called without `GoBriefing` (automation).
- Missing catalog assets: every `Place`/`PlaceGo` result is null-checked, and `AssetCatalog.Load()`, `cat.flameSheet`, `cat.skyHdri`, `house.lamps`, `house.neighbour` and `streetLights[i]` are all guarded. No null-ref found.

## Summary

| # | severity | item | file:line |
| --- | --- | --- | --- |
| 1 | MAJOR | Heartbeat and coughs restart on the feedback/timeout screen | Hazards.cs:716-722, 821-826; EvacuationGame.cs:552, 839 |
| 2 | MAJOR | Power-cut order (hallway 40 s, kitchen 60 s) is a route cue at J1 | SceneLighting.cs:39-47 |
| 3 | MAJOR | STAY LOW dwell time enters time-since-alarm and is not in the analysis | EvacuationGame.cs:23, 682-697; analysis/session_metrics.py |
| 4 | MAJOR | Low tier still 2–4× over the draw budget; assembly and J1 over triangles | perf_budget.md; StereoCompositor.cs:38; PlayerRig.cs:119; Hazards.cs:122 |
| 5 | MINOR | Back-door security light leaks indoors (faint J2 cue) | Exterior.cs:258 |
| 6 | MINOR | STAY LOW fog × 0.4 is independent of the layer; doc wording | Hazards.cs:804-805; data_dictionary.md:50 |
| 7 | MINOR | Crouched gaze not tested physically; N08→N09 56/75 rays at 0.9 m | ScriptedWalkthrough.cs:89-95; sightline output |
| 8 | MINOR | Wider belt, STAY LOW centred: accidental crouch risk | EvacuationGame.cs:159-168 |
| 9 | MINOR | `DOOR_CLOSED_BEHIND` slows the current room even when leaving a far room | Hazards.cs:638-642 |
| 10 | MINOR | L key works in AlarmPending while the button is hidden | EvacuationGame.cs:684, 779 |
| 11 | MINOR | `SfxVolume` initial 0.5 ≠ 0.5 × Volume | Interactables.cs:20; EvacuationGame.cs:715 |
| 12 | MINOR | Fire glow re-tracked every session | Hazards.cs:631 |
| 13 | MINOR | Quality tier changes models only at build; boots cue differs by tier | HouseBuilder.cs:146 |
| 14 | MINOR | Occlusion ray counts UI and door colliders | Hazards.cs:847 |
| 15 | MINOR | `TUTORIAL_STEP low` goes through the core log; tutorial longer than pre-v4 | EvacuationGame.cs:402, 473 |
