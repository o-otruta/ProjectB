# Visual Benchmark — before_20_2

- **Started (UTC):** 2026-12-04 09:44:36
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint20\before_20_2\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 240 | 5.04 / 6.26 / 13.15 | 5.01 / 6.33 | 200 / 209 | 13 / 20 | 2635 (2430) | 156 | 408 | 53 | 10555 |
| landscape | Horde W34 | 239 | 4.23 / 5.20 / 11.96 | 4.17 / 5.33 | 106 / 110 | 10 / 20 | 2243 (2075) | 153 | 325 | 10 | 10311 |
| landscape | Boss | 230 | 3.50 / 4.23 / 5.84 | 3.50 / 4.25 | 27 / 30 | 6 / 18 | 2197 (2005) | 140 | 331 | 27 | 9751 |
| landscape | Synergies Lv 20 | 244 | 4.93 / 7.62 / 14.28 | 4.89 / 7.98 | 81 / 110 | 20 / 20 | 4309 (4004) | 159 | 513 | 5 | 16407 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Natural W34 | 32.5° | 188 | 20 | 128 | - | - | - | [01_natural_w34.png](landscape_fovcfg/01_natural_w34.png) |
| landscape_light_day | Natural W34 | 32.5° | 196 | 20 | 128 | - | - | - | [01_natural_w34.png](landscape_light_day/01_natural_w34.png) |
| landscape_light_dusk | Natural W34 | 32.5° | 193 | 20 | 126 | - | - | - | [01_natural_w34.png](landscape_light_dusk/01_natural_w34.png) |
| landscape_fovcfg | Horde W34 | 32.5° | 110 | 12 | 120 | - | - | - | [02_horde_w34.png](landscape_fovcfg/02_horde_w34.png) |
| landscape_light_day | Horde W34 | 32.5° | 110 | 12 | 138 | - | - | - | [02_horde_w34.png](landscape_light_day/02_horde_w34.png) |
| landscape_light_dusk | Horde W34 | 32.5° | 110 | 12 | 139 | - | - | - | [02_horde_w34.png](landscape_light_dusk/02_horde_w34.png) |
| landscape_fovcfg | Boss | 32.5° | 28 | 5 | 115 | 494 | 233 | 20.30× | [03_boss.png](landscape_fovcfg/03_boss.png) |
| landscape_light_day | Boss | 32.5° | 28 | 5 | 126 | 491 | 232 | 15.42× | [03_boss.png](landscape_light_day/03_boss.png) |
| landscape_light_dusk | Boss | 32.5° | 28 | 5 | 136 | 490 | 231 | 11.32× | [03_boss.png](landscape_light_dusk/03_boss.png) |
| landscape_fovcfg | Synergies Lv 20 | 32.5° | 70 | 20 | 135 | - | - | - | [04_synergy_lv20.png](landscape_fovcfg/04_synergy_lv20.png) |
| landscape_light_day | Synergies Lv 20 | 32.5° | 68 | 20 | 136 | - | - | - | [04_synergy_lv20.png](landscape_light_day/04_synergy_lv20.png) |
| landscape_light_dusk | Synergies Lv 20 | 32.5° | 110 | 20 | 133 | - | - | - | [04_synergy_lv20.png](landscape_light_dusk/04_synergy_lv20.png) |

