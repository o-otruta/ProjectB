# BalanceBot Batch Summary

- **Generated (UTC):** 2026-12-04 12:39:48
- **Total runs:** 2
- **Simulation:** fixed step 1/60 s per frame, effective speed 3.1x

## 1. Hero x Strategy x Meta

Median/P25/P75 count only runs that ended in death; runs stopped by the time/watchdog limit are listed as Stalled (with their wave).

| Hero | Strategy | Meta | Runs | Median Wave | P25 Wave | P75 Wave | Median Time (s) | Avg Kills | Avg Coins | Stalled |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| knight | GreedyDamage | Full | 2 | 34.0 | 34.0 | 34.0 | 18.3 | 192.0 | 19.0 | - |

## 2. Top Damage Sources (Share & Top-3 Frequency)

| Source ID | Avg Damage Share (%) | Top-3 Frequency (%) | Top-3 Count | Runs With Damage |
|---|---:|---:|---:|---:|
| SkyfallSpire | 23.5% | 50.0% | 1 | 1 |
| Fireball | 17.3% | 100.0% | 2 | 2 |
| weapon | 11.6% | 50.0% | 1 | 2 |
| BuzzsawChakram | 9.0% | 50.0% | 1 | 1 |
| ChainLightning | 8.8% | 0.0% | 0 | 2 |
| GlacialShatter | 5.9% | 0.0% | 0 | 2 |
| orbital_small_sword | 5.8% | 0.0% | 0 | 2 |
| steam_blast | 4.7% | 50.0% | 1 | 1 |
| IceAura | 3.7% | 0.0% | 0 | 1 |
| barrel | 3.6% | 0.0% | 0 | 2 |
| LaserTurret | 2.9% | 0.0% | 0 | 1 |
| ultimate | 2.4% | 0.0% | 0 | 2 |
| thunder_storm | 1.0% | 0.0% | 0 | 1 |

## 3. Card Pick Rate

| Card ID | Offered (Free) | Picked | Pick Rate (%) |
|---|---:|---:|---:|
| BuzzsawChakramMod_Count | 1 | 1 | 100.0% |
| BuzzsawChakramCard | 1 | 1 | 100.0% |
| LaserTurretCard | 1 | 1 | 100.0% |
| FireballMod_Count | 1 | 1 | 100.0% |
| WeaponMod_Power | 1 | 1 | 100.0% |
| GlacialShatterCard | 3 | 2 | 66.7% |
| WeaponMod_Radius | 2 | 1 | 50.0% |
| IceAuraCard | 2 | 1 | 50.0% |
| Stat_GlobalDamage | 2 | 0 | 0.0% |
| IronSkinCard | 2 | 0 | 0.0% |
| WeaponMod_FireRate | 1 | 0 | 0.0% |
| LaserTurretMod_Damage | 1 | 0 | 0.0% |
| SwiftBootsCard | 1 | 0 | 0.0% |
| ChronoTomeCard | 1 | 0 | 0.0% |
| GlacialShatterMod_Radius | 1 | 0 | 0.0% |
| VampiricFangCard | 1 | 0 | 0.0% |
| BattleFuryCard | 1 | 0 | 0.0% |
| AreaTomeCard | 1 | 0 | 0.0% |
| PoisonFlaskCard | 1 | 0 | 0.0% |
| TitanHeartCard | 2 | 0 | 0.0% |
| FireballMod_Area | 2 | 0 | 0.0% |
| BuzzsawChakramMod_Damage | 1 | 0 | 0.0% |

## 4. LevelUp Intervals (Sprint 12.1 Target on W30+: >= 15.0s)

- **W1–10 avg interval:** N/A (0 level-ups)
- **W10–30 avg interval:** N/A (0 level-ups)
- **W30+ avg interval:** 8.71s (3 level-ups)

## 5. Coins & Shards Per Hour by Meta Profile

| Meta Profile | Runs | Total PlayTime (min) | Total Coins | Coins/hr (Raw) | Coins/hr (1.25x Menu Overhead) | Shards/hr (Raw) |
|---|---:|---:|---:|---:|---:|---:|
| Full | 2 | 0.61 | 38 | 3743 | 2994 | 0.0 |

## 6. Horde Density & Surround (Sprint 19 targets, AUDIT 8.4)

Living enemies sampled once per play-time second; values are medians across runs of each run's median for that minute. Surround = enemies in 3+ of 4 screen sectors (>= 2 per sector within 12 m of the hero), share of seconds from minute 3 on.
Targets: minute 1 = 15–30, minute 3 = 60–100, minute 6+ = 150–250 (cap 300), surround >= 40%.

| Meta Profile | Runs | Alive min 1 | Alive min 3 | Alive min 6+ | Surround after min 3 |
|---|---:|---:|---:|---:|---:|
| Full | 2 | 198 (n=2) | - | - | - |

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
