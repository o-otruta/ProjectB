# Visual Benchmark — after_19_4_review

- **Started (UTC):** 2026-11-29 23:11:12
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint19\after_19_4_review\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 239 | 7.02 / 8.55 / 12.29 | 7.02 / 8.70 | 193 / 210 | 11 / 20 | 2807 (2663) | 141 | 383 | 47 | 10883 |
| landscape | Horde W34 | 239 | 6.34 / 7.75 / 27.47 | 6.31 / 7.90 | 102 / 110 | 12 / 20 | 2718 (2567) | 141 | 402 | 15 | 17889 |
| landscape | Boss | 232 | 5.32 / 6.99 / 20.69 | 5.31 / 6.95 | 25 / 30 | 8 / 17 | 2347 (2217) | 140 | 312 | 16 | 10377 |
| landscape | Synergies Lv 20 | 232 | 6.85 / 12.44 / 21.54 | 6.91 / 12.18 | 65 / 110 | 20 / 20 | 3489 (3216) | 164 | 501 | 12 | 18638 |
| landscape | Barrels | 245 | 6.33 / 9.66 / 40.62 | 6.38 / 9.24 | 36 / 70 | 20 / 20 | 3143 (2833) | 165 | 424 | 13 | 16789 |
| portrait | Natural W34 | 239 | 7.16 / 8.68 / 25.40 | 7.08 / 9.04 | 199 / 209 | 14 / 20 | 2126 (1998) | 135 | 327 | 31 | 17700 |
| portrait | Horde W34 | 239 | 6.15 / 7.81 / 16.98 | 6.12 / 7.98 | 107 / 110 | 9 / 20 | 1854 (1708) | 133 | 248 | 6 | 11025 |
| portrait | Boss | 234 | 5.12 / 6.30 / 10.31 | 5.06 / 6.37 | 25 / 30 | 6 / 16 | 1621 (1503) | 128 | 219 | 8 | 17110 |
| portrait | Synergies Lv 20 | 234 | 7.08 / 11.87 / 19.93 | 7.17 / 11.91 | 69 / 110 | 20 / 20 | 2803 (2543) | 163 | 360 | 6 | 19069 |
| portrait | Barrels | 239 | 6.42 / 9.93 / 20.28 | 6.48 / 9.85 | 39 / 70 | 20 / 20 | 2591 (2292) | 153 | 352 | 6 | 23614 |
| landscape | GroundFxBase | 232 | 4.77 / 5.96 / 7.56 | 4.73 / 6.00 | 1 / 5 | 2 / 7 | 2144 (2022) | 131 | 273 | 18 | 10034 |
| landscape | GroundFxDanger | 232 | 4.61 / 5.82 / 9.43 | 4.61 / 5.86 | 1 / 1 | 1 / 2 | 1886 (1769) | 124 | 239 | 12 | 10003 |
| landscape | GroundFxLv20 | 239 | 4.88 / 6.21 / 7.84 | 4.87 / 6.15 | 0 / 0 | 0 / 0 | 2446 (2326) | 133 | 295 | 10 | 10038 |
| portrait | GroundFxBase | 234 | 4.53 / 5.78 / 6.65 | 4.50 / 5.81 | 0 / 4 | 1 / 6 | 1629 (1524) | 122 | 198 | 8 | 9980 |
| portrait | GroundFxDanger | 234 | 4.52 / 5.99 / 6.62 | 4.54 / 5.91 | 1 / 1 | 0 / 1 | 1630 (1521) | 121 | 201 | 11 | 10164 |
| portrait | GroundFxLv20 | 241 | 4.51 / 5.63 / 6.71 | 4.48 / 5.46 | 0 / 0 | 0 / 0 | 1396 (1291) | 118 | 178 | 7 | 10048 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fov50 | Natural W34 | 50.0° | 181 | 20 | 122 | - | - | - | [01_natural_w34.png](landscape_fov50/01_natural_w34.png) |
| landscape_fov44 | Natural W34 | 44.0° | 181 | 20 | 140 | - | - | - | [01_natural_w34.png](landscape_fov44/01_natural_w34.png) |
| landscape_fov40 | Natural W34 | 40.0° | 181 | 20 | 136 | - | - | - | [01_natural_w34.png](landscape_fov40/01_natural_w34.png) |
| landscape_fov50 | Horde W34 | 50.0° | 110 | 20 | 130 | - | - | - | [02_horde_w34.png](landscape_fov50/02_horde_w34.png) |
| landscape_fov44 | Horde W34 | 44.0° | 110 | 20 | 146 | - | - | - | [02_horde_w34.png](landscape_fov44/02_horde_w34.png) |
| landscape_fov40 | Horde W34 | 40.0° | 110 | 20 | 175 | - | - | - | [02_horde_w34.png](landscape_fov40/02_horde_w34.png) |
| landscape_fov50 | Boss | 50.0° | 27 | 6 | 133 | 154 | 73 | 1.11× | [03_boss.png](landscape_fov50/03_boss.png) |
| landscape_fov44 | Boss | 44.0° | 27 | 6 | 153 | 178 | 84 | 1.14× | [03_boss.png](landscape_fov44/03_boss.png) |
| landscape_fov40 | Boss | 40.0° | 25 | 7 | 169 | 198 | 93 | 1.17× | [03_boss.png](landscape_fov40/03_boss.png) |
| landscape_fov50 | Synergies Lv 20 | 50.0° | 45 | 20 | 126 | - | - | - | [04_synergy_lv20.png](landscape_fov50/04_synergy_lv20.png) |
| landscape_fov44 | Synergies Lv 20 | 44.0° | 45 | 20 | 140 | - | - | - | [04_synergy_lv20.png](landscape_fov44/04_synergy_lv20.png) |
| landscape_fov40 | Synergies Lv 20 | 40.0° | 105 | 20 | 155 | - | - | - | [04_synergy_lv20.png](landscape_fov40/04_synergy_lv20.png) |
| landscape_fov50 | Barrels | 50.0° | 39 | 20 | 141 | - | - | - | [05_barrels.png](landscape_fov50/05_barrels.png) |
| landscape_fov44 | Barrels | 44.0° | 39 | 20 | 162 | - | - | - | [05_barrels.png](landscape_fov44/05_barrels.png) |
| landscape_fov40 | Barrels | 40.0° | 39 | 20 | 177 | - | - | - | [05_barrels.png](landscape_fov40/05_barrels.png) |
| portrait | Natural W34 | 60.0° | 206 | 8 | 157 | - | - | - | [01_natural_w34.png](portrait/01_natural_w34.png) |
| portrait | Horde W34 | 60.0° | 110 | 4 | 191 | - | - | - | [02_horde_w34.png](portrait/02_horde_w34.png) |
| portrait | Boss | 60.0° | 29 | 2 | 181 | 196 | - | 1.28× | [03_boss.png](portrait/03_boss.png) |
| portrait | Synergies Lv 20 | 60.0° | 66 | 20 | 197 | - | - | - | [04_synergy_lv20.png](portrait/04_synergy_lv20.png) |
| portrait | Barrels | 60.0° | 68 | 14 | 162 | - | - | - | [05_barrels.png](portrait/05_barrels.png) |
| landscape_fov50 | GroundFxBase | 50.0° | 5 | 6 | 127 | - | - | - | [06_groundfx_lv1.png](landscape_fov50/06_groundfx_lv1.png) |
| landscape_fov44 | GroundFxBase | 44.0° | 5 | 6 | 148 | - | - | - | [06_groundfx_lv1.png](landscape_fov44/06_groundfx_lv1.png) |
| landscape_fov40 | GroundFxBase | 40.0° | 5 | 6 | 167 | - | - | - | [06_groundfx_lv1.png](landscape_fov40/06_groundfx_lv1.png) |
| landscape_fov50 | GroundFxDanger | 50.0° | 1 | 1 | 125 | 117 | 55 | 0.96× | [08_groundfx_danger.png](landscape_fov50/08_groundfx_danger.png) |
| landscape_fov44 | GroundFxDanger | 44.0° | 1 | 1 | 146 | 135 | 64 | 0.94× | [08_groundfx_danger.png](landscape_fov44/08_groundfx_danger.png) |
| landscape_fov40 | GroundFxDanger | 40.0° | 1 | 1 | 166 | 150 | 71 | 0.90× | [08_groundfx_danger.png](landscape_fov40/08_groundfx_danger.png) |
| landscape_fov50 | GroundFxLv20 | 50.0° | 0 | 0 | 109 | - | - | - | [07_groundfx_lv20_radius_x3.png](landscape_fov50/07_groundfx_lv20_radius_x3.png) |
| landscape_fov44 | GroundFxLv20 | 44.0° | 0 | 0 | 127 | - | - | - | [07_groundfx_lv20_radius_x3.png](landscape_fov44/07_groundfx_lv20_radius_x3.png) |
| landscape_fov40 | GroundFxLv20 | 40.0° | 0 | 0 | 142 | - | - | - | [07_groundfx_lv20_radius_x3.png](landscape_fov40/07_groundfx_lv20_radius_x3.png) |
| portrait | GroundFxBase | 60.0° | 4 | 3 | 194 | - | - | - | [06_groundfx_lv1.png](portrait/06_groundfx_lv1.png) |
| portrait | GroundFxDanger | 60.0° | 1 | 0 | 156 | 169 | - | 1.31× | [08_groundfx_danger.png](portrait/08_groundfx_danger.png) |
| portrait | GroundFxLv20 | 60.0° | 0 | 0 | 198 | - | - | - | [07_groundfx_lv20_radius_x3.png](portrait/07_groundfx_lv20_radius_x3.png) |

