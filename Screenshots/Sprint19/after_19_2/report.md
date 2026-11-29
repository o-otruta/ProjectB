# Visual Benchmark — after_19_2

- **Started (UTC):** 2026-11-29 19:47:13
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint19\after_19_2\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 239 | 7.66 / 9.44 / 11.31 | 7.64 / 9.45 | 202 / 214 | 17 / 69 | 3313 (3159) | 139 | 483 | 52 | 11042 |
| landscape | Horde W34 | 244 | 6.78 / 8.27 / 26.04 | 6.68 / 8.34 | 105 / 110 | 28 / 68 | 2448 (2295) | 143 | 377 | 9 | 17346 |
| landscape | Boss | 232 | 5.68 / 7.23 / 9.25 | 5.67 / 7.28 | 26 / 30 | 17 / 35 | 2518 (2388) | 134 | 333 | 15 | 10369 |
| landscape | Synergies Lv 20 | 232 | 7.62 / 14.83 / 22.94 | 7.18 / 16.88 | 68 / 110 | 80 / 80 | 3341 (3054) | 166 | 439 | 5 | 19018 |
| landscape | Barrels | 236 | 7.19 / 12.48 / 20.10 | 6.92 / 14.53 | 40 / 70 | 80 / 80 | 3353 (3067) | 161 | 445 | 9 | 17042 |
| portrait | Natural W34 | 239 | 7.36 / 8.92 / 13.17 | 7.30 / 8.98 | 178 / 197 | 30 / 72 | 2002 (1842) | 123 | 273 | 54 | 10574 |
| portrait | Horde W34 | 245 | 7.24 / 8.92 / 12.54 | 7.17 / 8.97 | 94 / 110 | 49 / 80 | 2264 (2078) | 149 | 325 | 10 | 10555 |
| portrait | Boss | 234 | 5.22 / 6.26 / 6.93 | 5.22 / 6.39 | 27 / 30 | 14 / 28 | 1630 (1503) | 125 | 229 | 9 | 9799 |
| portrait | Synergies Lv 20 | 234 | 7.68 / 15.04 / 20.71 | 7.44 / 16.82 | 68 / 110 | 80 / 80 | 2639 (2410) | 159 | 348 | 6 | 19154 |
| portrait | Barrels | 239 | 6.92 / 11.79 / 19.00 | 6.79 / 13.06 | 42 / 70 | 80 / 80 | 2579 (2332) | 152 | 316 | 5 | 15786 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fov50 | Natural W34 | 50.0° | 192 | 20 | 133 | - | - | - | [01_natural_w34.png](landscape_fov50/01_natural_w34.png) |
| landscape_fov44 | Natural W34 | 44.0° | 192 | 20 | 154 | - | - | - | [01_natural_w34.png](landscape_fov44/01_natural_w34.png) |
| landscape_fov40 | Natural W34 | 40.0° | 192 | 20 | 170 | - | - | - | [01_natural_w34.png](landscape_fov40/01_natural_w34.png) |
| landscape_fov50 | Horde W34 | 50.0° | 110 | 23 | 126 | - | - | - | [02_horde_w34.png](landscape_fov50/02_horde_w34.png) |
| landscape_fov44 | Horde W34 | 44.0° | 110 | 23 | 161 | - | - | - | [02_horde_w34.png](landscape_fov44/02_horde_w34.png) |
| landscape_fov40 | Horde W34 | 40.0° | 110 | 23 | 179 | - | - | - | [02_horde_w34.png](landscape_fov40/02_horde_w34.png) |
| landscape_fov50 | Boss | 50.0° | 26 | 27 | 133 | 146 | 69 | 1.00× | [03_boss.png](landscape_fov50/03_boss.png) |
| landscape_fov44 | Boss | 44.0° | 26 | 26 | 153 | 169 | 80 | 1.01× | [03_boss.png](landscape_fov44/03_boss.png) |
| landscape_fov40 | Boss | 40.0° | 26 | 27 | 169 | 187 | 88 | 1.03× | [03_boss.png](landscape_fov40/03_boss.png) |
| landscape_fov50 | Synergies Lv 20 | 50.0° | 81 | 80 | 139 | - | - | - | [04_synergy_lv20.png](landscape_fov50/04_synergy_lv20.png) |
| landscape_fov44 | Synergies Lv 20 | 44.0° | 81 | 80 | 156 | - | - | - | [04_synergy_lv20.png](landscape_fov44/04_synergy_lv20.png) |
| landscape_fov40 | Synergies Lv 20 | 40.0° | 110 | 80 | 173 | - | - | - | [04_synergy_lv20.png](landscape_fov40/04_synergy_lv20.png) |
| landscape_fov50 | Barrels | 50.0° | 41 | 80 | 136 | - | - | - | [05_barrels.png](landscape_fov50/05_barrels.png) |
| landscape_fov44 | Barrels | 44.0° | 41 | 80 | 158 | - | - | - | [05_barrels.png](landscape_fov44/05_barrels.png) |
| landscape_fov40 | Barrels | 40.0° | 41 | 80 | 169 | - | - | - | [05_barrels.png](landscape_fov40/05_barrels.png) |
| portrait | Natural W34 | 60.0° | 186 | 35 | 155 | - | - | - | [01_natural_w34.png](portrait/01_natural_w34.png) |
| portrait | Horde W34 | 60.0° | 109 | 46 | 194 | - | - | - | [02_horde_w34.png](portrait/02_horde_w34.png) |
| portrait | Boss | 60.0° | 27 | 19 | 193 | 189 | - | 0.95× | [03_boss.png](portrait/03_boss.png) |
| portrait | Synergies Lv 20 | 60.0° | 96 | 80 | 195 | - | - | - | [04_synergy_lv20.png](portrait/04_synergy_lv20.png) |
| portrait | Barrels | 60.0° | 69 | 80 | 184 | - | - | - | [05_barrels.png](portrait/05_barrels.png) |

