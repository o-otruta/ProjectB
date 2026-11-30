# Visual Benchmark — Necromancer

- **Started (UTC):** 2026-11-30 13:52:00
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 2.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint19\after_19_6_5\Necromancer\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Boss | 114 | 3.54 / 4.91 / 12.30 | 3.46 / 5.11 | 28 / 30 | 4 / 8 | 641 (502) | 115 | 112 | 18 | 10396 |
| portrait | Boss | 114 | 3.27 / 3.90 / 4.61 | 3.25 / 3.96 | 28 / 30 | 4 / 9 | 632 (509) | 117 | 107 | 17 | 9777 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Boss | 50.0° | 30 | 2 | 123 | 562 | 265 | 30.65× | [03_boss.png](landscape_fovcfg/03_boss.png) |
| portrait | Boss | 60.0° | 30 | 6 | 169 | 706 | - | 16.50× | [03_boss.png](portrait/03_boss.png) |

