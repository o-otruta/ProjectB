# BalanceBot Batch Summary

- **Generated (UTC):** 2026-12-08 04:13:37
- **Total runs:** 3
- **Simulation:** fixed step 1/60 s per frame, effective speed 2.8x

## 1. Hero x Strategy x Meta

Median/P25/P75 count only runs that ended in death; runs stopped by the time/watchdog limit are listed as Stalled (with their wave).

| Hero | Strategy | Meta | Runs | Median Wave | P25 Wave | P75 Wave | Median Time (s) | Avg Kills | Avg Coins | Stalled |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| knight | GreedyDamage | Full | 3 | 34.0 | 17.5 | 34.0 | 8.7 | 901.3 | 90.7 | - |

## 2. Top Damage Sources (Share & Top-3 Frequency)

| Source ID | Avg Damage Share (%) | Top-3 Frequency (%) | Top-3 Count | Runs With Damage |
|---|---:|---:|---:|---:|
| EarthquakeSlam | 37.0% | 66.7% | 2 | 2 |
| SkyfallSpire | 12.4% | 66.7% | 2 | 2 |
| Fireball | 10.2% | 66.7% | 2 | 2 |
| ChainLightning | 4.9% | 0.0% | 0 | 2 |
| orbital_small_sword | 1.9% | 0.0% | 0 | 2 |
| status_burning | 0.1% | 0.0% | 0 | 2 |
| ultimate | 0.1% | 0.0% | 0 | 2 |
| weapon | 0.0% | 0.0% | 0 | 2 |
| BuzzsawChakram | 0.0% | 0.0% | 0 | 1 |

## 3. Card Pick Rate

| Card ID | Offered (Free) | Picked | Pick Rate (%) |
|---|---:|---:|---:|
| VoxelTornadoCard | 2 | 2 | 100.0% |
| SeismicHammerMod_Damage | 2 | 2 | 100.0% |
| TarFlaskCard | 1 | 1 | 100.0% |
| BuzzsawChakramCard | 1 | 1 | 100.0% |
| SkyfallSpireMod_Damage | 1 | 1 | 100.0% |
| FireballCard | 1 | 1 | 100.0% |
| SeismicHammerMod_Radius | 1 | 1 | 100.0% |
| BuzzsawChakramMod_Damage | 1 | 1 | 100.0% |
| IceAuraCard | 1 | 1 | 100.0% |
| BattleFuryCard | 3 | 2 | 66.7% |
| ShadowDecoyCard | 2 | 1 | 50.0% |
| GuardianShieldCard | 2 | 1 | 50.0% |
| OrbitalSword_Plus10Damage | 2 | 1 | 50.0% |
| WeaponMod_Power | 2 | 1 | 50.0% |
| FireballMod_Count | 3 | 1 | 33.3% |
| IronSkinCard | 4 | 0 | 0.0% |
| Stat_MaxHP | 2 | 0 | 0.0% |
| ShooterCard | 1 | 0 | 0.0% |
| ChainLightningMod_Damage | 1 | 0 | 0.0% |
| ChainLightningMod_Count | 2 | 0 | 0.0% |
| GoldenIdolCard | 2 | 0 | 0.0% |
| FireballMod_Area | 2 | 0 | 0.0% |
| AreaTomeMod | 2 | 0 | 0.0% |
| IceAuraMod_Radius | 1 | 0 | 0.0% |
| RainCloudCard | 1 | 0 | 0.0% |
| FireballMod_Damage | 3 | 0 | 0.0% |
| VoxelTornadoMod_Duration | 1 | 0 | 0.0% |
| WeaponMod_FireRate | 3 | 0 | 0.0% |
| Stat_MagnetRadius | 2 | 0 | 0.0% |
| Stat_GlobalDamage | 1 | 0 | 0.0% |
| TitanHeartCard | 4 | 0 | 0.0% |
| IceAuraMod_Slow | 2 | 0 | 0.0% |
| SwiftBootsCard | 1 | 0 | 0.0% |

## 4. LevelUp Intervals (Sprint 12.1 Target on W30+: >= 15.0s)

- **W1–10 avg interval:** N/A (0 level-ups)
- **W10–30 avg interval:** N/A (0 level-ups)
- **W30+ avg interval:** 1.44s (12 level-ups)

## 5. Coins & Shards Per Hour by Meta Profile

| Meta Profile | Runs | Total PlayTime (min) | Total Coins | Coins/hr (Raw) | Coins/hr (1.25x Menu Overhead) | Shards/hr (Raw) |
|---|---:|---:|---:|---:|---:|---:|
| Full | 3 | 0.29 | 272 | 56114 | 44891 | 0.0 |

## 6. Horde Density & Surround (Sprint 19 targets, AUDIT 8.4)

Living enemies sampled once per play-time second; values are medians across runs of each run's median for that minute. Surround = enemies in 3+ of 4 screen sectors (>= 2 per sector within 12 m of the hero), share of seconds from minute 3 on.
Targets: minute 1 = 15–30, minute 3 = 60–100, minute 6+ = 150–250 (cap 300), surround >= 40%.

| Meta Profile | Runs | Alive min 1 | Alive min 3 | Alive min 6+ | Surround after min 3 |
|---|---:|---:|---:|---:|---:|
| Full | 3 | 35 (n=3) | - | - | - |

## 7. Reactions (Sprint 21.7f targets)

Medians across runs. Reaction + status damage = reaction rows plus Burning and Poisoned in the Damage Breakdown, share of all damage. Control = Frozen or Stunned share of enemy-seconds, bosses and mini-bosses excluded (sampled once per second). Surfaces and clouds: each run's 90th percentile, then the median and the maximum.
Targets: Elemental reaction + status damage 20–40%, control <= 30%, surfaces <= 40, clouds <= 10.

| Strategy | Meta | Runs | Median Wave | Reactions / min | Unique | Reaction + status dmg | Control | Surfaces p90 (max) | Clouds p90 (max) | Top reactions |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---|
| GreedyDamage | Full | 3 | 34.0 (n=3) | 0.0 (n=3) | 0 (n=3) | 0.2% (n=2) | 0.0% (n=2) | 10 (n=3) (12) | 0 (n=3) (0) | stun 100% |

## 8. BalanceCurveSimulator Forecast Comparison

### Analytical Wall Waves (`BalanceCurveSimulator`)

| Model Archetype | Assumed AoE DPS | Assumed ST DPS | Predicted Wall Wave | Req DPS at Wall |
|---|---:|---:|---:|---:|
| Run 1 Fresh (3 active Lv 2, 0% meta) | 110 | 55 | W12 | 121 |
| Early Meta (3 active Lv 5, 20% meta) | 385 | 180 | W19 | 404 |
| Mid Meta (3-4 active Lv 10 Overdrive, 40% meta) | 950 | 420 | W32 | 1062 |
| Late-Mid (6 active Lv 10 + Reactions, 65% meta) | 2400 | 1050 | W55 | 2497 |
| Endgame (6 active Lv 20 Awakened + Reactions, 100% meta) | 7500 | 3500 | Clears W100 | 739 |

### Analytical Economy & XP Forecast

- **Predicted Coins/hr (1.25x menu overhead):** W8=`1137` | W15=`1660` | W25=`2676` | W50=`4815` | W100=`8327`
- **Predicted Shards/hr (W25):** `49.7`
- **Predicted W30+ LevelUp interval (1.0x XP):** avg `80.6s` (min `15.6s`)


