# Visual Benchmark — iter_20_2_c

- **Started (UTC):** 2026-12-04 09:54:13
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint20\iter_20_2_c\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 252 | 5.09 / 6.24 / 17.34 | 5.03 / 6.48 | 191 / 206 | 16 / 20 | 2620 (2442) | 159 | 383 | 42 | 11034 |
| landscape | Boss | 230 | 3.76 / 4.47 / 5.12 | 3.74 / 4.61 | 26 / 30 | 7 / 14 | 2194 (2004) | 150 | 323 | 29 | 9843 |
| landscape | Synergies Lv 20 | 231 | 5.13 / 8.07 / 14.43 | 5.12 / 8.13 | 73 / 110 | 20 / 20 | 4651 (4355) | 162 | 547 | 3 | 17890 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Natural W34 | 32.5° | 191 | 20 | 133 | - | - | - | [01_natural_w34.png](landscape_fovcfg/01_natural_w34.png) |
| landscape_light_day | Natural W34 | 32.5° | 190 | 20 | 133 | - | - | - | [01_natural_w34.png](landscape_light_day/01_natural_w34.png) |
| landscape_light_dusk | Natural W34 | 32.5° | 190 | 20 | 132 | - | - | - | [01_natural_w34.png](landscape_light_dusk/01_natural_w34.png) |
| landscape_fovcfg | Boss | 32.5° | 29 | 2 | 132 | 525 | 248 | 16.77× | [03_boss.png](landscape_fovcfg/03_boss.png) |
| landscape_light_day | Boss | 32.5° | 29 | 2 | 121 | 524 | 248 | 21.18× | [03_boss.png](landscape_light_day/03_boss.png) |
| landscape_light_dusk | Boss | 32.5° | 29 | 2 | 114 | 524 | 248 | 24.43× | [03_boss.png](landscape_light_dusk/03_boss.png) |
| landscape_fovcfg | Synergies Lv 20 | 32.5° | 71 | 20 | 127 | - | - | - | [04_synergy_lv20.png](landscape_fovcfg/04_synergy_lv20.png) |
| landscape_light_day | Synergies Lv 20 | 32.5° | 71 | 20 | 109 | - | - | - | [04_synergy_lv20.png](landscape_light_day/04_synergy_lv20.png) |
| landscape_light_dusk | Synergies Lv 20 | 32.5° | 69 | 20 | 126 | - | - | - | [04_synergy_lv20.png](landscape_light_dusk/04_synergy_lv20.png) |

