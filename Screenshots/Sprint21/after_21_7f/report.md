# Visual Benchmark — after_21_7f

- **Started (UTC):** 2026-12-08 04:30:53
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint21\after_21_7f\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

Draw calls count every drawn object, including the ones merged into an instanced batch (in brackets: instanced). Submitted = calls actually sent to the GPU, merged draws excluded: compare this one for render cost, because each visible pickup or enemy adds to the first number while its batch stays one call.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | Submitted | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 251 | 4.98 / 5.85 / 6.72 | 4.96 / 5.94 | 194 / 207 | 15 / 20 | 1175 (1002) | 272 | 130 | 166 | 58 | 10546 |
| landscape | Horde W34 | 239 | 4.25 / 5.23 / 13.76 | 4.22 / 5.28 | 104 / 110 | 11 / 20 | 794 (663) | 195 | 124 | 130 | 7 | 12055 |
| landscape | Boss | 246 | 3.70 / 4.84 / 6.53 | 3.67 / 4.95 | 27 / 30 | 6 / 17 | 671 (493) | 230 | 127 | 176 | 25 | 10054 |
| landscape | Reactions Lv 20 | 248 | 5.34 / 9.39 / 14.71 | 5.39 / 9.27 | 53 / 104 | 20 / 20 | 2643 (2477) | 239 | 132 | 268 | 4 | 21788 |
| landscape | Barrels | 248 | 4.87 / 8.27 / 13.72 | 5.01 / 7.76 | 26 / 64 | 20 / 20 | 2715 (2514) | 253 | 132 | 273 | 6 | 19912 |
| portrait | Natural W34 | 251 | 4.82 / 5.74 / 6.89 | 4.72 / 5.96 | 190 / 203 | 15 / 20 | 934 (780) | 222 | 120 | 110 | 64 | 10579 |
| portrait | Horde W34 | 249 | 4.59 / 6.82 / 12.00 | 4.55 / 7.30 | 101 / 110 | 11 / 20 | 913 (781) | 217 | 128 | 158 | 8 | 12388 |
| portrait | Boss | 234 | 3.60 / 4.39 / 5.29 | 3.61 / 4.40 | 28 / 30 | 6 / 20 | 710 (550) | 217 | 116 | 162 | 24 | 10217 |
| portrait | Reactions Lv 20 | 250 | 4.64 / 7.74 / 13.50 | 4.67 / 7.53 | 46 / 108 | 20 / 20 | 1845 (1683) | 208 | 133 | 147 | 1 | 19587 |
| portrait | Barrels | 247 | 4.99 / 7.80 / 18.91 | 5.06 / 7.77 | 26 / 68 | 20 / 20 | 2232 (2058) | 220 | 136 | 185 | 3 | 20136 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Natural W34 | 32.5° | 202 | 10 | 122 | - | - | - | [01_natural_w34.png](landscape_fovcfg/01_natural_w34.png) |
| landscape_fovcfg | Horde W34 | 32.5° | 110 | 1 | 126 | - | - | - | [02_horde_w34.png](landscape_fovcfg/02_horde_w34.png) |
| landscape_fovcfg | Boss | 32.5° | 28 | 3 | 124 | 506 | 239 | 20.13× | [03_boss.png](landscape_fovcfg/03_boss.png) |
| landscape_fovcfg | Reactions Lv 20 | 32.5° | 45 | 20 | 126 | - | - | - | [04_reactions_lv20.png](landscape_fovcfg/04_reactions_lv20.png) |
| landscape_fovcfg | Barrels | 32.5° | 35 | 20 | 114 | - | - | - | [05_barrels.png](landscape_fovcfg/05_barrels.png) |
| portrait | Natural W34 | 39.0° | 185 | 14 | 185 | - | - | - | [01_natural_w34.png](portrait/01_natural_w34.png) |
| portrait | Horde W34 | 39.0° | 110 | 3 | 194 | - | - | - | [02_horde_w34.png](portrait/02_horde_w34.png) |
| portrait | Boss | 39.0° | 30 | 2 | 179 | 698 | - | 16.79× | [03_boss.png](portrait/03_boss.png) |
| portrait | Reactions Lv 20 | 39.0° | 93 | 20 | 185 | - | - | - | [04_reactions_lv20.png](portrait/04_reactions_lv20.png) |
| portrait | Barrels | 39.1° | 37 | 20 | 200 | - | - | - | [05_barrels.png](portrait/05_barrels.png) |

