# Visual Benchmark — before_w50

- **Started (UTC):** 2026-12-10 03:19:11
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 2110, hero `knight`, meta `Full`, staged wave W50
- **Windows:** settle 2.0 s (natural 14.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint21\21_10\before_w50\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

Draw calls count every drawn object, including the ones merged into an instanced batch (in brackets: instanced). Submitted = calls actually sent to the GPU, merged draws excluded: compare this one for render cost, because each visible pickup or enemy adds to the first number while its batch stays one call.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | Submitted | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 251 | 4.57 / 6.06 / 15.43 | 4.56 / 6.17 | 100 / 112 | 10 / 20 | 1511 (1132) | 403 | 136 | 279 | 53 | 12933 |
| portrait | Natural W34 | 251 | 4.69 / 5.75 / 6.59 | 4.67 / 5.70 | 99 / 108 | 13 / 20 | 1089 (773) | 339 | 123 | 209 | 39 | 10213 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Natural W34 | 32.5° | 94 | 8 | 114 | 441 | 208 | 15.42× | [01_natural_w34.png](landscape_fovcfg/01_natural_w34.png) |
| portrait | Natural W34 | 39.0° | 95 | 12 | 157 | 711 | - | 22.62× | [01_natural_w34.png](portrait/01_natural_w34.png) |

