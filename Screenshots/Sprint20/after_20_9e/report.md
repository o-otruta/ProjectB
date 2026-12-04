# Visual Benchmark — after_20_9e

- **Started (UTC):** 2026-12-04 15:21:22
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint20\after_20_9e\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 262 | 5.39 / 7.63 / 19.15 | 5.38 / 8.00 | 197 / 215 | 12 / 20 | 1667 (1473) | 145 | 279 | 47 | 16294 |
| landscape | Horde W34 | 239 | 4.71 / 5.69 / 7.47 | 4.66 / 5.68 | 104 / 110 | 9 / 20 | 1411 (1235) | 147 | 280 | 11 | 10435 |
| portrait | Natural W34 | 251 | 5.22 / 6.89 / 13.26 | 5.21 / 6.89 | 194 / 208 | 14 / 20 | 1055 (874) | 128 | 153 | 54 | 10822 |
| portrait | Horde W34 | 253 | 4.58 / 5.40 / 13.12 | 4.54 / 5.57 | 97 / 110 | 13 / 20 | 1126 (942) | 139 | 206 | 5 | 10970 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Natural W34 | 32.5° | 197 | 17 | 116 | - | - | - | [01_natural_w34.png](landscape_fovcfg/01_natural_w34.png) |
| landscape_fovcfg | Horde W34 | 32.5° | 97 | 18 | 136 | - | - | - | [02_horde_w34.png](landscape_fovcfg/02_horde_w34.png) |
| portrait | Natural W34 | 39.0° | 203 | 12 | 194 | - | - | - | [01_natural_w34.png](portrait/01_natural_w34.png) |
| portrait | Horde W34 | 39.0° | 110 | 20 | 182 | - | - | - | [02_horde_w34.png](portrait/02_horde_w34.png) |

