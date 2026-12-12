# v4 Visual Review (read-only)

Reviewer: read-only visual sub-agent, 2026-12-12. Inputs: `docs/screenshots/before_v4/` vs `after_v4/` (12 fixed views + 13–15 late-game), `before_after_v4.png`, `docs/screenshots/final/`, `after_v4/tour_stats.txt`, `docs/perf_budget.md`, and runtime code (`Tween.cs`, `PlayerRig.cs`, `Interactables.cs`, `Hud.cs`, `Hazards.cs`, `SceneLighting.cs`, `HouseDetail.cs`, `Exterior.cs`). Desktop editor stills only; nothing was run.

## Scores (acceptance table, section 3)

| Area | Score | Evidence |
| --- | --- | --- |
| Layering (fg/mid/bg) | PARTIAL | Clear 3 layers in `after_v4/04_J2_kitchen` (door frame / kitchen / back door + yard), `07_mudroom` (frame / fence / neighbour roofs + trees), `09_assembly`. But `03_J1_hallway` is ~65 % blank wall + a flat white slab, `06_hot_door` is a door on an empty wall, `12_facilitator_panel` is panel-on-wall. Big blank wall areas remain in 3 of 12 views. |
| Material detail | PARTIAL | Big gain vs before: 4-panel doors, dark trim/frames, baseboards, crown line, switch/outlet plates, wood floor, textured plaster (`01_bedroom`, `13_late_smoke_standing`). Weak: door wood grain is over-scaled and high-contrast ("zebra ripple", `final/12a_touch_hot_door.png`); doorknobs are matte off-white like plaster, and in `12a` the knob overhangs the frame; window glass is flat opaque blue in `07_mudroom`/`08_back_outside` (no reflection/transparency read); white slab in `03_J1_hallway` (fridge side?) is untextured; green cushion in `final/10_living_room_fire.png` is a flat-colour box. |
| Lighting realism | PARTIAL | Warm interior: yes (`01`, `13`, `14`). Cool exterior: night sky + warm lit windows in `09_assembly`, but exterior reads dark-neutral, not cool-blue. Flickering fire light: code only (`Hazards.cs` L773–782 Perlin 2.3/4.1 Hz, door glow Perlin) — cannot be seen in stills. Single soft shadow: `Hazards.cs` L119 (first fire light only, Soft) and shadow of the pendant lamp visible on the hallway wall in `13`/`14`. Door-gap glow: orange light leaking at the door's side edges in `final/12a_touch_hot_door.png` and faintly in `06_hot_door`; the floor gap strip is never visible in any shot (bottom of door is cropped/covered by MAP button). Tonal range: highlights and midtones present; true shadows/darks are scarce indoors — most interiors are evenly lit mid-orange with little falloff (`13`, `14`, `15`). |
| Surroundings | PARTIAL | Present: pitched shingle roof, porch with posts and steps, house number "806", porch light, planters, walkway, fence, neighbour houses with lit windows, covered car (`09_assembly`); street with lane markings, kerb, street lamp, neighbour row (`final/08_feedback_arrived.png`); tall tree silhouette band in the sky hides the world edge (`09`, `08_feedback`). Missing or unreadable in stills: no assembly-point sign/ground ring or waving neighbour visible in any shot (only a clipped green flag corner at top-right of `08_feedback_arrived`); driveway not clearly visible; neighbour houses are untextured boxes with windows floating on the facade; trees are lumpy low-poly blobs with lit undersides (`07_mudroom`). No world edge seen. |
| Fire realism | PARTIAL | Smoke layer descending: visible as a grey sheet under the ceiling in `13` (standing, sheet crosses eye level) vs `14` (STAY LOW, below it), and `final/09a`. Flames: `05_living_fire` / `final/10` read as a smeared orange blob with embers, better than before but no flame shape or base; no dark smoke column. Power cut: `15_late_kitchen_power_cut` is taken at 58 s elapsed, but the kitchen cuts at 60 s (`SceneLighting.PowerCutDelay`), so the shot does not show it; the hallway (cut at 40 s) in `13` still looks fully lit (fire light?). Power cut is therefore unproven in stills. T3 alarm, low-pass, cough, heartbeat, siren exist in code (`Hazards.cs` L93, L51, L249–267) — audio not reviewable here. |
| Motion (code) | PARTIAL | Smooth teleport 0.25 s ease-out + tunnel vignette ring, toggle via instant mode (`PlayerRig.cs` L26, L93–96); crouch 0.3 s InOutSine to 0.9 m (L28–29, L276–278); recoil 6 cm, no rotation (L64, L271); door 0.6 s swing, hot-door 3° crack + 0.15 s hold + creak (`Interactables.cs` L22–23, L69); marker 1 Hz breathing + 10 % gaze grow (L250–251); UI 0.2 s fade + 0.95→1 scale (`Tween.cs` L62–75); toasts fade 0.15/0.25 s (`Hud.cs` L27). All on unscaled time. **But GC target is missed**: `tour_stats.txt` reports `mean_bytes=8577, zero_frames=0` over 300 frames (also noted in `perf_budget.md` L47). Acceptance requires 0 B/frame. |

## Three weakest views and cheap fixes

| View | Problem | Fix (object / parameter) |
| --- | --- | --- |
| `03_J1_hallway` | Two-thirds of frame is a blank wall edge; a featureless white slab fills the centre-right; kitchen is a small slot. No "FIRE ALARM" banner (blink-off frame). | Move the `CameraTour()` J1 pose ~0.4 m back and yaw ~10° toward the kitchen doorway so the slab is not dead-centre; give the white slab (fridge side) the procedural panel/handle treatment or a `Steel`/painted-metal material with a dark seam line; hang a picture or put the shoe cabinet on the near wall. |
| `06_hot_door` | Hot door looks identical to every cool door; floor gap strip hidden under MAP button / frame crop; above-door there is an unexplained pale translucent rectangle (x≈780–830, y≈0–120) — likely a glow/smoke quad. | Pitch the tour camera down ~10° so the threshold is in frame; raise `DoorGapStrip` `_TintColor` alpha (0.5 → 0.8) and depth (`localScale.y` 0.5 → 0.7); raise `DoorGlow` light range 1.4 → 2.0 so the floor/wall in front of the door turns orange; identify and hide the pale rectangle. |
| `05_living_fire` / `final/10_living_room_fire` | Fire is a soft orange blob filling the centre; no flame silhouette, base or dark smoke; huge yellow pendant sphere in the top-right of `final/10`; flat green box (cushion) in the foreground. | Lower `FlamesOuter` start size (0.8–1.6 → 0.5–1.1) and alpha so individual flipbook tongues read; add a dark smoke column above the fire (grey particles, alpha-blended, not additive); raise the pendant (`HouseDetail.Lamps`: `H - 0.42` → `H - 0.25`) or scale 0.42 → 0.3; give the cushion a fabric texture. |

## Broken or wrong-looking items

| Severity | Item | Evidence |
| --- | --- | --- |
| Major | Smoke-layer sheet cuts walls/doors with a hard horizontal seam (no soft edge): visible line across both doors and the wall in `15_late_kitchen_power_cut` and on the left wall in `13`. A vertical stair-stepped pink strip also floats next to the light switch in `15` (x≈710–770). | `after_v4/15`, `after_v4/13` |
| Major | Pendant ceiling lamp hangs at eye-level band and sits exactly behind the HUD timer in `13` (timer drawn inside the glass sphere); appears as a giant yellow ball in `final/10`. | `after_v4/13`, `final/10` |
| Major | GC allocation ≈ 8.6 KB every frame (target 0 B). | `after_v4/tour_stats.txt` |
| Major (perf, not visual) | Triangles far over budget: 2.39 M at `09_assembly`, 1.5 M at `03`/`06` (High tier, all cameras); SetPass 600–1600 vs 150 draw budget. Low tier stated ~3× lighter but still over at assembly. | `tour_stats.txt`, `perf_budget.md` L44 |
| Minor | Assembly point not identifiable in any still (no sign, ring or neighbour silhouette in frame); `final/08_feedback_arrived` is framed with a street-lamp pole through the centre and only a green flag corner at top-right. | `final/08_feedback_arrived` |
| Minor | Door wood texture over-scaled/high-contrast; doorknob material looks like plaster and overhangs the frame. | `final/12a` |
| Minor | Window glass reads as opaque flat blue (no reflection), clashing with the night setting. | `after_v4/07`, `08` |
| Minor | Neighbour houses are untextured boxes; trees look like inflated blobs. Acceptable at distance, weak when close (`07`). | `after_v4/07`, `final/08` |
| OK | No z-fighting, no too-dark-to-navigate views, map and facilitator panel readable (`10_map`, `12_facilitator_panel`), stereo circles render correctly (`11_stereo_J2`). Teleport markers (cyan) remain clear. |

## Blockers

None of the visual issues block the demo on their own. Treat these as **must-fix before 12/16 if time allows** (cheap):
1. Pendant lamp overlapping the HUD timer / looming in view (raise or shrink the lamp).
2. Hard smoke-layer seam through doors and walls (fade the sheet alpha toward the room edges, or shrink the sheet rect by ~0.1 m per side so it stops before the walls).
3. Re-shoot `06_hot_door` and `15_late_kitchen_power_cut` so the gap glow and the power cut are actually in evidence (shot 15 at ≥ 62 s elapsed).

Acceptance-level FAILs to report honestly (not visual blockers): 0 B/frame GC is not met (≈ 8.6 KB), and triangle/draw budgets are exceeded on High tier.
