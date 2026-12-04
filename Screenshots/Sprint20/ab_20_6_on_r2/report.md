# Visual Benchmark — ab_20_6_on_r2

- **Started (UTC):** 2026-12-04 10:53:46
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint20\ab_20_6_on_r2\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 251 | 5.20 / 6.49 / 16.19 | 5.16 / 6.89 | 194 / 209 | 15 / 20 | 2672 (2456) | 158 | 356 | 51 | 15584 |
| landscape | Horde W34 | 239 | 4.46 / 5.37 / 12.62 | 4.43 / 5.47 | 101 / 110 | 12 / 20 | 2235 (2052) | 148 | 337 | 10 | 10424 |
| landscape | Boss | 234 | 3.88 / 5.30 / 7.15 | 3.86 / 5.25 | 26 / 30 | 7 / 20 | 1753 (1533) | 151 | 322 | 33 | 10032 |
| landscape | Synergies Lv 20 | 247 | 4.95 / 7.96 / 14.25 | 4.94 / 7.73 | 68 / 110 | 20 / 20 | 3665 (3396) | 165 | 391 | 11 | 16196 |
| landscape | Barrels | 247 | 4.60 / 6.34 / 12.89 | 4.54 / 6.47 | 42 / 70 | 20 / 20 | 3338 (3059) | 160 | 332 | 9 | 14498 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Natural W34 | 32.5° | 185 | 20 | 133 | - | - | - | [01_natural_w34.png](landscape_fovcfg/01_natural_w34.png) |
| landscape_fovcfg | Horde W34 | 32.5° | 78 | 20 | 134 | - | - | - | [02_horde_w34.png](landscape_fovcfg/02_horde_w34.png) |
| landscape_fovcfg | Boss | 32.5° | 27 | 4 | 124 | 406 | 192 | 12.14× | [03_boss.png](landscape_fovcfg/03_boss.png) |
| landscape_fovcfg | Synergies Lv 20 | 32.5° | 83 | 20 | 132 | - | - | - | [04_synergy_lv20.png](landscape_fovcfg/04_synergy_lv20.png) |
| landscape_fovcfg | Barrels | 32.5° | 25 | 20 | 137 | - | - | - | [05_barrels.png](landscape_fovcfg/05_barrels.png) |

