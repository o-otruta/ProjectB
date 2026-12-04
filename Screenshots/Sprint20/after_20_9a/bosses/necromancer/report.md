# Visual Benchmark — after_20_9a/bosses/necromancer

- **Started (UTC):** 2026-12-04 12:19:12
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint20\after_20_9a\bosses\necromancer\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Boss | 234 | 3.97 / 5.17 / 8.77 | 3.93 / 5.27 | 24 / 30 | 9 / 20 | 2594 (2409) | 144 | 363 | 27 | 10187 |
| portrait | Boss | 234 | 3.86 / 4.83 / 7.26 | 3.83 / 4.89 | 25 / 30 | 8 / 16 | 1576 (1407) | 136 | 234 | 24 | 9935 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Boss | 32.5° | 24 | 10 | 105 | 469 | 222 | 20.02× | [03_boss.png](landscape_fovcfg/03_boss.png) |
| portrait | Boss | 39.0° | 29 | 10 | 185 | 670 | - | 11.22× | [03_boss.png](portrait/03_boss.png) |
