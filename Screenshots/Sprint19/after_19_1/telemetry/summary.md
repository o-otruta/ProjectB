# BalanceBot Batch Summary

- **Generated (UTC):** 2026-11-29 12:24:06
- **Total runs:** 2
- **Simulation:** fixed step 1/60 s per frame, effective speed 3.1x

## 1. Hero x Strategy x Meta

Median/P25/P75 count only runs that ended in death; runs stopped by the time/watchdog limit are listed as Stalled (with their wave).

| Hero | Strategy | Meta | Runs | Median Wave | P25 Wave | P75 Wave | Median Time (s) | Avg Kills | Avg Coins | Stalled |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| knight | GreedyDamage | Full | 2 | 34.0 | 34.0 | 34.0 | 43.4 | 2874.5 | 898.5 | - |

## 2. Top Damage Sources (Share & Top-3 Frequency)

| Source ID | Avg Damage Share (%) | Top-3 Frequency (%) | Top-3 Count | Runs With Damage |
|---|---:|---:|---:|---:|
| Fireball | 56.2% | 100.0% | 2 | 2 |
| ChainLightning | 19.6% | 100.0% | 2 | 2 |
| orbital_small_sword | 9.5% | 50.0% | 1 | 2 |
| SkyfallSpire | 8.8% | 50.0% | 1 | 1 |
| ShadowDecoy | 1.7% | 0.0% | 0 | 1 |
| barrel | 1.0% | 0.0% | 0 | 2 |
| steam_blast | 0.9% | 0.0% | 0 | 1 |
| GlacialShatter | 0.6% | 0.0% | 0 | 2 |
| VoxelTornado | 0.5% | 0.0% | 0 | 1 |
| weapon | 0.5% | 0.0% | 0 | 2 |
| ultimate | 0.2% | 0.0% | 0 | 2 |
| thunder_storm | 0.2% | 0.0% | 0 | 1 |
| IceAura | 0.2% | 0.0% | 0 | 1 |

## 3. Card Pick Rate

| Card ID | Offered (Free) | Picked | Pick Rate (%) |
|---|---:|---:|---:|
| FireballMod_Damage | 8 | 8 | 100.0% |
| ChainLightningMod_Damage | 4 | 4 | 100.0% |
| FireballMod_Count | 3 | 3 | 100.0% |
| GlacialShatterCard | 2 | 2 | 100.0% |
| ShadowDecoyMod_Count | 2 | 2 | 100.0% |
| ShadowDecoyCard | 1 | 1 | 100.0% |
| IceAuraCard | 1 | 1 | 100.0% |
| VoxelTornadoCard | 1 | 1 | 100.0% |
| ChainLightningMod_Count | 1 | 1 | 100.0% |
| ChainLightningMod_Cooldown | 11 | 10 | 90.9% |
| OrbitalSword_Plus1Sphere | 10 | 9 | 90.0% |
| GlacialShatterMod_Cooldown | 6 | 5 | 83.3% |
| SkyfallSpireMod_Damage | 5 | 4 | 80.0% |
| Stat_GlobalDamage | 6 | 4 | 66.7% |
| SkyfallSpireMod_Count | 3 | 2 | 66.7% |
| IceAuraMod_Damage | 3 | 2 | 66.7% |
| OrbitalSword_Plus10Damage | 8 | 4 | 50.0% |
| WeaponMod_Power | 10 | 4 | 40.0% |
| IceAuraMod_Slow | 5 | 2 | 40.0% |
| FireballMod_Area | 3 | 1 | 33.3% |
| GlacialShatterMod_Damage | 10 | 3 | 30.0% |
| AreaTomeCard | 4 | 1 | 25.0% |
| VoxelTornadoMod_Damage | 4 | 1 | 25.0% |
| ShadowDecoyMod_Damage | 5 | 1 | 20.0% |
| WeaponMod_FireRate | 5 | 1 | 20.0% |
| VoxelTornadoMod_Duration | 6 | 1 | 16.7% |
| SkyfallSpireMod_Radius | 6 | 1 | 16.7% |
| ChronoTomeCard | 8 | 1 | 12.5% |
| WeaponMod_Radius | 8 | 1 | 12.5% |
| BattleFuryCard | 11 | 1 | 9.1% |
| SwiftBootsCard | 6 | 0 | 0.0% |
| ShadowDecoyMod_Radius | 5 | 0 | 0.0% |
| TitanHeartCard | 8 | 0 | 0.0% |
| Stat_MaxHP | 13 | 0 | 0.0% |
| BoomerangCard | 1 | 0 | 0.0% |

## 4. LevelUp Intervals (Sprint 12.1 Target on W30+: >= 15.0s)

- **W1–10 avg interval:** N/A (0 level-ups)
- **W10–30 avg interval:** N/A (0 level-ups)
- **W30+ avg interval:** 1.13s (76 level-ups)

## 5. Coins & Shards Per Hour by Meta Profile

| Meta Profile | Runs | Total PlayTime (min) | Total Coins | Coins/hr (Raw) | Coins/hr (1.25x Menu Overhead) | Shards/hr (Raw) |
|---|---:|---:|---:|---:|---:|---:|
| Full | 2 | 1.45 | 1797 | 74559 | 59648 | 0.0 |

## 6. Horde Density & Surround (Sprint 19 targets, AUDIT 8.4)

Living enemies sampled once per play-time second; values are medians across runs of each run's median for that minute. Surround = enemies in 3+ of 4 screen sectors (>= 2 per sector within 12 m of the hero), share of seconds from minute 3 on.
Targets: minute 1 = 15–30, minute 3 = 60–100, minute 6+ = 150–250 (cap 300), surround >= 40%.

| Meta Profile | Runs | Alive min 1 | Alive min 3 | Alive min 6+ | Surround after min 3 |
|---|---:|---:|---:|---:|---:|
| Full | 2 | 29 (n=2) | - | - | - |

## 7. BalanceCurveSimulator Forecast Comparison

### Analytical Wall Waves (`BalanceCurveSimulator`)

| Model Archetype | Assumed AoE DPS | Assumed ST DPS | Predicted Wall Wave | Req DPS at Wall |
|---|---:|---:|---:|---:|
| Run 1 Fresh (3 active Lv 2, 0% meta) | 110 | 55 | W12 | 121 |
| Early Meta (3 active Lv 5, 20% meta) | 385 | 180 | W19 | 404 |
| Mid Meta (3-4 active Lv 10 Overdrive, 40% meta) | 950 | 420 | W32 | 1062 |
| Late-Mid (6 active Lv 10 + Synergies, 65% meta) | 2400 | 1050 | W55 | 2497 |
| Endgame (6 active Lv 20 Awakened + Synergies, 100% meta) | 7500 | 3500 | Clears W100 | 739 |

### Analytical Economy & XP Forecast

- **Predicted Coins/hr (1.25x menu overhead):** W8=`1137` | W15=`1660` | W25=`2676` | W50=`4815` | W100=`8327`
- **Predicted Shards/hr (W25):** `49.7`
- **Predicted W30+ LevelUp interval (1.0x XP):** avg `80.6s` (min `15.6s`)


