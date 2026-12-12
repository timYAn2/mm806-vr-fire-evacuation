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
| Room lights (1 per room, no shadows) | forward pixel lights: `pixelLightCount` 4 (High) / 2 (Low) | Low tier |
| Fire light soft shadow (the only real-time shadow) | point-light shadow = 6 shadow-map renders per frame of the living-room casters | Low tier disables shadows |
| Glow sprites (lamps, street lamps, fire, door gap) | additive quads, small overdraw | fire glow off in Low |
| Flipbook fire (Unity Labs 16×4) + smoke (8×8) | ~74 flame + 30 ember + 24 column + ≤ 12 cards + 22 door particles ≈ 160 particles | none (procedural sprites when not imported) |
| Smoke layers (1–2 room-size sheets per room) | 7–14 transparent quads; large overdraw when standing under them | second sheet off in Low |
| Occlusion low-pass (raycast every 0.15 s per fire sound) | 3 raycasts / 0.15 s, 3 `AudioLowPassFilter` | none |
| Body sounds, heartbeat, glass/thud one-shots, siren | procedural clips generated at load (~1 MB PCM total) | none |
| Mono colour grade pass (desktop only) | one full-screen blit in mono view; stereo grade is inside the existing lens pass | Low tier → direct rendering, `_Grade = 0` |
| Tunnel / edge vignette rings, door sounds | 3 overlay draws only while visible; one AudioSource per door | `Move: instant` disables the tunnel |

## Measured (desktop)

Filled in by item 10 (see below).
