# Visual Benchmark — after_19_8

- **Started (UTC):** 2026-11-30 19:21:42
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint19\after_19_8\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 240 | 4.63 / 5.51 / 13.34 | 4.61 / 5.52 | 197 / 213 | 15 / 20 | 1110 (952) | 124 | 220 | 29 | 10752 |
| landscape | Horde W34 | 239 | 3.82 / 4.71 / 12.26 | 3.82 / 4.74 | 106 / 110 | 9 / 16 | 842 (717) | 117 | 178 | 11 | 10575 |
| landscape | Boss | 230 | 3.25 / 3.99 / 4.79 | 3.24 / 3.96 | 25 / 30 | 7 / 13 | 740 (571) | 114 | 180 | 30 | 9840 |
| landscape | Synergies Lv 20 | 245 | 4.47 / 7.44 / 15.48 | 4.52 / 7.42 | 64 / 110 | 20 / 20 | 1797 (1600) | 132 | 262 | 7 | 17383 |
| landscape | Barrels | 246 | 4.48 / 7.42 / 14.08 | 4.57 / 8.42 | 43 / 70 | 20 / 20 | 1746 (1557) | 125 | 208 | 4 | 16641 |
| portrait | Natural W34 | 239 | 4.51 / 5.33 / 22.45 | 4.48 / 5.43 | 200 / 209 | 14 / 20 | 844 (719) | 113 | 149 | 33 | 10573 |
| portrait | Horde W34 | 239 | 3.77 / 4.57 / 11.48 | 3.72 / 4.67 | 105 / 110 | 10 / 17 | 694 (573) | 113 | 113 | 3 | 10798 |
| portrait | Boss | 230 | 3.24 / 4.63 / 10.20 | 3.24 / 4.54 | 27 / 30 | 6 / 12 | 725 (567) | 112 | 160 | 24 | 10018 |
| portrait | Synergies Lv 20 | 245 | 4.49 / 7.48 / 12.78 | 4.46 / 7.27 | 80 / 110 | 20 / 20 | 1453 (1287) | 124 | 183 | 1 | 16596 |
| portrait | Barrels | 246 | 4.34 / 6.85 / 12.62 | 4.31 / 6.83 | 49 / 70 | 20 / 20 | 1435 (1265) | 123 | 170 | 2 | 16885 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Natural W34 | 32.5° | 183 | 20 | 114 | - | - | - | [01_natural_w34.png](landscape_fovcfg/01_natural_w34.png) |
| landscape_light_day | Natural W34 | 32.5° | 190 | 20 | 114 | - | - | - | [01_natural_w34.png](landscape_light_day/01_natural_w34.png) |
| landscape_light_dusk | Natural W34 | 32.5° | 190 | 19 | 131 | - | - | - | [01_natural_w34.png](landscape_light_dusk/01_natural_w34.png) |
| landscape_fovcfg | Horde W34 | 32.5° | 110 | 8 | 139 | - | - | - | [02_horde_w34.png](landscape_fovcfg/02_horde_w34.png) |
| landscape_light_day | Horde W34 | 32.5° | 110 | 9 | 140 | - | - | - | [02_horde_w34.png](landscape_light_day/02_horde_w34.png) |
| landscape_light_dusk | Horde W34 | 32.5° | 110 | 9 | 140 | - | - | - | [02_horde_w34.png](landscape_light_dusk/02_horde_w34.png) |
| landscape_fovcfg | Boss | 32.5° | 25 | 8 | 126 | 516 | 244 | 16.54× | [03_boss.png](landscape_fovcfg/03_boss.png) |
| landscape_light_day | Boss | 32.5° | 25 | 7 | 135 | 488 | 230 | 14.40× | [03_boss.png](landscape_light_day/03_boss.png) |
| landscape_light_dusk | Boss | 32.5° | 25 | 7 | 136 | 487 | 230 | 14.36× | [03_boss.png](landscape_light_dusk/03_boss.png) |
| landscape_fovcfg | Synergies Lv 20 | 32.5° | 90 | 20 | 121 | - | - | - | [04_synergy_lv20.png](landscape_fovcfg/04_synergy_lv20.png) |
| landscape_light_day | Synergies Lv 20 | 32.5° | 110 | 20 | 122 | - | - | - | [04_synergy_lv20.png](landscape_light_day/04_synergy_lv20.png) |
| landscape_light_dusk | Synergies Lv 20 | 32.5° | 110 | 20 | 124 | - | - | - | [04_synergy_lv20.png](landscape_light_dusk/04_synergy_lv20.png) |
| landscape_fovcfg | Barrels | 32.5° | 51 | 20 | 134 | - | - | - | [05_barrels.png](landscape_fovcfg/05_barrels.png) |
| landscape_light_day | Barrels | 32.5° | 51 | 20 | 136 | - | - | - | [05_barrels.png](landscape_light_day/05_barrels.png) |
| landscape_light_dusk | Barrels | 32.5° | 51 | 20 | 130 | - | - | - | [05_barrels.png](landscape_light_dusk/05_barrels.png) |
| portrait | Natural W34 | 39.0° | 204 | 9 | 188 | - | - | - | [01_natural_w34.png](portrait/01_natural_w34.png) |
| portrait_light_day | Natural W34 | 39.0° | 204 | 9 | 189 | - | - | - | [01_natural_w34.png](portrait_light_day/01_natural_w34.png) |
| portrait_light_dusk | Natural W34 | 39.0° | 201 | 12 | 185 | - | - | - | [01_natural_w34.png](portrait_light_dusk/01_natural_w34.png) |
| portrait | Horde W34 | 39.0° | 110 | 11 | 157 | - | - | - | [02_horde_w34.png](portrait/02_horde_w34.png) |
| portrait_light_day | Horde W34 | 39.0° | 110 | 11 | 199 | - | - | - | [02_horde_w34.png](portrait_light_day/02_horde_w34.png) |
| portrait_light_dusk | Horde W34 | 39.0° | 110 | 12 | 198 | - | - | - | [02_horde_w34.png](portrait_light_dusk/02_horde_w34.png) |
| portrait | Boss | 39.0° | 25 | 7 | 190 | 756 | - | 15.36× | [03_boss.png](portrait/03_boss.png) |
| portrait_light_day | Boss | 39.0° | 25 | 7 | 191 | 751 | - | 15.86× | [03_boss.png](portrait_light_day/03_boss.png) |
| portrait_light_dusk | Boss | 39.0° | 24 | 8 | 191 | 778 | - | 18.93× | [03_boss.png](portrait_light_dusk/03_boss.png) |
| portrait | Synergies Lv 20 | 39.0° | 108 | 20 | 178 | - | - | - | [04_synergy_lv20.png](portrait/04_synergy_lv20.png) |
| portrait_light_day | Synergies Lv 20 | 39.0° | 108 | 20 | 174 | - | - | - | [04_synergy_lv20.png](portrait_light_day/04_synergy_lv20.png) |
| portrait_light_dusk | Synergies Lv 20 | 39.0° | 101 | 20 | 171 | - | - | - | [04_synergy_lv20.png](portrait_light_dusk/04_synergy_lv20.png) |
| portrait | Barrels | 39.0° | 55 | 20 | 179 | - | - | - | [05_barrels.png](portrait/05_barrels.png) |
| portrait_light_day | Barrels | 39.0° | 50 | 20 | 186 | - | - | - | [05_barrels.png](portrait_light_day/05_barrels.png) |
| portrait_light_dusk | Barrels | 39.0° | 50 | 20 | 189 | - | - | - | [05_barrels.png](portrait_light_dusk/05_barrels.png) |

