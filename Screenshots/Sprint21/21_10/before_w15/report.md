# Visual Benchmark — before_w15

- **Started (UTC):** 2026-12-10 01:43:57
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 2110, hero `knight`, meta `Full`, staged wave W15
- **Windows:** settle 2.0 s (natural 14.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint21\21_10\before_w15\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

Draw calls count every drawn object, including the ones merged into an instanced batch (in brackets: instanced). Submitted = calls actually sent to the GPU, merged draws excluded: compare this one for render cost, because each visible pickup or enemy adds to the first number while its batch stays one call.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | Submitted | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 251 | 4.60 / 5.74 / 13.69 | 4.57 / 5.74 | 119 / 129 | 11 / 20 | 1531 (1200) | 357 | 117 | 237 | 31 | 12567 |
| portrait | Natural W34 | 252 | 4.49 / 5.88 / 11.30 | 4.47 / 5.85 | 107 / 123 | 13 / 20 | 1271 (1029) | 268 | 122 | 204 | 32 | 12100 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Natural W34 | 32.5° | 115 | 14 | 129 | - | - | - | [01_natural_w34.png](landscape_fovcfg/01_natural_w34.png) |
| portrait | Natural W34 | 39.2° | 121 | 12 | 190 | - | - | - | [01_natural_w34.png](portrait/01_natural_w34.png) |

