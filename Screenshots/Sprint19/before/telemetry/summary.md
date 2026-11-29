# BalanceBot Batch Summary

- **Generated (UTC):** 2026-11-29 10:36:37
- **Total runs:** 3
- **Simulation:** fixed step 1/60 s per frame, effective speed 2.9x

## 1. Hero x Strategy x Meta

Median/P25/P75 count only runs that ended in death; runs stopped by the time/watchdog limit are listed as Stalled (with their wave).

| Hero | Strategy | Meta | Runs | Median Wave | P25 Wave | P75 Wave | Median Time (s) | Avg Kills | Avg Coins | Stalled |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| knight | GreedyDamage | Full | 2 | 34.0 | 34.0 | 34.0 | 43.4 | 3232.0 | 1155.5 | - |
| knight | Manual | PlayerSave | 1 | 1.0 | 1.0 | 1.0 | 0.1 | 0.0 | 0.0 | - |

## 2. Top Damage Sources (Share & Top-3 Frequency)

| Source ID | Avg Damage Share (%) | Top-3 Frequency (%) | Top-3 Count | Runs With Damage |
|---|---:|---:|---:|---:|
| Fireball | 23.6% | 66.7% | 2 | 2 |
| SkyfallSpire | 13.4% | 66.7% | 2 | 2 |
| blade_storm | 12.9% | 33.3% | 1 | 1 |
| ChainLightning | 10.9% | 33.3% | 1 | 2 |
| orbital_small_sword | 3.6% | 0.0% | 0 | 2 |
| barrel | 0.5% | 0.0% | 0 | 2 |
| Boomerang | 0.4% | 0.0% | 0 | 1 |
| weapon | 0.4% | 0.0% | 0 | 2 |
| steam_blast | 0.3% | 0.0% | 0 | 1 |
| thunder_storm | 0.3% | 0.0% | 0 | 1 |
| GlacialShatter | 0.2% | 0.0% | 0 | 1 |
| IceAura | 0.1% | 0.0% | 0 | 1 |
| ultimate | 0.1% | 0.0% | 0 | 2 |
| Shooter | 0.0% | 0.0% | 0 | 1 |

## 3. Card Pick Rate

| Card ID | Offered (Free) | Picked | Pick Rate (%) |
|---|---:|---:|---:|
| SkyfallSpireMod_Count | 4 | 4 | 100.0% |
| ChainLightningMod_Count | 4 | 4 | 100.0% |
| CriticalLensMod_Multiplier | 1 | 1 | 100.0% |
| GlacialShatterCard | 1 | 1 | 100.0% |
| BoomerangMod_Damage | 1 | 1 | 100.0% |
| OrbitalSword_Plus1Sphere | 1 | 1 | 100.0% |
| IceAuraCard | 1 | 1 | 100.0% |
| BoomerangCard | 1 | 1 | 100.0% |
| ShooterCard | 1 | 1 | 100.0% |
| FireballCard | 1 | 1 | 100.0% |
| ChainLightningMod_Cooldown | 13 | 12 | 92.3% |
| SkyfallSpireMod_Damage | 9 | 8 | 88.9% |
| FireballMod_Count | 6 | 5 | 83.3% |
| BoomerangMod_Count | 4 | 3 | 75.0% |
| ChainLightningMod_Damage | 12 | 8 | 66.7% |
| GlacialShatterMod_Cooldown | 3 | 2 | 66.7% |
| FireballMod_Damage | 3 | 2 | 66.7% |
| ShooterMod_Count | 5 | 3 | 60.0% |
| GlacialShatterMod_Damage | 6 | 3 | 50.0% |
| IceAuraMod_Damage | 6 | 3 | 50.0% |
| ShooterMod_Cooldown | 4 | 2 | 50.0% |
| CriticalLensMod | 2 | 1 | 50.0% |
| OrbitalSword_Plus10Damage | 12 | 5 | 41.7% |
| CriticalLensCard | 3 | 1 | 33.3% |
| WeaponMod_Power | 13 | 4 | 30.8% |
| ShooterMod_Damage | 7 | 2 | 28.6% |
| WeaponMod_Radius | 11 | 3 | 27.3% |
| Stat_GlobalDamage | 9 | 2 | 22.2% |
| WeaponMod_FireRate | 15 | 3 | 20.0% |
| SkyfallSpireMod_Radius | 13 | 2 | 15.4% |
| SwiftBootsCard | 9 | 1 | 11.1% |
| TitanHeartCard | 5 | 0 | 0.0% |
| Stat_MaxHP | 8 | 0 | 0.0% |
| PoisonFlaskCard | 1 | 0 | 0.0% |
| BoomerangMod_Pierce | 5 | 0 | 0.0% |

## 4. LevelUp Intervals (Sprint 12.1 Target on W30+: >= 15.0s)

- **W1–10 avg interval:** N/A (0 level-ups)
- **W10–30 avg interval:** N/A (0 level-ups)
- **W30+ avg interval:** 1.01s (85 level-ups)

## 5. Coins & Shards Per Hour by Meta Profile

| Meta Profile | Runs | Total PlayTime (min) | Total Coins | Coins/hr (Raw) | Coins/hr (1.25x Menu Overhead) | Shards/hr (Raw) |
|---|---:|---:|---:|---:|---:|---:|
| PlayerSave | 1 | 0.00 | 0 | 0 | 0 | 0.0 |
| Full | 2 | 1.45 | 2311 | 95904 | 76723 | 83.0 |

## 6. Horde Density & Surround (Sprint 19 targets, AUDIT 8.4)

Living enemies sampled once per play-time second; values are medians across runs of each run's median for that minute. Surround = enemies in 3+ of 4 screen sectors (>= 2 per sector within 12 m of the hero), share of seconds from minute 3 on.
Targets: minute 1 = 15–30, minute 3 = 60–100, minute 6+ = 150–250 (cap 300), surround >= 40%.

| Meta Profile | Runs | Alive min 1 | Alive min 3 | Alive min 6+ | Surround after min 3 |
|---|---:|---:|---:|---:|---:|
| PlayerSave | 1 | 0 (n=1) | - | - | - |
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


