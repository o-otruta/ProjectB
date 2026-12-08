# BalanceBot Batch Summary

- **Generated (UTC):** 2026-12-08 06:48:08
- **Total runs:** 2
- **Simulation:** fixed step 1/60 s per frame, effective speed 3.0x

## 1. Hero x Strategy x Meta

Median/P25/P75 count only runs that ended in death; runs stopped by the time/watchdog limit or by leaving the scene are listed as Stalled (with their wave).

| Hero | Strategy | Meta | Runs | Median Wave | P25 Wave | P75 Wave | Median Time (s) | Avg Kills | Avg Coins | Stalled |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| knight | GreedyDamage | Full | 2 | 34.0 | 34.0 | 34.0 | 8.7 | 1413.5 | 140.0 | - |

## 2. Top Damage Sources (Share & Top-3 Frequency)

| Source ID | Avg Damage Share (%) | Top-3 Frequency (%) | Top-3 Count | Runs With Damage |
|---|---:|---:|---:|---:|
| reaction_electrify | 40.7% | 100.0% | 2 | 2 |
| Fireball | 17.0% | 100.0% | 2 | 2 |
| GlacialShatter | 15.6% | 100.0% | 2 | 2 |
| ChainLightning | 11.2% | 0.0% | 0 | 2 |
| reaction_explosion | 7.8% | 0.0% | 0 | 2 |
| PoisonAlchemist | 3.9% | 0.0% | 0 | 2 |
| reaction_thermal_shock | 2.2% | 0.0% | 0 | 2 |
| reaction_shatter | 0.5% | 0.0% | 0 | 2 |
| RainCloud | 0.5% | 0.0% | 0 | 2 |
| TarFlask | 0.2% | 0.0% | 0 | 2 |
| ultimate | 0.2% | 0.0% | 0 | 2 |
| weapon | 0.1% | 0.0% | 0 | 2 |
| reaction_wildfire | 0.0% | 0.0% | 0 | 1 |
| status_burning | 0.0% | 0.0% | 0 | 2 |

## 3. Card Pick Rate

| Card ID | Offered (Free) | Picked | Pick Rate (%) |
|---|---:|---:|---:|
| GlacialShatterMod_Damage | 2 | 2 | 100.0% |
| LaserTurretCard | 1 | 1 | 100.0% |
| ChainLightningMod_Damage | 1 | 1 | 100.0% |
| FireballMod_Count | 1 | 1 | 100.0% |
| VoxelTornadoCard | 1 | 1 | 100.0% |
| IceAuraCard | 1 | 1 | 100.0% |
| ShooterCard | 1 | 1 | 100.0% |
| FireballMod_Damage | 1 | 1 | 100.0% |
| TarFlaskCard | 1 | 1 | 100.0% |
| PoisonFlaskMod_Damage | 3 | 2 | 66.7% |
| WeaponMod_Power | 3 | 2 | 66.7% |
| FireballCard | 2 | 1 | 50.0% |
| TarFlaskMod_Damage | 2 | 1 | 50.0% |
| VampiricFangCard | 2 | 0 | 0.0% |
| PoisonFlaskMod_Area | 2 | 0 | 0.0% |
| ChainLightningMod_Count | 1 | 0 | 0.0% |
| BoomerangCard | 1 | 0 | 0.0% |
| IronSkinCard | 5 | 0 | 0.0% |
| Stat_MaxHP | 2 | 0 | 0.0% |
| GlacialShatterMod_Radius | 1 | 0 | 0.0% |
| VoxelTornadoMod_Duration | 1 | 0 | 0.0% |
| WeaponMod_FireRate | 3 | 0 | 0.0% |
| GuardianShieldCard | 1 | 0 | 0.0% |
| Stat_MagnetRadius | 4 | 0 | 0.0% |
| Stat_GlobalDamage | 2 | 0 | 0.0% |
| TitanHeartCard | 3 | 0 | 0.0% |
| ShadowDecoyCard | 1 | 0 | 0.0% |
| GoldenIdolCard | 1 | 0 | 0.0% |
| SwiftBootsCard | 1 | 0 | 0.0% |

## 4. LevelUp Intervals (Sprint 12.1 Target on W30+: >= 15.0s)

- **W1–10 avg interval:** N/A (0 level-ups)
- **W10–30 avg interval:** N/A (0 level-ups)
- **W30+ avg interval:** 1.67s (10 level-ups)

## 5. Coins & Shards Per Hour by Meta Profile

| Meta Profile | Runs | Total PlayTime (min) | Total Coins | Coins/hr (Raw) | Coins/hr (1.25x Menu Overhead) | Shards/hr (Raw) |
|---|---:|---:|---:|---:|---:|---:|
| Full | 2 | 0.29 | 280 | 57820 | 46256 | 0.0 |

## 6. Horde Density & Surround (Sprint 19 targets, AUDIT 8.4)

Living enemies sampled once per play-time second; values are medians across runs of each run's median for that minute. Surround = enemies in 3+ of 4 screen sectors (>= 2 per sector within 12 m of the hero), share of seconds from minute 3 on.
Targets: minute 1 = 15–30, minute 3 = 60–100, minute 6+ = 150–250 (cap 300), surround >= 40%.

| Meta Profile | Runs | Alive min 1 | Alive min 3 | Alive min 6+ | Surround after min 3 |
|---|---:|---:|---:|---:|---:|
| Full | 2 | 30 (n=2) | - | - | - |

## 7. Reactions (Sprint 21.7f targets)

Medians across runs. Reaction + status damage = reaction rows plus Burning and Poisoned in the Damage Breakdown, share of all damage. Control = Frozen or Stunned share of enemy-seconds, bosses and mini-bosses excluded (sampled once per second). Surfaces and clouds: each run's 90th percentile, then the median and the maximum.
Targets: Elemental reaction + status damage 20–40%, control <= 30%, surfaces <= 40, clouds <= 10.

| Strategy | Meta | Runs | Median Wave | Reactions / min | Unique | Reaction + status dmg | Control | Surfaces p90 (max) | Clouds p90 (max) | Top reactions |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---|
| GreedyDamage | Full | 2 | 34.0 (n=2) | 11312.8 (n=2) | 10 (n=2) | 51.3% (n=2) | 60.2% (n=2) | 3 (n=2) (3) | 4 (n=2) (4) | stun 72% · freeze 20% · thermal_shock 4% |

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


