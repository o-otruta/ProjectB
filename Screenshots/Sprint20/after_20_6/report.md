# Visual Benchmark — after_20_6

- **Started (UTC):** 2026-12-04 10:51:50
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint20\after_20_6\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 252 | 5.09 / 7.02 / 19.73 | 5.08 / 6.96 | 189 / 202 | 17 / 20 | 2709 (2494) | 160 | 332 | 57 | 10954 |
| landscape | Horde W34 | 239 | 4.54 / 5.79 / 11.99 | 4.54 / 5.84 | 101 / 110 | 14 / 20 | 2717 (2549) | 147 | 361 | 9 | 10399 |
| landscape | Boss | 234 | 3.97 / 4.65 / 5.97 | 3.91 / 4.75 | 25 / 30 | 8 / 20 | 2760 (2551) | 147 | 389 | 29 | 10133 |
| landscape | Synergies Lv 20 | 246 | 5.50 / 9.27 / 14.99 | 5.40 / 9.93 | 74 / 110 | 20 / 20 | 3820 (3519) | 165 | 448 | 10 | 23739 |
| landscape | Barrels | 245 | 4.71 / 6.71 / 14.17 | 4.66 / 6.92 | 47 / 70 | 20 / 20 | 3563 (3281) | 159 | 374 | 11 | 15289 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Natural W34 | 32.5° | 160 | 20 | 108 | - | - | - | [01_natural_w34.png](landscape_fovcfg/01_natural_w34.png) |
| landscape_fovcfg | Horde W34 | 32.5° | 90 | 20 | 135 | - | - | - | [02_horde_w34.png](landscape_fovcfg/02_horde_w34.png) |
| landscape_fovcfg | Boss | 32.5° | 30 | 1 | 106 | 406 | 192 | 17.04× | [03_boss.png](landscape_fovcfg/03_boss.png) |
| landscape_fovcfg | Synergies Lv 20 | 32.5° | 62 | 20 | 129 | - | - | - | [04_synergy_lv20.png](landscape_fovcfg/04_synergy_lv20.png) |
| landscape_fovcfg | Barrels | 32.5° | 68 | 20 | 133 | - | - | - | [05_barrels.png](landscape_fovcfg/05_barrels.png) |

