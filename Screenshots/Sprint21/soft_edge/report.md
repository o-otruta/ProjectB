# Visual Benchmark — soft_edge

- **Started (UTC):** 2026-12-08 14:02:47
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint21\soft_edge\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

Draw calls count every drawn object, including the ones merged into an instanced batch (in brackets: instanced). Submitted = calls actually sent to the GPU, merged draws excluded: compare this one for render cost, because each visible pickup or enemy adds to the first number while its batch stays one call.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | Submitted | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Reactions Lv 20 | 233 | 5.46 / 9.47 / 17.88 | 5.61 / 9.51 | 56 / 110 | 20 / 20 | 2216 (2030) | 249 | 139 | 246 | 7 | 23773 |
| portrait | Reactions Lv 20 | 234 | 5.35 / 9.79 / 17.13 | 5.47 / 10.04 | 37 / 107 | 20 / 20 | 1812 (1618) | 240 | 149 | 189 | 13 | 22644 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Reactions Lv 20 | 32.5° | 69 | 20 | 112 | - | - | - | [04_reactions_lv20.png](landscape_fovcfg/04_reactions_lv20.png) |
| landscape_edge_000 | Reactions Lv 20 | 32.5° | 69 | 20 | 112 | - | - | - | [04_reactions_lv20.png](landscape_edge_000/04_reactions_lv20.png) |
| landscape_edge_060 | Reactions Lv 20 | 32.5° | 69 | 20 | 112 | - | - | - | [04_reactions_lv20.png](landscape_edge_060/04_reactions_lv20.png) |
| landscape_edge_120 | Reactions Lv 20 | 32.5° | 69 | 20 | 112 | - | - | - | [04_reactions_lv20.png](landscape_edge_120/04_reactions_lv20.png) |
| landscape_edge_200 | Reactions Lv 20 | 32.5° | 69 | 20 | 112 | - | - | - | [04_reactions_lv20.png](landscape_edge_200/04_reactions_lv20.png) |
| portrait | Reactions Lv 20 | 39.0° | 84 | 20 | 184 | - | - | - | [04_reactions_lv20.png](portrait/04_reactions_lv20.png) |

