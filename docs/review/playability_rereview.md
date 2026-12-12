# Playability re-review of af916af (read-only, 2026-12-11)

This second reviewer did not run Unity. The checks were `git diff e969490 af916af`, the code at af916af, and a 3D line-of-sight script. The script models wall boxes 0.15 m thick and 2.6 m high, headers from 2.05 m, open and closed door leaves, furniture colliders, and rough model footprints. Python checks: fixtures 7/7 PASS, unittest OK, `compare_impl` 0 differences. EditMode XML: 14/14.

## 1. Fix status

| Issue | Status | Evidence |
|---|---|---|
| B1 | **PARTIAL** | `EvacuationGame.cs:631-647`. N08→N05 (the hot-door branch) is fixed: the marker is at (1.49, 4.23) in the living room, and 55/75 sampled gaze rays reach it at eye heights 1.2, 1.45 and 1.6 m. However, the open D_KL leaf (x 1.5, z 4.12–4.98) cuts the disc in half, so only 11/25 disc points are visible. N05→N08 57/75, N08→N15 67/75, N15→N08 66/75, N08→N09 50/75, N09→N10 75/75. **N09→N08 is 0/75**: the open D_MUD leaf (x 1.5, z 7.42–8.28) lies between N09 (1.25, 8.3) and the whole opening (this already happened before the fix). The blocked D_FRONT path (`:615-627`) is unchanged and its marker stays inside the living room. Teleport still goes to the real node (`:545`). Edges whose target is within 1.1 m of the door centre (D_BED both ways, N10→N09) keep their home marker, and those are clear. |
| B2 | **PARTIAL – needs device check** | `StereoCompositor.cs:295-302`. The maths is right: the centre distance is `sep × screen width` (`cx = sep·aspect`, `:217`). Examples: 6.1" (2532 px @ 460 dpi) gives 0.45; Max gives 0.41 (the radius then shrinks to cx, so the circles touch at the centre line); SE and mini are clamped to 0.5. `max(w,h)` is correct because the app is locked to landscape (`ProjectSettings` portrait=0). `resolutionScalingMode: 0`, so Screen.width is native. iOS Screen.dpi comes from Unity's device table and may be wrong for models newer than the engine. ResetLens uses it (`:304-306`). Saved PlayerPrefs still override it (`:327`). There are still no on-device adjustment buttons; the keys work only on a keyboard (`PlayerRig.cs:204-221`). |
| M1 | **FIXED (with caveat)** | `EvacuationGame.cs:162-163` sets `dwellSeconds = max(3, 2×1.5) = 3` on hot doors, and `Gaze.cs:166` honours it. A tap or headset-button confirm (`Gaze.cs:173-174`) still opens the door instantly, in the same frame as the "HOT" toast. This is acceptable for a dwell-only study protocol, but the "feel first" safeguard does not apply to button users. |
| M2 | **PARTIAL (mitigated)** | `HouseBuilder.cs:211-216`. The coats and boots are on the kitchen side, clear of the counter (counter z ≤ 7.2, coats z 7.25–7.35) and clear of the D_MUD leaf. In `04c_J2_kitchen_doors.png` only one flat blue box shows at the left edge; it does not read as a coat, and the boots and red coat are out of frame. `CoatHookRail` (z 7.335–7.385) lies entirely inside the wall (kitchen face at z 7.325), so it is invisible. |
| M3 | **NOT FIXED** | Frames are still logged only in Evacuation (`EvacuationGame.cs:709`). The new round-4 log `AUTO-S20261211-231747-A98B_frames.csv` again has a **357 ms** frame at N04 (t=7.0 s), which contradicts "could not be reproduced". Rounds 1 and 2 have repeated 45–61 ms frames. |
| M4 | **FIXED for the active backend (lock not done)** | `InputAdapter.cs:41,68-69,107-110`. The corner test (x < 18 % W, y > 82 % H, bottom-left origin) correctly means the top-left corner. Triple-tap still works (`EvacuationGame.cs:671-676`), but the panel is still not locked after selection. `activeInputHandler: 1` (Input System only). In the unused legacy path, `GetMouseButtonDown(0)` would still fire for corner taps through touch-to-mouse simulation. |

## 2. Re-scored requests

| Request | Score | Evidence |
|---|---|---|
| (1) Asset look | PARTIAL | `04c` shows plain flat doors and a texture-only wall. Earlier minors (header patches, olive smoke) are untouched. |
| (2) UI design | PARTIAL | `14_feedback_timeout.png`: the title still overflows the panel and the body text is clipped ("exit awa…"). |
| (3) Stutter on entering | PARTIAL | The condition-select moment is not recorded. A 357 ms stall at N04 is reproducible in the editor. Phone not measured. |
| (4) Game logic | PARTIAL→mostly PASS | The hot-door branch can now be entered by gaze. N09→N08 cannot be backtracked. The J2 cue is weak. |
| (5) Cat-eye mode | PARTIAL – needs device check | The lens spacing is now physical, but fusion and Screen.dpi on the team iPhone are untested, and lenses cannot be tuned on the device. |

**Rubric (`docs/final_push_prompt.md`):**

| Item | Verdict | Evidence |
|---|---|---|
| Stutter | FAIL (desktop) / needs device check | Selection is not logged. Alarm onset is fine, but a 357 ms frame appears later. |
| Cat-eye | PARTIAL / needs device check | Screenshots are symmetric with black outside the circles. Fusion is unverified. |
| UI | PARTIAL | No condition text in participant views. The timeout text overflows. |
| Visuals | PARTIAL | There is still no same-camera before/after pair. |
| Game logic | PARTIAL | J1/J2, fixtures, C#=Python and walkthrough 4/4 all pass. There is still no J1-south screenshot, and the walkthrough calls `onActivate` directly (`ScriptedWalkthrough.cs:91`), not through gaze. |
| Instructor items | PARTIAL | Alarm source, trace and SIMULATED overlay are present. There is no near/far fog screenshot pair. |

## 3. New or remaining issues

**MAJOR**

- **N1 – The kitchen cannot be reached from the mudroom.** With D_MUD open (swing −1, `house_layout.json` D_MUD), the leaf covers every line from N09 to the opening, and 0/75 gaze rays reach the N08 marker. A participant who enters the mudroom and wants to backtrack is stuck. This does not affect the correct route.
  - Fix: set D_MUD `swing: 1` (it opens into the kitchen, and the leaf at x 1.5, z 6.5–7.4 misses the coats), or move N09 to x ≈ 1.9.
  - Then re-run the line-of-sight script.
- **N2 – The perf claim does not match the data.** `docs/review/playability_review.md` says the stalls "could not be reproduced", but A98B shows 357 ms at N04.
  - Fix: correct the doc.
  - Log frames from `BeginSession` and from the Briefing state.
  - Profile the N04 moment, which is likely the first render of the fire or the D_KL wisps when the camera first faces the living room.

**MINOR**

- **N3 – The open D_KL leaf half-hides the N05 marker.** Gazing at the leaf for 3 s closes the hot door again. Fix: offset `pos` by 0.35 m away from the hinge (toward the latch side) when the target door is open (`EvacuationGame.cs:643`).
- **N4 – The N08→N15 marker box overlaps the Dryer collider.** The N15 node (3.8, 8.3) is itself inside the dryer footprint (x 3.64–4.26, z 8.24–8.86), so the participant teleports into the appliance. Fix: move N15 to (3.6, 7.95) or move the dryer west.
- **N5 – `CoatHookRail` is buried in the wall.** Fix: use z 7.30 (`HouseBuilder.cs:212`). Make the coats taller and wider, and put the boots in camera view at J2.
- **N6 – Tap confirm bypasses the hot-door dwell.** Fix: in `Gaze.cs:173`, ignore `clicked` for hot closed doors until `dwell ≥ 1 s`.
- **N7 – Lens spacing cannot be adjusted on the phone.** Fix: add separation ± and reset buttons to the facilitator panel.
- **N8 – Earlier minors were not addressed.** The timeout title overflow, tutorial map overlap and stale toasts remain.

## Fixes applied after the re-review (2026-12-11)

| Issue | Status | Evidence |
| --- | --- | --- |
| N1 mudroom → kitchen unreachable | FIXED | `D_MUD` swing +1 (opens into the kitchen); `tools/sightline_check.py`: N09→N08 marker 25/25 visible |
| N3 open D_KL leaf hides the living-room marker | FIXED | Opening moved to x 2.0–2.9; N08→N05 25/25, N05→N08 25/25 |
| N4 laundry node inside the dryer | FIXED | N15 moved to (3.15, 8.1); no furniture overlap reported |
| N5 coat rail buried in the wall | FIXED | Rail at z 7.28, coats with shoulders, boots and a doormat (`04c_J2_kitchen_doors.png`) |
| N6 tap bypasses the hot-door dwell | FIXED | `OnDoorGaze` ignores the open command on a hot door until it has been felt for ≥ 1 s |
| M3 entering-moment frames not logged | MEASURED (desktop) | `<session>_startup_frames.csv`: START frame 2.9–13.1 ms. Frames over 50 ms appear only in rounds 1–2, which take screenshots; rounds 3–4 (no screenshots) peak at 42 ms and 9 ms. Phone not measured. |
| Timeout page overflow | FIXED | `14_feedback_timeout.png` |
| B2 lens buttons on the phone | OPEN | Item 9 of `docs/final_polish_prompt_v4.md` |
