# Visual Benchmark — after_19_7_4

- **Started (UTC):** 2026-11-30 18:23:35
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Windows:** settle 2.0 s (natural 12.0 s), measure 4.0 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint19\after_19_7_4\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | Natural W34 | 240 | 4.89 / 6.12 / 13.41 | 4.87 / 6.31 | 197 / 213 | 15 / 20 | 1110 (952) | 124 | 220 | 29 | 11048 |
| landscape | Horde W34 | 239 | 4.20 / 5.54 / 12.00 | 4.19 / 5.38 | 104 / 110 | 13 / 20 | 916 (791) | 118 | 156 | 4 | 10582 |
| landscape | Boss | 229 | 3.58 / 4.76 / 10.54 | 3.59 / 4.84 | 26 / 30 | 8 / 17 | 803 (639) | 115 | 163 | 24 | 10364 |
| portrait | Natural W34 | 252 | 4.66 / 5.57 / 11.90 | 4.64 / 5.60 | 183 / 195 | 18 / 20 | 972 (834) | 118 | 161 | 31 | 10908 |
| portrait | Horde W34 | 253 | 4.27 / 6.00 / 12.79 | 4.24 / 6.18 | 97 / 110 | 17 / 20 | 991 (878) | 118 | 174 | 3 | 11374 |
| portrait | Boss | 230 | 3.52 / 4.30 / 4.98 | 3.52 / 4.33 | 26 / 30 | 7 / 11 | 741 (591) | 112 | 154 | 24 | 9905 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape_fovcfg | Natural W34 | 32.5° | 183 | 20 | 114 | - | - | - | [01_natural_w34.png](landscape_fovcfg/01_natural_w34.png) |
| landscape_light_day | Natural W34 | 32.5° | 190 | 20 | 114 | - | - | - | [01_natural_w34.png](landscape_light_day/01_natural_w34.png) |
| landscape_light_dusk | Natural W34 | 32.5° | 190 | 16 | 117 | - | - | - | [01_natural_w34.png](landscape_light_dusk/01_natural_w34.png) |
| landscape_fovcfg | Horde W34 | 32.5° | 110 | 11 | 127 | - | - | - | [02_horde_w34.png](landscape_fovcfg/02_horde_w34.png) |
| landscape_light_day | Horde W34 | 32.5° | 110 | 11 | 118 | - | - | - | [02_horde_w34.png](landscape_light_day/02_horde_w34.png) |
| landscape_light_dusk | Horde W34 | 32.5° | 110 | 11 | 135 | - | - | - | [02_horde_w34.png](landscape_light_dusk/02_horde_w34.png) |
| landscape_fovcfg | Boss | 32.5° | 29 | 6 | 117 | 507 | 239 | 15.96× | [03_boss.png](landscape_fovcfg/03_boss.png) |
| landscape_light_day | Boss | 32.5° | 29 | 6 | 109 | 508 | 240 | 18.54× | [03_boss.png](landscape_light_day/03_boss.png) |
| landscape_light_dusk | Boss | 32.5° | 28 | 7 | 103 | 507 | 239 | 20.41× | [03_boss.png](landscape_light_dusk/03_boss.png) |
| portrait | Natural W34 | 39.0° | 188 | 13 | 195 | - | - | - | [01_natural_w34.png](portrait/01_natural_w34.png) |
| portrait_light_day | Natural W34 | 39.0° | 200 | 13 | 191 | - | - | - | [01_natural_w34.png](portrait_light_day/01_natural_w34.png) |
| portrait_light_dusk | Natural W34 | 39.0° | 194 | 19 | 191 | - | - | - | [01_natural_w34.png](portrait_light_dusk/01_natural_w34.png) |
| portrait | Horde W34 | 39.0° | 110 | 6 | 148 | - | - | - | [02_horde_w34.png](portrait/02_horde_w34.png) |
| portrait_light_day | Horde W34 | 39.0° | 110 | 6 | 146 | - | - | - | [02_horde_w34.png](portrait_light_day/02_horde_w34.png) |
| portrait_light_dusk | Horde W34 | 39.0° | 110 | 10 | 151 | - | - | - | [02_horde_w34.png](portrait_light_dusk/02_horde_w34.png) |
| portrait | Boss | 39.0° | 28 | 3 | 160 | 730 | - | 18.55× | [03_boss.png](portrait/03_boss.png) |
| portrait_light_day | Boss | 39.0° | 28 | 3 | 174 | 724 | - | 15.34× | [03_boss.png](portrait_light_day/03_boss.png) |
| portrait_light_dusk | Boss | 39.0° | 28 | 3 | 181 | 716 | - | 12.98× | [03_boss.png](portrait_light_dusk/03_boss.png) |

