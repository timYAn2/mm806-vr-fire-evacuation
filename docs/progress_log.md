# Progress log (regular check-ins)

## 2026-11-22 — milestone 0: first evacuation loop (Claude Code, branch `claude/work`)

- **Built:** engine-free core (`MM806.Core`), Unity runtime layer, editor menu/batch entry points,
  EditMode tests, Python reference + analysis pipeline, data dictionary, requirement matrix.
- **Ran:** `tools/run_fixtures.py` (5/5 pass), `python -m unittest discover -s tests` (6/6 pass),
  `analysis/reconstruct_route.py` on all fixture logs, `analysis/analyze_study.py` on a 20-session
  simulated null-effect cohort (pipeline test only).
- **Evidence:** `data/sim_python/*.csv`, `analysis/output/*_route.png|md`, `analysis/output/pipeline_test/`.
- **Not yet run:** Unity compile / EditMode tests / Play loop / C#-vs-Python byte diff; any phone build.
- **Defects found and fixed during this milestone:** overlapping labels on the route figure when a node is
  revisited; end screen appearing before the final teleport finished (now deferred 0.6 s); tutorial steps
  that could not complete if the participant had already reached the goal.
- **Next:** team opens the project in Unity and reports Console output; confirm devices; generate the
  randomised allocation list and facilitator script.
- **Unity check attempt:** Unity Hub 3.22.3 is installed on the Mac but shows the sign-in screen, so the editor version and a compile run could not be checked from this session (Claude does not sign in on the team's behalf).

## 2026-11-22 (evening) — milestone 1: runs in Unity 6.6

- **Project:** `UnityProject/` recreated from the Unity 6.6 *3D (Built-In Render Pipeline)* template so the
  manifest and ProjectSettings match the installed editor; `Assets/MM806` copied in. The hand-written
  first version is in `_to_delete/UnityProject_src` (git-ignored).
- **Ran in Unity 6000.6.0f1:** compile (0 errors / 0 warnings); 12/12 EditMode tests
  (`data/unity_tests/editmode_results.txt`); fixture runs through the C# core, byte-identical to Python
  (`tools/compare_impl.py`: 0 differences); automated four-round walkthrough through the real runtime
  (`data/unity_playmode/walkthrough_report.txt`: 4/4 pass); macOS build (69 MB) and iOS Xcode project.
- **Defects found by running and fixed:**
  1. Translucent panels drew over their own text (equal-distance transparent sorting) → text sorting order,
     then dedicated overlay shaders.
  2. The map was cut by nearby walls when opened 1 m from a door → map, UI and text now drawn with
     `MM806/Overlay*` shaders (ZTest Always).
  3. HUD timer and FIRE ALARM banner overlapped the open map → hidden while the map is open; countdown moves to the map title.
  4. "You are here" arrow showed the previous position for one frame → updated when the map opens.
  5. Fire hard to see behind the smoke → smoke kept as a layer under the ceiling, larger flames from the
     top of the sofa; alarm strobe intensity halved.
  6. Modal "done" dialogs from the menu items could block the editor → replaced by Console messages.
  7. Automated runs used the same `S…` session ids as real sessions → automated runs now use `AUTO-S…`, and
     the analysis stamps them as scripted.
- **Observation for the design (not a bug):** in the first walkthrough the live gaze ray was still active, and
  dwelling on the bedroom door right after arriving toggled it a second time. In real use the same thing
  means a participant who keeps looking at a closed door opens it after 1.5 s without choosing to. It is
  logged as DOOR_OPEN and never counted as a route error; consider a longer door dwell if pilots show
  unintended door toggles.
- **Editor frame times** (`analysis/perf_summary.py`, desktop editor, NOT phone): median 0.9 ms, P95 1.1–5.7 ms;
  only long frames coincide with screenshot captures.
- **Study prep:** allocation list (24 rows, block size 4, seed 806), facilitator script with stop/exclusion
  rules, questionnaire and consent sheet — drafts pending the instructor's requirements.
- **Still blocked:** proposal PDF (folder access request timed out), device models, Android module, git commit.

## 2026-11-22 (late) — milestone 2: CC0 assets and a recorded demo

- **Assets:** ambientCG textures (8 sets) and 19 Poly Haven models imported through editor menus that record
  every source and licence (`Assets/ThirdParty/LICENSES.md`, `PolyHaven/LICENSE.md`). The builder uses them when
  present and falls back to primitives otherwise. Flame and smoke sprites are now procedural (tongue-shaped flame,
  fractal smoke) instead of a plain soft dot.
- **Design defect found by the live-gaze demo (fixed):** the blocked front-door route could never be *tried*
  with real gaze, because its marker sits behind the closed front door, so `blocked_attempt` errors were
  impossible for real participants (the scripted runs called the callback directly and hid this). The blocked
  target's marker is now shown on the near side of the obstacle (0.75 m in front of the door), and the demo
  logs both error types (round 1: 2 route errors).
- **Other fixes:** assembly-sign text faced away from arriving participants; multi-material models (plant,
  extinguisher, hydrant) got no textures; demo captions overlapped the end screen.
- **Ran:** scripted regression 4/4 PASS after the asset change (`data/unity_playmode/walkthrough_report.txt`);
  recorded demo `docs/demo/MM806_demo.mp4` (2:50, 1280×854, 30 fps, with the in-engine alarm and fire audio).

## 2026-12-11 — final push (prompt v3.1)

- **Scenario:** layout `house02_two_junctions`: J1 in the hallway and J2 in the kitchen, with three alike doors (mudroom → back door, a hot door into the smoky living room, a laundry dead end). Default limit is 150 s. Fixtures F01–F07 match across C# and Python (0 differences).
- **Hazards:** distance fog plus smoke cards replace the heavy particles (no prewarm). The hot doors (D_KL, D_FRONT) glow and hiss, and opening one releases smoke. The alarm now comes from 3 spatialised smoke detectors, and the strobe is local and gentle.
- **Gaze touch:** gazing at a closed door feels it and shows hot or cool; this logs `DOOR_TOUCH` (runtime only, not a route error). Hot doors need a 3 s dwell to open.
- **UI:** sharper text, a dwell ring, a re-laid-out HUD and map, and a single map button. The participant sees only a neutral START panel; the facilitator panel (F key, or a top-left triple tap) holds the condition, time, volume and Study/Demo controls.
- **Stereo:** two circular, pre-distorted lenses that are black outside. Spacing comes from the screen dpi on phones and can be adjusted with keys on desktop.
- **Smoothness:** off-screen shader warm-up at load; 60 fps target on mobile. The worst desktop alarm-onset frame was 6.8 ms (`analysis/output/perf_compare_desktop.csv`). The phone has not been measured.
- **Traces:** each session writes `<session>_trace.csv` at 5 Hz; `analysis/route_overlay.py` draws the group route figure (simulated data for now).
- **Checks:** EditMode 14/14, Python unittest 8/8, fixtures 7/7 in both C# and Python, walkthrough 4/4 PASS (`docs/screenshots/final/`). The iOS Xcode project was exported (`Builds/iOS`) and the macOS app built. An independent playability review is in `docs/review/playability_review.md`, with fixes for B1, B2 (partial), M1, M2 and M4.
- **Team only:** install Xcode and sign in with the team Apple ID, turn on iPhone Developer Mode, check lens fusion and the 60 fps target on the device, reinstall before Dec 16, get ethics approval, run the pilot, and assign the five roles.

## 2026-12-11 (night) — second review fixes and v4 prompt

- Second independent review (`docs/review/playability_rereview.md`) verified with `tools/sightline_check.py` (now in the repo). Fixed: mudroom door swing, kitchen–living opening moved, laundry node out of the dryer, coat cue visible, hot door must be felt ≥ 1 s before a tap opens it, timeout page layout, new `_startup_frames.csv`.
- Checks: EditMode 14/14, Python 8/8, fixtures 7/7 (C# and Python), compare_impl 0 differences, walkthrough 4/4, every door edge visible in both directions.
- Desktop startup frames: START frame 2.9–13.1 ms; frames over 50 ms only in rounds that take screenshots.
- Next: `docs/final_polish_prompt_v4.md` (visual and realism polish, rules frozen).

## 2026-12-12 — v4 polish (`docs/final_polish_prompt_v4.md`)

- **Look:** night scene (Poly Haven HDRI sky, moonlight, one warm lamp per room, street and porch lights); 2K ambientCG PBR materials (colour, normal, roughness, AO) for floors, walls, tiles, doors, counters, siding, roof, paving; 23 more Poly Haven models (dense ones swapped for primitives on the Low tier); trims, door casings, panelled doors, nine windows, light switches, fake contact shadows.
- **Outside:** siding and roof on the house, porch, driveway with a covered car, street with lamps, neighbour houses with lit windows, distant silhouettes, assembly sign; a waving neighbour and a siren with red/blue lights on arrival.
- **Fire:** flipbook flames and smoke (Unity Labs), the fire light casts the only real-time shadow (High tier), a smoke layer sinks from each ceiling, power cut after the alarm (20/40/60 s), muffled fire through walls, coughing, heartbeat in the last 30 s, glass/thud one-shots, a glowing gap under hot doors.
- **New behaviour (runtime events only):** STAY LOW (crouch to 0.9 m under the smoke; tutorial step) logs `STAY_LOW`; closing the door you just came through logs `DOOR_CLOSED_BEHIND`. Rules, node graph, fixtures and the core library are unchanged (`git diff pre-polish-v4` on `Core/`, `Tests/`, `evac_core.py`, `house_layout.json` is empty).
- **Motion:** 0.25 s glide with a tunnel ring (instant mode on the facilitator panel), door easing, panel pop-in, dwell ring smoothing, red edge flash on a blocked move.
- **Facilitator panel:** lens spacing and distortion buttons, movement style, Quality High/Low (phones start on Low).
- **Checks:** fixtures 7/7 C# and Python, compare_impl 0 differences, Python unittest OK, sightline check (now with the 0.9 m eye), walkthrough 4/4 PASS. Before/after grid `docs/screenshots/before_after_v4.png`; numbers in `docs/perf_budget.md` (desktop only; High tier is over the phone budget, Low is about 3× lighter).
- **Reviews:** `docs/review/v4_visual_review.md` (all six areas PARTIAL, no FAIL) and `docs/review/v4_playability_review.md` (no BLOCKER, 4 MAJOR). Fixed: heartbeat on the end screen, power cut now simultaneous outside the fire room (the old order hinted the safe branch at J1), STAY LOW toggles and time low reported as covariates, security light reach, door volume, Low-tier eyes at 75 % and far clip, lamp size, smoke-layer edges, flame size, door-gap glow (D32).
- **Final regression (after fixes):** EditMode 14/14, C# fixtures 0 failures, Python fixtures 7/7, compare_impl 0 differences, unittest OK, sightline check OK, walkthrough 4/4 PASS, iOS Xcode project and macOS app built. Tag `polish-v4-done`.
- **Still open (team / device):** phone fps on the Low tier, night readability on the phone, lens fusion; SetPass counts (~270–690 on Low) are well above the 150 budget and 101 imported meshes are not batched.

## 2026-12-13 — first iPhone install

- Built `Builds/iOS` (v4 export) with Xcode 16.4 (`~/Downloads/Xcode.app`, iPhoneOS 18.5 SDK), Release, signed with Tim's free Personal Team (automatic provisioning), bundle `ca.ualberta.mm806.fireevac`.
- Installed on Tim's iPhone 13 Pro Max (iOS 27.0). The free-profile limit is 3 apps, so Moonlit Wayfinder VR was uninstalled (Tim's choice). Tim opened the app on the phone and it runs.
- Free signing expires after 7 days: reinstall around Dec 15 before the Dec 16 demo.
- Still open: headset test (head tracking, lens fusion, gaze), 60 fps on the Low tier, night readability.
- **Phone buttons:** Recenter (top-right corner) and VR view / 1st person (bottom-right corner) on mobile. In VR they shrink until they sit outside the right lens circle (`StereoCompositor.RightLensScreenCircle`); taps on them are hit-tested in `PlayerRig` and excluded from Confirm (`InputAdapter.TouchButtons`). The facilitator panel text now follows the view mode however it is switched.
- **Checks:** C# fixtures 0 failures, walkthrough 4/4 PASS (`data/unity_playmode/walkthrough_report.txt`), iOS re-export and Xcode build OK, installed and launched on the iPhone. Button size outside the lens on the iPhone 13 Pro Max: 86 pt at its physical lens spacing (0.409), 51–86 pt across 0.38–0.70. The on-device look and feel of the buttons is still to be checked by hand.

## 2026-12-15 — narrated v4 demo video, READY panel fix

- **Demo video re-recorded on the current build** (the old one was from Nov 22): `DemoWalkthrough` rewritten for the two-junction house with live gaze. Round 1 no map (wrong branch, STAY LOW, blocked by fire, hot door at J2, back door; 2 route errors), round 2 map (map at J1, correct route, stereo view outside; 0 errors). New batch entry `MM806Menu.BatchRecordDemo`.
- **Voice-over:** `tools/narrate_demo.py` with the open Kokoro-82M model (Apache-2.0, voice `af_heart`; model files in git-ignored `_downloads/tts`). Script in `docs/demo/narration/lines.tsv` (27 lines, 139 s); the demo waits for each clip, so lines never overlap. Output `docs/demo/MM806_demo_narrated.mp4` (3:58).
- **Bug fixed:** the READY panel was placed when the "return" glide started, so the player glided past it and saw it mirrored from behind; it is now placed once the move ends.
- **Demo-script finding:** from the start node, gazing at the N02 marker can pass through the EXIT belt button (3 s dwell quits). The demo now aims over the belt; worth watching in the user test.
- **Checks:** fixtures 0 failures, walkthrough 4/4 PASS, iOS build installed on Tim's iPhone.
