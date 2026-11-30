# BalanceBot Batch Summary

- **Generated (UTC):** 2026-11-30 19:06:33
- **Total runs:** 34
- **Simulation:** fixed step 1/60 s per frame, effective speed 4.3x

## 1. Hero x Strategy x Meta

Median/P25/P75 count only runs that ended in death; runs stopped by the time/watchdog limit are listed as Stalled (with their wave).

| Hero | Strategy | Meta | Runs | Median Wave | P25 Wave | P75 Wave | Median Time (s) | Avg Kills | Avg Coins | Stalled |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| knight | GreedyDamage | Full | 34 | 34.0 | 34.0 | 34.0 | 7.2 | 35.5 | 1.7 | - |

## 2. Top Damage Sources (Share & Top-3 Frequency)

| Source ID | Avg Damage Share (%) | Top-3 Frequency (%) | Top-3 Count | Runs With Damage |
|---|---:|---:|---:|---:|
| orbital_small_sword | 5.9% | 5.9% | 2 | 2 |
| ShadowDecoy | 5.9% | 5.9% | 2 | 2 |
| SkyfallSpire | 5.9% | 5.9% | 2 | 2 |
| VoxelTornado | 5.9% | 5.9% | 2 | 2 |
| MiniDragon | 5.9% | 5.9% | 2 | 2 |
| LaserTurret | 5.9% | 5.9% | 2 | 2 |
| IceAura | 5.9% | 5.9% | 2 | 2 |
| BlackHole | 5.9% | 5.9% | 2 | 2 |
| GlacialShatter | 5.9% | 5.9% | 2 | 2 |
| BuzzsawChakram | 5.9% | 5.9% | 2 | 2 |
| ChainLightning | 5.9% | 5.9% | 2 | 2 |
| Boomerang | 5.9% | 5.9% | 2 | 2 |
| Fireball | 5.9% | 5.9% | 2 | 2 |
| Shooter | 5.9% | 5.9% | 2 | 2 |
| GuardianShield | 5.9% | 5.9% | 2 | 2 |
| PoisonAlchemist | 5.9% | 5.9% | 2 | 2 |
| EarthquakeSlam | 5.9% | 5.9% | 2 | 2 |

## 3. Card Pick Rate

| Card ID | Offered (Free) | Picked | Pick Rate (%) |
|---|---:|---:|---:|
| PoisonFlaskCard | 31 | 31 | 100.0% |
| FireballCard | 5 | 5 | 100.0% |
| GlacialShatterCard | 3 | 3 | 100.0% |
| SkyfallSpireCard | 2 | 2 | 100.0% |
| IceAuraCard | 1 | 1 | 100.0% |
| VoxelTornadoCard | 1 | 1 | 100.0% |
| GuardianShieldCard | 32 | 30 | 93.8% |
| ShooterCard | 32 | 29 | 90.6% |
| GoldenIdolCard | 29 | 0 | 0.0% |
| TitanHeartCard | 32 | 0 | 0.0% |
| CriticalLensCard | 2 | 0 | 0.0% |
| Stat_MagnetRadius | 2 | 0 | 0.0% |
| AreaTomeCard | 3 | 0 | 0.0% |
| BattleFuryCard | 1 | 0 | 0.0% |
| SwiftBootsCard | 34 | 0 | 0.0% |
| Stat_GlobalDamage | 31 | 0 | 0.0% |
| WeaponMod_Radius | 5 | 0 | 0.0% |
| Stat_MaxHP | 31 | 0 | 0.0% |
| OrbitalSmallSwordCard | 30 | 0 | 0.0% |
| WeaponMod_Power | 5 | 0 | 0.0% |

## 4. LevelUp Intervals (Sprint 12.1 Target on W30+: >= 15.0s)

- **W1–10 avg interval:** N/A (0 level-ups)
- **W10–30 avg interval:** N/A (0 level-ups)
- **W30+ avg interval:** N/A (no runs reached W30+) (0 level-ups)

## 5. Coins & Shards Per Hour by Meta Profile

| Meta Profile | Runs | Total PlayTime (min) | Total Coins | Coins/hr (Raw) | Coins/hr (1.25x Menu Overhead) | Shards/hr (Raw) |
|---|---:|---:|---:|---:|---:|---:|
| Full | 34 | 4.09 | 57 | 836 | 669 | 0.0 |

## 6. Horde Density & Surround (Sprint 19 targets, AUDIT 8.4)

Living enemies sampled once per play-time second; values are medians across runs of each run's median for that minute. Surround = enemies in 3+ of 4 screen sectors (>= 2 per sector within 12 m of the hero), share of seconds from minute 3 on.
Targets: minute 1 = 15–30, minute 3 = 60–100, minute 6+ = 150–250 (cap 300), surround >= 40%.

| Meta Profile | Runs | Alive min 1 | Alive min 3 | Alive min 6+ | Surround after min 3 |
|---|---:|---:|---:|---:|---:|
| Full | 34 | 0 (n=34) | - | - | - |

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


