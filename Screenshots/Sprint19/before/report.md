# Visual Benchmark — before

- **Started (UTC):** 2026-11-29 10:36:05
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint19\before\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 239 | 3.65 / 4.87 / 14.94 | 3.63 / 5.34 | 12 / 25 | 13 / 40 | 1944 (1809) | 133 | 256 | 41 | 11000 |
| landscape | Horde W34 | 239 | 4.93 / 7.36 / 1480.44 | 4.94 / 7.42 | 103 / 110 | 39 / 80 | 2811 (2641) | 153 | 532 | 231 | 212783 |
| landscape | Boss | 232 | 3.80 / 4.97 / 11.54 | 3.81 / 5.10 | 27 / 30 | 18 / 44 | 2337 (2192) | 139 | 326 | 96 | 10404 |
| landscape | Synergies Lv 20 | 241 | 5.74 / 12.45 / 15.78 | 5.49 / 14.28 | 68 / 110 | 80 / 80 | 4286 (4004) | 174 | 747 | 723 | 25766 |
| landscape | Barrels | 241 | 5.49 / 12.09 / 16.55 | 5.36 / 13.35 | 39 / 70 | 80 / 80 | 4596 (4262) | 170 | 774 | 925 | 18365 |
| portrait | Natural W34 | 250 | 3.67 / 4.46 / 11.67 | 3.66 / 4.50 | 23 / 30 | 28 / 55 | 2066 (1881) | 138 | 258 | 55 | 10414 |
| portrait | Horde W34 | 239 | 4.99 / 6.52 / 12.45 | 4.97 / 6.64 | 96 / 110 | 56 / 80 | 2320 (2116) | 140 | 338 | 139 | 12507 |
| portrait | Boss | 234 | 3.71 / 4.61 / 11.41 | 3.73 / 4.72 | 22 / 30 | 23 / 44 | 1821 (1664) | 129 | 237 | 91 | 10286 |
| portrait | Synergies Lv 20 | 235 | 6.10 / 13.33 / 69.57 | 6.13 / 15.23 | 48 / 108 | 80 / 80 | 3843 (3473) | 177 | 640 | 747 | 66196 |
| portrait | Barrels | 265 | 5.30 / 11.37 / 25.11 | 5.36 / 13.40 | 34 / 70 | 80 / 80 | 3090 (2720) | 164 | 435 | 262 | 18002 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fov50 | Natural W34 | 50.0° | 13 | 3 | 120 | - | - | - | [01_natural_w34.png](landscape_fov50/01_natural_w34.png) |
| landscape_fov44 | Natural W34 | 44.0° | 13 | 3 | 146 | - | - | - | [01_natural_w34.png](landscape_fov44/01_natural_w34.png) |
| landscape_fov40 | Natural W34 | 40.0° | 13 | 2 | 169 | - | - | - | [01_natural_w34.png](landscape_fov40/01_natural_w34.png) |
| landscape_fov50 | Horde W34 | 50.0° | 110 | 38 | 134 | - | - | - | [02_horde_w34.png](landscape_fov50/02_horde_w34.png) |
| landscape_fov44 | Horde W34 | 44.0° | 110 | 33 | 158 | - | - | - | [02_horde_w34.png](landscape_fov44/02_horde_w34.png) |
| landscape_fov40 | Horde W34 | 40.0° | 110 | 33 | 175 | - | - | - | [02_horde_w34.png](landscape_fov40/02_horde_w34.png) |
| landscape_fov50 | Boss | 50.0° | 28 | 16 | 117 | 153 | 72 | 1.75× | [03_boss.png](landscape_fov50/03_boss.png) |
| landscape_fov44 | Boss | 44.0° | 28 | 16 | 141 | 177 | 83 | 1.52× | [03_boss.png](landscape_fov44/03_boss.png) |
| landscape_fov40 | Boss | 40.0° | 28 | 19 | 161 | 189 | 89 | 1.04× | [03_boss.png](landscape_fov40/03_boss.png) |
| landscape_fov50 | Synergies Lv 20 | 50.0° | 65 | 80 | 136 | - | - | - | [04_synergy_lv20.png](landscape_fov50/04_synergy_lv20.png) |
| landscape_fov44 | Synergies Lv 20 | 44.0° | 47 | 80 | 151 | - | - | - | [04_synergy_lv20.png](landscape_fov44/04_synergy_lv20.png) |
| landscape_fov40 | Synergies Lv 20 | 40.0° | 92 | 80 | 168 | - | - | - | [04_synergy_lv20.png](landscape_fov40/04_synergy_lv20.png) |
| landscape_fov50 | Barrels | 50.0° | 10 | 80 | 129 | - | - | - | [05_barrels.png](landscape_fov50/05_barrels.png) |
| landscape_fov44 | Barrels | 44.0° | 10 | 80 | 155 | - | - | - | [05_barrels.png](landscape_fov44/05_barrels.png) |
| landscape_fov40 | Barrels | 40.0° | 10 | 80 | 169 | - | - | - | [05_barrels.png](landscape_fov40/05_barrels.png) |
| portrait | Natural W34 | 60.0° | 17 | 30 | 194 | - | - | - | [01_natural_w34.png](portrait/01_natural_w34.png) |
| portrait | Horde W34 | 60.0° | 110 | 20 | 195 | - | - | - | [02_horde_w34.png](portrait/02_horde_w34.png) |
| portrait | Boss | 60.0° | 24 | 29 | 194 | 181 | - | 0.77× | [03_boss.png](portrait/03_boss.png) |
| portrait | Synergies Lv 20 | 60.0° | 45 | 80 | 192 | - | - | - | [04_synergy_lv20.png](portrait/04_synergy_lv20.png) |
| portrait | Barrels | 60.0° | 66 | 80 | 175 | - | - | - | [05_barrels.png](portrait/05_barrels.png) |

