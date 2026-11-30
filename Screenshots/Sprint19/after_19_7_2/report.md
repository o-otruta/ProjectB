# Visual Benchmark — after_19_7_2

- **Started (UTC):** 2026-11-30 15:58:05
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint19\after_19_7_2\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 251 | 5.34 / 7.39 / 15.31 | 5.35 / 7.48 | 191 / 206 | 12 / 20 | 2806 (2637) | 149 | 394 | 62 | 15679 |
| landscape | Horde W34 | 239 | 4.76 / 5.83 / 12.47 | 4.71 / 6.08 | 98 / 110 | 12 / 20 | 3162 (2983) | 158 | 456 | 15 | 11350 |
| landscape | Boss | 243 | 3.87 / 4.98 / 6.21 | 3.88 / 4.91 | 26 / 30 | 7 / 15 | 2516 (2343) | 146 | 353 | 32 | 9881 |
| landscape | Synergies Lv 20 | 242 | 5.14 / 7.52 / 13.00 | 5.14 / 8.25 | 67 / 110 | 20 / 20 | 4529 (4212) | 172 | 537 | 8 | 16480 |
| landscape | Barrels | 241 | 4.82 / 6.90 / 12.52 | 4.75 / 7.35 | 46 / 70 | 20 / 20 | 3901 (3613) | 167 | 443 | 6 | 15213 |
| portrait | Natural W34 | 250 | 5.42 / 6.76 / 14.18 | 5.38 / 6.77 | 198 / 209 | 12 / 20 | 2377 (2224) | 152 | 321 | 53 | 10623 |
| portrait | Horde W34 | 239 | 4.73 / 5.92 / 12.02 | 4.72 / 5.97 | 99 / 110 | 11 / 20 | 1853 (1708) | 143 | 230 | 4 | 10555 |
| portrait | Boss | 230 | 3.79 / 4.53 / 5.67 | 3.75 / 4.54 | 25 / 30 | 8 / 15 | 1896 (1748) | 133 | 261 | 22 | 9975 |
| portrait | Synergies Lv 20 | 243 | 4.90 / 7.59 / 13.69 | 4.91 / 7.68 | 68 / 110 | 20 / 20 | 3162 (2928) | 164 | 320 | 5 | 22659 |
| portrait | Barrels | 243 | 5.01 / 6.96 / 13.77 | 4.93 / 7.18 | 45 / 70 | 20 / 20 | 3362 (3107) | 163 | 329 | 1 | 14637 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Natural W34 | 50.0° | 203 | 6 | 131 | - | - | - | [01_natural_w34.png](landscape_fovcfg/01_natural_w34.png) |
| landscape_light_day | Natural W34 | 50.0° | 203 | 6 | 133 | - | - | - | [01_natural_w34.png](landscape_light_day/01_natural_w34.png) |
| landscape_light_dusk | Natural W34 | 50.0° | 196 | 13 | 124 | - | - | - | [01_natural_w34.png](landscape_light_dusk/01_natural_w34.png) |
| landscape_fovcfg | Horde W34 | 50.0° | 110 | 4 | 140 | - | - | - | [02_horde_w34.png](landscape_fovcfg/02_horde_w34.png) |
| landscape_light_day | Horde W34 | 50.0° | 110 | 4 | 139 | - | - | - | [02_horde_w34.png](landscape_light_day/02_horde_w34.png) |
| landscape_light_dusk | Horde W34 | 50.0° | 110 | 4 | 139 | - | - | - | [02_horde_w34.png](landscape_light_dusk/02_horde_w34.png) |
| landscape_fovcfg | Boss | 50.0° | 23 | 10 | 125 | 555 | 262 | 23.81× | [03_boss.png](landscape_fovcfg/03_boss.png) |
| landscape_light_day | Boss | 50.0° | 23 | 10 | 135 | 553 | 261 | 22.77× | [03_boss.png](landscape_light_day/03_boss.png) |
| landscape_light_dusk | Boss | 50.0° | 23 | 10 | 121 | 550 | 260 | 32.96× | [03_boss.png](landscape_light_dusk/03_boss.png) |
| landscape_fovcfg | Synergies Lv 20 | 50.0° | 48 | 20 | 136 | - | - | - | [04_synergy_lv20.png](landscape_fovcfg/04_synergy_lv20.png) |
| landscape_light_day | Synergies Lv 20 | 50.0° | 105 | 20 | 135 | - | - | - | [04_synergy_lv20.png](landscape_light_day/04_synergy_lv20.png) |
| landscape_light_dusk | Synergies Lv 20 | 50.0° | 105 | 20 | 131 | - | - | - | [04_synergy_lv20.png](landscape_light_dusk/04_synergy_lv20.png) |
| landscape_fovcfg | Barrels | 50.0° | 55 | 20 | 110 | - | - | - | [05_barrels.png](landscape_fovcfg/05_barrels.png) |
| landscape_light_day | Barrels | 50.0° | 55 | 20 | 109 | - | - | - | [05_barrels.png](landscape_light_day/05_barrels.png) |
| landscape_light_dusk | Barrels | 50.0° | 55 | 20 | 112 | - | - | - | [05_barrels.png](landscape_light_dusk/05_barrels.png) |
| portrait | Natural W34 | 60.0° | 198 | 15 | 169 | - | - | - | [01_natural_w34.png](portrait/01_natural_w34.png) |
| portrait_light_day | Natural W34 | 60.0° | 198 | 9 | 180 | - | - | - | [01_natural_w34.png](portrait_light_day/01_natural_w34.png) |
| portrait_light_dusk | Natural W34 | 60.0° | 202 | 12 | 165 | - | - | - | [01_natural_w34.png](portrait_light_dusk/01_natural_w34.png) |
| portrait | Horde W34 | 60.0° | 110 | 20 | 201 | - | - | - | [02_horde_w34.png](portrait/02_horde_w34.png) |
| portrait_light_day | Horde W34 | 60.0° | 110 | 20 | 194 | - | - | - | [02_horde_w34.png](portrait_light_day/02_horde_w34.png) |
| portrait_light_dusk | Horde W34 | 60.0° | 110 | 20 | 201 | - | - | - | [02_horde_w34.png](portrait_light_dusk/02_horde_w34.png) |
| portrait | Boss | 60.0° | 29 | 1 | 183 | 761 | - | 17.55× | [03_boss.png](portrait/03_boss.png) |
| portrait_light_day | Boss | 60.0° | 29 | 1 | 179 | 740 | - | 17.28× | [03_boss.png](portrait_light_day/03_boss.png) |
| portrait_light_dusk | Boss | 60.0° | 29 | 2 | 172 | 727 | - | 17.86× | [03_boss.png](portrait_light_dusk/03_boss.png) |
| portrait | Synergies Lv 20 | 60.0° | 37 | 20 | 187 | - | - | - | [04_synergy_lv20.png](portrait/04_synergy_lv20.png) |
| portrait_light_day | Synergies Lv 20 | 60.0° | 13 | 20 | 178 | - | - | - | [04_synergy_lv20.png](portrait_light_day/04_synergy_lv20.png) |
| portrait_light_dusk | Synergies Lv 20 | 60.0° | 10 | 20 | 178 | - | - | - | [04_synergy_lv20.png](portrait_light_dusk/04_synergy_lv20.png) |
| portrait | Barrels | 60.0° | 38 | 20 | 187 | - | - | - | [05_barrels.png](portrait/05_barrels.png) |
| portrait_light_day | Barrels | 60.0° | 34 | 20 | 196 | - | - | - | [05_barrels.png](portrait_light_day/05_barrels.png) |
| portrait_light_dusk | Barrels | 60.0° | 34 | 20 | 195 | - | - | - | [05_barrels.png](portrait_light_dusk/05_barrels.png) |

