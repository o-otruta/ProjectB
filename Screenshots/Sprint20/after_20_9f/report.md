# Visual Benchmark — after_20_9f

- **Started (UTC):** 2026-12-04 16:16:15
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint20\after_20_9f\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 251 | 5.19 / 6.14 / 15.55 | 5.15 / 6.18 | 204 / 217 | 11 / 20 | 1412 (1199) | 134 | 240 | 62 | 15592 |
| landscape | Horde W34 | 239 | 4.52 / 5.49 / 11.00 | 4.52 / 5.67 | 104 / 110 | 10 / 20 | 1078 (917) | 145 | 200 | 13 | 10742 |
| portrait | Natural W34 | 250 | 5.12 / 6.70 / 10.15 | 5.10 / 6.56 | 200 / 211 | 11 / 20 | 1093 (928) | 126 | 164 | 43 | 10060 |
| portrait | Horde W34 | 239 | 4.65 / 5.60 / 12.71 | 4.60 / 5.86 | 98 / 110 | 18 / 20 | 1287 (1130) | 132 | 225 | 6 | 11454 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Natural W34 | 32.5° | 187 | 20 | 107 | - | - | - | [01_natural_w34.png](landscape_fovcfg/01_natural_w34.png) |
| landscape_fovcfg | Horde W34 | 32.5° | 92 | 20 | 113 | - | - | - | [02_horde_w34.png](landscape_fovcfg/02_horde_w34.png) |
| portrait | Natural W34 | 39.0° | 185 | 20 | 194 | - | - | - | [01_natural_w34.png](portrait/01_natural_w34.png) |
| portrait | Horde W34 | 39.0° | 102 | 20 | 172 | - | - | - | [02_horde_w34.png](portrait/02_horde_w34.png) |

