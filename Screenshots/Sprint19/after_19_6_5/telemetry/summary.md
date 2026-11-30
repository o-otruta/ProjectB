# BalanceBot Batch Summary

- **Generated (UTC):** 2026-11-30 13:48:34
- **Total runs:** 2
- **Simulation:** fixed step 1/60 s per frame, effective speed 4.1x

## 1. Hero x Strategy x Meta

Median/P25/P75 count only runs that ended in death; runs stopped by the time/watchdog limit are listed as Stalled (with their wave).

| Hero | Strategy | Meta | Runs | Median Wave | P25 Wave | P75 Wave | Median Time (s) | Avg Kills | Avg Coins | Stalled |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| knight | GreedyDamage | Full | 2 | 34.0 | 34.0 | 34.0 | 20.3 | 182.5 | 18.5 | - |

## 2. Top Damage Sources (Share & Top-3 Frequency)

| Source ID | Avg Damage Share (%) | Top-3 Frequency (%) | Top-3 Count | Runs With Damage |
|---|---:|---:|---:|---:|
| SkyfallSpire | 18.6% | 50.0% | 1 | 1 |
| ShadowDecoy | 12.9% | 50.0% | 1 | 1 |
| PoisonAlchemist | 12.7% | 50.0% | 1 | 1 |
| toxic_inferno | 12.7% | 50.0% | 1 | 1 |
| weapon | 6.9% | 0.0% | 0 | 2 |
| Fireball | 6.7% | 0.0% | 0 | 2 |
| aegis_phalanx | 6.6% | 50.0% | 1 | 1 |
| ChainLightning | 6.5% | 0.0% | 0 | 2 |
| EarthquakeSlam | 6.1% | 50.0% | 1 | 1 |
| orbital_small_sword | 5.9% | 0.0% | 0 | 2 |
| GuardianShield | 2.8% | 0.0% | 0 | 1 |
| Shooter | 0.8% | 0.0% | 0 | 1 |
| ultimate | 0.8% | 0.0% | 0 | 2 |

## 3. Card Pick Rate

| Card ID | Offered (Free) | Picked | Pick Rate (%) |
|---|---:|---:|---:|
| GuardianShieldCard | 1 | 1 | 100.0% |
| SkyfallSpireMod_Radius | 1 | 1 | 100.0% |
| ChainLightningMod_Cooldown | 1 | 1 | 100.0% |
| FireballCard | 1 | 1 | 100.0% |
| ShadowDecoyCard | 1 | 1 | 100.0% |
| OrbitalSword_Plus10Damage | 1 | 1 | 100.0% |
| PoisonFlaskCard | 1 | 1 | 100.0% |
| ShooterCard | 2 | 1 | 50.0% |
| OrbitalSmallSwordCard | 2 | 1 | 50.0% |
| GoldenIdolCard | 2 | 0 | 0.0% |
| TitanHeartCard | 2 | 0 | 0.0% |
| ShadowDecoyMod_Radius | 1 | 0 | 0.0% |
| ShooterMod_Cooldown | 1 | 0 | 0.0% |
| WeaponMod_Power | 1 | 0 | 0.0% |
| Stat_GlobalDamage | 3 | 0 | 0.0% |
| AreaTomeCard | 1 | 0 | 0.0% |
| Stat_MaxHP | 2 | 0 | 0.0% |
| SwiftBootsCard | 2 | 0 | 0.0% |
| FireballMod_Area | 1 | 0 | 0.0% |

## 4. LevelUp Intervals (Sprint 12.1 Target on W30+: >= 15.0s)

- **W1–10 avg interval:** N/A (0 level-ups)
- **W10–30 avg interval:** N/A (0 level-ups)
- **W30+ avg interval:** 8.07s (3 level-ups)

## 5. Coins & Shards Per Hour by Meta Profile

| Meta Profile | Runs | Total PlayTime (min) | Total Coins | Coins/hr (Raw) | Coins/hr (1.25x Menu Overhead) | Shards/hr (Raw) |
|---|---:|---:|---:|---:|---:|---:|
| Full | 2 | 0.68 | 37 | 3286 | 2629 | 0.0 |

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


