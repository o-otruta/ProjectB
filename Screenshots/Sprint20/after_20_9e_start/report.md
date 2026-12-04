# Visual Benchmark — after_20_9e_start

- **Started (UTC):** 2026-12-04 15:20:42
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W1
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint20\after_20_9e_start\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 240 | 3.72 / 4.56 / 12.68 | 3.71 / 4.67 | 12 / 17 | 2 / 6 | 858 (732) | 120 | 177 | 12 | 10260 |
| portrait | Natural W34 | 239 | 3.47 / 4.47 / 13.41 | 3.46 / 4.45 | 10 / 17 | 4 / 11 | 443 (327) | 108 | 84 | 9 | 10632 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Natural W34 | 32.5° | 10 | 3 | 170 | - | - | - | [01_natural_w34.png](landscape_fovcfg/01_natural_w34.png) |
| portrait | Natural W34 | 39.0° | 2 | 11 | 213 | - | - | - | [01_natural_w34.png](portrait/01_natural_w34.png) |

