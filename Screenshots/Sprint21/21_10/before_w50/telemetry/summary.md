# BalanceBot Batch Summary

- **Generated (UTC):** 2026-12-10 03:19:26
- **Total runs:** 2
- **Simulation:** fixed step 1/60 s per frame, effective speed 3.4x

## 1. Hero x Strategy x Meta

Median/P25/P75 count only runs that ended in death; runs stopped by the time/watchdog limit or by leaving the scene are listed as Stalled (with their wave).

| Hero | Strategy | Meta | Runs | Median Wave | P25 Wave | P75 Wave | Median Time (s) | Avg Kills | Avg Coins | Stalled |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| knight | GreedyDamage | Full | 2 | 50.0 | 50.0 | 50.0 | 20.3 | 196.5 | 16.5 | - |

## 2. Top Damage Sources (Share & Top-3 Frequency)

| Source ID | Avg Damage Share (%) | Top-3 Frequency (%) | Top-3 Count | Runs With Damage |
|---|---:|---:|---:|---:|
| Fireball | 18.2% | 100.0% | 2 | 2 |
| SkyfallSpire | 17.4% | 50.0% | 1 | 1 |
| VoxelTornado | 15.3% | 50.0% | 1 | 1 |
| weapon | 12.0% | 50.0% | 1 | 2 |
| reaction_explosion | 10.2% | 50.0% | 1 | 1 |
| orbital_small_sword | 8.0% | 0.0% | 0 | 2 |
| ChainLightning | 7.1% | 0.0% | 0 | 2 |
| status_burning | 4.3% | 0.0% | 0 | 2 |
| LaserTurret | 2.4% | 0.0% | 0 | 1 |
| reaction_wildfire | 1.4% | 0.0% | 0 | 1 |
| PoisonAlchemist | 1.0% | 0.0% | 0 | 1 |
| Shooter | 0.9% | 0.0% | 0 | 1 |
| ultimate | 0.9% | 0.0% | 0 | 2 |
| TarFlask | 0.8% | 0.0% | 0 | 1 |
| status_poisoned | 0.0% | 0.0% | 0 | 1 |

## 3. Card Pick Rate

| Card ID | Offered (Free) | Picked | Pick Rate (%) |
|---|---:|---:|---:|
| SkyfallSpireMod_Count | 1 | 1 | 100.0% |
| LaserTurretCard | 1 | 1 | 100.0% |
| ShooterCard | 1 | 1 | 100.0% |
| VoxelTornadoCard | 1 | 1 | 100.0% |
| FireballCard | 1 | 1 | 100.0% |
| PoisonFlaskCard | 1 | 1 | 100.0% |
| OrbitalSword_Plus10Damage | 1 | 1 | 100.0% |
| TarFlaskCard | 1 | 1 | 100.0% |
| TarFlaskMod_Area | 2 | 0 | 0.0% |
| WeaponMod_Radius | 1 | 0 | 0.0% |
| WeaponMod_FireRate | 1 | 0 | 0.0% |
| ShooterMod_Damage | 1 | 0 | 0.0% |
| SkyfallSpireMod_Damage | 1 | 0 | 0.0% |
| ChainLightningCard | 1 | 0 | 0.0% |
| SwiftBootsCard | 1 | 0 | 0.0% |
| WeaponMod_Power | 2 | 0 | 0.0% |
| ShadowDecoyCard | 1 | 0 | 0.0% |
| BattleFuryCard | 4 | 0 | 0.0% |
| Stat_GlobalDamage | 1 | 0 | 0.0% |
| GoldenIdolCard | 2 | 0 | 0.0% |
| OrbitalSmallSwordCard | 1 | 0 | 0.0% |

## 4. LevelUp Intervals (Sprint 12.1 Target on W30+: >= 15.0s)

- **W1–10 avg interval:** N/A (0 level-ups)
- **W10–30 avg interval:** N/A (0 level-ups)
- **W30+ avg interval:** 16.55s (2 level-ups)

## 5. Coins & Shards Per Hour by Meta Profile

| Meta Profile | Runs | Total PlayTime (min) | Total Coins | Coins/hr (Raw) | Coins/hr (1.25x Menu Overhead) | Shards/hr (Raw) |
|---|---:|---:|---:|---:|---:|---:|
| Full | 2 | 0.68 | 33 | 2930 | 2344 | 0.0 |

## 6. Horde Density & Surround (Sprint 19 targets, AUDIT 8.4)

Living enemies sampled once per play-time second; values are medians across runs of each run's median for that minute. Surround = enemies in 3+ of 4 screen sectors (>= 2 per sector within 12 m of the hero), share of seconds from minute 3 on.
Targets: minute 1 = 15–30, minute 3 = 60–100, minute 6+ = 150–250 (cap 300), surround >= 40%.

| Meta Profile | Runs | Alive min 1 | Alive min 3 | Alive min 6+ | Surround after min 3 |
|---|---:|---:|---:|---:|---:|
| Full | 2 | 99 (n=2) | - | - | - |

## 7. Reactions (Sprint 21.7f targets)

Medians across runs. Reaction + status damage = reaction rows plus Burning and Poisoned in the Damage Breakdown, share of all damage. Control = Frozen or Stunned share of enemy-seconds, bosses and mini-bosses excluded (sampled once per second). Surfaces and clouds: each run's 90th percentile, then the median and the maximum.
Targets: Elemental reaction + status damage 20–40%, control <= 30%, surfaces <= 40, clouds <= 10.

| Strategy | Meta | Runs | Median Wave | Reactions / min | Unique | Reaction + status dmg | Control | Surfaces p90 (max) | Clouds p90 (max) | Top reactions |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---|
| GreedyDamage | Full | 2 | 50.0 (n=2) | 57.7 (n=2) | 2 (n=2) | 16.0% (n=2) | 0.1% (n=2) | 4 (n=2) (5) | 0 (n=2) (0) | wildfire 56% · explosion 18% · stun 18% |

## 8. BalanceCurveSimulator Forecast Comparison

### Analytical Wall Waves (`BalanceCurveSimulator`)

| Model Archetype | Assumed AoE DPS | Assumed ST DPS | Predicted Wall Wave | Req DPS at Wall |
|---|---:|---:|---:|---:|
| Run 1 Fresh (3 active Lv 2, 0% meta) | 110 | 55 | W10 | 143 |
| Early Meta (3 active Lv 5, 20% meta) | 385 | 180 | W15 | 388 |
| Mid Meta (3-4 active Lv 10 Overdrive, 40% meta) | 950 | 420 | W23 | 994 |
| Late-Mid (6 active Lv 10 + Reactions, 65% meta) | 2400 | 1050 | W51 | 2465 |
| Endgame (6 active Lv 20 Awakened + Reactions, 100% meta) | 7500 | 3500 | Clears W100 | 739 |

### Analytical Economy & XP Forecast

- **Predicted Coins/hr (1.25x menu overhead):** W8=`1143` | W15=`2047` | W25=`3516` | W50=`5671` | W100=`8288`
- **Predicted Shards/hr (W25):** `62.1`
- **Predicted W30+ LevelUp interval (1.0x XP):** avg `73.2s` (min `42.8s`)


