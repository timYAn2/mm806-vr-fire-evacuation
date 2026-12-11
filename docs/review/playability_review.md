# Playability review: final push (read-only, 2026-12-11)

Reviewer did not run Unity. Evidence: `docs/screenshots/final/*`, `data/unity_playmode/AUTO-S20261211-23*`, `analysis/output/*`, code at HEAD. Python checks re-run: fixtures 7/7 PASS, unittest 8/8 OK, `compare_impl` 0 differences. EditMode XML: 14/14 passed.

## 1. Rubric

| Item | Verdict | Evidence | Reason |
|---|---|---|---|
| Stutter | PARTIAL | `analysis/output/perf_compare_desktop.csv`, `*_frames.csv` | Alarm-onset worst frame 2.2–6.8 ms (<33). The condition-select moment is never recorded because frames are only logged in Evacuation (`EvacuationGame.cs:691`). Round 4 has two unexplained 325 ms stalls at N04 with no screenshot. Phone not measured. |
| Cat-eye | PARTIAL | `stereo_01_briefing.png`, `stereo_04c_*.png`, D20 | Circles are symmetric with black outside and a consistent reticle. Cardboard trial is recorded. Fusion on the device is not verified (**needs device check**). |
| UI | PARTIAL | `01_briefing_participant.png`, `05_*.png`, `14_*.png` | No condition or device text appears in participant views, and there is one close control. The timeout title overflows the panel, and the tutorial text overlaps the practice map. |
| Visuals | PARTIAL | `10_*.png`, `11_*.png`, `09_*.png` | No whole-room pink. Smoke near the fire still has an olive/green tint. Living-room walls look smeared. Lighter header patches show above doors. No same-camera before/after pair. |
| Game logic | PARTIAL | layout JSON, F01–F07, walkthrough 4/4 | J1 and J2 exist, C# and Python agree, and DOOR_TOUCH gives route_error=0. No J1 screenshot faces south toward the fire glow (04/04a both face the kitchen). The D_KL entry is unreachable by gaze (B1). |
| Instructor items | PARTIAL | `Hazards.cs`, `_trace.csv`, `route_overlay_SIMULATED.png` | 3D alarm at the detectors, a trace file and a labelled overlay all exist. No near/far fog screenshot pair at one spot. No stay-low button. 60 FPS **needs device check**. |
| Req (1) assets/texture | PARTIAL | screenshots | Better than before, but header seams, stretched living-room walls and a flat kitchen remain. |
| Req (2) UI design | PARTIAL | as above | Dwell ring and crisp text are in. Minor layout overlaps remain. |
| Req (3) less stutter | PARTIAL | as above | Editor only. Fixes target the alarm onset only. |
| Req (4) game logic | PARTIAL | B1, M2 | Two junctions, but the hot-door branch cannot be entered. |
| Req (5) phone stereo | PARTIAL | `StereoCompositor.cs` | Works on desktop. Lens spacing is not physical and cannot be tuned on the phone (B2). |

## 2. First-time participant walk-through

- **Tutorial** is clear and short. The closet-door step teaches "look = feel, keep looking = open". The practice-map instruction still says "open" while the map is open, and it overlaps the map (`02_*.png`).
- **J1** is fair in both conditions: the hallway south is lit and smoky, and the kitchen slot between the pantry and fridge (`HouseBuilder.cs:206-207`) is narrow (about 0.5 m) but readable.
- **J2** is a 50/50 guess between D_MUD and D_LAUNDRY without the map, because the doors are identical (`04c_*.png`). The map names Mudroom/Laundry next to BACK DOOR (`05_*.png`). That is the intended manipulation, but the no-map laundry error is pure chance, and the report should say so.
- **Hot door**: touch and open share one gaze. The toast appears at about −11°, and the door opens 1.5 s later unless the participant looks away. The visual glow/wisps are not visible in `12a_touch_hot_door.png`, where the frame is an unidentifiable close-up.
- **Smoke/fog**: readable. At N05 (density 0.3) about 70% visibility at 2 m. The kitchen gets 0.078 through the wall (fog ignores walls). Not unfair.
- **HUD**: timer at about 18° up and banner at 14° are separate. Legibility in a headset **needs device check**.
- **End screen**: neutral, with safety tips and no score in Study mode. It keeps a participant-facing Restart button.

## 3. Issues

**BLOCKER**

- **B1 – The hot door leads nowhere.** `EvacuationGame.cs:607-629` puts the N05 marker at the node, (3.5, 3.2). Every gaze line from N08 through the D_KL opening (x 1.5–2.4, z 5) misses the marker box (x 3.05–3.95), so the wall at x 2.4–5 blocks the raycast. The reverse direction is also blocked. A 2D line-of-sight check over all edges flags only these two. The documented "door into smoke" `wrong_branch` (F06, D14) can therefore never occur in VR. The walkthrough misses this because it calls callbacks directly, not gaze. Fix: add a doorway node in the living room at about (1.95, 4.3) inside zone `front_route`, or generalise the "approach" placement (`:620-626`) to open-door edges. Re-run F06 and the walkthrough with a real gaze ray.
- **B2 – Lens geometry cannot be set on the phone** (**needs device check**). Separation is 0.5 × screen width (`StereoCompositor.cs:18,217`). That gives about 73 mm on a 6.1" iPhone and about 80 mm on a Max, against roughly 60–64 mm for Cardboard lenses, which risks failed fusion. The adjust keys are keyboard-only (`PlayerRig.cs:204-221`), and PlayerPrefs from the Mac do not reach the phone. Fix: compute separation from `Screen.dpi` (target 63 mm) and add separation/distortion ± buttons to the facilitator panel.

**MAJOR**

- **M1 – Hot-door "touch" fires on first glance and opening needs only 1.5 s** (`EvacuationGame.cs:163,564-572`; `Gaze.cs:174`). First-timers will open D_KL while reading the toast. Fix: give the hot door `dwellSeconds = 3`, or make the first dwell only "feel" the door.
- **M2 – J2 has no non-map cue.** The no-map laundry error is a coin flip, so it inflates the map effect. Fix: add a coat hook or boots by D_MUD (visible from N08), or declare this in the report's threats section.
- **M3 – Perf evidence is weak.** Two 325 ms stalls (`AUTO-S20261211-230838-C8C7_frames.csv`, t≈8.6/9.7 s). The condition-select moment is unmeasured. Fix: log frames from BeginSession and profile a player/iOS build.
- **M4 – Facilitator separation is not locked after selection** (`:276-296`, triple-tap reopens). Any screen touch is also Confirm (`InputAdapter.cs:39-41`), so corner taps can activate whatever is gazed. Fix: ignore Confirm for corner touches and lock the panel once START is shown.

**MINOR**

- The timeout title overflows (`:488`). Split it into two lines.
- The tutorial map text overlaps the map. Hide `hud.message` while the map is visible.
- Stale toasts: "The door is closed." stays after opening (`06_*.png`). Clear the toast on DOOR_OPEN.
- Smoke detector positions are hard-coded (`Hazards.cs:133`), not taken from the layout.
- D_FRONT glow/wisps render outside the house (`Hazards.cs:98-101`).
- Lighter header patches above doors; olive smoke at the fire.
- No J1-south and near/far fog screenshots for the rubric.
- The simulated overlay draws N08→N05 through D_KL. Add a caption saying it is schematic.

## Fixes applied after this review (2026-12-11)

| Issue | Status | Change |
| --- | --- | --- |
| B1 hot door leads nowhere | FIXED (geometry checked; needs headset check) | `EvacuationGame.RefreshInteractables`: a neighbour behind a door more than 1.1 m away has its marker drawn 0.9 m past the opening, on the line from the participant through the opening's centre, so gaze can reach it through the doorway (all door edges, both directions). |
| B2 lens spacing on phone | PARTIAL (needs device check) | `StereoCompositor.PhysicalSeparation()`: default lens spacing is now 63 mm worked out from `Screen.dpi` on mobile (clamped 0.38–0.5 of the screen width); saved values still override it. There are still no on-device adjustment buttons. |
| M1 hot door opens too easily | FIXED | Hot doors need a 3 s dwell (normal 1.5 s). A short glance only "feels" the door. |
| M2 J2 is a coin flip without a map | MITIGATED | Coats on hooks and boots sit beside the mudroom door on the kitchen side (`HouseBuilder`). Report limitation: the cue is mild and identical in both conditions. |
| M3 perf evidence | OPEN | Desktop numbers only. The two 325 ms stalls in round 4 are editor stalls and could not be reproduced. A phone profile is a team task. |
| M4 corner taps as confirms | FIXED | A touch in the facilitator corner (top-left 18 %) never counts as a confirm, for either input backend. |
