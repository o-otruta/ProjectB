# Visual Benchmark — after_19_6_5

- **Started (UTC):** 2026-11-30 13:48:22
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 7.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint19\after_19_6_5\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Horde W34 | 419 | 3.92 / 5.24 / 7.17 | 3.89 / 5.20 | 104 / 110 | 12 / 20 | 782 (649) | 126 | 115 | 4 | 10031 |
| landscape | Boss | 427 | 3.57 / 4.49 / 12.23 | 3.55 / 4.50 | 26 / 32 | 7 / 18 | 853 (698) | 126 | 151 | 22 | 10250 |
| portrait | Horde W34 | 419 | 3.95 / 4.95 / 12.32 | 3.90 / 4.98 | 99 / 110 | 10 / 20 | 750 (629) | 122 | 126 | 3 | 11097 |
| portrait | Boss | 414 | 3.23 / 3.91 / 4.61 | 3.23 / 3.90 | 26 / 33 | 6 / 19 | 595 (474) | 108 | 109 | 20 | 9916 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Horde W34 | 50.0° | 110 | 3 | 137 | - | - | - | [02_horde_w34.png](landscape_fovcfg/02_horde_w34.png) |
| landscape_fovcfg | Boss | 50.0° | 27 | 6 | 107 | 510 | 241 | 20.06× | [03_boss.png](landscape_fovcfg/03_boss.png) |
| portrait | Horde W34 | 60.0° | 110 | 8 | 201 | - | - | - | [02_horde_w34.png](portrait/02_horde_w34.png) |
| portrait | Boss | 60.0° | 29 | 1 | 190 | 768 | - | 20.68× | [03_boss.png](portrait/03_boss.png) |

