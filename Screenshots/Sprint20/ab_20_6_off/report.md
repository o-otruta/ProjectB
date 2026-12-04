# Visual Benchmark — ab_20_6_off

- **Started (UTC):** 2026-12-04 10:52:37
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint20\ab_20_6_off\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 251 | 5.09 / 6.14 / 16.07 | 5.07 / 6.23 | 194 / 209 | 15 / 20 | 2638 (2423) | 158 | 355 | 50 | 15689 |
| landscape | Horde W34 | 239 | 4.39 / 5.41 / 11.71 | 4.38 / 5.40 | 106 / 110 | 8 / 20 | 1961 (1806) | 158 | 278 | 11 | 10420 |
| landscape | Boss | 234 | 3.85 / 4.63 / 7.39 | 3.83 / 4.75 | 25 / 30 | 8 / 20 | 2286 (2093) | 141 | 339 | 30 | 10012 |
| landscape | Synergies Lv 20 | 247 | 4.87 / 6.99 / 14.05 | 4.85 / 7.24 | 78 / 110 | 20 / 20 | 3514 (3250) | 157 | 382 | 8 | 16162 |
| landscape | Barrels | 248 | 4.48 / 6.29 / 7.68 | 4.48 / 6.39 | 45 / 70 | 20 / 20 | 3294 (3014) | 155 | 317 | 8 | 14066 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Natural W34 | 32.5° | 191 | 20 | 133 | - | - | - | [01_natural_w34.png](landscape_fovcfg/01_natural_w34.png) |
| landscape_fovcfg | Horde W34 | 32.5° | 105 | 5 | 135 | - | - | - | [02_horde_w34.png](landscape_fovcfg/02_horde_w34.png) |
| landscape_fovcfg | Boss | 32.5° | 26 | 7 | 117 | 455 | 215 | 15.42× | [03_boss.png](landscape_fovcfg/03_boss.png) |
| landscape_fovcfg | Synergies Lv 20 | 32.5° | 55 | 20 | 140 | - | - | - | [04_synergy_lv20.png](landscape_fovcfg/04_synergy_lv20.png) |
| landscape_fovcfg | Barrels | 32.5° | 44 | 20 | 135 | - | - | - | [05_barrels.png](landscape_fovcfg/05_barrels.png) |

