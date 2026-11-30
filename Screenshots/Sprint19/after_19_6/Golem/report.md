# Visual Benchmark — Golem

- **Started (UTC):** 2026-11-30 15:02:54
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 2.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint19\after_19_6\Golem\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Boss | 114 | 3.75 / 4.74 / 5.45 | 3.72 / 4.81 | 26 / 30 | 7 / 12 | 842 (717) | 121 | 140 | 13 | 9936 |
| portrait | Boss | 114 | 3.34 / 4.35 / 5.48 | 3.35 / 4.25 | 26 / 30 | 8 / 14 | 630 (518) | 112 | 107 | 11 | 9977 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Boss | 50.0° | 29 | 3 | 116 | 446 | 211 | 14.92× | [03_boss.png](landscape_fovcfg/03_boss.png) |
| portrait | Boss | 60.0° | 30 | 3 | 181 | 552 | - | 8.61× | [03_boss.png](portrait/03_boss.png) |

