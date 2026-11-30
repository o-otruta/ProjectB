# Visual Benchmark — after_19_7_3

- **Started (UTC):** 2026-11-30 17:05:55
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint19\after_19_7_3\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 252 | 5.14 / 6.20 / 17.48 | 5.12 / 6.30 | 193 / 204 | 16 / 20 | 2888 (2686) | 159 | 412 | 62 | 16140 |
| landscape | Horde W34 | 253 | 4.37 / 5.15 / 12.37 | 4.37 / 5.21 | 107 / 110 | 10 / 20 | 2576 (2407) | 158 | 348 | 18 | 10513 |
| landscape | Boss | 234 | 3.74 / 4.49 / 7.69 | 3.73 / 4.55 | 25 / 30 | 7 / 16 | 2578 (2390) | 144 | 378 | 35 | 10030 |
| landscape | Synergies Lv 20 | 246 | 5.15 / 8.63 / 14.49 | 5.23 / 8.51 | 67 / 110 | 20 / 20 | 5131 (4845) | 177 | 582 | 10 | 17604 |
| landscape | Barrels | 246 | 4.86 / 7.01 / 12.88 | 4.83 / 7.01 | 47 / 70 | 20 / 20 | 4511 (4161) | 173 | 502 | 12 | 22271 |
| portrait | Natural W34 | 251 | 4.94 / 5.78 / 12.55 | 4.91 / 5.98 | 196 / 205 | 15 / 20 | 2134 (1952) | 142 | 313 | 47 | 10835 |
| portrait | Horde W34 | 239 | 4.41 / 5.90 / 12.29 | 4.39 / 5.89 | 108 / 110 | 5 / 14 | 1830 (1698) | 137 | 234 | 3 | 10637 |
| portrait | Boss | 234 | 3.68 / 4.55 / 17.70 | 3.67 / 4.70 | 24 / 30 | 8 / 16 | 1963 (1796) | 124 | 305 | 23 | 16980 |
| portrait | Synergies Lv 20 | 248 | 5.04 / 7.13 / 13.39 | 4.96 / 7.75 | 69 / 110 | 20 / 20 | 3321 (3098) | 159 | 326 | 2 | 16536 |
| portrait | Barrels | 246 | 4.72 / 6.82 / 12.65 | 4.70 / 6.89 | 45 / 70 | 20 / 20 | 3340 (3094) | 167 | 331 | 2 | 15577 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Natural W34 | 50.0° | 191 | 20 | 134 | - | - | - | [01_natural_w34.png](landscape_fovcfg/01_natural_w34.png) |
| landscape_fovcfg | Horde W34 | 50.0° | 110 | 9 | 135 | - | - | - | [02_horde_w34.png](landscape_fovcfg/02_horde_w34.png) |
| landscape_fovcfg | Boss | 50.0° | 30 | 4 | 112 | 448 | 212 | 18.19× | [03_boss.png](landscape_fovcfg/03_boss.png) |
| landscape_fovcfg | Synergies Lv 20 | 50.0° | 29 | 20 | 117 | - | - | - | [04_synergy_lv20.png](landscape_fovcfg/04_synergy_lv20.png) |
| landscape_fovcfg | Barrels | 50.0° | 69 | 19 | 141 | - | - | - | [05_barrels.png](landscape_fovcfg/05_barrels.png) |
| portrait | Natural W34 | 60.0° | 197 | 8 | 193 | - | - | - | [01_natural_w34.png](portrait/01_natural_w34.png) |
| portrait | Horde W34 | 60.0° | 110 | 6 | 196 | - | - | - | [02_horde_w34.png](portrait/02_horde_w34.png) |
| portrait | Boss | 60.0° | 24 | 10 | 185 | 621 | - | 12.86× | [03_boss.png](portrait/03_boss.png) |
| portrait | Synergies Lv 20 | 60.0° | 81 | 20 | 199 | - | - | - | [04_synergy_lv20.png](portrait/04_synergy_lv20.png) |
| portrait | Barrels | 60.0° | 2 | 20 | 181 | - | - | - | [05_barrels.png](portrait/05_barrels.png) |

