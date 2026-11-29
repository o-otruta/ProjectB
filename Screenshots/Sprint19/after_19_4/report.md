# Visual Benchmark — after_19_4

- **Started (UTC):** 2026-11-29 22:40:10
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint19\after_19_4\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 239 | 7.12 / 9.05 / 11.52 | 7.11 / 8.93 | 193 / 210 | 11 / 20 | 2805 (2661) | 141 | 383 | 47 | 10807 |
| landscape | Horde W34 | 239 | 6.54 / 8.79 / 24.12 | 6.54 / 9.06 | 99 / 110 | 13 / 20 | 2710 (2548) | 145 | 424 | 15 | 18180 |
| landscape | Boss | 99 | 5.87 / 7.73 / 19.11 | 5.80 / 7.94 | 27 / 30 | 4 / 10 | 2346 (2225) | 134 | 307 | 16 | 11226 |
| landscape | Synergies Lv 20 | 106 | 6.96 / 12.95 / 19.39 | 6.89 / 11.71 | 63 / 110 | 20 / 20 | 3366 (3092) | 167 | 475 | 10 | 19439 |
| landscape | Barrels | 105 | 6.60 / 9.85 / 19.60 | 6.56 / 10.59 | 53 / 70 | 19 / 20 | 3538 (3152) | 164 | 524 | 9 | 16707 |
| portrait | Natural W34 | 239 | 7.17 / 8.90 / 19.61 | 7.13 / 8.96 | 200 / 209 | 11 / 20 | 2121 (1971) | 134 | 327 | 50 | 10821 |
| portrait | Horde W34 | 239 | 6.37 / 8.23 / 16.35 | 6.26 / 8.47 | 105 / 110 | 10 / 20 | 1838 (1690) | 140 | 246 | 6 | 10325 |
| portrait | Boss | 99 | 5.24 / 6.78 / 7.92 | 5.19 / 6.47 | 23 / 30 | 7 / 19 | 1868 (1748) | 126 | 228 | 6 | 10057 |
| portrait | Synergies Lv 20 | 106 | 6.40 / 11.82 / 18.39 | 6.44 / 12.07 | 55 / 110 | 19 / 20 | 2409 (2192) | 153 | 299 | 4 | 19240 |
| portrait | Barrels | 110 | 6.06 / 9.36 / 17.38 | 6.07 / 9.79 | 45 / 70 | 20 / 20 | 2280 (2015) | 145 | 277 | 5 | 16313 |
| landscape | GroundFxBase | 240 | 4.47 / 5.79 / 11.66 | 4.44 / 5.88 | 0 / 1 | 1 / 8 | 1959 (1838) | 132 | 247 | 17 | 9971 |
| landscape | GroundFxDanger | 232 | 4.65 / 5.71 / 8.88 | 4.63 / 5.70 | 1 / 1 | 1 / 2 | 2571 (2448) | 133 | 315 | 11 | 10028 |
| landscape | GroundFxLv20 | 239 | 4.55 / 5.78 / 23.72 | 4.54 / 5.84 | 0 / 0 | 0 / 0 | 2406 (2279) | 134 | 295 | 12 | 17196 |
| portrait | GroundFxBase | 242 | 4.48 / 5.47 / 7.02 | 4.50 / 5.47 | 1 / 4 | 1 / 4 | 1530 (1426) | 119 | 185 | 7 | 9969 |
| portrait | GroundFxDanger | 241 | 4.55 / 5.97 / 10.36 | 4.53 / 5.99 | 1 / 1 | 0 / 1 | 1719 (1611) | 128 | 214 | 9 | 10002 |
| portrait | GroundFxLv20 | 235 | 4.81 / 5.97 / 10.78 | 4.78 / 6.16 | 0 / 0 | 0 / 0 | 1396 (1293) | 117 | 184 | 8 | 10028 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fov50 | Natural W34 | 50.0° | 181 | 20 | 122 | - | - | - | [01_natural_w34.png](landscape_fov50/01_natural_w34.png) |
| landscape_fov44 | Natural W34 | 44.0° | 181 | 20 | 140 | - | - | - | [01_natural_w34.png](landscape_fov44/01_natural_w34.png) |
| landscape_fov40 | Natural W34 | 40.0° | 181 | 20 | 136 | - | - | - | [01_natural_w34.png](landscape_fov40/01_natural_w34.png) |
| landscape_dmg_full | Natural W34 | 50.0° | 204 | 5 | 130 | - | - | - | [01_natural_w34.png](landscape_dmg_full/01_natural_w34.png) |
| landscape_dmg_compact | Natural W34 | 50.0° | 202 | 12 | 130 | - | - | - | [01_natural_w34.png](landscape_dmg_compact/01_natural_w34.png) |
| landscape_dmg_off | Natural W34 | 50.0° | 198 | 0 | 111 | - | - | - | [01_natural_w34.png](landscape_dmg_off/01_natural_w34.png) |
| landscape_fov50 | Horde W34 | 50.0° | 110 | 10 | 131 | - | - | - | [02_horde_w34.png](landscape_fov50/02_horde_w34.png) |
| landscape_fov44 | Horde W34 | 44.0° | 110 | 10 | 147 | - | - | - | [02_horde_w34.png](landscape_fov44/02_horde_w34.png) |
| landscape_fov40 | Horde W34 | 40.0° | 110 | 10 | 163 | - | - | - | [02_horde_w34.png](landscape_fov40/02_horde_w34.png) |
| landscape_dmg_full | Horde W34 | 50.0° | 106 | 9 | 135 | - | - | - | [02_horde_w34.png](landscape_dmg_full/02_horde_w34.png) |
| landscape_dmg_compact | Horde W34 | 50.0° | 108 | 20 | 137 | - | - | - | [02_horde_w34.png](landscape_dmg_compact/02_horde_w34.png) |
| landscape_dmg_off | Horde W34 | 50.0° | 109 | 0 | 137 | - | - | - | [02_horde_w34.png](landscape_dmg_off/02_horde_w34.png) |
| landscape_fov50 | Boss | 50.0° | 27 | 10 | 133 | 153 | 72 | 0.96× | [03_boss.png](landscape_fov50/03_boss.png) |
| landscape_fov44 | Boss | 44.0° | 27 | 10 | 153 | 177 | 83 | 0.95× | [03_boss.png](landscape_fov44/03_boss.png) |
| landscape_fov40 | Boss | 40.0° | 27 | 10 | 173 | 176 | 83 | 0.84× | [03_boss.png](landscape_fov40/03_boss.png) |
| landscape_dmg_full | Boss | 50.0° | 30 | 10 | 118 | 149 | 70 | 1.07× | [03_boss.png](landscape_dmg_full/03_boss.png) |
| landscape_dmg_compact | Boss | 50.0° | 22 | 10 | 133 | 177 | 84 | 2.07× | [03_boss.png](landscape_dmg_compact/03_boss.png) |
| landscape_dmg_off | Boss | 50.0° | 28 | 0 | 135 | 187 | 88 | 2.78× | [03_boss.png](landscape_dmg_off/03_boss.png) |
| landscape_fov50 | Synergies Lv 20 | 50.0° | 61 | 20 | 134 | - | - | - | [04_synergy_lv20.png](landscape_fov50/04_synergy_lv20.png) |
| landscape_fov44 | Synergies Lv 20 | 44.0° | 41 | 20 | 155 | - | - | - | [04_synergy_lv20.png](landscape_fov44/04_synergy_lv20.png) |
| landscape_fov40 | Synergies Lv 20 | 40.0° | 101 | 20 | 172 | - | - | - | [04_synergy_lv20.png](landscape_fov40/04_synergy_lv20.png) |
| landscape_dmg_full | Synergies Lv 20 | 50.0° | 56 | 30 | 126 | - | - | - | [04_synergy_lv20.png](landscape_dmg_full/04_synergy_lv20.png) |
| landscape_dmg_compact | Synergies Lv 20 | 50.0° | 100 | 20 | 120 | - | - | - | [04_synergy_lv20.png](landscape_dmg_compact/04_synergy_lv20.png) |
| landscape_dmg_off | Synergies Lv 20 | 50.0° | 49 | 0 | 135 | - | - | - | [04_synergy_lv20.png](landscape_dmg_off/04_synergy_lv20.png) |
| landscape_fov50 | Barrels | 50.0° | 69 | 20 | 118 | - | - | - | [05_barrels.png](landscape_fov50/05_barrels.png) |
| landscape_fov44 | Barrels | 44.0° | 65 | 20 | 155 | - | - | - | [05_barrels.png](landscape_fov44/05_barrels.png) |
| landscape_fov40 | Barrels | 40.0° | 65 | 20 | 175 | - | - | - | [05_barrels.png](landscape_fov40/05_barrels.png) |
| landscape_dmg_full | Barrels | 50.0° | 39 | 30 | 111 | - | - | - | [05_barrels.png](landscape_dmg_full/05_barrels.png) |
| landscape_dmg_compact | Barrels | 50.0° | 38 | 20 | 134 | - | - | - | [05_barrels.png](landscape_dmg_compact/05_barrels.png) |
| landscape_dmg_off | Barrels | 50.0° | 68 | 0 | 122 | - | - | - | [05_barrels.png](landscape_dmg_off/05_barrels.png) |
| portrait | Natural W34 | 60.0° | 206 | 5 | 153 | - | - | - | [01_natural_w34.png](portrait/01_natural_w34.png) |
| portrait_dmg_full | Natural W34 | 60.0° | 210 | 8 | 183 | - | - | - | [01_natural_w34.png](portrait_dmg_full/01_natural_w34.png) |
| portrait_dmg_compact | Natural W34 | 60.0° | 208 | 11 | 149 | - | - | - | [01_natural_w34.png](portrait_dmg_compact/01_natural_w34.png) |
| portrait_dmg_off | Natural W34 | 60.0° | 204 | 0 | 198 | - | - | - | [01_natural_w34.png](portrait_dmg_off/01_natural_w34.png) |
| portrait | Horde W34 | 60.0° | 110 | 6 | 184 | - | - | - | [02_horde_w34.png](portrait/02_horde_w34.png) |
| portrait_dmg_full | Horde W34 | 60.0° | 78 | 30 | 196 | - | - | - | [02_horde_w34.png](portrait_dmg_full/02_horde_w34.png) |
| portrait_dmg_compact | Horde W34 | 60.0° | 110 | 1 | 198 | - | - | - | [02_horde_w34.png](portrait_dmg_compact/02_horde_w34.png) |
| portrait_dmg_off | Horde W34 | 60.0° | 107 | 0 | 197 | - | - | - | [02_horde_w34.png](portrait_dmg_off/02_horde_w34.png) |
| portrait | Boss | 60.0° | 23 | 8 | 177 | 172 | - | 1.04× | [03_boss.png](portrait/03_boss.png) |
| portrait_dmg_full | Boss | 60.0° | 29 | 9 | 189 | 190 | - | 0.84× | [03_boss.png](portrait_dmg_full/03_boss.png) |
| portrait_dmg_compact | Boss | 60.0° | 26 | 5 | 193 | 259 | - | 1.76× | [03_boss.png](portrait_dmg_compact/03_boss.png) |
| portrait_dmg_off | Boss | 60.0° | 26 | 0 | 200 | 239 | - | 1.45× | [03_boss.png](portrait_dmg_off/03_boss.png) |
| portrait | Synergies Lv 20 | 60.0° | 100 | 20 | 194 | - | - | - | [04_synergy_lv20.png](portrait/04_synergy_lv20.png) |
| portrait_dmg_full | Synergies Lv 20 | 60.0° | 10 | 30 | 159 | - | - | - | [04_synergy_lv20.png](portrait_dmg_full/04_synergy_lv20.png) |
| portrait_dmg_compact | Synergies Lv 20 | 60.0° | 13 | 20 | 177 | - | - | - | [04_synergy_lv20.png](portrait_dmg_compact/04_synergy_lv20.png) |
| portrait_dmg_off | Synergies Lv 20 | 60.0° | 36 | 0 | 169 | - | - | - | [04_synergy_lv20.png](portrait_dmg_off/04_synergy_lv20.png) |
| portrait | Barrels | 60.0° | 55 | 20 | 202 | - | - | - | [05_barrels.png](portrait/05_barrels.png) |
| portrait_dmg_full | Barrels | 60.0° | 53 | 30 | 193 | - | - | - | [05_barrels.png](portrait_dmg_full/05_barrels.png) |
| portrait_dmg_compact | Barrels | 60.0° | 70 | 20 | 187 | - | - | - | [05_barrels.png](portrait_dmg_compact/05_barrels.png) |
| portrait_dmg_off | Barrels | 60.0° | 54 | 0 | 168 | - | - | - | [05_barrels.png](portrait_dmg_off/05_barrels.png) |
| landscape_fov50 | GroundFxBase | 50.0° | 1 | 8 | 118 | - | - | - | [06_groundfx_lv1.png](landscape_fov50/06_groundfx_lv1.png) |
| landscape_fov44 | GroundFxBase | 44.0° | 1 | 8 | 136 | - | - | - | [06_groundfx_lv1.png](landscape_fov44/06_groundfx_lv1.png) |
| landscape_fov40 | GroundFxBase | 40.0° | 1 | 8 | 151 | - | - | - | [06_groundfx_lv1.png](landscape_fov40/06_groundfx_lv1.png) |
| landscape_fov50 | GroundFxDanger | 50.0° | 1 | 0 | 112 | 119 | 56 | 0.86× | [08_groundfx_danger.png](landscape_fov50/08_groundfx_danger.png) |
| landscape_fov44 | GroundFxDanger | 44.0° | 1 | 0 | 128 | 137 | 65 | 0.87× | [08_groundfx_danger.png](landscape_fov44/08_groundfx_danger.png) |
| landscape_fov40 | GroundFxDanger | 40.0° | 1 | 0 | 145 | 152 | 72 | 0.84× | [08_groundfx_danger.png](landscape_fov40/08_groundfx_danger.png) |
| landscape_fov50 | GroundFxLv20 | 50.0° | 0 | 0 | 139 | - | - | - | [07_groundfx_lv20_radius_x3.png](landscape_fov50/07_groundfx_lv20_radius_x3.png) |
| landscape_fov44 | GroundFxLv20 | 44.0° | 0 | 0 | 160 | - | - | - | [07_groundfx_lv20_radius_x3.png](landscape_fov44/07_groundfx_lv20_radius_x3.png) |
| landscape_fov40 | GroundFxLv20 | 40.0° | 0 | 0 | 177 | - | - | - | [07_groundfx_lv20_radius_x3.png](landscape_fov40/07_groundfx_lv20_radius_x3.png) |
| portrait | GroundFxBase | 60.0° | 4 | 1 | 179 | - | - | - | [06_groundfx_lv1.png](portrait/06_groundfx_lv1.png) |
| portrait | GroundFxDanger | 60.0° | 1 | 0 | 189 | 168 | - | 0.71× | [08_groundfx_danger.png](portrait/08_groundfx_danger.png) |
| portrait | GroundFxLv20 | 60.0° | 0 | 0 | 164 | - | - | - | [07_groundfx_lv20_radius_x3.png](portrait/07_groundfx_lv20_radius_x3.png) |

