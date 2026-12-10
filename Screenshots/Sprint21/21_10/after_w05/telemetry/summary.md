# BalanceBot Batch Summary

- **Generated (UTC):** 2026-12-10 03:20:53
- **Total runs:** 2
- **Simulation:** fixed step 1/60 s per frame, effective speed 4.0x

## 1. Hero x Strategy x Meta

Median/P25/P75 count only runs that ended in death; runs stopped by the time/watchdog limit or by leaving the scene are listed as Stalled (with their wave).

| Hero | Strategy | Meta | Runs | Median Wave | P25 Wave | P75 Wave | Median Time (s) | Avg Kills | Avg Coins | Stalled |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| knight | GreedyDamage | Full | 2 | 5.0 | 5.0 | 5.0 | 20.3 | 117.0 | 46.0 | - |

## 2. Top Damage Sources (Share & Top-3 Frequency)

| Source ID | Avg Damage Share (%) | Top-3 Frequency (%) | Top-3 Count | Runs With Damage |
|---|---:|---:|---:|---:|
| SkyfallSpire | 35.3% | 100.0% | 2 | 2 |
| ChainLightning | 24.4% | 100.0% | 2 | 2 |
| Fireball | 15.4% | 50.0% | 1 | 2 |
| weapon | 9.0% | 50.0% | 1 | 2 |
| orbital_small_sword | 3.4% | 0.0% | 0 | 2 |
| barrel | 3.1% | 0.0% | 0 | 1 |
| PoisonAlchemist | 1.7% | 0.0% | 0 | 1 |
| reaction_electrify | 1.6% | 0.0% | 0 | 1 |
| status_burning | 1.4% | 0.0% | 0 | 1 |
| TarFlask | 1.4% | 0.0% | 0 | 1 |
| RainCloud | 1.3% | 0.0% | 0 | 1 |
| ultimate | 1.0% | 0.0% | 0 | 1 |
| reaction_explosion | 1.0% | 0.0% | 0 | 1 |

## 3. Card Pick Rate

| Card ID | Offered (Free) | Picked | Pick Rate (%) |
|---|---:|---:|---:|
| TarFlaskCard | 2 | 2 | 100.0% |
| RainCloudMod_Damage | 1 | 1 | 100.0% |
| PoisonFlaskCard | 1 | 1 | 100.0% |
| FireballCard | 1 | 1 | 100.0% |
| RainCloudCard | 1 | 1 | 100.0% |
| ChainLightningMod_Cooldown | 1 | 1 | 100.0% |
| OrbitalSword_Plus1Sphere | 1 | 1 | 100.0% |
| OrbitalSmallSwordCard | 2 | 1 | 50.0% |
| RainCloudMod_Count | 2 | 0 | 0.0% |
| RainCloudMod_Radius | 2 | 0 | 0.0% |
| SwiftBootsCard | 1 | 0 | 0.0% |
| ShooterCard | 1 | 0 | 0.0% |
| TitanHeartCard | 1 | 0 | 0.0% |
| WeaponMod_FireRate | 1 | 0 | 0.0% |
| GoldenIdolCard | 2 | 0 | 0.0% |
| TarFlaskMod_Area | 2 | 0 | 0.0% |
| WeaponMod_Radius | 2 | 0 | 0.0% |
| ShadowDecoyCard | 1 | 0 | 0.0% |
| BattleFuryCard | 3 | 0 | 0.0% |
| AreaTomeCard | 1 | 0 | 0.0% |
| TarFlaskMod_Damage | 1 | 0 | 0.0% |

## 4. LevelUp Intervals (Sprint 12.1 Target on W30+: >= 15.0s)

- **W1–10 avg interval:** 9.17s (3 level-ups)
- **W10–30 avg interval:** N/A (0 level-ups)
- **W30+ avg interval:** N/A (no runs reached W30+) (0 level-ups)

## 5. Coins & Shards Per Hour by Meta Profile

| Meta Profile | Runs | Total PlayTime (min) | Total Coins | Coins/hr (Raw) | Coins/hr (1.25x Menu Overhead) | Shards/hr (Raw) |
|---|---:|---:|---:|---:|---:|---:|
| Full | 2 | 0.68 | 92 | 8168 | 6534 | 355.1 |

## 6. Horde Density & Surround (Sprint 19 targets, AUDIT 8.4)

Living enemies sampled once per play-time second; values are medians across runs of each run's median for that minute. Surround = enemies in 3+ of 4 screen sectors (>= 2 per sector within 12 m of the hero), share of seconds from minute 3 on.
Targets: minute 1 = 15–30, minute 3 = 60–100, minute 6+ = 150–250 (cap 300), surround >= 40%.

| Meta Profile | Runs | Alive min 1 | Alive min 3 | Alive min 6+ | Surround after min 3 |
|---|---:|---:|---:|---:|---:|
| Full | 2 | 20 (n=2) | - | - | - |

## 7. Reactions (Sprint 21.7f targets)

Medians across runs. Reaction + status damage = reaction rows plus Burning and Poisoned in the Damage Breakdown, share of all damage. Control = Frozen or Stunned share of enemy-seconds, bosses and mini-bosses excluded (sampled once per second). Surfaces and clouds: each run's 90th percentile, then the median and the maximum.
Targets: Elemental reaction + status damage 20–40%, control <= 30%, surfaces <= 40, clouds <= 10.

| Strategy | Meta | Runs | Median Wave | Reactions / min | Unique | Reaction + status dmg | Control | Surfaces p90 (max) | Clouds p90 (max) | Top reactions |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---|
| GreedyDamage | Full | 2 | 5.0 (n=2) | 69.5 (n=2) | 3 (n=2) | 4.1% (n=2) | 0.0% (n=2) | 6 (n=2) (6) | 1 (n=2) (1) | stun 47% · wildfire 15% · explosion 13% |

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


