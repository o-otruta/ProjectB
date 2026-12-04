# Visual Benchmark — after_20_9b_start

- **Started (UTC):** 2026-12-04 12:23:17
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W1
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint20\after_20_9b_start\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 240 | 3.51 / 4.90 / 8.87 | 3.49 / 4.73 | 13 / 17 | 2 / 8 | 1460 (1341) | 124 | 187 | 10 | 9724 |
| portrait | Natural W34 | 239 | 3.60 / 4.69 / 5.84 | 3.58 / 4.66 | 12 / 16 | 2 / 11 | 1153 (1035) | 118 | 160 | 9 | 9798 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Natural W34 | 32.5° | 17 | 0 | 147 | - | - | - | [01_natural_w34.png](landscape_fovcfg/01_natural_w34.png) |
| portrait | Natural W34 | 39.0° | 15 | 1 | 238 | - | - | - | [01_natural_w34.png](portrait/01_natural_w34.png) |
