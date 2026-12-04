# Visual Benchmark — after_20_9d

- **Started (UTC):** 2026-12-04 13:50:04
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint20\after_20_9d\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 251 | 5.17 / 6.39 / 16.09 | 5.10 / 6.65 | 192 / 206 | 14 / 20 | 1507 (1278) | 159 | 240 | 51 | 16576 |
| landscape | Horde W34 | 239 | 4.24 / 5.16 / 7.09 | 4.24 / 5.00 | 105 / 110 | 8 / 20 | 893 (737) | 132 | 156 | 8 | 10021 |
| portrait | Natural W34 | 250 | 4.89 / 5.71 / 14.06 | 4.90 / 5.86 | 199 / 212 | 11 / 20 | 938 (761) | 129 | 129 | 42 | 10440 |
| portrait | Horde W34 | 239 | 4.07 / 4.76 / 5.53 | 4.06 / 4.78 | 104 / 110 | 12 / 20 | 529 (395) | 121 | 94 | 2 | 9805 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Natural W34 | 32.5° | 190 | 20 | 131 | - | - | - | [01_natural_w34.png](landscape_fovcfg/01_natural_w34.png) |
| landscape_fovcfg | Horde W34 | 32.5° | 110 | 20 | 134 | - | - | - | [02_horde_w34.png](landscape_fovcfg/02_horde_w34.png) |
| portrait | Natural W34 | 39.0° | 190 | 9 | 166 | - | - | - | [01_natural_w34.png](portrait/01_natural_w34.png) |
| portrait | Horde W34 | 39.0° | 110 | 2 | 195 | - | - | - | [02_horde_w34.png](portrait/02_horde_w34.png) |

