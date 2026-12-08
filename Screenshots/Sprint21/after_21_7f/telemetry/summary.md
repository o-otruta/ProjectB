# BalanceBot Batch Summary

- **Generated (UTC):** 2026-12-08 04:31:35
- **Total runs:** 3
- **Simulation:** fixed step 1/60 s per frame, effective speed 3.2x

## 1. Hero x Strategy x Meta

Median/P25/P75 count only runs that ended in death; runs stopped by the time/watchdog limit are listed as Stalled (with their wave).

| Hero | Strategy | Meta | Runs | Median Wave | P25 Wave | P75 Wave | Median Time (s) | Avg Kills | Avg Coins | Stalled |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| knight | GreedyDamage | Full | 3 | 34.0 | 17.5 | 34.0 | 43.3 | 2319.7 | 313.0 | - |

## 2. Top Damage Sources (Share & Top-3 Frequency)

| Source ID | Avg Damage Share (%) | Top-3 Frequency (%) | Top-3 Count | Runs With Damage |
|---|---:|---:|---:|---:|
| reaction_electrify | 32.1% | 66.7% | 2 | 2 |
| Fireball | 9.6% | 66.7% | 2 | 2 |
| GlacialShatter | 6.9% | 66.7% | 2 | 2 |
| ChainLightning | 6.4% | 0.0% | 0 | 2 |
| PoisonAlchemist | 3.1% | 0.0% | 0 | 2 |
| reaction_explosion | 2.4% | 0.0% | 0 | 2 |
| SkyfallSpire | 1.6% | 0.0% | 0 | 2 |
| reaction_thermal_shock | 0.7% | 0.0% | 0 | 2 |
| EarthquakeSlam | 0.6% | 0.0% | 0 | 1 |
| barrel | 0.6% | 0.0% | 0 | 2 |
| TarFlask | 0.6% | 0.0% | 0 | 2 |
| RainCloud | 0.5% | 0.0% | 0 | 2 |
| weapon | 0.4% | 0.0% | 0 | 2 |
| VoxelTornado | 0.3% | 0.0% | 0 | 1 |
| Boomerang | 0.2% | 0.0% | 0 | 1 |
| orbital_small_sword | 0.2% | 0.0% | 0 | 2 |
| status_burning | 0.2% | 0.0% | 0 | 2 |
| ultimate | 0.1% | 0.0% | 0 | 2 |
| reaction_shatter | 0.1% | 0.0% | 0 | 2 |
| reaction_wildfire | 0.0% | 0.0% | 0 | 1 |

## 3. Card Pick Rate

| Card ID | Offered (Free) | Picked | Pick Rate (%) |
|---|---:|---:|---:|
| GlacialShatterMod_Damage | 5 | 5 | 100.0% |
| PoisonFlaskMod_Damage | 3 | 3 | 100.0% |
| ChainLightningMod_Damage | 3 | 3 | 100.0% |
| GlacialShatterMod_Radius | 1 | 1 | 100.0% |
| ChainLightningMod_Count | 1 | 1 | 100.0% |
| BoomerangCard | 1 | 1 | 100.0% |
| TarFlaskCard | 1 | 1 | 100.0% |
| BoomerangMod_Damage | 1 | 1 | 100.0% |
| FireballMod_Damage | 1 | 1 | 100.0% |
| SkyfallSpireCard | 1 | 1 | 100.0% |
| VoxelTornadoCard | 1 | 1 | 100.0% |
| FireballMod_Count | 1 | 1 | 100.0% |
| SeismicHammerMod_Damage | 1 | 1 | 100.0% |
| FireballCard | 1 | 1 | 100.0% |
| TarFlaskMod_Damage | 7 | 4 | 57.1% |
| WeaponMod_Power | 2 | 1 | 50.0% |
| OrbitalSword_Plus10Damage | 2 | 1 | 50.0% |
| WeaponMod_FireRate | 3 | 1 | 33.3% |
| WeaponMod_Radius | 4 | 1 | 25.0% |
| ShooterCard | 1 | 0 | 0.0% |
| SkyfallSpireMod_Radius | 1 | 0 | 0.0% |
| BattleFuryCard | 2 | 0 | 0.0% |
| AreaTomeMod | 2 | 0 | 0.0% |
| PoisonFlaskMod_Area | 1 | 0 | 0.0% |
| Stat_MaxHP | 5 | 0 | 0.0% |
| RainCloudMod_Damage | 5 | 0 | 0.0% |
| ChronoTomeCard | 6 | 0 | 0.0% |
| ChainLightningMod_Cooldown | 1 | 0 | 0.0% |
| VampiricFangCard | 3 | 0 | 0.0% |
| FireballMod_Area | 3 | 0 | 0.0% |
| VoxelTornadoMod_Duration | 2 | 0 | 0.0% |
| GuardianShieldCard | 1 | 0 | 0.0% |
| Stat_MagnetRadius | 7 | 0 | 0.0% |
| Stat_GlobalDamage | 4 | 0 | 0.0% |
| TitanHeartCard | 6 | 0 | 0.0% |

## 4. LevelUp Intervals (Sprint 12.1 Target on W30+: >= 15.0s)

- **W1–10 avg interval:** N/A (0 level-ups)
- **W10–30 avg interval:** N/A (0 level-ups)
- **W30+ avg interval:** 3.56s (24 level-ups)

## 5. Coins & Shards Per Hour by Meta Profile

| Meta Profile | Runs | Total PlayTime (min) | Total Coins | Coins/hr (Raw) | Coins/hr (1.25x Menu Overhead) | Shards/hr (Raw) |
|---|---:|---:|---:|---:|---:|---:|
| Full | 3 | 1.45 | 939 | 38975 | 31180 | 0.0 |

## 6. Horde Density & Surround (Sprint 19 targets, AUDIT 8.4)

Living enemies sampled once per play-time second; values are medians across runs of each run's median for that minute. Surround = enemies in 3+ of 4 screen sectors (>= 2 per sector within 12 m of the hero), share of seconds from minute 3 on.
Targets: minute 1 = 15–30, minute 3 = 60–100, minute 6+ = 150–250 (cap 300), surround >= 40%.

| Meta Profile | Runs | Alive min 1 | Alive min 3 | Alive min 6+ | Surround after min 3 |
|---|---:|---:|---:|---:|---:|
| Full | 3 | 90 (n=3) | - | - | - |

## 7. Reactions (Sprint 21.7f targets)

Medians across runs. Reaction + status damage = reaction rows plus Burning and Poisoned in the Damage Breakdown, share of all damage. Control = Frozen or Stunned share of enemy-seconds, bosses and mini-bosses excluded (sampled once per second). Surfaces and clouds: each run's 90th percentile, then the median and the maximum.
Targets: Elemental reaction + status damage 20–40%, control <= 30%, surfaces <= 40, clouds <= 10.

| Strategy | Meta | Runs | Median Wave | Reactions / min | Unique | Reaction + status dmg | Control | Surfaces p90 (max) | Clouds p90 (max) | Top reactions |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---|
| GreedyDamage | Full | 3 | 34.0 (n=3) | 4599.4 (n=3) | 10 (n=3) | 53.3% (n=2) | 7.4% (n=2) | 5 (n=3) (6) | 10 (n=3) (10) | stun 78% · freeze 12% · steam 3% |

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


