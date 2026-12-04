# Visual Benchmark — after_20_9a/bosses/frostlich

- **Started (UTC):** 2026-12-04 12:19:32
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint20\after_20_9a\bosses\frostlich\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Boss | 234 | 4.15 / 6.62 / 7.55 | 4.15 / 6.38 | 24 / 30 | 8 / 17 | 2690 (2523) | 144 | 371 | 22 | 10004 |
| portrait | Boss | 234 | 4.16 / 5.63 / 6.49 | 4.18 / 5.79 | 25 / 30 | 8 / 19 | 1290 (1128) | 139 | 214 | 19 | 9872 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Boss | 32.5° | 23 | 11 | 120 | 472 | 223 | 21.48× | [03_boss.png](landscape_fovcfg/03_boss.png) |
| portrait | Boss | 39.0° | 29 | 5 | 187 | 616 | - | 12.86× | [03_boss.png](portrait/03_boss.png) |
