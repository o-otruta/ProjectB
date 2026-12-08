# Visual Benchmark — after_21_7g_final

- **Started (UTC):** 2026-12-08 11:20:39
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint21\after_21_7g_final\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

Draw calls count every drawn object, including the ones merged into an instanced batch (in brackets: instanced). Submitted = calls actually sent to the GPU, merged draws excluded: compare this one for render cost, because each visible pickup or enemy adds to the first number while its batch stays one call.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | Submitted | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Reactions Lv 20 | 234 | 5.78 / 10.30 / 18.04 | 5.84 / 10.47 | 53 / 110 | 20 / 20 | 2235 (2040) | 255 | 142 | 259 | 10 | 24782 |
| portrait | Reactions Lv 20 | 234 | 5.34 / 8.69 / 14.93 | 5.45 / 8.69 | 49 / 110 | 20 / 20 | 1714 (1528) | 234 | 146 | 169 | 10 | 24631 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Reactions Lv 20 | 32.5° | 67 | 20 | 128 | - | - | - | [04_reactions_lv20.png](landscape_fovcfg/04_reactions_lv20.png) |
| portrait | Reactions Lv 20 | 39.7° | 67 | 20 | 177 | - | - | - | [04_reactions_lv20.png](portrait/04_reactions_lv20.png) |

