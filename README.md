# MM806 Final Project — Affordable Unity-Based VR Residential Fire Evacuation Training

University of Alberta, MM806 (Fall 2026). A first-time user puts on a low-cost phone headset, hears a
smoke alarm, decides which way out of a house is passable, and reaches the assembly point outside.
Every attempt is logged so the route choice can be rebuilt and evaluated afterwards.

Research question: *In the same house evacuation task, does allowing a floor-plan map reduce the
number of route errors?* (between-subjects: `map` vs `nomap`).

> **Status (2026-11-22, evening):** runs in **Unity 6.6 (6000.6.0f1)**. The project compiles with 0 errors
> and 0 warnings, 12/12 EditMode tests pass, the C# core produces byte-identical logs to the Python
> reference, an automated four-round play-through in the editor passes (arrived / wrong turn then
> recovery / quit / timeout), and macOS and iOS (Xcode project) builds succeed. **Not yet done: any run on
> a phone or headset** — see "Verification status".

## Repository layout

| path | what |
| --- | --- |
| `UnityProject/Assets/MM806/Core/` | engine-free C# (`MM806.Core.asmdef`): layout model, evacuation state machine, route-error rules, CSV logger, scripted runner |
| `UnityProject/Assets/MM806/Runtime/` | Unity layer: house builder, gaze + dwell, doors, teleport markers, map, fire/smoke/alarm, HUD, desktop & stereo rig, `EvacuationGame` flow |
| `UnityProject/Assets/MM806/Editor/` | menu + batch entry points: create scene, run fixtures, scripted walkthrough, builds |
| `UnityProject/Assets/MM806/Shaders/` | three small unlit overlay shaders (UI, map, text drawn on top so walls never cut them) |
| `UnityProject/Assets/MM806/Resources/house_layout.json` | the single source of truth for the house, teleport graph, doors, fire and wrong-branch zone |
| `UnityProject/Assets/MM806/Tests/` | EditMode tests, test-report menu, shared scripted-session fixtures (`Fixtures/F*.json`) |
| `tools/` | Python reference of the core rules, fixture runner, C#/Python comparison, simulated cohort |
| `analysis/` | per-session metrics, route reconstruction (figure + narrative), group analysis |
| `tests/` | Python unit tests for the pipeline |
| `data/sim_python/`, `data/sim_unity/` | fixture logs from each implementation (software verification only) |
| `data/unity_playmode/` | logs + frame times from the automated Unity walkthrough (`AUTO-` session ids: scripted, never participant data) |
| `data/unity_tests/` | EditMode test report written by Unity |
| `docs/screenshots/` | Game-view captures from the walkthrough (report / slides material) |
| `study/` | draft facilitator script, questionnaire, consent sheet, block-randomised allocation (seed 806) |
| `data/raw_participants/` | git-ignored; anything that could identify a participant |
| `docs/` | requirement matrix, data dictionary, decisions/risks, ownership |

## Quick check without Unity (Python 3.10+, numpy, matplotlib)

```bash
python tools/run_fixtures.py                     # 5 scripted sessions -> data/sim_python, checks expectations
python analysis/reconstruct_route.py data/sim_python/FIX_F02_front_then_back_nomap.csv
python -m unittest discover -s tests -v
python tools/simulate_cohort.py --n 20           # SIMULATED null-effect cohort, pipeline test only
python analysis/analyze_study.py data/sim_python/cohort_SIMULATED --out analysis/output/pipeline_test
```

## Open and run in Unity

The repo's `UnityProject/` is a Unity 6.6 project created from the **3D (Built-In Render Pipeline)** template
(Built-in RP is deprecated from Unity 6.5 but supported through 6.7 LTS; the code also handles URP).

1. Unity Hub → **Add → Add project from disk** → `UnityProject/` → editor **6000.6.0f1**.
2. **MM806 → 1. Create Evacuation Scene** (regenerates `Assets/MM806/Scenes/Evacuation.unity` and the material assets).
3. Open `Assets/MM806/Scenes/Evacuation.unity` and press **Play** (desktop mode).
4. Checks, each writes its evidence to a file:
   - **MM806 → 2. Run Fixture Sessions (C# core)** → `data/sim_unity/`; then `python tools/compare_impl.py` (must print 0 differences)
   - **MM806 → 3. Play Scripted Walkthrough** → four automated rounds through the real runtime; logs to
     `data/unity_playmode/`, screenshots to `docs/screenshots/`, PASS/FAIL in `walkthrough_report.txt`; exits Play mode by itself
   - **MM806 → 4. Run EditMode Tests (write report)** → `data/unity_tests/editmode_results.txt`
5. Optional CC0 assets (textures, furniture). The house runs without them on primitives:
   - **MM806 → 5. Download Open Assets (CC0)** — ambientCG 1K PBR textures (floors, walls, brick, grass, asphalt, paving)
   - **MM806 → 7. Download Poly Haven Models (CC0)** — 19 furniture/props models (sofa, bed, kitchen, fire alarm, hydrant, …)
   - **MM806 → 6. Rebuild Asset Catalog** after adding or removing assets.
   Assets land in `Assets/ThirdParty/` (git-ignored, ~140 MB) with `LICENSES.md`.
6. **MM806 → 8. Record Demo Video** — a narrated two-round play-through with the *live* gaze dwell, captured to
   `docs/demo/` (frames + audio). Then `python tools/encode_demo.py docs/demo --out docs/demo/MM806_demo.mp4`.

Batch (Unity closed, from the repo root):

```bash
"/Applications/Unity/Hub/Editor/6000.6.0f1/Unity.app/Contents/MacOS/Unity" -batchmode -nographics -quit \
  -projectPath UnityProject -executeMethod MM806.EditorTools.MM806Menu.BatchSetupAndRunFixtures -logFile -
python tools/compare_impl.py
```

## Controls

| action | desktop | phone headset |
| --- | --- | --- |
| look | hold right mouse button and move; Q/E or arrows turn 30° | turn head (gyroscope) |
| recentre the view | C | **Recenter** button (top-right corner of the screen) |
| VR (two lenses) / first-person (single view) | V | **VR view / 1st person** button (bottom-right corner); in VR both buttons shrink to stay outside the lenses |
| select (move / door / button) | look at it and click or Space, or keep looking 1.5 s (a ring fills) | keep looking 1.5 s, or press the viewer button (screen tap) |
| feel a door (hot / cool) | rest the gaze on a closed door | same |
| map (map condition) | M, or look down at **MAP** (the same button closes it) | look down at **MAP** |
| stop the session | Esc, or keep looking at **EXIT** for 3 s | keep looking at **EXIT** |
| stay low (crouch under the smoke) / stand up | L, or look down at **STAY LOW** | look down at **STAY LOW** |
| facilitator panel (condition, time, volume, Study/Demo mode) | F | triple-tap the top-left corner of the screen before the phone goes into the viewer |
| choose condition (facilitator) | 1 = map, 2 = no map | A / B buttons on the facilitator panel |
| start the round (participant) | Enter, or look at **START** | look at **START** |
| time limit / volume (facilitator) | `[` `]` ±15 s, `-` `=` volume | facilitator panel buttons |
| next round | R (or **Restart**) | gaze at **Restart** |
| stereo (two circular lenses) on/off | V | starts in stereo on phones |
| lens spacing / distortion / reset (stereo only) | `,` `.` / `;` `'` / `0` | saved per device (PlayerPrefs) |
| show/hide details on end screen | S | Demo mode shows them by default |
| movement style: smooth glide / instant (facilitator) | facilitator panel | facilitator panel |
| quality High / Low (facilitator; phones start on Low) | facilitator panel | facilitator panel |
| lens spacing / distortion (facilitator) | facilitator panel −/+ buttons | facilitator panel −/+ buttons |

One round: neutral welcome panel (the participant never sees the condition) → facilitator picks A or B →
START → tutorial in the bedroom (look around, move, feel and open the practice closet, practice map in the
map condition only, STAY LOW, return, READY) → alarm after 2 s from the smoke detectors → evacuation at night with flipbook fire,
a smoke layer that sinks from the ceiling, a power cut, muffled fire sounds, hot doors → end screen (arrived / time is up / stopped) with safety reminders
(details in Demo mode) → Restart resets doors, timer, smoke, map and opens a new log file.

The house has two junctions: **J1** in the hallway (west to the kitchen is correct; south leads toward the
fire) and **J2** in the kitchen (three alike doors: mudroom → back door is correct, the living-room door is
hot with smoke behind it, the laundry is a dead end). See `docs/decisions_and_risks.md` D14–D24.

## Build for a phone

**MM806 → Build → Android APK / iOS (Xcode project) / macOS desktop** writes to `Builds/` (git-ignored).
Verified so far: macOS desktop (69 MB) and iOS Xcode project. The installed editor has macOS, iOS and Web
modules only — an Android phone needs **Android Build Support** added in Unity Hub → Installs → Manage.
For iOS, open `Builds/iOS/Unity-iPhone.xcodeproj` in Xcode, set a signing team, and run on the phone.
After the iOS build the editor's active platform is iOS; switch back in File → Build Profiles if needed.
The built-in stereo view is side-by-side without lens-distortion correction. When the target viewer is
confirmed, the Google Cardboard XR Plugin can replace `PlayerRig`'s cameras; gaze, logging and the
scene are unaffected.

## Device and version table

| item | value | source |
| --- | --- | --- |
| Unity editor | 6000.6.0f1 (Unity 6.6), Apple Silicon; modules: macOS, iOS, Web | Unity Hub on the team Mac |
| render pipeline | Built-in (3D Built-In template); URP fallbacks in code | this repo |
| input | Input System package (template default); legacy input also supported | this repo |
| test phone | _to confirm_ | team |
| headset / viewer | _to confirm_ | team |
| OS / build target | _to confirm_ | team |

## Assets and licences

The house layout, rules, code, shaders, alarm and fire sounds, and flame/smoke sprites are original
(sounds and sprites are generated in code). Optional third-party assets are all **CC0**:
textures from [ambientCG](https://ambientcg.com) and furniture/props from [Poly Haven](https://polyhaven.com),
downloaded by the editor menus above and listed one by one in `Assets/ThirdParty/LICENSES.md` and
`Assets/ThirdParty/PolyHaven/LICENSE.md`. Without them the project falls back to primitives.
(Kenney's CC0 Furniture Kit and Particle Pack were also downloaded through a browser into `~/Downloads`
but are not used: the site refuses scripted downloads and the session could not read that folder.)

## Verification status

| check | how | result (2026-11-22) |
| --- | --- | --- |
| route rules, three end states, door blocking, map permission, timeout, repeat-trigger dedupe | `tools/run_fixtures.py` (Python) and EditMode `FixtureMatchesExpectations` (C#) | pass / pass |
| C# and Python logs identical | `tools/compare_impl.py` on 5 fixtures | 0 differences |
| compile in Unity 6.6 | Console | 0 errors, 0 warnings |
| EditMode tests | `data/unity_tests/editmode_results.txt` | 12 passed, 0 failed |
| full runtime loop: briefing → tutorial → alarm → evacuation → end screen → reset, 4 rounds | `data/unity_playmode/walkthrough_report.txt` | 4/4 pass; doors closed again after every reset; one log per round |
| route choice rebuilt from a real Unity log | `analysis/reconstruct_route.py` on `data/unity_playmode/` | paths, decisions and errors match the actions taken |
| player builds | MM806 → Build | macOS app and iOS Xcode project succeeded |
| phone build on device, stereo view, gyro orientation, frame time median/P95 on the phone | target device | **pending: device not yet confirmed** |
| user study | `study/` drafts | **pending: course requirements for participant testing** |
