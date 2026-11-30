# Visual Benchmark — abilities_before

- **Started (UTC):** 2026-11-30 19:05:19
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Abilities:** Web quality, Day, Compact, isolated runs; one window per level.
- **Windows:** settle 2.0 s (natural 12.0 s), measure 1.5 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint19\abilities_before\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | ab_orbital_small_sword_lv01_land | 87 | 3.05 / 4.78 / 6.21 | 2.99 / 4.80 | 21 / 21 | 0 / 2 | 474 (406) | 75 | 78 | 8 | 9290 |
| landscape | ab_orbital_small_sword_lv10_land | 87 | 3.04 / 3.99 / 4.51 | 3.04 / 4.13 | 12 / 20 | 7 / 15 | 522 (454) | 79 | 76 | 8 | 9908 |
| landscape | ab_orbital_small_sword_lv30_land | 87 | 3.05 / 3.84 / 5.10 | 3.03 / 3.79 | 6 / 10 | 6 / 15 | 511 (441) | 80 | 77 | 8 | 9722 |
| landscape | ab_GuardianShield_lv01_land | 87 | 3.17 / 4.52 / 5.98 | 3.20 / 4.49 | 21 / 21 | 0 / 1 | 476 (405) | 76 | 78 | 6 | 9934 |
| landscape | ab_GuardianShield_lv10_land | 87 | 3.14 / 4.73 / 5.73 | 3.19 / 4.58 | 17 / 20 | 3 / 11 | 496 (417) | 78 | 79 | 6 | 9675 |
| landscape | ab_GuardianShield_lv30_land | 87 | 3.30 / 4.03 / 4.57 | 3.26 / 4.19 | 16 / 20 | 3 / 11 | 520 (423) | 79 | 88 | 6 | 9496 |
| landscape | ab_Shooter_lv01_land | 87 | 3.01 / 4.76 / 5.34 | 2.97 / 4.52 | 21 / 21 | 0 / 0 | 470 (406) | 74 | 77 | 8 | 9720 |
| landscape | ab_Shooter_lv10_land | 87 | 3.08 / 3.81 / 5.07 | 3.04 / 3.92 | 18 / 21 | 2 / 4 | 486 (415) | 77 | 76 | 8 | 9988 |
| landscape | ab_Shooter_lv30_land | 87 | 3.15 / 3.97 / 4.67 | 3.16 / 3.92 | 7 / 21 | 10 / 18 | 547 (445) | 79 | 74 | 8 | 10026 |
| landscape | ab_Fireball_lv01_land | 87 | 3.07 / 3.99 / 5.61 | 3.04 / 4.19 | 21 / 21 | 0 / 2 | 478 (412) | 76 | 77 | 8 | 9975 |
| landscape | ab_Fireball_lv10_land | 87 | 3.10 / 4.00 / 4.70 | 3.09 / 4.11 | 8 / 21 | 9 / 17 | 528 (453) | 80 | 70 | 8 | 10435 |
| landscape | ab_Fireball_lv30_land | 87 | 3.05 / 4.00 / 5.57 | 3.00 / 4.05 | 3 / 21 | 10 / 20 | 526 (450) | 74 | 66 | 5 | 9974 |
| landscape | ab_Boomerang_lv01_land | 87 | 2.97 / 4.19 / 5.61 | 3.02 / 4.33 | 21 / 21 | 0 / 1 | 471 (402) | 75 | 77 | 6 | 10170 |
| landscape | ab_Boomerang_lv10_land | 87 | 3.07 / 3.89 / 4.81 | 3.07 / 4.08 | 16 / 21 | 4 / 8 | 503 (423) | 79 | 76 | 6 | 10284 |
| landscape | ab_Boomerang_lv30_land | 87 | 3.35 / 3.78 / 5.52 | 3.30 / 3.87 | 8 / 19 | 9 / 14 | 556 (445) | 78 | 79 | 5 | 10431 |
| landscape | ab_ChainLightning_lv01_land | 87 | 3.30 / 4.06 / 5.71 | 3.28 / 4.17 | 21 / 21 | 0 / 0 | 470 (406) | 74 | 77 | 8 | 9737 |
| landscape | ab_ChainLightning_lv10_land | 87 | 2.91 / 4.09 / 4.79 | 2.92 / 4.29 | 4 / 11 | 10 / 20 | 505 (437) | 78 | 67 | 8 | 10219 |
| landscape | ab_ChainLightning_lv30_land | 87 | 2.99 / 3.88 / 5.13 | 2.96 / 3.86 | 1 / 10 | 10 / 20 | 504 (435) | 76 | 66 | 8 | 9968 |
| landscape | ab_BuzzsawChakram_lv01_land | 87 | 3.23 / 4.42 / 7.39 | 3.19 / 4.56 | 21 / 21 | 0 / 0 | 475 (410) | 75 | 77 | 8 | 9974 |
| landscape | ab_BuzzsawChakram_lv10_land | 87 | 3.04 / 4.15 / 4.33 | 3.02 / 3.93 | 8 / 21 | 10 / 17 | 540 (471) | 81 | 70 | 8 | 9879 |
| landscape | ab_BuzzsawChakram_lv30_land | 87 | 3.01 / 4.01 / 4.58 | 3.02 / 3.90 | 5 / 21 | 11 / 20 | 544 (474) | 79 | 69 | 8 | 9943 |
| landscape | ab_PoisonAlchemist_lv01_land | 87 | 3.15 / 3.94 / 5.45 | 3.09 / 4.04 | 21 / 21 | 0 / 0 | 471 (403) | 76 | 76 | 6 | 9739 |
| landscape | ab_PoisonAlchemist_lv10_land | 87 | 2.96 / 3.97 / 4.93 | 2.95 / 3.86 | 9 / 21 | 10 / 20 | 520 (447) | 79 | 69 | 6 | 10097 |
| landscape | ab_PoisonAlchemist_lv30_land | 87 | 2.95 / 3.61 / 4.35 | 2.93 / 3.63 | 3 / 10 | 9 / 20 | 527 (452) | 76 | 65 | 5 | 9531 |
| landscape | ab_GlacialShatter_lv01_land | 87 | 2.98 / 3.89 / 5.48 | 2.96 / 4.03 | 20 / 21 | 1 / 3 | 481 (414) | 75 | 75 | 6 | 10192 |
| landscape | ab_GlacialShatter_lv10_land | 87 | 3.05 / 3.98 / 4.56 | 3.02 / 4.19 | 1 / 1 | 10 / 20 | 464 (393) | 78 | 62 | 6 | 10228 |
| landscape | ab_GlacialShatter_lv30_land | 87 | 2.90 / 3.56 / 4.75 | 2.89 / 3.65 | 0 / 0 | 9 / 20 | 466 (401) | 74 | 60 | 4 | 9656 |
| landscape | ab_IceAura_lv01_land | 87 | 3.01 / 3.85 / 5.50 | 3.02 / 3.86 | 20 / 21 | 1 / 2 | 501 (433) | 78 | 77 | 8 | 10352 |
| landscape | ab_IceAura_lv10_land | 87 | 3.02 / 5.04 / 5.47 | 3.00 / 4.90 | 8 / 21 | 10 / 17 | 539 (466) | 82 | 69 | 8 | 10478 |
| landscape | ab_IceAura_lv30_land | 87 | 3.12 / 4.12 / 5.96 | 3.09 / 4.20 | 0 / 0 | 9 / 20 | 472 (402) | 76 | 62 | 6 | 10063 |
| landscape | ab_LaserTurret_lv01_land | 87 | 3.08 / 4.80 / 6.03 | 3.05 / 4.96 | 21 / 21 | 2 / 3 | 471 (402) | 77 | 77 | 6 | 9739 |
| landscape | ab_LaserTurret_lv10_land | 87 | 3.03 / 3.69 / 4.29 | 3.00 / 3.76 | 20 / 21 | 3 / 4 | 480 (405) | 78 | 77 | 6 | 9937 |
| landscape | ab_LaserTurret_lv30_land | 87 | 3.14 / 4.14 / 4.63 | 3.14 / 4.06 | 19 / 21 | 4 / 8 | 494 (413) | 80 | 77 | 6 | 9964 |
| landscape | ab_MiniDragon_lv01_land | 87 | 3.77 / 6.12 / 7.50 | 3.75 / 5.74 | 20 / 21 | 1 / 1 | 479 (408) | 77 | 76 | 6 | 9987 |
| landscape | ab_MiniDragon_lv10_land | 87 | 3.19 / 3.92 / 4.72 | 3.21 / 3.90 | 14 / 21 | 6 / 11 | 531 (431) | 80 | 82 | 6 | 9760 |
| landscape | ab_MiniDragon_lv30_land | 87 | 3.51 / 4.53 / 5.58 | 3.47 / 4.48 | 9 / 21 | 10 / 18 | 721 (446) | 80 | 136 | 6 | 10604 |
| landscape | ab_VoxelTornado_lv01_land | 87 | 3.04 / 4.30 / 6.25 | 3.00 / 4.52 | 20 / 21 | 1 / 4 | 480 (412) | 76 | 83 | 8 | 10198 |
| landscape | ab_VoxelTornado_lv10_land | 87 | 3.06 / 3.85 / 4.85 | 3.06 / 4.02 | 16 / 20 | 4 / 5 | 503 (425) | 80 | 109 | 8 | 9981 |
| landscape | ab_VoxelTornado_lv30_land | 87 | 3.24 / 3.63 / 4.59 | 3.19 / 3.87 | 10 / 20 | 9 / 14 | 555 (452) | 82 | 184 | 8 | 9838 |
| landscape | ab_SkyfallSpire_lv01_land | 87 | 3.00 / 3.80 / 5.50 | 2.98 / 3.94 | 17 / 21 | 4 / 7 | 494 (427) | 78 | 75 | 8 | 10197 |
| landscape | ab_SkyfallSpire_lv10_land | 87 | 2.97 / 3.61 / 3.88 | 2.98 / 3.65 | 14 / 21 | 7 / 13 | 512 (444) | 78 | 73 | 8 | 9984 |
| landscape | ab_SkyfallSpire_lv30_land | 87 | 2.98 / 3.52 / 5.27 | 2.94 / 3.64 | 9 / 21 | 10 / 20 | 503 (434) | 76 | 69 | 7 | 9528 |
| landscape | ab_ShadowDecoy_lv01_land | 87 | 2.96 / 4.27 / 5.43 | 2.93 / 4.44 | 21 / 21 | 0 / 0 | 475 (407) | 76 | 77 | 6 | 9739 |
| landscape | ab_ShadowDecoy_lv10_land | 87 | 2.90 / 3.81 / 4.33 | 2.90 / 3.85 | 13 / 21 | 8 / 19 | 521 (451) | 78 | 73 | 6 | 10059 |
| landscape | ab_ShadowDecoy_lv30_land | 87 | 3.07 / 3.83 / 4.51 | 3.04 / 3.85 | 21 / 21 | 0 / 0 | 489 (420) | 78 | 80 | 6 | 9526 |
| landscape | ab_BlackHole_lv01_land | 87 | 3.41 / 5.44 / 5.87 | 3.36 / 5.23 | 17 / 21 | 4 / 10 | 490 (423) | 77 | 74 | 8 | 10211 |
| landscape | ab_BlackHole_lv10_land | 87 | 2.94 / 3.59 / 5.10 | 2.96 / 3.67 | 2 / 20 | 10 / 20 | 474 (406) | 76 | 63 | 8 | 10021 |
| landscape | ab_BlackHole_lv30_land | 87 | 2.94 / 3.84 / 5.57 | 2.94 / 3.84 | 0 / 21 | 10 / 20 | 469 (401) | 75 | 62 | 8 | 9960 |
| landscape | ab_EarthquakeSlam_lv01_land | 87 | 2.95 / 4.03 / 5.69 | 2.93 / 4.09 | 18 / 18 | 1 / 3 | 476 (409) | 77 | 75 | 8 | 10387 |
| landscape | ab_EarthquakeSlam_lv10_land | 87 | 2.97 / 3.87 / 4.19 | 2.92 / 3.89 | 1 / 1 | 10 / 20 | 467 (398) | 78 | 64 | 8 | 9990 |
| landscape | ab_EarthquakeSlam_lv30_land | 87 | 2.93 / 3.56 / 4.38 | 2.95 / 3.66 | 0 / 0 | 10 / 20 | 471 (407) | 73 | 62 | 4 | 9669 |
| portrait | ab_orbital_small_sword_lv01_port | 87 | 2.88 / 4.13 / 5.48 | 2.90 / 3.97 | 21 / 21 | 0 / 2 | 358 (299) | 68 | 59 | 3 | 9932 |
| portrait | ab_orbital_small_sword_lv10_port | 87 | 2.91 / 3.53 / 5.44 | 2.91 / 3.51 | 12 / 20 | 7 / 15 | 404 (347) | 71 | 55 | 2 | 9905 |
| portrait | ab_orbital_small_sword_lv30_port | 87 | 3.00 / 3.73 / 4.47 | 3.01 / 3.86 | 6 / 10 | 6 / 15 | 394 (330) | 79 | 56 | 2 | 9958 |
| portrait | ab_GuardianShield_lv01_port | 87 | 3.07 / 4.72 / 5.81 | 3.03 / 4.87 | 21 / 21 | 0 / 1 | 361 (303) | 69 | 58 | 2 | 9742 |
| portrait | ab_GuardianShield_lv10_port | 87 | 2.96 / 3.57 / 4.42 | 2.93 / 3.59 | 17 / 20 | 3 / 11 | 380 (313) | 71 | 59 | 2 | 9970 |
| portrait | ab_GuardianShield_lv30_port | 87 | 3.08 / 3.81 / 5.76 | 3.09 / 3.80 | 16 / 20 | 3 / 11 | 408 (320) | 79 | 68 | 2 | 9537 |
| portrait | ab_Shooter_lv01_port | 87 | 2.94 / 3.84 / 5.60 | 2.93 / 4.19 | 21 / 21 | 0 / 0 | 353 (299) | 66 | 56 | 2 | 9718 |
| portrait | ab_Shooter_lv10_port | 87 | 2.96 / 3.49 / 4.38 | 2.98 / 3.59 | 18 / 21 | 2 / 4 | 370 (309) | 70 | 55 | 2 | 9750 |
| portrait | ab_Shooter_lv30_port | 87 | 3.04 / 3.85 / 4.14 | 3.06 / 3.82 | 7 / 21 | 10 / 19 | 435 (341) | 77 | 54 | 2 | 10251 |
| portrait | ab_Fireball_lv01_port | 87 | 2.87 / 4.12 / 5.51 | 2.90 / 4.32 | 21 / 21 | 0 / 2 | 361 (305) | 69 | 56 | 2 | 9974 |
| portrait | ab_Fireball_lv10_port | 87 | 2.86 / 3.71 / 4.39 | 2.86 / 3.67 | 8 / 21 | 9 / 17 | 408 (344) | 72 | 49 | 2 | 10153 |
| portrait | ab_Fireball_lv30_port | 87 | 2.98 / 3.78 / 5.30 | 3.03 / 3.69 | 3 / 21 | 10 / 20 | 420 (347) | 76 | 48 | 2 | 9544 |
| portrait | ab_Boomerang_lv01_port | 87 | 2.95 / 3.64 / 4.65 | 2.89 / 3.67 | 21 / 21 | 0 / 1 | 356 (299) | 68 | 57 | 2 | 9812 |
| portrait | ab_Boomerang_lv10_port | 87 | 3.63 / 5.05 / 5.83 | 3.58 / 4.84 | 17 / 21 | 3 / 6 | 384 (317) | 72 | 56 | 2 | 9858 |
| portrait | ab_Boomerang_lv30_port | 87 | 3.22 / 4.65 / 5.07 | 3.20 / 4.63 | 7 / 18 | 9 / 14 | 436 (338) | 79 | 58 | 2 | 10813 |
| portrait | ab_ChainLightning_lv01_port | 87 | 2.88 / 4.00 / 5.18 | 2.87 / 3.81 | 21 / 21 | 0 / 0 | 353 (299) | 66 | 56 | 2 | 9916 |
| portrait | ab_ChainLightning_lv10_port | 87 | 2.77 / 3.65 / 4.70 | 2.77 / 3.61 | 4 / 11 | 10 / 20 | 384 (326) | 70 | 45 | 2 | 10025 |
| portrait | ab_ChainLightning_lv30_port | 87 | 2.86 / 3.49 / 4.77 | 2.84 / 3.61 | 1 / 10 | 10 / 20 | 390 (328) | 74 | 45 | 2 | 9539 |
| portrait | ab_BuzzsawChakram_lv01_port | 87 | 3.08 / 3.94 / 4.13 | 3.07 / 3.91 | 21 / 21 | 0 / 0 | 358 (303) | 67 | 56 | 2 | 9717 |
| portrait | ab_BuzzsawChakram_lv10_port | 87 | 3.35 / 4.61 / 5.33 | 3.35 / 4.44 | 8 / 21 | 10 / 17 | 422 (363) | 72 | 49 | 2 | 10146 |
| portrait | ab_BuzzsawChakram_lv30_port | 87 | 3.18 / 4.32 / 5.39 | 3.14 / 4.27 | 5 / 21 | 11 / 20 | 429 (365) | 77 | 48 | 2 | 9988 |
| portrait | ab_PoisonAlchemist_lv01_port | 87 | 2.86 / 3.49 / 5.48 | 2.87 / 3.52 | 21 / 21 | 0 / 0 | 356 (300) | 67 | 56 | 2 | 9739 |
| portrait | ab_PoisonAlchemist_lv10_port | 87 | 3.00 / 4.58 / 5.63 | 3.00 / 4.40 | 9 / 21 | 10 / 20 | 403 (342) | 70 | 49 | 2 | 10092 |
| portrait | ab_PoisonAlchemist_lv30_port | 87 | 3.19 / 4.17 / 4.75 | 3.20 / 4.08 | 3 / 11 | 9 / 20 | 410 (339) | 77 | 47 | 2 | 9574 |
| portrait | ab_GlacialShatter_lv01_port | 87 | 2.89 / 3.36 / 4.60 | 2.89 / 3.39 | 20 / 21 | 1 / 3 | 365 (310) | 67 | 56 | 2 | 9936 |
| portrait | ab_GlacialShatter_lv10_port | 87 | 2.82 / 3.38 / 4.13 | 2.82 / 3.58 | 1 / 1 | 10 / 20 | 344 (286) | 68 | 42 | 2 | 9797 |
| portrait | ab_GlacialShatter_lv30_port | 87 | 3.55 / 4.31 / 4.73 | 3.51 / 4.28 | 0 / 0 | 9 / 20 | 364 (301) | 76 | 43 | 2 | 10086 |
| portrait | ab_IceAura_lv01_port | 87 | 3.00 / 4.47 / 5.64 | 2.99 / 4.13 | 20 / 21 | 1 / 2 | 383 (325) | 71 | 56 | 2 | 10256 |
| portrait | ab_IceAura_lv10_port | 87 | 3.00 / 4.10 / 5.66 | 2.98 / 4.25 | 7 / 21 | 10 / 17 | 416 (355) | 73 | 47 | 2 | 10571 |
| portrait | ab_IceAura_lv30_port | 87 | 2.94 / 3.87 / 4.53 | 2.96 / 3.79 | 0 / 0 | 9 / 20 | 359 (295) | 76 | 43 | 2 | 9525 |
| portrait | ab_LaserTurret_lv01_port | 87 | 2.95 / 4.00 / 6.37 | 2.94 / 4.17 | 21 / 21 | 2 / 3 | 357 (299) | 70 | 58 | 3 | 9930 |
| portrait | ab_LaserTurret_lv10_port | 87 | 3.33 / 4.58 / 5.02 | 3.31 / 4.40 | 20 / 21 | 3 / 4 | 366 (302) | 71 | 57 | 2 | 9941 |
| portrait | ab_LaserTurret_lv30_port | 87 | 3.11 / 3.78 / 5.49 | 3.11 / 3.92 | 19 / 21 | 4 / 7 | 383 (311) | 80 | 57 | 2 | 9532 |
| portrait | ab_MiniDragon_lv01_port | 87 | 2.91 / 3.86 / 5.78 | 2.89 / 4.02 | 20 / 21 | 1 / 1 | 362 (303) | 70 | 56 | 2 | 10381 |
| portrait | ab_MiniDragon_lv10_port | 87 | 2.99 / 3.68 / 3.88 | 2.97 / 3.66 | 15 / 21 | 5 / 10 | 408 (324) | 72 | 61 | 2 | 9819 |
| portrait | ab_MiniDragon_lv30_port | 87 | 3.45 / 4.54 / 5.80 | 3.44 / 4.56 | 9 / 21 | 10 / 18 | 593 (348) | 79 | 110 | 2 | 10862 |
| portrait | ab_VoxelTornado_lv01_port | 87 | 2.98 / 4.07 / 5.45 | 2.96 / 4.06 | 20 / 21 | 1 / 4 | 362 (305) | 70 | 62 | 2 | 10388 |
| portrait | ab_VoxelTornado_lv10_port | 87 | 3.27 / 3.88 / 4.00 | 3.27 / 3.88 | 16 / 20 | 4 / 5 | 385 (318) | 73 | 89 | 2 | 9743 |
| portrait | ab_VoxelTornado_lv30_port | 87 | 3.25 / 4.50 / 4.89 | 3.24 / 4.45 | 10 / 20 | 9 / 14 | 433 (341) | 81 | 150 | 2 | 9839 |
| portrait | ab_SkyfallSpire_lv01_port | 87 | 2.91 / 3.52 / 5.25 | 2.90 / 3.58 | 17 / 21 | 4 / 7 | 377 (319) | 70 | 55 | 3 | 10196 |
| portrait | ab_SkyfallSpire_lv10_port | 87 | 2.94 / 4.00 / 4.32 | 2.92 / 3.82 | 14 / 21 | 7 / 13 | 396 (337) | 70 | 53 | 3 | 9984 |
| portrait | ab_SkyfallSpire_lv30_port | 87 | 3.14 / 4.65 / 5.54 | 3.14 / 4.58 | 9 / 21 | 10 / 20 | 394 (329) | 76 | 50 | 3 | 9720 |
| portrait | ab_ShadowDecoy_lv01_port | 87 | 2.85 / 3.35 / 5.32 | 2.84 / 3.40 | 21 / 21 | 0 / 0 | 360 (304) | 68 | 57 | 2 | 9915 |
| portrait | ab_ShadowDecoy_lv10_port | 87 | 3.00 / 4.68 / 7.49 | 3.01 / 4.57 | 13 / 21 | 8 / 19 | 409 (351) | 70 | 54 | 2 | 9870 |
| portrait | ab_ShadowDecoy_lv30_port | 87 | 3.01 / 3.65 / 4.57 | 2.99 / 3.70 | 21 / 21 | 0 / 0 | 378 (317) | 77 | 60 | 2 | 9483 |
| portrait | ab_BlackHole_lv01_port | 87 | 3.03 / 3.74 / 5.64 | 3.03 / 3.74 | 18 / 21 | 4 / 9 | 374 (316) | 69 | 54 | 2 | 10208 |
| portrait | ab_BlackHole_lv10_port | 87 | 2.78 / 3.79 / 4.13 | 2.81 / 3.84 | 2 / 20 | 10 / 20 | 356 (299) | 68 | 43 | 2 | 9992 |
| portrait | ab_BlackHole_lv30_port | 87 | 2.97 / 3.56 / 4.63 | 2.91 / 3.50 | 0 / 0 | 7 / 20 | 337 (275) | 74 | 41 | 2 | 9523 |
| portrait | ab_EarthquakeSlam_lv01_port | 87 | 2.91 / 4.72 / 7.03 | 2.93 / 4.86 | 18 / 18 | 1 / 3 | 358 (302) | 69 | 54 | 2 | 10193 |
| portrait | ab_EarthquakeSlam_lv10_port | 87 | 2.82 / 3.58 / 3.90 | 2.75 / 3.50 | 1 / 1 | 10 / 20 | 344 (286) | 68 | 42 | 2 | 9990 |
| portrait | ab_EarthquakeSlam_lv30_port | 87 | 2.85 / 3.53 / 4.61 | 2.88 / 3.87 | 0 / 0 | 10 / 20 | 367 (304) | 75 | 44 | 2 | 9669 |

## Captures

Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). "@907×510" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). Area ratio = boss rect area / hero rect area (target >= 3×).

| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| landscape | Abilities | 32.5° | 21 | 0 | 116 | - | - | - | [ab_orbital_small_sword_lv01_land.png](ab_orbital_small_sword_lv01_land.png) |
| landscape | Abilities | 32.5° | 20 | 1 | 116 | - | - | - | [ab_orbital_small_sword_lv10_land.png](ab_orbital_small_sword_lv10_land.png) |
| landscape | Abilities | 32.5° | 9 | 12 | 116 | - | - | - | [ab_orbital_small_sword_lv30_land.png](ab_orbital_small_sword_lv30_land.png) |
| landscape | Abilities | 32.5° | 21 | 0 | 133 | - | - | - | [ab_GuardianShield_lv01_land.png](ab_GuardianShield_lv01_land.png) |
| landscape | Abilities | 32.5° | 20 | 1 | 133 | - | - | - | [ab_GuardianShield_lv10_land.png](ab_GuardianShield_lv10_land.png) |
| landscape | Abilities | 32.5° | 20 | 1 | 133 | - | - | - | [ab_GuardianShield_lv30_land.png](ab_GuardianShield_lv30_land.png) |
| landscape | Abilities | 32.5° | 21 | 0 | 132 | - | - | - | [ab_Shooter_lv01_land.png](ab_Shooter_lv01_land.png) |
| landscape | Abilities | 32.5° | 21 | 0 | 132 | - | - | - | [ab_Shooter_lv10_land.png](ab_Shooter_lv10_land.png) |
| landscape | Abilities | 32.5° | 21 | 0 | 132 | - | - | - | [ab_Shooter_lv30_land.png](ab_Shooter_lv30_land.png) |
| landscape | Abilities | 32.5° | 21 | 0 | 131 | - | - | - | [ab_Fireball_lv01_land.png](ab_Fireball_lv01_land.png) |
| landscape | Abilities | 32.5° | 18 | 3 | 131 | - | - | - | [ab_Fireball_lv10_land.png](ab_Fireball_lv10_land.png) |
| landscape | Abilities | 32.5° | 0 | 20 | 131 | - | - | - | [ab_Fireball_lv30_land.png](ab_Fireball_lv30_land.png) |
| landscape | Abilities | 32.5° | 21 | 0 | 133 | - | - | - | [ab_Boomerang_lv01_land.png](ab_Boomerang_lv01_land.png) |
| landscape | Abilities | 32.5° | 19 | 2 | 133 | - | - | - | [ab_Boomerang_lv10_land.png](ab_Boomerang_lv10_land.png) |
| landscape | Abilities | 32.5° | 19 | 2 | 133 | - | - | - | [ab_Boomerang_lv30_land.png](ab_Boomerang_lv30_land.png) |
| landscape | Abilities | 32.5° | 21 | 0 | 118 | - | - | - | [ab_ChainLightning_lv01_land.png](ab_ChainLightning_lv01_land.png) |
| landscape | Abilities | 32.5° | 11 | 10 | 118 | - | - | - | [ab_ChainLightning_lv10_land.png](ab_ChainLightning_lv10_land.png) |
| landscape | Abilities | 32.5° | 10 | 11 | 118 | - | - | - | [ab_ChainLightning_lv30_land.png](ab_ChainLightning_lv30_land.png) |
| landscape | Abilities | 32.5° | 21 | 0 | 131 | - | - | - | [ab_BuzzsawChakram_lv01_land.png](ab_BuzzsawChakram_lv01_land.png) |
| landscape | Abilities | 32.5° | 19 | 2 | 131 | - | - | - | [ab_BuzzsawChakram_lv10_land.png](ab_BuzzsawChakram_lv10_land.png) |
| landscape | Abilities | 32.5° | 19 | 2 | 131 | - | - | - | [ab_BuzzsawChakram_lv30_land.png](ab_BuzzsawChakram_lv30_land.png) |
| landscape | Abilities | 32.5° | 21 | 0 | 130 | - | - | - | [ab_PoisonAlchemist_lv01_land.png](ab_PoisonAlchemist_lv01_land.png) |
| landscape | Abilities | 32.5° | 8 | 13 | 130 | - | - | - | [ab_PoisonAlchemist_lv10_land.png](ab_PoisonAlchemist_lv10_land.png) |
| landscape | Abilities | 32.5° | 0 | 20 | 131 | - | - | - | [ab_PoisonAlchemist_lv30_land.png](ab_PoisonAlchemist_lv30_land.png) |
| landscape | Abilities | 32.5° | 21 | 0 | 110 | - | - | - | [ab_GlacialShatter_lv01_land.png](ab_GlacialShatter_lv01_land.png) |
| landscape | Abilities | 32.5° | 1 | 20 | 110 | - | - | - | [ab_GlacialShatter_lv10_land.png](ab_GlacialShatter_lv10_land.png) |
| landscape | Abilities | 32.5° | 0 | 20 | 110 | - | - | - | [ab_GlacialShatter_lv30_land.png](ab_GlacialShatter_lv30_land.png) |
| landscape | Abilities | 32.5° | 21 | 0 | 115 | - | - | - | [ab_IceAura_lv01_land.png](ab_IceAura_lv01_land.png) |
| landscape | Abilities | 32.5° | 18 | 3 | 115 | - | - | - | [ab_IceAura_lv10_land.png](ab_IceAura_lv10_land.png) |
| landscape | Abilities | 32.5° | 0 | 20 | 115 | - | - | - | [ab_IceAura_lv30_land.png](ab_IceAura_lv30_land.png) |
| landscape | Abilities | 32.5° | 21 | 0 | 112 | - | - | - | [ab_LaserTurret_lv01_land.png](ab_LaserTurret_lv01_land.png) |
| landscape | Abilities | 32.5° | 21 | 0 | 112 | - | - | - | [ab_LaserTurret_lv10_land.png](ab_LaserTurret_lv10_land.png) |
| landscape | Abilities | 32.5° | 21 | 0 | 112 | - | - | - | [ab_LaserTurret_lv30_land.png](ab_LaserTurret_lv30_land.png) |
| landscape | Abilities | 32.5° | 21 | 0 | 130 | - | - | - | [ab_MiniDragon_lv01_land.png](ab_MiniDragon_lv01_land.png) |
| landscape | Abilities | 32.5° | 20 | 1 | 130 | - | - | - | [ab_MiniDragon_lv10_land.png](ab_MiniDragon_lv10_land.png) |
| landscape | Abilities | 32.5° | 20 | 1 | 130 | - | - | - | [ab_MiniDragon_lv30_land.png](ab_MiniDragon_lv30_land.png) |
| landscape | Abilities | 32.5° | 21 | 0 | 131 | - | - | - | [ab_VoxelTornado_lv01_land.png](ab_VoxelTornado_lv01_land.png) |
| landscape | Abilities | 32.5° | 20 | 1 | 130 | - | - | - | [ab_VoxelTornado_lv10_land.png](ab_VoxelTornado_lv10_land.png) |
| landscape | Abilities | 32.5° | 19 | 2 | 130 | - | - | - | [ab_VoxelTornado_lv30_land.png](ab_VoxelTornado_lv30_land.png) |
| landscape | Abilities | 32.5° | 21 | 0 | 118 | - | - | - | [ab_SkyfallSpire_lv01_land.png](ab_SkyfallSpire_lv01_land.png) |
| landscape | Abilities | 32.5° | 21 | 0 | 118 | - | - | - | [ab_SkyfallSpire_lv10_land.png](ab_SkyfallSpire_lv10_land.png) |
| landscape | Abilities | 32.5° | 21 | 0 | 118 | - | - | - | [ab_SkyfallSpire_lv30_land.png](ab_SkyfallSpire_lv30_land.png) |
| landscape | Abilities | 32.5° | 21 | 0 | 133 | - | - | - | [ab_ShadowDecoy_lv01_land.png](ab_ShadowDecoy_lv01_land.png) |
| landscape | Abilities | 32.5° | 21 | 0 | 133 | - | - | - | [ab_ShadowDecoy_lv10_land.png](ab_ShadowDecoy_lv10_land.png) |
| landscape | Abilities | 32.5° | 21 | 0 | 133 | - | - | - | [ab_ShadowDecoy_lv30_land.png](ab_ShadowDecoy_lv30_land.png) |
| landscape | Abilities | 32.5° | 21 | 0 | 132 | - | - | - | [ab_BlackHole_lv01_land.png](ab_BlackHole_lv01_land.png) |
| landscape | Abilities | 32.5° | 0 | 20 | 132 | - | - | - | [ab_BlackHole_lv10_land.png](ab_BlackHole_lv10_land.png) |
| landscape | Abilities | 32.5° | 0 | 20 | 132 | - | - | - | [ab_BlackHole_lv30_land.png](ab_BlackHole_lv30_land.png) |
| landscape | Abilities | 32.5° | 18 | 3 | 132 | - | - | - | [ab_EarthquakeSlam_lv01_land.png](ab_EarthquakeSlam_lv01_land.png) |
| landscape | Abilities | 32.5° | 1 | 20 | 132 | - | - | - | [ab_EarthquakeSlam_lv10_land.png](ab_EarthquakeSlam_lv10_land.png) |
| landscape | Abilities | 32.5° | 0 | 20 | 132 | - | - | - | [ab_EarthquakeSlam_lv30_land.png](ab_EarthquakeSlam_lv30_land.png) |
| portrait | Abilities | 39.0° | 21 | 0 | 191 | - | - | - | [ab_orbital_small_sword_lv01_port.png](ab_orbital_small_sword_lv01_port.png) |
| portrait | Abilities | 39.0° | 20 | 1 | 191 | - | - | - | [ab_orbital_small_sword_lv10_port.png](ab_orbital_small_sword_lv10_port.png) |
| portrait | Abilities | 39.0° | 9 | 12 | 191 | - | - | - | [ab_orbital_small_sword_lv30_port.png](ab_orbital_small_sword_lv30_port.png) |
| portrait | Abilities | 39.0° | 21 | 0 | 167 | - | - | - | [ab_GuardianShield_lv01_port.png](ab_GuardianShield_lv01_port.png) |
| portrait | Abilities | 39.0° | 20 | 1 | 167 | - | - | - | [ab_GuardianShield_lv10_port.png](ab_GuardianShield_lv10_port.png) |
| portrait | Abilities | 39.0° | 19 | 2 | 167 | - | - | - | [ab_GuardianShield_lv30_port.png](ab_GuardianShield_lv30_port.png) |
| portrait | Abilities | 39.0° | 21 | 0 | 187 | - | - | - | [ab_Shooter_lv01_port.png](ab_Shooter_lv01_port.png) |
| portrait | Abilities | 39.0° | 21 | 0 | 187 | - | - | - | [ab_Shooter_lv10_port.png](ab_Shooter_lv10_port.png) |
| portrait | Abilities | 39.0° | 21 | 0 | 187 | - | - | - | [ab_Shooter_lv30_port.png](ab_Shooter_lv30_port.png) |
| portrait | Abilities | 39.0° | 21 | 0 | 186 | - | - | - | [ab_Fireball_lv01_port.png](ab_Fireball_lv01_port.png) |
| portrait | Abilities | 39.0° | 18 | 3 | 186 | - | - | - | [ab_Fireball_lv10_port.png](ab_Fireball_lv10_port.png) |
| portrait | Abilities | 39.0° | 0 | 20 | 186 | - | - | - | [ab_Fireball_lv30_port.png](ab_Fireball_lv30_port.png) |
| portrait | Abilities | 39.0° | 21 | 0 | 161 | - | - | - | [ab_Boomerang_lv01_port.png](ab_Boomerang_lv01_port.png) |
| portrait | Abilities | 39.0° | 19 | 2 | 161 | - | - | - | [ab_Boomerang_lv10_port.png](ab_Boomerang_lv10_port.png) |
| portrait | Abilities | 39.0° | 18 | 3 | 161 | - | - | - | [ab_Boomerang_lv30_port.png](ab_Boomerang_lv30_port.png) |
| portrait | Abilities | 39.0° | 21 | 0 | 164 | - | - | - | [ab_ChainLightning_lv01_port.png](ab_ChainLightning_lv01_port.png) |
| portrait | Abilities | 39.0° | 11 | 10 | 164 | - | - | - | [ab_ChainLightning_lv10_port.png](ab_ChainLightning_lv10_port.png) |
| portrait | Abilities | 39.0° | 10 | 11 | 164 | - | - | - | [ab_ChainLightning_lv30_port.png](ab_ChainLightning_lv30_port.png) |
| portrait | Abilities | 39.0° | 21 | 0 | 158 | - | - | - | [ab_BuzzsawChakram_lv01_port.png](ab_BuzzsawChakram_lv01_port.png) |
| portrait | Abilities | 39.0° | 19 | 2 | 158 | - | - | - | [ab_BuzzsawChakram_lv10_port.png](ab_BuzzsawChakram_lv10_port.png) |
| portrait | Abilities | 39.0° | 19 | 2 | 158 | - | - | - | [ab_BuzzsawChakram_lv30_port.png](ab_BuzzsawChakram_lv30_port.png) |
| portrait | Abilities | 39.0° | 21 | 0 | 187 | - | - | - | [ab_PoisonAlchemist_lv01_port.png](ab_PoisonAlchemist_lv01_port.png) |
| portrait | Abilities | 39.0° | 9 | 12 | 187 | - | - | - | [ab_PoisonAlchemist_lv10_port.png](ab_PoisonAlchemist_lv10_port.png) |
| portrait | Abilities | 39.0° | 0 | 12 | 187 | - | - | - | [ab_PoisonAlchemist_lv30_port.png](ab_PoisonAlchemist_lv30_port.png) |
| portrait | Abilities | 39.0° | 21 | 0 | 188 | - | - | - | [ab_GlacialShatter_lv01_port.png](ab_GlacialShatter_lv01_port.png) |
| portrait | Abilities | 39.0° | 1 | 20 | 188 | - | - | - | [ab_GlacialShatter_lv10_port.png](ab_GlacialShatter_lv10_port.png) |
| portrait | Abilities | 39.0° | 0 | 20 | 188 | - | - | - | [ab_GlacialShatter_lv30_port.png](ab_GlacialShatter_lv30_port.png) |
| portrait | Abilities | 39.0° | 21 | 0 | 170 | - | - | - | [ab_IceAura_lv01_port.png](ab_IceAura_lv01_port.png) |
| portrait | Abilities | 39.0° | 18 | 3 | 170 | - | - | - | [ab_IceAura_lv10_port.png](ab_IceAura_lv10_port.png) |
| portrait | Abilities | 39.0° | 0 | 20 | 170 | - | - | - | [ab_IceAura_lv30_port.png](ab_IceAura_lv30_port.png) |
| portrait | Abilities | 39.0° | 21 | 0 | 191 | - | - | - | [ab_LaserTurret_lv01_port.png](ab_LaserTurret_lv01_port.png) |
| portrait | Abilities | 39.0° | 21 | 0 | 191 | - | - | - | [ab_LaserTurret_lv10_port.png](ab_LaserTurret_lv10_port.png) |
| portrait | Abilities | 39.0° | 21 | 1 | 191 | - | - | - | [ab_LaserTurret_lv30_port.png](ab_LaserTurret_lv30_port.png) |
| portrait | Abilities | 39.0° | 21 | 0 | 189 | - | - | - | [ab_MiniDragon_lv01_port.png](ab_MiniDragon_lv01_port.png) |
| portrait | Abilities | 39.0° | 20 | 1 | 189 | - | - | - | [ab_MiniDragon_lv10_port.png](ab_MiniDragon_lv10_port.png) |
| portrait | Abilities | 39.0° | 20 | 1 | 189 | - | - | - | [ab_MiniDragon_lv30_port.png](ab_MiniDragon_lv30_port.png) |
| portrait | Abilities | 39.0° | 21 | 0 | 190 | - | - | - | [ab_VoxelTornado_lv01_port.png](ab_VoxelTornado_lv01_port.png) |
| portrait | Abilities | 39.0° | 20 | 1 | 189 | - | - | - | [ab_VoxelTornado_lv10_port.png](ab_VoxelTornado_lv10_port.png) |
| portrait | Abilities | 39.0° | 19 | 2 | 189 | - | - | - | [ab_VoxelTornado_lv30_port.png](ab_VoxelTornado_lv30_port.png) |
| portrait | Abilities | 39.0° | 21 | 0 | 191 | - | - | - | [ab_SkyfallSpire_lv01_port.png](ab_SkyfallSpire_lv01_port.png) |
| portrait | Abilities | 39.0° | 21 | 0 | 191 | - | - | - | [ab_SkyfallSpire_lv10_port.png](ab_SkyfallSpire_lv10_port.png) |
| portrait | Abilities | 39.0° | 21 | 0 | 191 | - | - | - | [ab_SkyfallSpire_lv30_port.png](ab_SkyfallSpire_lv30_port.png) |
| portrait | Abilities | 39.0° | 21 | 0 | 167 | - | - | - | [ab_ShadowDecoy_lv01_port.png](ab_ShadowDecoy_lv01_port.png) |
| portrait | Abilities | 39.0° | 21 | 0 | 167 | - | - | - | [ab_ShadowDecoy_lv10_port.png](ab_ShadowDecoy_lv10_port.png) |
| portrait | Abilities | 39.0° | 21 | 0 | 167 | - | - | - | [ab_ShadowDecoy_lv30_port.png](ab_ShadowDecoy_lv30_port.png) |
| portrait | Abilities | 39.0° | 21 | 0 | 187 | - | - | - | [ab_BlackHole_lv01_port.png](ab_BlackHole_lv01_port.png) |
| portrait | Abilities | 39.0° | 0 | 20 | 187 | - | - | - | [ab_BlackHole_lv10_port.png](ab_BlackHole_lv10_port.png) |
| portrait | Abilities | 39.0° | 0 | 20 | 187 | - | - | - | [ab_BlackHole_lv30_port.png](ab_BlackHole_lv30_port.png) |
| portrait | Abilities | 39.0° | 18 | 3 | 186 | - | - | - | [ab_EarthquakeSlam_lv01_port.png](ab_EarthquakeSlam_lv01_port.png) |
| portrait | Abilities | 39.0° | 1 | 20 | 186 | - | - | - | [ab_EarthquakeSlam_lv10_port.png](ab_EarthquakeSlam_lv10_port.png) |
| portrait | Abilities | 39.0° | 0 | 20 | 186 | - | - | - | [ab_EarthquakeSlam_lv30_port.png](ab_EarthquakeSlam_lv30_port.png) |

