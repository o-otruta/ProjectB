# Visual Benchmark — after

- **Started (UTC):** 2026-12-04 11:42:31
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint20\after\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 252 | 5.08 / 6.19 / 15.26 | 5.05 / 6.27 | 196 / 209 | 13 / 20 | 2553 (2339) | 164 | 346 | 54 | 16280 |
| landscape | Horde W34 | 239 | 4.64 / 6.25 / 12.61 | 4.64 / 6.19 | 104 / 110 | 9 / 20 | 2108 (1953) | 148 | 285 | 11 | 10514 |
| landscape | Boss | 234 | 3.96 / 4.69 / 6.10 | 3.92 / 4.73 | 27 / 30 | 7 / 20 | 2164 (1966) | 153 | 326 | 32 | 10231 |
| landscape | Synergies Lv 20 | 246 | 5.30 / 8.20 / 13.90 | 5.25 / 8.44 | 82 / 110 | 20 / 20 | 4052 (3796) | 158 | 435 | 9 | 17328 |
| landscape | Barrels | 246 | 4.73 / 6.45 / 13.41 | 4.77 / 6.37 | 46 / 70 | 20 / 20 | 3387 (3112) | 156 | 318 | 10 | 14992 |
| portrait | Natural W34 | 251 | 4.98 / 5.74 / 8.20 | 4.97 / 5.92 | 200 / 213 | 13 / 20 | 1552 (1384) | 137 | 188 | 30 | 9821 |
| portrait | Horde W34 | 239 | 4.38 / 5.03 / 6.11 | 4.36 / 5.08 | 106 / 110 | 8 / 19 | 1364 (1212) | 149 | 197 | 9 | 9728 |
| portrait | Boss | 234 | 3.84 / 4.51 / 5.48 | 3.82 / 4.45 | 26 / 30 | 9 / 19 | 1492 (1309) | 140 | 251 | 26 | 9653 |
| portrait | Synergies Lv 20 | 244 | 5.23 / 11.68 / 18.94 | 5.34 / 11.48 | 51 / 110 | 20 / 20 | 2968 (2717) | 155 | 305 | 6 | 18322 |
| portrait | Barrels | 248 | 4.72 / 7.41 / 13.44 | 4.74 / 7.48 | 35 / 70 | 20 / 20 | 2437 (2197) | 155 | 242 | 6 | 16200 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Natural W34 | 32.5° | 185 | 20 | 120 | - | - | - | [01_natural_w34.png](landscape_fovcfg/01_natural_w34.png) |
| landscape_fovcfg | Horde W34 | 32.5° | 91 | 20 | 136 | - | - | - | [02_horde_w34.png](landscape_fovcfg/02_horde_w34.png) |
| landscape_fovcfg | Boss | 32.5° | 29 | 6 | 114 | 452 | 214 | 16.64× | [03_boss.png](landscape_fovcfg/03_boss.png) |
| landscape_fovcfg | Synergies Lv 20 | 32.5° | 91 | 20 | 139 | - | - | - | [04_synergy_lv20.png](landscape_fovcfg/04_synergy_lv20.png) |
| landscape_fovcfg | Barrels | 32.5° | 59 | 20 | 105 | - | - | - | [05_barrels.png](landscape_fovcfg/05_barrels.png) |
| portrait | Natural W34 | 39.0° | 196 | 17 | 195 | - | - | - | [01_natural_w34.png](portrait/01_natural_w34.png) |
| portrait | Horde W34 | 39.0° | 110 | 16 | 191 | - | - | - | [02_horde_w34.png](portrait/02_horde_w34.png) |
| portrait | Boss | 39.0° | 28 | 6 | 152 | 604 | - | 14.27× | [03_boss.png](portrait/03_boss.png) |
| portrait | Synergies Lv 20 | 39.0° | 0 | 20 | 176 | - | - | - | [04_synergy_lv20.png](portrait/04_synergy_lv20.png) |
| portrait | Barrels | 39.0° | 59 | 20 | 165 | - | - | - | [05_barrels.png](portrait/05_barrels.png) |

