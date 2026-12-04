# Visual Benchmark — after_20_9a

- **Started (UTC):** 2026-12-04 12:17:47
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint20\after_20_9a\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 248 | 5.21 / 6.96 / 15.29 | 5.18 / 7.22 | 189 / 202 | 17 / 20 | 2646 (2431) | 160 | 330 | 57 | 16347 |
| landscape | Horde W34 | 239 | 4.53 / 7.37 / 11.93 | 4.50 / 7.25 | 102 / 110 | 11 / 20 | 2120 (1958) | 144 | 274 | 11 | 10792 |
| landscape | Boss | 234 | 3.97 / 4.86 / 5.63 | 3.94 / 4.80 | 26 / 30 | 7 / 19 | 2000 (1795) | 148 | 309 | 32 | 10327 |
| landscape | Synergies Lv 20 | 248 | 5.50 / 9.23 / 1832.73 | 5.43 / 9.69 | 76 / 110 | 20 / 20 | 3759 (3450) | 165 | 431 | 9 | 212044 |
| landscape | Barrels | 248 | 4.86 / 6.98 / 14.86 | 4.84 / 7.02 | 42 / 70 | 20 / 20 | 3783 (3509) | 159 | 421 | 10 | 15254 |
| portrait | Natural W34 | 251 | 5.14 / 7.81 / 10.53 | 5.14 / 7.61 | 201 / 214 | 9 / 20 | 1726 (1567) | 140 | 197 | 35 | 10200 |
| portrait | Horde W34 | 239 | 4.40 / 5.41 / 12.17 | 4.36 / 5.26 | 107 / 110 | 7 / 20 | 1355 (1226) | 132 | 153 | 3 | 10647 |
| portrait | Boss | 234 | 3.84 / 4.68 / 16.59 | 3.81 / 4.74 | 26 / 30 | 5 / 13 | 1417 (1227) | 137 | 243 | 29 | 16745 |
| portrait | Synergies Lv 20 | 248 | 5.05 / 7.37 / 13.52 | 5.00 / 7.40 | 72 / 110 | 20 / 20 | 2847 (2595) | 159 | 278 | 7 | 15955 |
| portrait | Barrels | 247 | 4.91 / 7.62 / 75.40 | 4.89 / 7.72 | 42 / 70 | 20 / 20 | 2805 (2558) | 155 | 246 | 6 | 66621 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Natural W34 | 32.5° | 161 | 20 | 122 | - | - | - | [01_natural_w34.png](landscape_fovcfg/01_natural_w34.png) |
| landscape_fovcfg | Horde W34 | 32.5° | 100 | 14 | 129 | - | - | - | [02_horde_w34.png](landscape_fovcfg/02_horde_w34.png) |
| landscape_fovcfg | Boss | 32.5° | 29 | 2 | 125 | 471 | 222 | 14.62× | [03_boss.png](landscape_fovcfg/03_boss.png) |
| landscape_fovcfg | Synergies Lv 20 | 32.5° | 63 | 20 | 134 | - | - | - | [04_synergy_lv20.png](landscape_fovcfg/04_synergy_lv20.png) |
| landscape_fovcfg | Barrels | 32.5° | 41 | 20 | 127 | - | - | - | [05_barrels.png](landscape_fovcfg/05_barrels.png) |
| portrait | Natural W34 | 39.0° | 193 | 16 | 195 | - | - | - | [01_natural_w34.png](portrait/01_natural_w34.png) |
| portrait | Horde W34 | 39.0° | 110 | 3 | 190 | - | - | - | [02_horde_w34.png](portrait/02_horde_w34.png) |
| portrait | Boss | 39.0° | 30 | 1 | 163 | 635 | - | 15.99× | [03_boss.png](portrait/03_boss.png) |
| portrait | Synergies Lv 20 | 39.0° | 57 | 20 | 199 | - | - | - | [04_synergy_lv20.png](portrait/04_synergy_lv20.png) |
| portrait | Barrels | 39.0° | 24 | 20 | 195 | - | - | - | [05_barrels.png](portrait/05_barrels.png) |
