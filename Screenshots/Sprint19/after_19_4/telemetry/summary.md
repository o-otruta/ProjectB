# BalanceBot Batch Summary

- **Generated (UTC):** 2026-11-29 22:41:13
- **Total runs:** 4
- **Simulation:** fixed step 1/60 s per frame, effective speed 2.2x

## 1. Hero x Strategy x Meta

Median/P25/P75 count only runs that ended in death; runs stopped by the time/watchdog limit are listed as Stalled (with their wave).

| Hero | Strategy | Meta | Runs | Median Wave | P25 Wave | P75 Wave | Median Time (s) | Avg Kills | Avg Coins | Stalled |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| knight | GreedyDamage | Full | 4 | 34.0 | 34.0 | 34.0 | 32.3 | 1602.3 | 225.5 | - |

## 2. Top Damage Sources (Share & Top-3 Frequency)

| Source ID | Avg Damage Share (%) | Top-3 Frequency (%) | Top-3 Count | Runs With Damage |
|---|---:|---:|---:|---:|
| BlackHole | 22.1% | 50.0% | 2 | 2 |
| Fireball | 20.2% | 50.0% | 2 | 2 |
| EarthquakeSlam | 14.4% | 50.0% | 2 | 3 |
| solar_eclipse | 13.8% | 50.0% | 2 | 2 |
| ChainLightning | 7.6% | 25.0% | 1 | 2 |
| orbital_small_sword | 5.9% | 0.0% | 0 | 4 |
| SkyfallSpire | 5.4% | 50.0% | 2 | 2 |
| weapon | 3.4% | 25.0% | 1 | 4 |
| IceAura | 2.8% | 0.0% | 0 | 3 |
| ultimate | 2.1% | 0.0% | 0 | 4 |
| PoisonAlchemist | 1.0% | 0.0% | 0 | 2 |
| steam_blast | 0.6% | 0.0% | 0 | 1 |
| barrel | 0.3% | 0.0% | 0 | 2 |
| thunder_storm | 0.2% | 0.0% | 0 | 1 |
| aegis_phalanx | 0.1% | 0.0% | 0 | 1 |
| GlacialShatter | 0.1% | 0.0% | 0 | 1 |
| GuardianShield | 0.1% | 0.0% | 0 | 1 |

## 3. Card Pick Rate

| Card ID | Offered (Free) | Picked | Pick Rate (%) |
|---|---:|---:|---:|
| FireballMod_Count | 5 | 5 | 100.0% |
| OrbitalSword_Plus1Sphere | 4 | 4 | 100.0% |
| SkyfallSpireMod_Count | 2 | 2 | 100.0% |
| GlacialShatterCard | 2 | 2 | 100.0% |
| IceAuraCard | 2 | 2 | 100.0% |
| FireballMod_Damage | 2 | 2 | 100.0% |
| BoomerangCard | 1 | 1 | 100.0% |
| ChainLightningMod_Count | 1 | 1 | 100.0% |
| OrbitalSmallSwordCard | 1 | 1 | 100.0% |
| IceAuraMod_Damage | 1 | 1 | 100.0% |
| SeismicHammerCard | 1 | 1 | 100.0% |
| SeismicHammerMod_Cooldown | 1 | 1 | 100.0% |
| SeismicHammerMod_Damage | 1 | 1 | 100.0% |
| VoxelTornadoCard | 1 | 1 | 100.0% |
| ChainLightningMod_Cooldown | 5 | 4 | 80.0% |
| GlacialShatterMod_Damage | 3 | 2 | 66.7% |
| OrbitalSword_Plus10Damage | 6 | 3 | 50.0% |
| GuardianShieldMod_Count | 4 | 2 | 50.0% |
| ChainLightningMod_Damage | 4 | 2 | 50.0% |
| IceAuraMod_Radius | 2 | 1 | 50.0% |
| GuardianShieldCard | 2 | 1 | 50.0% |
| WeaponMod_Radius | 7 | 3 | 42.9% |
| SkyfallSpireMod_Radius | 7 | 3 | 42.9% |
| SkyfallSpireMod_Damage | 3 | 1 | 33.3% |
| AreaTomeCard | 3 | 1 | 33.3% |
| SwiftBootsCard | 3 | 1 | 33.3% |
| Stat_GlobalDamage | 3 | 0 | 0.0% |
| GuardianShieldMod_Area | 2 | 0 | 0.0% |
| FireballCard | 1 | 0 | 0.0% |
| FireballMod_Area | 3 | 0 | 0.0% |
| WeaponMod_Power | 3 | 0 | 0.0% |
| Stat_MagnetRadius | 7 | 0 | 0.0% |
| WeaponMod_FireRate | 4 | 0 | 0.0% |
| GoldenIdolCard | 2 | 0 | 0.0% |
| GlacialShatterMod_Cooldown | 1 | 0 | 0.0% |

## 4. LevelUp Intervals (Sprint 12.1 Target on W30+: >= 15.0s)

- **W1–10 avg interval:** N/A (0 level-ups)
- **W10–30 avg interval:** N/A (0 level-ups)
- **W30+ avg interval:** 2.57s (37 level-ups)

## 5. Coins & Shards Per Hour by Meta Profile

| Meta Profile | Runs | Total PlayTime (min) | Total Coins | Coins/hr (Raw) | Coins/hr (1.25x Menu Overhead) | Shards/hr (Raw) |
|---|---:|---:|---:|---:|---:|---:|
| Full | 4 | 2.15 | 902 | 25146 | 20117 | 0.0 |

## 6. Horde Density & Surround (Sprint 19 targets, AUDIT 8.4)

Living enemies sampled once per play-time second; values are medians across runs of each run's median for that minute. Surround = enemies in 3+ of 4 screen sectors (>= 2 per sector within 12 m of the hero), share of seconds from minute 3 on.
Targets: minute 1 = 15–30, minute 3 = 60–100, minute 6+ = 150–250 (cap 300), surround >= 40%.

| Meta Profile | Runs | Alive min 1 | Alive min 3 | Alive min 6+ | Surround after min 3 |
|---|---:|---:|---:|---:|---:|
| Full | 4 | 50 (n=4) | - | - | - |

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


