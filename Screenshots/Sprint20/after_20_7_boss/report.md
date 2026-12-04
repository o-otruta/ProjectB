# Visual Benchmark — after_20_7_boss

- **Started (UTC):** 2026-12-04 10:36:46
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint20\after_20_7_boss\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 252 | 5.08 / 6.16 / 12.87 | 5.07 / 6.08 | 190 / 206 | 16 / 20 | 2770 (2539) | 162 | 361 | 59 | 10917 |
| landscape | Boss | 234 | 3.76 / 4.62 / 12.01 | 3.74 / 4.68 | 26 / 30 | 7 / 16 | 1888 (1701) | 141 | 299 | 31 | 10294 |
| portrait | Natural W34 | 251 | 4.90 / 5.61 / 6.34 | 4.86 / 5.63 | 194 / 207 | 14 / 20 | 1969 (1803) | 134 | 241 | 52 | 9869 |
| portrait | Boss | 234 | 3.63 / 4.53 / 11.83 | 3.62 / 4.44 | 26 / 30 | 6 / 9 | 1396 (1229) | 128 | 235 | 24 | 10092 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Natural W34 | 32.5° | 187 | 20 | 125 | - | - | - | [01_natural_w34.png](landscape_fovcfg/01_natural_w34.png) |
| landscape_fovcfg | Boss | 32.5° | 25 | 8 | 99 | 421 | 199 | 18.72× | [03_boss.png](landscape_fovcfg/03_boss.png) |
| portrait | Natural W34 | 39.0° | 206 | 6 | 177 | - | - | - | [01_natural_w34.png](portrait/01_natural_w34.png) |
| portrait | Boss | 39.0° | 27 | 3 | 146 | 683 | - | 22.31× | [03_boss.png](portrait/03_boss.png) |

