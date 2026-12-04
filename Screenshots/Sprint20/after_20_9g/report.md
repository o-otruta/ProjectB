# Visual Benchmark — after_20_9g

- **Started (UTC):** 2026-12-04 16:46:21
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint20\after_20_9g\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 250 | 5.26 / 6.56 / 17.06 | 5.23 / 6.39 | 202 / 214 | 9 / 20 | 1629 (1434) | 143 | 285 | 50 | 16225 |
| landscape | Horde W34 | 239 | 4.85 / 7.20 / 14.60 | 4.89 / 7.13 | 104 / 110 | 10 / 20 | 1383 (1220) | 141 | 270 | 17 | 10805 |
| portrait | Natural W34 | 251 | 5.09 / 6.54 / 12.22 | 5.06 / 6.78 | 174 / 205 | 14 / 20 | 1120 (953) | 124 | 168 | 45 | 10916 |
| portrait | Horde W34 | 239 | 4.60 / 5.59 / 7.09 | 4.56 / 5.56 | 103 / 110 | 9 / 20 | 789 (628) | 122 | 130 | 7 | 10148 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Natural W34 | 32.5° | 183 | 20 | 128 | - | - | - | [01_natural_w34.png](landscape_fovcfg/01_natural_w34.png) |
| landscape_fovcfg | Horde W34 | 32.5° | 100 | 12 | 133 | - | - | - | [02_horde_w34.png](landscape_fovcfg/02_horde_w34.png) |
| portrait | Natural W34 | 39.0° | 189 | 10 | 192 | - | - | - | [01_natural_w34.png](portrait/01_natural_w34.png) |
| portrait | Horde W34 | 39.0° | 110 | 2 | 196 | - | - | - | [02_horde_w34.png](portrait/02_horde_w34.png) |

