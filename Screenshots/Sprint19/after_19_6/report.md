# Visual Benchmark — after_19_6

- **Started (UTC):** 2026-11-30 15:02:31
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 7.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint19\after_19_6\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Boss | 414 | 3.42 / 4.62 / 7.11 | 3.40 / 4.61 | 26 / 30 | 8 / 18 | 861 (711) | 121 | 150 | 21 | 9975 |
| portrait | Boss | 415 | 3.26 / 4.24 / 7.40 | 3.25 / 4.27 | 26 / 32 | 7 / 16 | 655 (538) | 108 | 113 | 13 | 9812 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Boss | 50.0° | 30 | 2 | 129 | 538 | 254 | 23.31× | [03_boss.png](landscape_fovcfg/03_boss.png) |
| portrait | Boss | 60.0° | 29 | 10 | 166 | 730 | - | 19.85× | [03_boss.png](portrait/03_boss.png) |

