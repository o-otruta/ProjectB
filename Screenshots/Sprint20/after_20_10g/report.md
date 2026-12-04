# Visual Benchmark — after_20_10g

- **Started (UTC):** 2026-12-04 18:42:00
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint20\after_20_10g\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Barrels | 234 | 4.04 / 5.10 / 8.14 | 4.05 / 5.12 | 68 / 70 | 8 / 20 | 972 (808) | 133 | 167 | 7 | 10409 |
| portrait | Barrels | 234 | 4.23 / 5.55 / 16.53 | 4.25 / 5.47 | 69 / 70 | 6 / 20 | 883 (737) | 122 | 169 | 12 | 11589 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Barrels | 32.8° | 70 | 20 | 123 | - | - | - | [05_barrels.png](landscape_fovcfg/05_barrels.png) |
| portrait | Barrels | 39.8° | 70 | 20 | 187 | - | - | - | [05_barrels.png](portrait/05_barrels.png) |

