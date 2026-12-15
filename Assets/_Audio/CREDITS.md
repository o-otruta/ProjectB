# Audio Credits & Licenses (ProjectB / Starlit Horde)

All audio assets in `Assets/_Audio/` are cleared for commercial Web (CrazyGames) and mobile distribution.

## 1. Sound Effects — Kenney CC0 Packs (`CC0 1.0 Universal`)

- **Author:** Kenney (`kenney.nl`)
- **License:** Creative Commons Zero (CC0 1.0 Universal — Public Domain, no attribution required)
- **Source Packs:**
  - Impact Sounds (`impact-sounds`): https://kenney.nl/assets/impact-sounds
  - Interface Sounds (`interface-sounds`): https://kenney.nl/assets/interface-sounds
  - RPG Audio (`rpg-audio`): https://kenney.nl/assets/rpg-audio
  - Digital Audio (`digital-audio`): https://kenney.nl/assets/digital-audio

| Active File(s) | Kenney Source Clips | Processing (`ArtSources/Audio/build_sfx.py`) | License |
|---|---|---|---|
| `SFX/sfx_hit_01..06.wav` (Active — Voxel Crack) | `impactGeneric_light_000..004`, `rpg-audio/chop.ogg`, `impactPlate_light_000..003` | Tight voxel carapace crack (`720→205 Hz`) + pitched chop (`1.08–1.24×`) + ceramic tap, pre-EQ crest lift (`drive=2.5`), HPF 170 Hz, −4.0 dB @ 520 Hz, +4.0 dB @ 2300 Hz, LPF 5800 Hz, 1.5 ms fade-in, peak −12.1 dBFS | CC0 1.0 |
| `SFX/sfx_crit_hit_01..04.wav` (Active — Voxel Crack) | `impactGeneric_light_000..003`, `rpg-audio/chop.ogg`, `impactGlass_light_000..003` | Crisp voxel shatter (`780→215 Hz`) + crystal ring, pre-EQ crest lift (`drive=2.2`), HPF 180 Hz, +4.0 dB @ 2900 Hz, LPF 6400 Hz, peak −9.8 dBFS | CC0 1.0 |
| `SFX/sfx_enemy_death_01..04.wav` (Active — Voxel Shatter-Pop) | `impactGlass_medium_000..003`, `rpg-audio/chop.ogg`, `impactGeneric_light_000..003`, `glass_002.ogg`, `impactGlass_light_001..004` | Crisp voxel shatter-pop cohesive with Voxel Crack, HPF 135 Hz, −3.5 dB @ 500 Hz, LPF 5200 Hz, peak −11.0 dBFS | CC0 1.0 |
| `SFX/sfx_enemy_death_heavy_01..04.wav` (Active — Voxel Shatter-Pop) | `impactGlass_heavy_000..003`, `impactPlate_medium_000..003`, `rpg-audio/chop.ogg`, `impactGeneric_light_002..004`, `impactGlass_light_000..003` | Heavy voxel shatter-pop, HPF 95 Hz, LPF 5400 Hz, peak −10.2 dBFS | CC0 1.0 |
| `SFX/sfx_xp_pickup_01..04.wav` | `drop_001`, `drop_002`, `drop_003`, `drop_004` | Soft water/crystal drop timbre across all 4 variants (HPF 220 Hz, LPF 3100–3800 Hz), peak −12.5 dBFS | CC0 1.0 |
| `SFX/sfx_coin_pickup_01..03.wav` | `handleCoins.ogg`, `handleCoins2.ogg` | Sliced coin clinks, HPF 420 Hz, LPF 5200 Hz, peak −11.5 dBFS | CC0 1.0 |
| `SFX/sfx_hero_hit_01..03.wav` | `impactSoft_heavy_000..002`, `cloth1..3.ogg`, `dropLeather.ogg` | Taut cloth/canvas strike (damped membrane thump + fabric snap, notch −5.5 dB @ 480 Hz, LPF 2400 Hz), peak −7.5 dBFS | CC0 1.0 |
| `SFX/sfx_ui_click.wav` | `click_003.ogg` | Soft click, HPF 240 Hz, LPF 4400 Hz, peak −9.5 dBFS | CC0 1.0 |

## 2. Ability Sound Effects — OpenGameArt CC0 Packs (`CC0 1.0 Universal`)

| Active File | Sources | Processing (`ArtSources/Audio/build_sfx.py`) | License |
|---|---|---|---|
| `SFX/sfx_lightning_zap.wav` (Arc Crackle) | `continuousspark.wav`, `spark.wav` from [Electricity Sound Effects by BMacZero (Brian MacIntosh)](https://opengameart.org/content/electricity-sound-effects-0) | 218 ms, HPF 180 Hz, LPF 5100 Hz, peak −8.0 dBFS | CC0 1.0 |
| `SFX/sfx_arrow_whoosh.wav` (Full Whoosh) | `swish-7.wav`, `swish-9.wav` from [Swishes Sound Pack by artisticdude](https://opengameart.org/content/swishes-sound-pack) | 102 ms, HPF 220 Hz, LPF 6000 Hz, peak −10.0 dBFS | CC0 1.0 |
| `SFX/sfx_ice_shatter.wav` (Crystal Shards) | `ice.wav` from [Ice spells by bart](https://opengameart.org/content/ice-spells) and `glass_02.ogg` from [100 CC0 SFX by rubberduck](https://opengameart.org/content/100-cc0-sfx) | 379 ms, HPF 185 Hz, LPF 6000 Hz, peak −8.0 dBFS | CC0 1.0 |

## 2a. Reaction Sound Effects — Sprint 21.7e (CC0 1.0 + original synthesis)

Layered by `build_reaction_sfx()` in `ArtSources/Audio/build_sfx.py` (`--reactions-only`) from the CC0 packs listed above and the project's own legacy synthesis. Shatter reuses `sfx_ice_shatter.wav`.

| Active File | Sources | Processing | License |
|---|---|---|---|
| `SFX/sfx_reaction_explosion.wav` (Explosion) | `_legacy/sfx_explosion.wav` (×1.15 pitch), `_legacy/sfx_poison_splash.wav` (×0.92) — original ProjectB synthesis | 346 ms, HPF 55 Hz, LPF 6200 Hz, peak −6.5 dBFS | Original |
| `SFX/sfx_reaction_wildfire.wav` (Wildfire) | `swish-3.wav`, `swish-5.wav` from [Swishes Sound Pack by artisticdude](https://opengameart.org/content/swishes-sound-pack); `noise_02.ogg` from [100 CC0 SFX by rubberduck](https://opengameart.org/content/100-cc0-sfx) | Swishes ×0.55–0.62 pitch + high-passed noise crackle, 419 ms, HPF 110 Hz, LPF 3300 Hz, peak −9.0 dBFS | CC0 1.0 |
| `SFX/sfx_reaction_steam.wav` (Steam) | `noise_01.ogg`, `noise_02.ogg` from [100 CC0 SFX by rubberduck](https://opengameart.org/content/100-cc0-sfx) | Hiss, 28 ms attack, 434 ms, HPF 2100 Hz, LPF 9000 Hz, peak −12.0 dBFS | CC0 1.0 |
| `SFX/sfx_reaction_thaw.wav` (Thaw) | Kenney Interface Sounds `drop_002.ogg`, `drop_004.ogg` | Drops ×0.85 / ×0.75 pitch, 175 ms, HPF 200 Hz, LPF 3200 Hz, peak −12.0 dBFS | CC0 1.0 |
| `SFX/sfx_reaction_freeze.wav` (Freeze, Ice) | Kenney Impact Sounds `impactGlass_light_000.ogg`; `coldsnap.wav` from [Ice spells by bart](https://opengameart.org/content/ice-spells); `glass_03.ogg` from [100 CC0 SFX by rubberduck](https://opengameart.org/content/100-cc0-sfx) | Frost crunch, soft saturation (drive 2.2), 380 ms, HPF 420 Hz, LPF 7500 Hz, peak −10.0 dBFS | CC0 1.0 |
| `SFX/sfx_reaction_shock.wav` (Stun, Electrify) | `spark.wav`, `continuousspark.wav` from [Electricity Sound Effects by BMacZero (Brian MacIntosh)](https://opengameart.org/content/electricity-sound-effects-0) | Short discharge ×1.12–1.25 pitch, soft saturation (drive 2.6), 175 ms, HPF 300 Hz, LPF 6500 Hz, peak −10.0 dBFS | CC0 1.0 |
| `SFX/sfx_reaction_thermal_shock.wav` (Thermal Shock) | Kenney Impact Sounds `impactGlass_light_002.ogg`; `noise_01.ogg` from [100 CC0 SFX by rubberduck](https://opengameart.org/content/100-cc0-sfx) | Crack ×0.9 pitch + hiss tail, 264 ms, HPF 150 Hz, LPF 7000 Hz, peak −9.0 dBFS | CC0 1.0 |
| `SFX/sfx_reaction_vortex.wav` (Elemental Vortex) | `swish-1.wav`, `swish-3.wav`, `swish-11.wav` from [Swishes Sound Pack by artisticdude](https://opengameart.org/content/swishes-sound-pack) | Gust: swishes ×0.40–0.50 pitch, time-stretched (`atempo` 0.6–0.7), 389 ms, HPF 90 Hz, LPF 1800 Hz, peak −10.0 dBFS | CC0 1.0 |
| `SFX/sfx_reaction_discovered.wav` ("New reaction" chime) | Kenney Interface Sounds `confirmation_002.ogg` | 304 ms, HPF 300 Hz, LPF 6500 Hz, peak −11.0 dBFS | CC0 1.0 |

## 3. Sound Effects & Music — Original Project Synthesis

- **Author:** ProjectB (Windbag)
- **License:** Original project assets (all rights reserved by ProjectB)

| File(s) | Origin | Processing / Notes |
|---|---|---|
| `SFX/sfx_explosion.wav`, `sfx_poison_splash.wav` | Original ProjectB synthesis (`_legacy/`) | Re-processed via `build_sfx.py`: edge silence trimmed, 2.5 ms fade-in, LPF harsh-high tame, peak-capped (−3.5 dBFS explosion, −8.0 dBFS poison) |
| `SFX/sfx_boss_spawn.wav`, `sfx_boss_death.wav`, `sfx_hero_death.wav`, `sfx_level_up.wav`, `sfx_fanfare.wav`, `sfx_shrine_start.wav`, `sfx_shield_ult.wav`, `sfx_combo_milestone.wav`, `sfx_secret_pickup.wav`, `sfx_ult_ready.wav`, `sfx_ui_confirm.wav`, `sfx_ui_error.wav` | Original ProjectB synthesis (`_legacy/` + `UiKitGenerator.cs`) | Re-processed via `build_sfx.py`: edge silence trimmed, 2.5 ms fade-in, peak-capped ≤ −6.5 dBFS |
| `Music/music_menu.wav`, `Music/music_gameplay.wav`, `Music/music_boss.wav` | Original ProjectB synthesis | Kept as-is by author decision (Sprint 21.2d candidate list saved in handoff) |
| `Music/music_swamp.wav`, `Music/music_ice.wav` | Original ProjectB synthesis: `ArtSources/Audio/build_music.py` (`swamp_drift`, `ice_snowdrift`), additive instruments, no samples | Seamless 50.5 s / 48.0 s loops, mono 22 050 Hz, RMS levelled to `music_gameplay.wav`; chosen by the author 16.12.2026 |
