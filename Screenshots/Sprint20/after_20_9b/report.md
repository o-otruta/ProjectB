# Visual Benchmark — after_20_9b

- **Started (UTC):** 2026-12-04 12:23:41
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint20\after_20_9b\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 251 | 5.21 / 6.56 / 16.05 | 5.21 / 6.68 | 194 / 209 | 15 / 20 | 2635 (2418) | 159 | 356 | 51 | 15522 |
| landscape | Horde W34 | 239 | 5.00 / 6.93 / 15.44 | 4.96 / 6.86 | 105 / 110 | 9 / 20 | 1933 (1780) | 142 | 259 | 8 | 10452 |
| portrait | Natural W34 | 250 | 5.03 / 6.52 / 11.25 | 5.04 / 6.67 | 196 / 211 | 11 / 20 | 1561 (1396) | 130 | 202 | 47 | 9865 |
| portrait | Horde W34 | 252 | 4.28 / 5.21 / 11.95 | 4.27 / 5.15 | 98 / 110 | 8 / 20 | 1387 (1231) | 130 | 181 | 7 | 10225 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Natural W34 | 32.5° | 186 | 20 | 133 | - | - | - | [01_natural_w34.png](landscape_fovcfg/01_natural_w34.png) |
| landscape_fovcfg | Horde W34 | 32.5° | 79 | 20 | 114 | - | - | - | [02_horde_w34.png](landscape_fovcfg/02_horde_w34.png) |
| portrait | Natural W34 | 39.0° | 190 | 9 | 173 | - | - | - | [01_natural_w34.png](portrait/01_natural_w34.png) |
| portrait | Horde W34 | 39.0° | 100 | 2 | 169 | - | - | - | [02_horde_w34.png](portrait/02_horde_w34.png) |
