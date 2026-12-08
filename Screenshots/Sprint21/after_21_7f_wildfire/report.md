# Visual Benchmark — after_21_7f_wildfire

- **Started (UTC):** 2026-12-08 06:47:59
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint21\after_21_7f_wildfire\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

Draw calls count every drawn object, including the ones merged into an instanced batch (in brackets: instanced). Submitted = calls actually sent to the GPU, merged draws excluded: compare this one for render cost, because each visible pickup or enemy adds to the first number while its batch stays one call.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | Submitted | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Reactions Lv 20 | 234 | 4.94 / 8.12 / 14.26 | 4.99 / 7.80 | 57 / 110 | 20 / 20 | 2474 (2299) | 250 | 133 | 290 | 3 | 21542 |
| portrait | Reactions Lv 20 | 234 | 5.01 / 8.32 / 16.04 | 5.03 / 7.93 | 42 / 109 | 20 / 20 | 1942 (1764) | 233 | 134 | 175 | 10 | 22237 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Reactions Lv 20 | 32.5° | 79 | 20 | 125 | - | - | - | [04_reactions_lv20.png](landscape_fovcfg/04_reactions_lv20.png) |
| portrait | Reactions Lv 20 | 39.0° | 108 | 20 | 151 | - | - | - | [04_reactions_lv20.png](portrait/04_reactions_lv20.png) |

