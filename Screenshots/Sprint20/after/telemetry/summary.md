# BalanceBot Batch Summary

- **Generated (UTC):** 2026-12-04 11:43:02
- **Total runs:** 2
- **Simulation:** fixed step 1/60 s per frame, effective speed 3.1x

## 1. Hero x Strategy x Meta

Median/P25/P75 count only runs that ended in death; runs stopped by the time/watchdog limit are listed as Stalled (with their wave).

| Hero | Strategy | Meta | Runs | Median Wave | P25 Wave | P75 Wave | Median Time (s) | Avg Kills | Avg Coins | Stalled |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| knight | GreedyDamage | Full | 2 | 34.0 | 34.0 | 34.0 | 43.3 | 2959.5 | 480.0 | - |

## 2. Top Damage Sources (Share & Top-3 Frequency)

| Source ID | Avg Damage Share (%) | Top-3 Frequency (%) | Top-3 Count | Runs With Damage |
|---|---:|---:|---:|---:|
| Fireball | 29.5% | 100.0% | 2 | 2 |
| EarthquakeSlam | 23.3% | 50.0% | 1 | 1 |
| SkyfallSpire | 21.5% | 100.0% | 2 | 2 |
| ChainLightning | 13.5% | 50.0% | 1 | 2 |
| orbital_small_sword | 9.1% | 0.0% | 0 | 2 |
| steam_blast | 0.8% | 0.0% | 0 | 1 |
| barrel | 0.7% | 0.0% | 0 | 2 |
| weapon | 0.5% | 0.0% | 0 | 2 |
| thunder_storm | 0.5% | 0.0% | 0 | 1 |
| GlacialShatter | 0.2% | 0.0% | 0 | 1 |
| IceAura | 0.2% | 0.0% | 0 | 1 |
| ultimate | 0.2% | 0.0% | 0 | 2 |
| LaserTurret | 0.1% | 0.0% | 0 | 1 |

## 3. Card Pick Rate

| Card ID | Offered (Free) | Picked | Pick Rate (%) |
|---|---:|---:|---:|
| SkyfallSpireMod_Damage | 4 | 4 | 100.0% |
| SeismicHammerMod_Damage | 1 | 1 | 100.0% |
| GlacialShatterMod_Damage | 1 | 1 | 100.0% |
| ChainLightningMod_Cooldown | 1 | 1 | 100.0% |
| CriticalLensMod_Multiplier | 1 | 1 | 100.0% |
| FireballCard | 1 | 1 | 100.0% |
| OrbitalSmallSwordCard | 1 | 1 | 100.0% |
| LaserTurretCard | 1 | 1 | 100.0% |
| SeismicHammerMod_Cooldown | 1 | 1 | 100.0% |
| SkyfallSpireMod_Radius | 1 | 1 | 100.0% |
| ChainLightningMod_Count | 1 | 1 | 100.0% |
| OrbitalSword_Plus1Sphere | 1 | 1 | 100.0% |
| IceAuraCard | 1 | 1 | 100.0% |
| LaserTurretMod_Duration | 1 | 1 | 100.0% |
| LaserTurretMod_Cooldown | 1 | 1 | 100.0% |
| GlacialShatterCard | 1 | 1 | 100.0% |
| CriticalLensCard | 1 | 1 | 100.0% |
| SkyfallSpireMod_Count | 1 | 1 | 100.0% |
| ChainLightningMod_Damage | 5 | 4 | 80.0% |
| Stat_GlobalDamage | 3 | 2 | 66.7% |
| FireballMod_Damage | 3 | 2 | 66.7% |
| CriticalLensMod | 2 | 1 | 50.0% |
| FireballMod_Count | 2 | 1 | 50.0% |
| OrbitalSword_Plus10Damage | 5 | 2 | 40.0% |
| LaserTurretMod_Damage | 3 | 1 | 33.3% |
| BattleFuryMod | 3 | 1 | 33.3% |
| WeaponMod_Radius | 4 | 1 | 25.0% |
| BattleFuryCard | 4 | 1 | 25.0% |
| WeaponMod_Power | 4 | 1 | 25.0% |
| OrbitalSword_SpeedAndRadius | 4 | 1 | 25.0% |
| AreaTomeMod | 7 | 1 | 14.3% |
| Stat_MagnetRadius | 11 | 0 | 0.0% |
| IceAuraMod_Slow | 2 | 0 | 0.0% |
| BoomerangCard | 1 | 0 | 0.0% |
| Stat_MaxHP | 5 | 0 | 0.0% |

## 4. LevelUp Intervals (Sprint 12.1 Target on W30+: >= 15.0s)

- **W1–10 avg interval:** N/A (0 level-ups)
- **W10–30 avg interval:** N/A (0 level-ups)
- **W30+ avg interval:** 2.47s (34 level-ups)

## 5. Coins & Shards Per Hour by Meta Profile

| Meta Profile | Runs | Total PlayTime (min) | Total Coins | Coins/hr (Raw) | Coins/hr (1.25x Menu Overhead) | Shards/hr (Raw) |
|---|---:|---:|---:|---:|---:|---:|
| Full | 2 | 1.44 | 960 | 39870 | 31896 | 0.0 |

## 6. Horde Density & Surround (Sprint 19 targets, AUDIT 8.4)

Living enemies sampled once per play-time second; values are medians across runs of each run's median for that minute. Surround = enemies in 3+ of 4 screen sectors (>= 2 per sector within 12 m of the hero), share of seconds from minute 3 on.
Targets: minute 1 = 15–30, minute 3 = 60–100, minute 6+ = 150–250 (cap 300), surround >= 40%.

| Meta Profile | Runs | Alive min 1 | Alive min 3 | Alive min 6+ | Surround after min 3 |
|---|---:|---:|---:|---:|---:|
| Full | 2 | 93 (n=2) | - | - | - |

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


