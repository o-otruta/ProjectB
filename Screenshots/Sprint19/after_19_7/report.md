# Visual Benchmark — after_19_7

- **Started (UTC):** 2026-11-30 18:39:52
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint19\after_19_7\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 252 | 4.71 / 6.12 / 13.81 | 4.77 / 6.15 | 197 / 213 | 15 / 20 | 1113 (954) | 124 | 220 | 30 | 10941 |
| landscape | Horde W34 | 239 | 3.89 / 5.01 / 13.19 | 3.87 / 5.17 | 106 / 110 | 9 / 16 | 842 (718) | 117 | 178 | 11 | 10509 |
| landscape | Boss | 230 | 3.15 / 3.89 / 4.68 | 3.15 / 3.93 | 25 / 30 | 7 / 13 | 740 (571) | 114 | 180 | 30 | 9833 |
| landscape | Synergies Lv 20 | 195 | 4.26 / 7.09 / 13.25 | 4.30 / 7.17 | 66 / 110 | 20 / 20 | 1805 (1607) | 133 | 261 | 7 | 16953 |
| landscape | Barrels | 246 | 4.36 / 6.96 / 14.13 | 4.43 / 6.67 | 43 / 70 | 20 / 20 | 1745 (1556) | 125 | 208 | 4 | 16781 |
| portrait | Natural W34 | 239 | 4.64 / 5.74 / 6.36 | 4.62 / 5.67 | 200 / 209 | 14 / 20 | 844 (718) | 113 | 150 | 33 | 10446 |
| portrait | Horde W34 | 239 | 3.74 / 5.03 / 12.03 | 3.74 / 5.14 | 105 / 110 | 10 / 17 | 694 (572) | 113 | 113 | 3 | 10787 |
| portrait | Boss | 230 | 3.20 / 4.07 / 10.29 | 3.20 / 4.04 | 27 / 30 | 6 / 12 | 723 (565) | 112 | 161 | 24 | 10200 |
| portrait | Synergies Lv 20 | 247 | 4.46 / 7.45 / 12.96 | 4.53 / 7.63 | 80 / 110 | 20 / 20 | 1452 (1286) | 124 | 183 | 1 | 16557 |
| portrait | Barrels | 241 | 4.23 / 6.36 / 14.13 | 4.13 / 6.40 | 49 / 70 | 20 / 20 | 1434 (1265) | 122 | 170 | 2 | 16733 |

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
| landscape_light_dusk | Synergies Lv 20 | 32.5° | 57 | 20 | 128 | - | - | - | [04_synergy_lv20.png](landscape_light_dusk/04_synergy_lv20.png) |
| landscape_fovcfg | Barrels | 32.5° | 51 | 20 | 133 | - | - | - | [05_barrels.png](landscape_fovcfg/05_barrels.png) |
| landscape_light_day | Barrels | 32.5° | 51 | 20 | 136 | - | - | - | [05_barrels.png](landscape_light_day/05_barrels.png) |
| landscape_light_dusk | Barrels | 32.5° | 51 | 20 | 130 | - | - | - | [05_barrels.png](landscape_light_dusk/05_barrels.png) |
| portrait | Natural W34 | 39.0° | 204 | 9 | 188 | - | - | - | [01_natural_w34.png](portrait/01_natural_w34.png) |
| portrait_light_day | Natural W34 | 39.0° | 204 | 9 | 189 | - | - | - | [01_natural_w34.png](portrait_light_day/01_natural_w34.png) |
| portrait_light_dusk | Natural W34 | 39.0° | 201 | 12 | 185 | - | - | - | [01_natural_w34.png](portrait_light_dusk/01_natural_w34.png) |
| portrait | Horde W34 | 39.0° | 110 | 11 | 157 | - | - | - | [02_horde_w34.png](portrait/02_horde_w34.png) |
| portrait_light_day | Horde W34 | 39.0° | 110 | 11 | 199 | - | - | - | [02_horde_w34.png](portrait_light_day/02_horde_w34.png) |
| portrait_light_dusk | Horde W34 | 39.0° | 110 | 12 | 198 | - | - | - | [02_horde_w34.png](portrait_light_dusk/02_horde_w34.png) |
| portrait | Boss | 39.0° | 25 | 7 | 190 | 756 | - | 15.36× | [03_boss.png](portrait/03_boss.png) |
| portrait_light_day | Boss | 39.0° | 25 | 7 | 191 | 752 | - | 15.86× | [03_boss.png](portrait_light_day/03_boss.png) |
| portrait_light_dusk | Boss | 39.0° | 24 | 8 | 191 | 778 | - | 18.93× | [03_boss.png](portrait_light_dusk/03_boss.png) |
| portrait | Synergies Lv 20 | 39.0° | 108 | 20 | 178 | - | - | - | [04_synergy_lv20.png](portrait/04_synergy_lv20.png) |
| portrait_light_day | Synergies Lv 20 | 39.0° | 108 | 20 | 174 | - | - | - | [04_synergy_lv20.png](portrait_light_day/04_synergy_lv20.png) |
| portrait_light_dusk | Synergies Lv 20 | 39.0° | 101 | 20 | 171 | - | - | - | [04_synergy_lv20.png](portrait_light_dusk/04_synergy_lv20.png) |
| portrait | Barrels | 39.0° | 55 | 20 | 179 | - | - | - | [05_barrels.png](portrait/05_barrels.png) |
| portrait_light_day | Barrels | 39.0° | 50 | 20 | 186 | - | - | - | [05_barrels.png](portrait_light_day/05_barrels.png) |
| portrait_light_dusk | Barrels | 39.0° | 50 | 20 | 189 | - | - | - | [05_barrels.png](portrait_light_dusk/05_barrels.png) |

