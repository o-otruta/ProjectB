# Visual Benchmark — abilities_after

- **Started (UTC):** 2026-11-30 19:26:14
- **Unity:** 6000.5.5f1, Editor, Genuine Intel(R) CPU 0000 @ 2.50GHz, NVIDIA GeForce RTX 3080
- **Seed:** 1900, hero `knight`, meta `Full`, staged wave W34
- **Abilities:** Web quality, Day, Compact, isolated runs; one window per level.
- **Windows:** settle 2.0 s (natural 12.0 s), measure 1.5 s at a fixed 1/60 s step, frames uncapped
- **Bot telemetry:** `D:\UnityProjects\ProjectB\Screenshots\Sprint19\abilities_after\telemetry`

Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost including Editor overhead: compare runs on the same machine, not with device targets. Frames with a LevelUp modal or a capture are excluded.

## Frame cost and density per scene

| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | SetPass | Triangles (k) | Shadow casters | GC B/frame |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| landscape | ab_orbital_small_sword_lv01_land | 87 | 3.34 / 4.16 / 5.76 | 3.32 / 4.03 | 21 / 21 | 0 / 2 | 474 (406) | 75 | 78 | 8 | 9493 |
| landscape | ab_orbital_small_sword_lv10_land | 87 | 3.39 / 4.52 / 5.98 | 3.41 / 4.47 | 12 / 20 | 7 / 15 | 521 (453) | 79 | 76 | 8 | 9918 |
| landscape | ab_orbital_small_sword_lv30_land | 87 | 3.45 / 4.06 / 5.30 | 3.41 / 4.18 | 6 / 10 | 6 / 15 | 510 (440) | 80 | 77 | 8 | 9538 |
| landscape | ab_GuardianShield_lv01_land | 87 | 3.33 / 3.91 / 6.15 | 3.32 / 3.97 | 21 / 21 | 0 / 1 | 476 (406) | 76 | 78 | 6 | 9742 |
| landscape | ab_GuardianShield_lv10_land | 87 | 3.41 / 4.03 / 5.03 | 3.34 / 4.03 | 17 / 20 | 3 / 11 | 496 (417) | 78 | 79 | 6 | 9686 |
| landscape | ab_GuardianShield_lv30_land | 87 | 3.57 / 4.58 / 6.10 | 3.56 / 4.47 | 16 / 20 | 3 / 11 | 520 (423) | 79 | 88 | 6 | 9505 |
| landscape | ab_Shooter_lv01_land | 87 | 3.36 / 4.46 / 4.88 | 3.35 / 4.57 | 21 / 21 | 0 / 0 | 470 (406) | 74 | 77 | 8 | 9537 |
| landscape | ab_Shooter_lv10_land | 87 | 3.40 / 4.07 / 4.80 | 3.38 / 4.09 | 18 / 21 | 2 / 4 | 486 (415) | 77 | 76 | 8 | 9765 |
| landscape | ab_Shooter_lv30_land | 87 | 3.29 / 4.37 / 5.22 | 3.34 / 4.50 | 7 / 21 | 10 / 18 | 547 (445) | 79 | 74 | 8 | 10059 |
| landscape | ab_Fireball_lv01_land | 87 | 3.50 / 4.44 / 6.40 | 3.47 / 4.65 | 21 / 21 | 0 / 2 | 478 (412) | 76 | 77 | 8 | 9986 |
| landscape | ab_Fireball_lv10_land | 87 | 3.37 / 4.10 / 4.83 | 3.38 / 4.18 | 8 / 21 | 9 / 17 | 528 (454) | 80 | 70 | 8 | 10016 |
| landscape | ab_Fireball_lv30_land | 87 | 3.46 / 4.57 / 6.05 | 3.42 / 4.41 | 3 / 21 | 10 / 20 | 525 (449) | 74 | 66 | 5 | 9562 |
| landscape | ab_Boomerang_lv01_land | 87 | 3.42 / 4.35 / 6.11 | 3.38 / 4.37 | 21 / 21 | 0 / 1 | 471 (402) | 75 | 77 | 6 | 9989 |
| landscape | ab_Boomerang_lv10_land | 87 | 3.11 / 3.80 / 4.33 | 3.10 / 3.89 | 16 / 21 | 4 / 8 | 502 (422) | 79 | 76 | 6 | 9868 |
| landscape | ab_Boomerang_lv30_land | 87 | 3.81 / 5.11 / 5.80 | 3.84 / 5.10 | 8 / 19 | 9 / 14 | 555 (444) | 78 | 79 | 5 | 10656 |
| landscape | ab_ChainLightning_lv01_land | 87 | 3.46 / 4.00 / 6.29 | 3.42 / 4.00 | 21 / 21 | 0 / 0 | 470 (406) | 74 | 77 | 8 | 9738 |
| landscape | ab_ChainLightning_lv10_land | 87 | 3.26 / 4.63 / 5.08 | 3.26 / 4.76 | 4 / 11 | 10 / 20 | 504 (435) | 78 | 67 | 8 | 10036 |
| landscape | ab_ChainLightning_lv30_land | 87 | 3.18 / 3.98 / 5.10 | 3.17 / 3.95 | 1 / 10 | 10 / 20 | 504 (436) | 76 | 66 | 8 | 9550 |
| landscape | ab_BuzzsawChakram_lv01_land | 87 | 2.91 / 3.98 / 5.40 | 2.92 / 4.16 | 21 / 21 | 0 / 0 | 474 (410) | 75 | 77 | 8 | 10358 |
| landscape | ab_BuzzsawChakram_lv10_land | 87 | 3.01 / 3.61 / 6.06 | 3.01 / 3.65 | 8 / 21 | 10 / 17 | 541 (471) | 81 | 70 | 8 | 9699 |
| landscape | ab_BuzzsawChakram_lv30_land | 87 | 3.21 / 4.10 / 5.17 | 3.22 / 4.06 | 5 / 21 | 11 / 20 | 544 (473) | 79 | 69 | 8 | 10020 |
| landscape | ab_PoisonAlchemist_lv01_land | 87 | 3.02 / 4.06 / 5.61 | 3.03 / 3.98 | 21 / 21 | 0 / 0 | 471 (403) | 76 | 76 | 6 | 9997 |
| landscape | ab_PoisonAlchemist_lv10_land | 87 | 3.29 / 5.22 / 6.47 | 3.20 / 5.52 | 9 / 21 | 10 / 20 | 519 (446) | 79 | 69 | 6 | 10467 |
| landscape | ab_PoisonAlchemist_lv30_land | 87 | 3.26 / 4.03 / 4.52 | 3.26 / 4.10 | 3 / 10 | 9 / 20 | 526 (451) | 76 | 65 | 5 | 9837 |
| landscape | ab_GlacialShatter_lv01_land | 87 | 3.11 / 3.82 / 6.02 | 3.13 / 3.88 | 20 / 21 | 1 / 3 | 481 (414) | 75 | 75 | 6 | 10202 |
| landscape | ab_GlacialShatter_lv10_land | 87 | 2.98 / 3.83 / 4.20 | 2.90 / 3.99 | 1 / 1 | 10 / 20 | 465 (393) | 78 | 62 | 6 | 10258 |
| landscape | ab_GlacialShatter_lv30_land | 87 | 3.03 / 3.66 / 5.10 | 3.04 / 3.76 | 0 / 0 | 9 / 20 | 468 (403) | 74 | 60 | 4 | 9666 |
| landscape | ab_IceAura_lv01_land | 87 | 2.93 / 3.94 / 5.45 | 2.92 / 3.98 | 20 / 21 | 1 / 2 | 501 (432) | 78 | 77 | 8 | 10249 |
| landscape | ab_IceAura_lv10_land | 87 | 3.16 / 4.08 / 36.18 | 3.18 / 4.13 | 8 / 21 | 10 / 17 | 539 (467) | 82 | 69 | 8 | 10609 |
| landscape | ab_IceAura_lv30_land | 87 | 3.04 / 4.16 / 7.49 | 3.06 / 4.21 | 0 / 0 | 9 / 20 | 471 (401) | 76 | 62 | 6 | 9982 |
| landscape | ab_LaserTurret_lv01_land | 87 | 3.02 / 4.19 / 5.61 | 3.07 / 4.35 | 21 / 21 | 2 / 3 | 471 (401) | 77 | 77 | 6 | 10016 |
| landscape | ab_LaserTurret_lv10_land | 87 | 3.42 / 4.66 / 5.29 | 3.35 / 4.58 | 20 / 21 | 3 / 4 | 480 (405) | 78 | 77 | 6 | 9958 |
| landscape | ab_LaserTurret_lv30_land | 87 | 3.09 / 3.85 / 4.91 | 3.07 / 3.73 | 19 / 21 | 4 / 8 | 494 (413) | 80 | 77 | 6 | 9747 |
| landscape | ab_MiniDragon_lv01_land | 87 | 3.07 / 4.16 / 6.59 | 3.06 / 4.39 | 20 / 21 | 1 / 1 | 478 (407) | 77 | 76 | 6 | 10218 |
| landscape | ab_MiniDragon_lv10_land | 87 | 3.60 / 4.77 / 5.06 | 3.61 / 4.70 | 14 / 21 | 6 / 11 | 532 (432) | 80 | 82 | 6 | 10232 |
| landscape | ab_MiniDragon_lv30_land | 87 | 3.62 / 4.84 / 5.11 | 3.61 / 4.89 | 9 / 21 | 10 / 18 | 720 (446) | 80 | 136 | 6 | 10692 |
| landscape | ab_VoxelTornado_lv01_land | 87 | 3.24 / 4.24 / 5.61 | 3.20 / 4.22 | 20 / 21 | 1 / 4 | 476 (408) | 76 | 82 | 8 | 10208 |
| landscape | ab_VoxelTornado_lv10_land | 87 | 3.06 / 3.66 / 4.32 | 3.04 / 3.76 | 16 / 20 | 4 / 5 | 508 (431) | 81 | 109 | 8 | 9764 |
| landscape | ab_VoxelTornado_lv30_land | 87 | 3.17 / 3.85 / 5.68 | 3.17 / 3.97 | 10 / 20 | 9 / 14 | 572 (469) | 84 | 184 | 8 | 9850 |
| landscape | ab_SkyfallSpire_lv01_land | 87 | 2.86 / 3.88 / 5.35 | 2.86 / 4.10 | 17 / 21 | 4 / 7 | 494 (427) | 78 | 75 | 8 | 10207 |
| landscape | ab_SkyfallSpire_lv10_land | 87 | 3.06 / 4.15 / 5.17 | 2.98 / 4.37 | 14 / 21 | 7 / 13 | 512 (444) | 78 | 73 | 8 | 10004 |
| landscape | ab_SkyfallSpire_lv30_land | 87 | 3.02 / 3.90 / 5.04 | 2.99 / 3.84 | 9 / 21 | 10 / 20 | 496 (428) | 75 | 68 | 7 | 9539 |
| landscape | ab_ShadowDecoy_lv01_land | 87 | 2.90 / 3.67 / 6.29 | 2.91 / 3.85 | 21 / 21 | 0 / 0 | 475 (407) | 76 | 77 | 6 | 9821 |
| landscape | ab_ShadowDecoy_lv10_land | 87 | 2.92 / 3.67 / 4.44 | 2.92 / 3.76 | 13 / 21 | 8 / 19 | 520 (450) | 78 | 73 | 6 | 10079 |
| landscape | ab_ShadowDecoy_lv30_land | 87 | 3.01 / 3.58 / 4.88 | 3.00 / 3.53 | 21 / 21 | 0 / 0 | 489 (420) | 78 | 80 | 6 | 9534 |
| landscape | ab_BlackHole_lv01_land | 87 | 3.11 / 4.23 / 5.39 | 3.14 / 4.18 | 17 / 21 | 4 / 10 | 490 (423) | 77 | 74 | 8 | 10221 |
| landscape | ab_BlackHole_lv10_land | 87 | 2.84 / 3.67 / 3.94 | 2.84 / 3.68 | 2 / 20 | 10 / 20 | 475 (408) | 76 | 63 | 8 | 10245 |
| landscape | ab_BlackHole_lv30_land | 87 | 2.85 / 3.60 / 4.49 | 2.86 / 3.53 | 0 / 21 | 10 / 20 | 470 (402) | 75 | 62 | 8 | 9539 |
| landscape | ab_EarthquakeSlam_lv01_land | 87 | 3.21 / 3.93 / 6.10 | 3.23 / 4.10 | 18 / 18 | 1 / 3 | 476 (409) | 77 | 75 | 8 | 10204 |
| landscape | ab_EarthquakeSlam_lv10_land | 87 | 3.12 / 3.95 / 4.57 | 3.11 / 4.09 | 1 / 1 | 10 / 20 | 466 (397) | 78 | 64 | 8 | 9807 |
| landscape | ab_EarthquakeSlam_lv30_land | 87 | 3.65 / 5.05 / 7.72 | 3.60 / 5.17 | 0 / 0 | 10 / 20 | 472 (408) | 73 | 62 | 4 | 10087 |
| portrait | ab_orbital_small_sword_lv01_port | 87 | 3.28 / 4.09 / 6.87 | 3.27 / 4.08 | 21 / 21 | 0 / 2 | 358 (299) | 68 | 59 | 3 | 9738 |
| portrait | ab_orbital_small_sword_lv10_port | 87 | 3.49 / 4.22 / 4.36 | 3.43 / 4.29 | 12 / 20 | 7 / 15 | 406 (349) | 71 | 55 | 2 | 10119 |
| portrait | ab_orbital_small_sword_lv30_port | 87 | 2.99 / 3.71 / 5.73 | 3.03 / 3.83 | 6 / 10 | 6 / 15 | 392 (328) | 79 | 55 | 2 | 9740 |
| portrait | ab_GuardianShield_lv01_port | 87 | 3.03 / 4.44 / 5.54 | 3.04 / 4.28 | 21 / 21 | 0 / 1 | 361 (302) | 69 | 58 | 2 | 9742 |
| portrait | ab_GuardianShield_lv10_port | 87 | 3.18 / 4.12 / 4.40 | 3.16 / 4.04 | 17 / 20 | 3 / 11 | 380 (313) | 71 | 59 | 2 | 9754 |
| portrait | ab_GuardianShield_lv30_port | 87 | 3.10 / 3.97 / 4.77 | 3.09 / 4.01 | 16 / 20 | 3 / 11 | 408 (320) | 79 | 68 | 2 | 9749 |
| portrait | ab_Shooter_lv01_port | 87 | 3.02 / 3.80 / 4.82 | 3.03 / 3.78 | 21 / 21 | 0 / 0 | 353 (299) | 66 | 56 | 2 | 9739 |
| portrait | ab_Shooter_lv10_port | 87 | 3.36 / 4.00 / 4.50 | 3.38 / 4.08 | 18 / 21 | 2 / 4 | 370 (309) | 70 | 55 | 2 | 10170 |
| portrait | ab_Shooter_lv30_port | 87 | 3.58 / 4.29 / 5.58 | 3.61 / 4.45 | 7 / 21 | 10 / 19 | 433 (339) | 77 | 54 | 2 | 10297 |
| portrait | ab_Fireball_lv01_port | 87 | 3.35 / 4.49 / 5.87 | 3.33 / 4.45 | 21 / 21 | 0 / 2 | 361 (305) | 69 | 56 | 2 | 9985 |
| portrait | ab_Fireball_lv10_port | 87 | 3.52 / 4.41 / 5.05 | 3.55 / 4.31 | 8 / 21 | 9 / 17 | 409 (345) | 72 | 49 | 2 | 10467 |
| portrait | ab_Fireball_lv30_port | 87 | 3.69 / 6.00 / 7.25 | 3.69 / 5.81 | 3 / 21 | 10 / 20 | 420 (347) | 76 | 48 | 2 | 9561 |
| portrait | ab_Boomerang_lv01_port | 87 | 3.36 / 4.54 / 5.68 | 3.30 / 4.43 | 21 / 21 | 0 / 1 | 356 (299) | 68 | 57 | 2 | 9990 |
| portrait | ab_Boomerang_lv10_port | 87 | 3.52 / 4.14 / 5.00 | 3.50 / 4.18 | 17 / 21 | 3 / 6 | 384 (318) | 72 | 56 | 2 | 9873 |
| portrait | ab_Boomerang_lv30_port | 87 | 3.77 / 4.39 / 4.82 | 3.77 / 4.46 | 7 / 18 | 9 / 14 | 436 (338) | 79 | 58 | 2 | 10449 |
| portrait | ab_ChainLightning_lv01_port | 87 | 3.13 / 3.67 / 5.43 | 3.13 / 3.71 | 21 / 21 | 0 / 0 | 353 (299) | 66 | 56 | 2 | 9738 |
| portrait | ab_ChainLightning_lv10_port | 87 | 3.11 / 4.10 / 4.77 | 3.12 / 4.08 | 4 / 11 | 10 / 20 | 385 (328) | 70 | 45 | 2 | 10240 |
| portrait | ab_ChainLightning_lv30_port | 87 | 3.26 / 4.13 / 6.99 | 3.25 / 4.23 | 1 / 10 | 10 / 20 | 389 (327) | 74 | 45 | 2 | 10000 |
| portrait | ab_BuzzsawChakram_lv01_port | 87 | 3.17 / 4.00 / 6.09 | 3.14 / 4.05 | 21 / 21 | 0 / 0 | 358 (303) | 68 | 56 | 2 | 9985 |
| portrait | ab_BuzzsawChakram_lv10_port | 87 | 3.22 / 4.14 / 5.10 | 3.18 / 3.98 | 8 / 21 | 10 / 17 | 420 (361) | 72 | 49 | 2 | 10371 |
| portrait | ab_BuzzsawChakram_lv30_port | 87 | 3.35 / 4.20 / 4.54 | 3.26 / 4.18 | 5 / 21 | 11 / 20 | 429 (366) | 77 | 48 | 2 | 10020 |
| portrait | ab_PoisonAlchemist_lv01_port | 87 | 3.20 / 3.80 / 6.32 | 3.17 / 3.84 | 21 / 21 | 0 / 0 | 356 (300) | 67 | 56 | 2 | 9696 |
| portrait | ab_PoisonAlchemist_lv10_port | 87 | 3.09 / 3.72 / 4.24 | 3.06 / 3.75 | 9 / 21 | 10 / 20 | 401 (340) | 70 | 49 | 2 | 9909 |
| portrait | ab_PoisonAlchemist_lv30_port | 87 | 3.71 / 5.77 / 7.33 | 3.73 / 5.82 | 3 / 11 | 9 / 20 | 410 (339) | 77 | 47 | 2 | 9837 |
| portrait | ab_GlacialShatter_lv01_port | 87 | 3.16 / 3.92 / 5.87 | 3.19 / 4.02 | 20 / 21 | 1 / 3 | 366 (311) | 67 | 56 | 2 | 10204 |
| portrait | ab_GlacialShatter_lv10_port | 87 | 3.12 / 4.28 / 4.93 | 3.20 / 4.13 | 1 / 1 | 10 / 20 | 344 (286) | 68 | 42 | 2 | 10055 |
| portrait | ab_GlacialShatter_lv30_port | 87 | 3.25 / 4.11 / 4.86 | 3.17 / 4.39 | 0 / 0 | 9 / 20 | 362 (299) | 76 | 43 | 2 | 10116 |
| portrait | ab_IceAura_lv01_port | 87 | 3.19 / 4.55 / 12.00 | 3.23 / 4.57 | 20 / 21 | 1 / 2 | 384 (326) | 72 | 56 | 2 | 10266 |
| portrait | ab_IceAura_lv10_port | 87 | 3.24 / 4.51 / 5.03 | 3.20 / 4.53 | 7 / 21 | 10 / 17 | 415 (355) | 72 | 47 | 2 | 10255 |
| portrait | ab_IceAura_lv30_port | 87 | 3.16 / 4.01 / 4.91 | 3.14 / 3.99 | 0 / 0 | 9 / 20 | 359 (295) | 76 | 43 | 2 | 9989 |
| portrait | ab_LaserTurret_lv01_port | 87 | 3.21 / 4.25 / 5.32 | 3.22 / 4.31 | 21 / 21 | 2 / 3 | 357 (299) | 70 | 58 | 3 | 9942 |
| portrait | ab_LaserTurret_lv10_port | 87 | 3.11 / 3.95 / 4.17 | 3.16 / 3.98 | 20 / 21 | 3 / 4 | 366 (302) | 71 | 57 | 2 | 9960 |
| portrait | ab_LaserTurret_lv30_port | 87 | 3.29 / 4.29 / 4.91 | 3.35 / 4.28 | 19 / 21 | 4 / 7 | 383 (310) | 80 | 57 | 2 | 9993 |
| portrait | ab_MiniDragon_lv01_port | 87 | 3.10 / 3.64 / 5.48 | 3.05 / 3.73 | 20 / 21 | 1 / 1 | 363 (304) | 70 | 56 | 2 | 10217 |
| portrait | ab_MiniDragon_lv10_port | 87 | 3.29 / 4.56 / 5.23 | 3.29 / 4.45 | 15 / 21 | 5 / 10 | 406 (322) | 72 | 61 | 2 | 10098 |
| portrait | ab_MiniDragon_lv30_port | 87 | 3.75 / 5.78 / 7.31 | 3.76 / 5.85 | 9 / 21 | 10 / 18 | 591 (348) | 79 | 109 | 2 | 11399 |
| portrait | ab_VoxelTornado_lv01_port | 87 | 3.18 / 3.92 / 4.38 | 3.19 / 3.91 | 20 / 21 | 1 / 4 | 364 (306) | 70 | 62 | 2 | 9959 |
| portrait | ab_VoxelTornado_lv10_port | 87 | 3.07 / 4.27 / 5.59 | 3.08 / 4.33 | 16 / 20 | 4 / 5 | 391 (324) | 74 | 89 | 2 | 10012 |
| portrait | ab_VoxelTornado_lv30_port | 87 | 3.22 / 3.80 / 4.45 | 3.19 / 3.87 | 10 / 20 | 9 / 14 | 450 (358) | 83 | 150 | 2 | 9851 |
| portrait | ab_SkyfallSpire_lv01_port | 87 | 3.07 / 4.26 / 5.97 | 3.12 / 4.17 | 17 / 21 | 4 / 7 | 378 (319) | 70 | 55 | 3 | 10206 |
| portrait | ab_SkyfallSpire_lv10_port | 87 | 2.95 / 3.84 / 4.47 | 2.94 / 3.99 | 14 / 21 | 7 / 13 | 397 (338) | 70 | 53 | 3 | 10004 |
| portrait | ab_SkyfallSpire_lv30_port | 87 | 3.05 / 3.73 / 4.73 | 3.03 / 3.74 | 9 / 21 | 10 / 20 | 394 (329) | 76 | 50 | 3 | 9495 |
| portrait | ab_ShadowDecoy_lv01_port | 87 | 2.98 / 3.56 / 5.45 | 2.94 / 3.50 | 21 / 21 | 0 / 0 | 360 (304) | 68 | 57 | 2 | 9942 |
| portrait | ab_ShadowDecoy_lv10_port | 87 | 2.98 / 3.80 / 4.84 | 2.98 / 3.71 | 13 / 21 | 8 / 19 | 407 (349) | 70 | 54 | 2 | 9880 |
| portrait | ab_ShadowDecoy_lv30_port | 87 | 3.42 / 5.48 / 6.61 | 3.41 / 5.63 | 21 / 21 | 0 / 0 | 378 (317) | 77 | 60 | 2 | 9740 |
| portrait | ab_BlackHole_lv01_port | 87 | 3.08 / 4.13 / 5.29 | 3.08 / 4.29 | 18 / 21 | 4 / 9 | 374 (317) | 69 | 54 | 2 | 10218 |
| portrait | ab_BlackHole_lv10_port | 87 | 2.79 / 3.54 / 3.94 | 2.79 / 3.64 | 2 / 20 | 10 / 20 | 355 (298) | 68 | 43 | 2 | 10012 |
| portrait | ab_BlackHole_lv30_port | 87 | 2.84 / 3.34 / 4.39 | 2.82 / 3.33 | 0 / 0 | 7 / 20 | 336 (274) | 74 | 41 | 2 | 9533 |
| portrait | ab_EarthquakeSlam_lv01_port | 87 | 2.88 / 3.89 / 5.32 | 2.87 / 3.93 | 18 / 18 | 1 / 3 | 359 (302) | 69 | 54 | 2 | 10406 |
| portrait | ab_EarthquakeSlam_lv10_port | 87 | 2.81 / 3.28 / 4.92 | 2.76 / 3.41 | 1 / 1 | 10 / 20 | 342 (285) | 68 | 42 | 2 | 9807 |
| portrait | ab_EarthquakeSlam_lv30_port | 87 | 2.86 / 3.36 / 4.72 | 2.85 / 3.45 | 0 / 0 | 10 / 20 | 368 (306) | 75 | 44 | 2 | 9679 |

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

