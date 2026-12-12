# Performance budget (v4 polish)

Target: iPhone 12-class phone, two-eye stereo, 60 fps (16.7 ms). Budget per eye: ≤ 150 draw calls, ≤ 250k triangles, 1 real-time shadow light, textures ≤ 2K (ASTC 6×6 on iOS), ≤ 400 particles, no full-screen post pass in stereo.

**All measured numbers in this file are desktop-only (MacBook, editor play mode). Nothing has been measured on a phone yet; that is a team device check.**

## What each v4 effect adds

| added | estimated cost | switch (Low tier = facilitator panel "Quality: Low") |
| --- | --- | --- |
| 2K ambientCG textures + roughness (gloss) + AO maps | texture memory ~4 maps × 15 sets; iOS ASTC 6×6 ≈ 1.8 MB per 2K map with mips | none (import setting; drop `maxTextureSize` to 1024 if memory is tight) |
| Poly Haven models (23 new, 1K textures) | triangles: see measured table; frustum culling keeps per-view counts lower | none (each model falls back to primitives when not imported) |
| Static batching of the house (`StaticBatchingUtility.Combine`) + per-colour shared materials | lowers draw calls; extra mesh memory for combined buffers | always on |
| Contact-shadow quads (fake AO) | 1 shared transparent material, small overdraw at floor level | always on |
| Night HDRI skybox + skybox ambient | 1 cubemap (1K); skybox draw per eye | none |
| Reflection probe (rendered once at load) | 6 × 128² renders at load only | none |
| Room lights (1 per room, no shadows) | forward pixel lights: `pixelLightCount` 3 (High) / 1 (Low) | Low tier |
| Fire light soft shadow (the only real-time shadow) | point-light shadow = 6 shadow-map renders per frame of the living-room casters | Low tier disables shadows |
| Glow sprites (lamps, street lamps, fire, door gap) | additive quads, small overdraw | fire glow off in Low |
| Flipbook fire (Unity Labs 16×4) + smoke (8×8) | ~74 flame + 30 ember + 24 column + ≤ 12 cards + 22 door particles ≈ 160 particles | none (procedural sprites when not imported) |
| Smoke layers (1–2 room-size sheets per room) | 7–14 transparent quads; large overdraw when standing under them | second sheet off in Low |
| Occlusion low-pass (raycast every 0.15 s per fire sound) | 3 raycasts / 0.15 s, 3 `AudioLowPassFilter` | none |
| Body sounds, heartbeat, glass/thud one-shots, siren | procedural clips generated at load (~1 MB PCM total) | none |
| Mono colour grade pass (desktop only) | one full-screen blit in mono view; stereo grade is inside the existing lens pass | Low tier → direct rendering, `_Grade = 0` |
| Tunnel / edge vignette rings, door sounds | 3 overlay draws only while visible; one AudioSource per door | `Move: instant` disables the tunnel |

## Measured (desktop)

Source: `docs/screenshots/after_v4/tour_stats.txt` (High tier) and two extra camera-tour runs (Low tier: `-lowQuality`; static batching off: `-noBatch`). Counters come from `ProfilerRecorder` (Render category) for the frame of each screenshot. They add up **all cameras** in that frame: in mono the main camera plus the point-light shadow renders; in stereo both eye cameras. `Draw Calls Count` / `Batches Count` read 0 in editor play mode on this Unity version, so SetPass calls stand in for draw cost. Phones run on the Low tier by default (`Application.isMobilePlatform`).

| view | High: SetPass | High: triangles | Low: SetPass | Low: triangles |
| --- | ---: | ---: | ---: | ---: |
| 03 J1 hallway | 978 | 750 k | 510 | 290 k |
| 04 J2 kitchen | 695 | 407 k | 366 | 179 k |
| 05 living room fire | 621 | 397 k | 339 | 159 k |
| 06 hot door | 866 | 741 k | 459 | 297 k |
| 07 mudroom | 501 | 103 k | 267 | 53 k |
| 08 back door outside | 877 | 712 k | 461 | 264 k |
| 09 assembly point | 1300 | 1.46 M | 645 | 500 k |
| 11 stereo J2 (both eyes) | 1298 | 622 k | 684 | 283 k (≈ 141 k per eye) |
| 13 late smoke (standing) | 671 | 437 k | 369 | 183 k |

(After the review fixes: indoor far clip 18 m, Low tier eyes at 75 % resolution. The first High-tier run before the far clip had up to 1.56 M triangles indoors and 2.39 M at the assembly point.)

- **High tier is over the phone budget** (the fire light's point shadow re-renders the casters 6 times, plus 3 pixel lights and models up to 40k triangles). It is meant for desktop demos and the recorded video.
- **Low tier** (no shadows, 1 pixel light, eyes at 75 % resolution, models over 12k triangles replaced by primitives: hydrant, plant, boots, drawer cabinet, air-con, kettle, trash can, car) is about 3× lighter. Indoor stereo views sit near the triangle budget per eye; the assembly view (500 k mono) is over it. SetPass counts are still far above 150; on a phone this is the first thing to watch.
- Static batching off vs on (`-noBatch`) gave the same SetPass counts within 1 %: 101 of 179 static renderers are imported meshes that are not readable, so they are not batched. Making them readable (or merging the procedural detail more) is the next optimisation.
- Frame time, desktop editor, walkthrough rounds (`analysis/output/perf_compare_v4_desktop.csv`, v3 → v4): median 1.2–1.6 → 2.1–2.9 ms, P95 2.2–6.7 → 3.1–3.6 ms, worst alarm-onset frame 6.8 → 6.0 ms. Startup frames (`_startup_frames.csv`, 15 s after START): max 64 ms, only in rounds that take screenshots; 9.5 ms max in the round without screenshots.
- Managed allocation during evacuation (editor play mode, includes editor-side allocations): ≈ 8.6 KB per frame, never zero. Not verified on device.
- Particles: ≤ 130 alive in the fire room (walkthrough round 2 counts), under the 400 budget.

**Not measured:** any phone number (fps, thermal, memory). Team check on the iPhone: Low tier, stereo, 60 fps at J1, J2, the fire room and the assembly point.
