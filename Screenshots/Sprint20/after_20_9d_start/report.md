# Visual Benchmark — after_20_9d_start

- **Started (UTC):** 2026-12-04 13:49:16
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W1
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint20\after_20_9d_start\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 240 | 3.40 / 4.31 / 7.05 | 3.38 / 4.29 | 10 / 16 | 4 / 12 | 555 (429) | 123 | 105 | 11 | 9812 |
| portrait | Natural W34 | 239 | 3.38 / 4.08 / 7.41 | 3.36 / 4.13 | 13 / 17 | 2 / 6 | 409 (298) | 112 | 82 | 9 | 10033 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Natural W34 | 32.5° | 8 | 2 | 167 | - | - | - | [01_natural_w34.png](landscape_fovcfg/01_natural_w34.png) |
| portrait | Natural W34 | 39.0° | 17 | 0 | 194 | - | - | - | [01_natural_w34.png](portrait/01_natural_w34.png) |

