# BalanceBot Batch Summary

- **Generated (UTC):** 2026-11-30 15:58:37
- **Total runs:** 2
- **Simulation:** fixed step 1/60 s per frame, effective speed 2.9x

## 1. Hero x Strategy x Meta

Median/P25/P75 count only runs that ended in death; runs stopped by the time/watchdog limit are listed as Stalled (with their wave).

| Hero | Strategy | Meta | Runs | Median Wave | P25 Wave | P75 Wave | Median Time (s) | Avg Kills | Avg Coins | Stalled |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| knight | GreedyDamage | Full | 2 | 34.0 | 34.0 | 34.0 | 43.5 | 2967.0 | 382.0 | - |

## 2. Top Damage Sources (Share & Top-3 Frequency)

| Source ID | Avg Damage Share (%) | Top-3 Frequency (%) | Top-3 Count | Runs With Damage |
|---|---:|---:|---:|---:|
| Fireball | 40.9% | 100.0% | 2 | 2 |
| SkyfallSpire | 30.3% | 100.0% | 2 | 2 |
| ChainLightning | 15.9% | 100.0% | 2 | 2 |
| orbital_small_sword | 7.9% | 0.0% | 0 | 2 |
| steam_blast | 1.3% | 0.0% | 0 | 2 |
| weapon | 0.9% | 0.0% | 0 | 2 |
| thunder_storm | 0.8% | 0.0% | 0 | 2 |
| barrel | 0.8% | 0.0% | 0 | 2 |
| GlacialShatter | 0.5% | 0.0% | 0 | 2 |
| IceAura | 0.5% | 0.0% | 0 | 2 |
| ultimate | 0.2% | 0.0% | 0 | 2 |

## 3. Card Pick Rate

| Card ID | Offered (Free) | Picked | Pick Rate (%) |
|---|---:|---:|---:|
| SkyfallSpireMod_Damage | 5 | 5 | 100.0% |
| SkyfallSpireMod_Count | 2 | 2 | 100.0% |
| FireballMod_Damage | 2 | 2 | 100.0% |
| IceAuraCard | 2 | 2 | 100.0% |
| FireballMod_Count | 2 | 2 | 100.0% |
| GlacialShatterCard | 2 | 2 | 100.0% |
| IceAuraMod_Damage | 1 | 1 | 100.0% |
| OrbitalSword_Plus10Damage | 6 | 5 | 83.3% |
| ChainLightningMod_Cooldown | 4 | 3 | 75.0% |
| ChainLightningMod_Count | 3 | 2 | 66.7% |
| GlacialShatterMod_Damage | 4 | 2 | 50.0% |
| FireballMod_Area | 2 | 1 | 50.0% |
| GlacialShatterMod_Cooldown | 2 | 1 | 50.0% |
| WeaponMod_Radius | 11 | 5 | 45.5% |
| WeaponMod_FireRate | 9 | 3 | 33.3% |
| ChainLightningMod_Damage | 3 | 1 | 33.3% |
| SkyfallSpireMod_Radius | 5 | 1 | 20.0% |
| Stat_GlobalDamage | 6 | 1 | 16.7% |
| IceAuraMod_Slow | 4 | 0 | 0.0% |
| WeaponMod_Power | 1 | 0 | 0.0% |
| CriticalLensCard | 3 | 0 | 0.0% |
| Stat_MagnetRadius | 2 | 0 | 0.0% |
| IceAuraMod_Radius | 1 | 0 | 0.0% |
| IronSkinCard | 4 | 0 | 0.0% |
| Stat_MaxHP | 7 | 0 | 0.0% |
| OrbitalSword_SpeedAndRadius | 5 | 0 | 0.0% |
| GoldenIdolCard | 2 | 0 | 0.0% |
| ChronoTomeCard | 5 | 0 | 0.0% |
| GlacialShatterMod_Radius | 5 | 0 | 0.0% |
| VampiricFangCard | 4 | 0 | 0.0% |
| BattleFuryCard | 5 | 0 | 0.0% |
| AreaTomeCard | 4 | 0 | 0.0% |
| PoisonFlaskCard | 2 | 0 | 0.0% |
| TitanHeartCard | 5 | 0 | 0.0% |
| SwiftBootsCard | 1 | 0 | 0.0% |

## 4. LevelUp Intervals (Sprint 12.1 Target on W30+: >= 15.0s)

- **W1–10 avg interval:** N/A (0 level-ups)
- **W10–30 avg interval:** N/A (0 level-ups)
- **W30+ avg interval:** 2.40s (36 level-ups)

## 5. Coins & Shards Per Hour by Meta Profile

| Meta Profile | Runs | Total PlayTime (min) | Total Coins | Coins/hr (Raw) | Coins/hr (1.25x Menu Overhead) | Shards/hr (Raw) |
|---|---:|---:|---:|---:|---:|---:|
| Full | 2 | 1.45 | 764 | 31638 | 25311 | 0.0 |

## 6. Horde Density & Surround (Sprint 19 targets, AUDIT 8.4)

Living enemies sampled once per play-time second; values are medians across runs of each run's median for that minute. Surround = enemies in 3+ of 4 screen sectors (>= 2 per sector within 12 m of the hero), share of seconds from minute 3 on.
Targets: minute 1 = 15–30, minute 3 = 60–100, minute 6+ = 150–250 (cap 300), surround >= 40%.

| Meta Profile | Runs | Alive min 1 | Alive min 3 | Alive min 6+ | Surround after min 3 |
|---|---:|---:|---:|---:|---:|
| Full | 2 | 90 (n=2) | - | - | - |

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


