# Visual Benchmark — after_19_5

- **Started (UTC):** 2026-11-30 08:44:03
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint19\after_19_5\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 239 | 4.74 / 5.85 / 13.61 | 4.72 / 5.89 | 197 / 208 | 13 / 20 | 3412 (3243) | 149 | 509 | 69 | 10647 |
| landscape | Horde W34 | 253 | 4.14 / 5.26 / 7.37 | 4.15 / 5.26 | 106 / 110 | 11 / 20 | 2463 (2306) | 157 | 342 | 18 | 10187 |
| landscape | Boss | 234 | 3.69 / 4.61 / 6.99 | 3.68 / 4.57 | 28 / 30 | 8 / 20 | 2470 (2334) | 143 | 309 | 14 | 9928 |
| landscape | Synergies Lv 20 | 248 | 4.60 / 7.43 / 12.54 | 4.65 / 7.59 | 61 / 110 | 20 / 20 | 4267 (4007) | 166 | 423 | 5 | 17643 |
| landscape | Barrels | 249 | 4.54 / 6.90 / 15.18 | 4.48 / 6.80 | 43 / 70 | 20 / 20 | 4068 (3760) | 170 | 436 | 5 | 15532 |
| portrait | Natural W34 | 252 | 4.64 / 6.06 / 11.05 | 4.63 / 5.86 | 197 / 210 | 13 / 20 | 2161 (2033) | 130 | 306 | 24 | 10272 |
| portrait | Horde W34 | 254 | 4.00 / 5.26 / 6.48 | 3.96 / 5.21 | 105 / 110 | 8 / 20 | 1936 (1797) | 134 | 265 | 6 | 9736 |
| portrait | Boss | 234 | 3.87 / 4.78 / 12.85 | 3.87 / 4.82 | 24 / 30 | 8 / 20 | 1847 (1722) | 131 | 243 | 6 | 10134 |
| portrait | Synergies Lv 20 | 247 | 4.75 / 8.45 / 13.77 | 4.77 / 8.23 | 58 / 110 | 20 / 20 | 3291 (3043) | 154 | 368 | 5 | 17567 |
| portrait | Barrels | 249 | 4.42 / 6.69 / 13.01 | 4.44 / 6.94 | 37 / 70 | 20 / 20 | 3270 (3007) | 158 | 340 | 5 | 15927 |
| landscape | GroundFxBase | 234 | 3.17 / 4.16 / 5.13 | 3.15 / 4.16 | 3 / 8 | 2 / 4 | 2166 (2044) | 131 | 274 | 16 | 9667 |
| landscape | GroundFxDanger | 234 | 3.09 / 4.16 / 5.52 | 3.08 / 4.18 | 1 / 1 | 0 / 1 | 2640 (2518) | 127 | 334 | 16 | 9709 |
| landscape | GroundFxLv20 | 234 | 3.22 / 4.01 / 7.00 | 3.21 / 4.04 | 0 / 0 | 0 / 0 | 2245 (2120) | 131 | 274 | 13 | 9609 |
| portrait | GroundFxBase | 234 | 3.05 / 3.87 / 7.81 | 3.04 / 3.87 | 2 / 7 | 2 / 5 | 1618 (1513) | 123 | 193 | 8 | 9713 |
| portrait | GroundFxDanger | 234 | 2.99 / 3.75 / 16.09 | 2.96 / 3.80 | 1 / 1 | 0 / 1 | 1633 (1518) | 124 | 203 | 13 | 16428 |
| portrait | GroundFxLv20 | 234 | 2.98 / 3.77 / 5.21 | 2.99 / 3.70 | 0 / 0 | 0 / 0 | 1655 (1535) | 128 | 200 | 10 | 9617 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fov50 | Natural W34 | 50.0° | 192 | 19 | 129 | - | - | - | [01_natural_w34.png](landscape_fov50/01_natural_w34.png) |
| landscape_fov50 | Horde W34 | 50.0° | 101 | 9 | 121 | - | - | - | [02_horde_w34.png](landscape_fov50/02_horde_w34.png) |
| landscape_fov50 | Boss | 50.0° | 30 | 9 | 130 | 147 | 69 | 0.99× | [03_boss.png](landscape_fov50/03_boss.png) |
| landscape_fov50 | Synergies Lv 20 | 50.0° | 46 | 20 | 129 | - | - | - | [04_synergy_lv20.png](landscape_fov50/04_synergy_lv20.png) |
| landscape_fov50 | Barrels | 50.0° | 10 | 20 | 139 | - | - | - | [05_barrels.png](landscape_fov50/05_barrels.png) |
| portrait | Natural W34 | 60.0° | 200 | 18 | 170 | - | - | - | [01_natural_w34.png](portrait/01_natural_w34.png) |
| portrait | Horde W34 | 60.0° | 110 | 9 | 194 | - | - | - | [02_horde_w34.png](portrait/02_horde_w34.png) |
| portrait | Boss | 60.0° | 24 | 6 | 194 | 211 | - | 0.86× | [03_boss.png](portrait/03_boss.png) |
| portrait | Synergies Lv 20 | 60.0° | 57 | 20 | 183 | - | - | - | [04_synergy_lv20.png](portrait/04_synergy_lv20.png) |
| portrait | Barrels | 60.0° | 57 | 20 | 194 | - | - | - | [05_barrels.png](portrait/05_barrels.png) |
| landscape_fov50 | GroundFxBase | 50.0° | 8 | 1 | 137 | - | - | - | [06_groundfx_lv1.png](landscape_fov50/06_groundfx_lv1.png) |
| landscape_fov50 | GroundFxDanger | 50.0° | 1 | 0 | 125 | 118 | 56 | 0.88× | [08_groundfx_danger.png](landscape_fov50/08_groundfx_danger.png) |
| landscape_fov50 | GroundFxLv20 | 50.0° | 0 | 0 | 130 | - | - | - | [07_groundfx_lv20_radius_x3.png](landscape_fov50/07_groundfx_lv20_radius_x3.png) |
| portrait | GroundFxBase | 60.0° | 7 | 4 | 189 | - | - | - | [06_groundfx_lv1.png](portrait/06_groundfx_lv1.png) |
| portrait | GroundFxDanger | 60.0° | 1 | 0 | 175 | 171 | - | 0.94× | [08_groundfx_danger.png](portrait/08_groundfx_danger.png) |
| portrait | GroundFxLv20 | 60.0° | 0 | 0 | 177 | - | - | - | [07_groundfx_lv20_radius_x3.png](portrait/07_groundfx_lv20_radius_x3.png) |

