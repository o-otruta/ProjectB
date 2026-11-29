# Visual Benchmark — after_19_1

- **Started (UTC):** 2026-11-29 12:23:37
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** [telemetry](telemetry/)

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 239 | 3.58 / 4.79 / 14.27 | 3.57 / 4.65 | 12 / 18 | 11 / 24 | 2209 (2064) | 148 | 290 | 28 | 10950 |
| landscape | Horde W34 | 248 | 4.51 / 5.85 / 17.77 | 4.46 / 5.77 | 99 / 110 | 30 / 80 | 2417 (2242) | 147 | 340 | 74 | 17666 |
| landscape | Boss | 232 | 3.93 / 5.56 / 11.46 | 3.91 / 5.40 | 26 / 30 | 18 / 37 | 2332 (2200) | 142 | 314 | 115 | 10449 |
| landscape | Synergies Lv 20 | 241 | 5.71 / 12.58 / 17.33 | 5.79 / 14.77 | 61 / 110 | 80 / 80 | 4068 (3754) | 172 | 650 | 522 | 19361 |
| landscape | Barrels | 248 | 5.03 / 12.25 / 16.29 | 4.84 / 14.50 | 41 / 70 | 80 / 80 | 3919 (3636) | 174 | 590 | 654 | 16095 |
| portrait | Natural W34 | 250 | 3.78 / 5.13 / 11.75 | 3.76 / 5.03 | 16 / 22 | 24 / 47 | 1588 (1453) | 133 | 202 | 21 | 11283 |
| portrait | Horde W34 | 248 | 4.32 / 5.53 / 11.92 | 4.32 / 5.69 | 102 / 110 | 25 / 66 | 2125 (1976) | 146 | 280 | 39 | 10644 |
| portrait | Boss | 234 | 3.69 / 4.57 / 10.91 | 3.65 / 4.50 | 26 / 30 | 17 / 36 | 1599 (1464) | 132 | 223 | 36 | 9928 |
| portrait | Synergies Lv 20 | 241 | 5.50 / 12.35 / 13.84 | 5.42 / 14.39 | 60 / 110 | 80 / 80 | 3135 (2890) | 158 | 447 | 286 | 20327 |
| portrait | Barrels | 241 | 5.24 / 11.42 / 14.48 | 5.01 / 13.18 | 42 / 70 | 80 / 80 | 3099 (2805) | 156 | 450 | 405 | 18057 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fov50 | Natural W34 | 50.0° | 17 | 21 | 128 | - | - | - | [01_natural_w34.png](landscape_fov50/01_natural_w34.png) |
| landscape_fov44 | Natural W34 | 44.0° | 17 | 21 | 141 | - | - | - | [01_natural_w34.png](landscape_fov44/01_natural_w34.png) |
| landscape_fov40 | Natural W34 | 40.0° | 17 | 21 | 170 | - | - | - | [01_natural_w34.png](landscape_fov40/01_natural_w34.png) |
| landscape_fov50 | Horde W34 | 50.0° | 110 | 26 | 128 | - | - | - | [02_horde_w34.png](landscape_fov50/02_horde_w34.png) |
| landscape_fov44 | Horde W34 | 44.0° | 110 | 23 | 160 | - | - | - | [02_horde_w34.png](landscape_fov44/02_horde_w34.png) |
| landscape_fov40 | Horde W34 | 40.0° | 110 | 23 | 178 | - | - | - | [02_horde_w34.png](landscape_fov40/02_horde_w34.png) |
| landscape_fov50 | Boss | 50.0° | 28 | 26 | 121 | 139 | 66 | 1.02× | [03_boss.png](landscape_fov50/03_boss.png) |
| landscape_fov44 | Boss | 44.0° | 28 | 21 | 143 | 146 | 69 | 0.79× | [03_boss.png](landscape_fov44/03_boss.png) |
| landscape_fov40 | Boss | 40.0° | 28 | 22 | 161 | 162 | 76 | 0.76× | [03_boss.png](landscape_fov40/03_boss.png) |
| landscape_fov50 | Synergies Lv 20 | 50.0° | 67 | 80 | 134 | - | - | - | [04_synergy_lv20.png](landscape_fov50/04_synergy_lv20.png) |
| landscape_fov44 | Synergies Lv 20 | 44.0° | 51 | 80 | 148 | - | - | - | [04_synergy_lv20.png](landscape_fov44/04_synergy_lv20.png) |
| landscape_fov40 | Synergies Lv 20 | 40.0° | 110 | 80 | 164 | - | - | - | [04_synergy_lv20.png](landscape_fov40/04_synergy_lv20.png) |
| landscape_fov50 | Barrels | 50.0° | 68 | 80 | 141 | - | - | - | [05_barrels.png](landscape_fov50/05_barrels.png) |
| landscape_fov44 | Barrels | 44.0° | 68 | 80 | 162 | - | - | - | [05_barrels.png](landscape_fov44/05_barrels.png) |
| landscape_fov40 | Barrels | 40.0° | 53 | 80 | 174 | - | - | - | [05_barrels.png](landscape_fov40/05_barrels.png) |
| portrait | Natural W34 | 60.0° | 19 | 21 | 188 | - | - | - | [01_natural_w34.png](portrait/01_natural_w34.png) |
| portrait | Horde W34 | 60.0° | 110 | 24 | 173 | - | - | - | [02_horde_w34.png](portrait/02_horde_w34.png) |
| portrait | Boss | 60.0° | 20 | 26 | 150 | 221 | - | 1.63× | [03_boss.png](portrait/03_boss.png) |
| portrait | Synergies Lv 20 | 60.0° | 47 | 80 | 194 | - | - | - | [04_synergy_lv20.png](portrait/04_synergy_lv20.png) |
| portrait | Barrels | 60.0° | 68 | 80 | 185 | - | - | - | [05_barrels.png](portrait/05_barrels.png) |

