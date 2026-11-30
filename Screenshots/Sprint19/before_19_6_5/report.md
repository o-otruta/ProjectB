# Visual Benchmark — before_19_6_5

- **Started (UTC):** 2026-11-30 13:31:08
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 7.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint19\before_19_6_5\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Horde W34 | 419 | 3.89 / 4.86 / 7.51 | 3.87 / 4.95 | 106 / 110 | 7 / 20 | 901 (782) | 121 | 141 | 2 | 9983 |
| landscape | Boss | 414 | 3.30 / 4.36 / 10.34 | 3.28 / 4.32 | 25 / 30 | 7 / 13 | 755 (617) | 115 | 138 | 23 | 10081 |
| portrait | Horde W34 | 419 | 3.86 / 4.80 / 6.44 | 3.86 / 4.90 | 103 / 110 | 12 / 20 | 652 (541) | 116 | 98 | 4 | 10033 |
| portrait | Boss | 414 | 3.22 / 4.13 / 12.53 | 3.20 / 4.25 | 25 / 31 | 8 / 17 | 639 (517) | 111 | 110 | 21 | 10605 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Horde W34 | 50.0° | 110 | 17 | 126 | - | - | - | [02_horde_w34.png](landscape_fovcfg/02_horde_w34.png) |
| landscape_fovcfg | Boss | 50.0° | 29 | 2 | 136 | 525 | 248 | 19.37× | [03_boss.png](landscape_fovcfg/03_boss.png) |
| portrait | Horde W34 | 60.0° | 110 | 3 | 200 | - | - | - | [02_horde_w34.png](portrait/02_horde_w34.png) |
| portrait | Boss | 60.0° | 29 | 9 | 191 | 742 | - | 15.54× | [03_boss.png](portrait/03_boss.png) |

