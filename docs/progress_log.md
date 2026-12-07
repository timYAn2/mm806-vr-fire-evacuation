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
