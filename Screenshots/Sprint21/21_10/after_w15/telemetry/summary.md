# BalanceBot Batch Summary

- **Generated (UTC):** 2026-12-10 03:21:42
- **Total runs:** 2
- **Simulation:** fixed step 1/60 s per frame, effective speed 3.6x

## 1. Hero x Strategy x Meta

Median/P25/P75 count only runs that ended in death; runs stopped by the time/watchdog limit or by leaving the scene are listed as Stalled (with their wave).

| Hero | Strategy | Meta | Runs | Median Wave | P25 Wave | P75 Wave | Median Time (s) | Avg Kills | Avg Coins | Stalled |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| knight | GreedyDamage | Full | 2 | 15.0 | 15.0 | 15.0 | 20.3 | 173.0 | 67.5 | - |

## 2. Top Damage Sources (Share & Top-3 Frequency)

| Source ID | Avg Damage Share (%) | Top-3 Frequency (%) | Top-3 Count | Runs With Damage |
|---|---:|---:|---:|---:|
| barrel | 18.7% | 100.0% | 2 | 2 |
| SkyfallSpire | 18.6% | 50.0% | 1 | 1 |
| ChainLightning | 11.9% | 50.0% | 1 | 2 |
| Fireball | 10.9% | 50.0% | 1 | 2 |
| reaction_explosion | 9.9% | 50.0% | 1 | 1 |
| weapon | 9.3% | 0.0% | 0 | 2 |
| orbital_small_sword | 4.5% | 0.0% | 0 | 2 |
| LaserTurret | 4.2% | 0.0% | 0 | 1 |
| status_burning | 2.8% | 0.0% | 0 | 2 |
| TarFlask | 2.8% | 0.0% | 0 | 2 |
| RainCloud | 2.0% | 0.0% | 0 | 1 |
| reaction_electrify | 1.9% | 0.0% | 0 | 1 |
| reaction_wildfire | 1.6% | 0.0% | 0 | 2 |
| PoisonAlchemist | 0.6% | 0.0% | 0 | 1 |
| ultimate | 0.3% | 0.0% | 0 | 1 |

## 3. Card Pick Rate

| Card ID | Offered (Free) | Picked | Pick Rate (%) |
|---|---:|---:|---:|
| TarFlaskCard | 2 | 2 | 100.0% |
| TarFlaskMod_Damage | 2 | 2 | 100.0% |
| OrbitalSword_Plus1Sphere | 2 | 2 | 100.0% |
| FireballMod_Damage | 1 | 1 | 100.0% |
| LaserTurretCard | 1 | 1 | 100.0% |
| PoisonFlaskCard | 1 | 1 | 100.0% |
| FireballCard | 1 | 1 | 100.0% |
| RainCloudCard | 1 | 1 | 100.0% |
| PoisonFlaskMod_Count | 1 | 1 | 100.0% |
| Stat_GlobalDamage | 1 | 0 | 0.0% |
| CriticalLensCard | 1 | 0 | 0.0% |
| RainCloudMod_Radius | 2 | 0 | 0.0% |
| ShooterCard | 1 | 0 | 0.0% |
| AreaTomeCard | 1 | 0 | 0.0% |
| TitanHeartCard | 3 | 0 | 0.0% |
| OrbitalSmallSwordCard | 2 | 0 | 0.0% |
| FireballMod_Area | 1 | 0 | 0.0% |
| OrbitalSword_Plus10Damage | 1 | 0 | 0.0% |
| TarFlaskMod_Count | 1 | 0 | 0.0% |
| WeaponMod_FireRate | 1 | 0 | 0.0% |
| GoldenIdolCard | 3 | 0 | 0.0% |
| TarFlaskMod_Area | 2 | 0 | 0.0% |
| WeaponMod_Radius | 1 | 0 | 0.0% |
| ShadowDecoyCard | 1 | 0 | 0.0% |
| BattleFuryCard | 2 | 0 | 0.0% |
| IronSkinCard | 2 | 0 | 0.0% |
| Stat_MaxHP | 1 | 0 | 0.0% |

## 4. LevelUp Intervals (Sprint 12.1 Target on W30+: >= 15.0s)

- **W1–10 avg interval:** N/A (0 level-ups)
- **W10–30 avg interval:** 6.55s (6 level-ups)
- **W30+ avg interval:** N/A (no runs reached W30+) (0 level-ups)

## 5. Coins & Shards Per Hour by Meta Profile

| Meta Profile | Runs | Total PlayTime (min) | Total Coins | Coins/hr (Raw) | Coins/hr (1.25x Menu Overhead) | Shards/hr (Raw) |
|---|---:|---:|---:|---:|---:|---:|
| Full | 2 | 0.68 | 135 | 11985 | 9588 | 355.1 |

## 6. Horde Density & Surround (Sprint 19 targets, AUDIT 8.4)

Living enemies sampled once per play-time second; values are medians across runs of each run's median for that minute. Surround = enemies in 3+ of 4 screen sectors (>= 2 per sector within 12 m of the hero), share of seconds from minute 3 on.
Targets: minute 1 = 15–30, minute 3 = 60–100, minute 6+ = 150–250 (cap 300), surround >= 40%.

| Meta Profile | Runs | Alive min 1 | Alive min 3 | Alive min 6+ | Surround after min 3 |
|---|---:|---:|---:|---:|---:|
| Full | 2 | 57 (n=2) | - | - | - |

## 7. Reactions (Sprint 21.7f targets)

Medians across runs. Reaction + status damage = reaction rows plus Burning and Poisoned in the Damage Breakdown, share of all damage. Control = Frozen or Stunned share of enemy-seconds, bosses and mini-bosses excluded (sampled once per second). Surfaces and clouds: each run's 90th percentile, then the median and the maximum.
Targets: Elemental reaction + status damage 20–40%, control <= 30%, surfaces <= 40, clouds <= 10.

| Strategy | Meta | Runs | Median Wave | Reactions / min | Unique | Reaction + status dmg | Control | Surfaces p90 (max) | Clouds p90 (max) | Top reactions |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---|
| GreedyDamage | Full | 2 | 15.0 (n=2) | 113.9 (n=2) | 3 (n=2) | 16.2% (n=2) | 0.5% (n=2) | 5 (n=2) (5) | 1 (n=2) (2) | wildfire 36% · stun 31% · steam 14% |

## 8. BalanceCurveSimulator Forecast Comparison

### Analytical Wall Waves (`BalanceCurveSimulator`)

| Model Archetype | Assumed AoE DPS | Assumed ST DPS | Predicted Wall Wave | Req DPS at Wall |
|---|---:|---:|---:|---:|
| Run 1 Fresh (3 active Lv 2, 0% meta) | 110 | 55 | W13 | 122 |
| Early Meta (3 active Lv 5, 20% meta) | 385 | 180 | W20 | 386 |
| Mid Meta (3-4 active Lv 10 Overdrive, 40% meta) | 950 | 420 | W32 | 974 |
| Late-Mid (6 active Lv 10 + Reactions, 65% meta) | 2400 | 1050 | W52 | 2446 |
| Endgame (6 active Lv 20 Awakened + Reactions, 100% meta) | 7500 | 3500 | Clears W100 | 739 |

### Analytical Economy & XP Forecast

- **Predicted Coins/hr (1.25x menu overhead):** W8=`1080` | W15=`1824` | W25=`2979` | W50=`4990` | W100=`7863`
- **Predicted Shards/hr (W25):** `62.1`
- **Predicted W30+ LevelUp interval (1.0x XP):** avg `73.2s` (min `48.3s`)


