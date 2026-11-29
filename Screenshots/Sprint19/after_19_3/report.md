# Visual Benchmark — after_19_3

- **Started (UTC):** 2026-11-29 21:50:45
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint19\after_19_3\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 239 | 7.65 / 9.39 / 19.16 | 7.58 / 9.48 | 201 / 209 | 12 / 20 | 2958 (2798) | 148 | 466 | 53 | 10996 |
| landscape | Horde W34 | 239 | 6.47 / 8.13 / 17.36 | 6.45 / 8.24 | 105 / 110 | 8 / 20 | 2916 (2765) | 144 | 408 | 9 | 10819 |
| landscape | Boss | 99 | 5.31 / 6.70 / 7.18 | 5.28 / 6.57 | 25 / 30 | 5 / 10 | 2230 (2114) | 131 | 279 | 7 | 10277 |
| landscape | Synergies Lv 20 | 100 | 6.94 / 11.87 / 23.45 | 7.02 / 12.88 | 50 / 110 | 20 / 20 | 3259 (2985) | 162 | 464 | 7 | 36752 |
| landscape | Barrels | 105 | 6.93 / 10.56 / 20.61 | 6.79 / 10.45 | 41 / 70 | 19 / 20 | 3847 (3534) | 167 | 525 | 7 | 18159 |
| portrait | Natural W34 | 239 | 7.21 / 8.82 / 17.23 | 7.14 / 8.97 | 201 / 209 | 11 / 20 | 1841 (1715) | 127 | 259 | 36 | 11028 |
| portrait | Horde W34 | 239 | 6.13 / 7.74 / 24.89 | 6.09 / 7.84 | 108 / 110 | 3 / 8 | 1714 (1585) | 129 | 210 | 4 | 16840 |
| portrait | Boss | 99 | 5.26 / 6.70 / 7.41 | 5.14 / 6.63 | 28 / 30 | 2 / 7 | 1654 (1538) | 122 | 201 | 12 | 10322 |
| portrait | Synergies Lv 20 | 106 | 6.87 / 10.97 / 20.51 | 6.87 / 11.25 | 70 / 110 | 20 / 20 | 2508 (2233) | 160 | 319 | 7 | 17759 |
| portrait | Barrels | 110 | 6.55 / 9.55 / 12.91 | 6.49 / 9.45 | 36 / 70 | 20 / 20 | 2473 (2122) | 153 | 307 | 6 | 15414 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fov50 | Natural W34 | 50.0° | 203 | 17 | 126 | - | - | - | [01_natural_w34.png](landscape_fov50/01_natural_w34.png) |
| landscape_fov44 | Natural W34 | 44.0° | 203 | 17 | 144 | - | - | - | [01_natural_w34.png](landscape_fov44/01_natural_w34.png) |
| landscape_fov40 | Natural W34 | 40.0° | 203 | 17 | 171 | - | - | - | [01_natural_w34.png](landscape_fov40/01_natural_w34.png) |
| landscape_dmg_full | Natural W34 | 50.0° | 210 | 11 | 136 | - | - | - | [01_natural_w34.png](landscape_dmg_full/01_natural_w34.png) |
| landscape_dmg_compact | Natural W34 | 50.0° | 205 | 5 | 133 | - | - | - | [01_natural_w34.png](landscape_dmg_compact/01_natural_w34.png) |
| landscape_dmg_off | Natural W34 | 50.0° | 213 | 0 | 102 | - | - | - | [01_natural_w34.png](landscape_dmg_off/01_natural_w34.png) |
| landscape_fov50 | Horde W34 | 50.0° | 110 | 3 | 117 | - | - | - | [02_horde_w34.png](landscape_fov50/02_horde_w34.png) |
| landscape_fov44 | Horde W34 | 44.0° | 110 | 3 | 134 | - | - | - | [02_horde_w34.png](landscape_fov44/02_horde_w34.png) |
| landscape_fov40 | Horde W34 | 40.0° | 110 | 3 | 154 | - | - | - | [02_horde_w34.png](landscape_fov40/02_horde_w34.png) |
| landscape_dmg_full | Horde W34 | 50.0° | 109 | 9 | 113 | - | - | - | [02_horde_w34.png](landscape_dmg_full/02_horde_w34.png) |
| landscape_dmg_compact | Horde W34 | 50.0° | 109 | 6 | 107 | - | - | - | [02_horde_w34.png](landscape_dmg_compact/02_horde_w34.png) |
| landscape_dmg_off | Horde W34 | 50.0° | 110 | 0 | 131 | - | - | - | [02_horde_w34.png](landscape_dmg_off/02_horde_w34.png) |
| landscape_fov50 | Boss | 50.0° | 27 | 6 | 118 | 144 | 68 | 1.16× | [03_boss.png](landscape_fov50/03_boss.png) |
| landscape_fov44 | Boss | 44.0° | 27 | 6 | 133 | 166 | 78 | 1.26× | [03_boss.png](landscape_fov44/03_boss.png) |
| landscape_fov40 | Boss | 40.0° | 27 | 6 | 149 | 184 | 87 | 1.29× | [03_boss.png](landscape_fov40/03_boss.png) |
| landscape_dmg_full | Boss | 50.0° | 30 | 6 | 122 | 152 | 72 | 1.70× | [03_boss.png](landscape_dmg_full/03_boss.png) |
| landscape_dmg_compact | Boss | 50.0° | 21 | 11 | 136 | 179 | 85 | 1.84× | [03_boss.png](landscape_dmg_compact/03_boss.png) |
| landscape_dmg_off | Boss | 50.0° | 19 | 0 | 136 | 169 | 80 | 1.82× | [03_boss.png](landscape_dmg_off/03_boss.png) |
| landscape_fov50 | Synergies Lv 20 | 50.0° | 23 | 20 | 135 | - | - | - | [04_synergy_lv20.png](landscape_fov50/04_synergy_lv20.png) |
| landscape_fov44 | Synergies Lv 20 | 44.0° | 23 | 20 | 155 | - | - | - | [04_synergy_lv20.png](landscape_fov44/04_synergy_lv20.png) |
| landscape_fov40 | Synergies Lv 20 | 40.0° | 83 | 20 | 171 | - | - | - | [04_synergy_lv20.png](landscape_fov40/04_synergy_lv20.png) |
| landscape_dmg_full | Synergies Lv 20 | 50.0° | 105 | 30 | 133 | - | - | - | [04_synergy_lv20.png](landscape_dmg_full/04_synergy_lv20.png) |
| landscape_dmg_compact | Synergies Lv 20 | 50.0° | 110 | 20 | 104 | - | - | - | [04_synergy_lv20.png](landscape_dmg_compact/04_synergy_lv20.png) |
| landscape_dmg_off | Synergies Lv 20 | 50.0° | 56 | 0 | 127 | - | - | - | [04_synergy_lv20.png](landscape_dmg_off/04_synergy_lv20.png) |
| landscape_fov50 | Barrels | 50.0° | 41 | 20 | 131 | - | - | - | [05_barrels.png](landscape_fov50/05_barrels.png) |
| landscape_fov44 | Barrels | 44.0° | 41 | 20 | 151 | - | - | - | [05_barrels.png](landscape_fov44/05_barrels.png) |
| landscape_fov40 | Barrels | 40.0° | 41 | 20 | 167 | - | - | - | [05_barrels.png](landscape_fov40/05_barrels.png) |
| landscape_dmg_full | Barrels | 50.0° | 68 | 30 | 134 | - | - | - | [05_barrels.png](landscape_dmg_full/05_barrels.png) |
| landscape_dmg_compact | Barrels | 50.0° | 26 | 20 | 118 | - | - | - | [05_barrels.png](landscape_dmg_compact/05_barrels.png) |
| landscape_dmg_off | Barrels | 50.0° | 8 | 0 | 125 | - | - | - | [05_barrels.png](landscape_dmg_off/05_barrels.png) |
| portrait | Natural W34 | 60.0° | 202 | 9 | 174 | - | - | - | [01_natural_w34.png](portrait/01_natural_w34.png) |
| portrait_dmg_full | Natural W34 | 60.0° | 207 | 22 | 151 | - | - | - | [01_natural_w34.png](portrait_dmg_full/01_natural_w34.png) |
| portrait_dmg_compact | Natural W34 | 60.0° | 195 | 20 | 193 | - | - | - | [01_natural_w34.png](portrait_dmg_compact/01_natural_w34.png) |
| portrait_dmg_off | Natural W34 | 60.0° | 198 | 0 | 152 | - | - | - | [01_natural_w34.png](portrait_dmg_off/01_natural_w34.png) |
| portrait | Horde W34 | 60.0° | 110 | 5 | 189 | - | - | - | [02_horde_w34.png](portrait/02_horde_w34.png) |
| portrait_dmg_full | Horde W34 | 60.0° | 109 | 7 | 196 | - | - | - | [02_horde_w34.png](portrait_dmg_full/02_horde_w34.png) |
| portrait_dmg_compact | Horde W34 | 60.0° | 104 | 6 | 156 | - | - | - | [02_horde_w34.png](portrait_dmg_compact/02_horde_w34.png) |
| portrait_dmg_off | Horde W34 | 60.0° | 109 | 0 | 185 | - | - | - | [02_horde_w34.png](portrait_dmg_off/02_horde_w34.png) |
| portrait | Boss | 60.0° | 29 | 7 | 184 | 189 | - | 0.93× | [03_boss.png](portrait/03_boss.png) |
| portrait_dmg_full | Boss | 60.0° | 30 | 10 | 192 | 191 | - | 0.74× | [03_boss.png](portrait_dmg_full/03_boss.png) |
| portrait_dmg_compact | Boss | 60.0° | 24 | 6 | 194 | 250 | - | 1.50× | [03_boss.png](portrait_dmg_compact/03_boss.png) |
| portrait_dmg_off | Boss | 60.0° | 26 | 0 | 193 | 240 | - | 1.59× | [03_boss.png](portrait_dmg_off/03_boss.png) |
| portrait | Synergies Lv 20 | 60.0° | 91 | 20 | 198 | - | - | - | [04_synergy_lv20.png](portrait/04_synergy_lv20.png) |
| portrait_dmg_full | Synergies Lv 20 | 60.0° | 60 | 30 | 146 | - | - | - | [04_synergy_lv20.png](portrait_dmg_full/04_synergy_lv20.png) |
| portrait_dmg_compact | Synergies Lv 20 | 60.0° | 24 | 20 | 179 | - | - | - | [04_synergy_lv20.png](portrait_dmg_compact/04_synergy_lv20.png) |
| portrait_dmg_off | Synergies Lv 20 | 60.0° | 39 | 0 | 183 | - | - | - | [04_synergy_lv20.png](portrait_dmg_off/04_synergy_lv20.png) |
| portrait | Barrels | 60.0° | 29 | 20 | 187 | - | - | - | [05_barrels.png](portrait/05_barrels.png) |
| portrait_dmg_full | Barrels | 60.0° | 8 | 30 | 190 | - | - | - | [05_barrels.png](portrait_dmg_full/05_barrels.png) |
| portrait_dmg_compact | Barrels | 60.0° | 37 | 20 | 180 | - | - | - | [05_barrels.png](portrait_dmg_compact/05_barrels.png) |
| portrait_dmg_off | Barrels | 60.0° | 52 | 0 | 183 | - | - | - | [05_barrels.png](portrait_dmg_off/05_barrels.png) |

