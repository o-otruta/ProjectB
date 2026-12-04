# Visual Benchmark — after_20_5

- **Started (UTC):** 2026-12-04 11:21:51
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint20\after_20_5\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 248 | 5.30 / 7.84 / 14.60 | 5.31 / 8.03 | 194 / 209 | 15 / 20 | 2660 (2444) | 158 | 356 | 51 | 15554 |
| landscape | Horde W34 | 239 | 4.42 / 5.30 / 6.85 | 4.37 / 5.34 | 103 / 110 | 11 / 20 | 1865 (1713) | 140 | 253 | 8 | 10100 |
| landscape | Boss | 234 | 3.95 / 5.05 / 9.49 | 3.94 / 4.98 | 26 / 30 | 6 / 12 | 2025 (1824) | 144 | 312 | 26 | 9899 |
| landscape | Synergies Lv 20 | 247 | 5.30 / 8.83 / 14.08 | 5.27 / 8.66 | 74 / 110 | 20 / 20 | 4031 (3750) | 160 | 465 | 10 | 17263 |
| landscape | Barrels | 247 | 4.86 / 7.17 / 17.28 | 4.78 / 7.24 | 42 / 70 | 20 / 20 | 3535 (3239) | 160 | 375 | 9 | 21974 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Natural W34 | 32.5° | 189 | 20 | 128 | - | - | - | [01_natural_w34.png](landscape_fovcfg/01_natural_w34.png) |
| landscape_fovcfg | Horde W34 | 32.5° | 86 | 20 | 117 | - | - | - | [02_horde_w34.png](landscape_fovcfg/02_horde_w34.png) |
| landscape_fovcfg | Boss | 32.5° | 27 | 4 | 100 | 471 | 223 | 21.81× | [03_boss.png](landscape_fovcfg/03_boss.png) |
| landscape_fovcfg | Synergies Lv 20 | 32.5° | 50 | 20 | 135 | - | - | - | [04_synergy_lv20.png](landscape_fovcfg/04_synergy_lv20.png) |
| landscape_fovcfg | Barrels | 32.5° | 67 | 20 | 138 | - | - | - | [05_barrels.png](landscape_fovcfg/05_barrels.png) |

