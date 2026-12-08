"""Reproducible SFX builder and acoustic verifier for ProjectB (Sprint 21.2b).

Sources:
  - Kenney CC0 1.0 packs (Recordings/AudioRaw/kenney/):
    impact-sounds, interface-sounds, rpg-audio, digital-audio
  - OpenGameArt CC0 clips for abilities (Recordings/AudioRaw/oga/):
    tesla, swishes, icespells, sfx100. See Assets/_Audio/CREDITS.md.
  - Legacy synthesized clips (Assets/_Audio/SFX/_legacy/) for peak-capped big/UI SFX
  - Sprint 21.7e reaction SFX: layered from the same Kenney / OGA CC0 clips and the legacy synthesis

Usage:
  python ArtSources/Audio/build_sfx.py                    # everything
  python ArtSources/Audio/build_sfx.py --reactions-only   # only the 21.7e reaction clips
  python ArtSources/Audio/build_sfx.py --verify
"""

import argparse
import math
import os
import random
import re
import struct
import subprocess
import tempfile
import wave
from array import array

# ---------------------------------------------------------------------------
# Tunable DSP parameters (all timings in ms, levels in dBFS, freqs in Hz)
# ---------------------------------------------------------------------------
SAMPLE_RATE = 44100
FADE_IN_MS_CRUNCH = 1.5
FADE_IN_MS_DEFAULT = 2.5
FADE_OUT_MS_CRUNCH = 16.0
FADE_OUT_MS_DEFAULT = 14.0

# Pack A (_pack_a): "1: Аркадный удар (Thwack)" — punch + soft cushion, modern successor to legacy
PACK_A_HIT_PEAK_DB = -12.1
PACK_A_HIT_DUR_MS = (60, 78)
PACK_A_CRIT_PEAK_DB = -9.8   # +2.3 dB vs Hit (<= +3 dB)
PACK_A_CRIT_DUR_MS = (85, 102)

# Pack B (Default active): "Воксельный скол (Voxel Crack)" — tight crisp carapace/voxel crack + punch
PACK_B_HIT_PEAK_DB = -12.1
PACK_B_HIT_DUR_MS = (55, 74)
PACK_B_CRIT_PEAK_DB = -9.8   # +2.3 dB vs Hit (<= +3 dB)
PACK_B_CRIT_DUR_MS = (80, 98)

# Deaths, Pickups, Hero Hit
DEATH_PEAK_DB = -11.0
DEATH_DUR_MS = (135, 185)
DEATH_HEAVY_PEAK_DB = -10.2
DEATH_HEAVY_DUR_MS = (175, 225)
XP_PICKUP_PEAK_DB = -12.5
XP_PICKUP_DUR_MS = (76, 94)
COIN_PICKUP_PEAK_DB = -11.5
COIN_PICKUP_DUR_MS = (85, 118)
HERO_HIT_PEAK_DB = -7.5
HERO_HIT_DUR_MS = (125, 160)

# Peak targets for remaining legacy-processed / UI SFX
REMAINING_TARGETS = {
    "sfx_explosion.wav": {"peak_db": -3.5, "lpf": 6500, "hpf": 45},
    "sfx_boss_spawn.wav": {"peak_db": -6.5, "lpf": 7500, "hpf": 40},
    "sfx_boss_death.wav": {"peak_db": -6.5, "lpf": 7500, "hpf": 40},
    "sfx_hero_death.wav": {"peak_db": -6.5, "lpf": 7500, "hpf": 40},
    "sfx_level_up.wav": {"peak_db": -6.5, "lpf": 8000, "hpf": 80},
    "sfx_fanfare.wav": {"peak_db": -6.5, "lpf": 8000, "hpf": 80},
    "sfx_shrine_start.wav": {"peak_db": -6.5, "lpf": 7500, "hpf": 60},
    "sfx_shield_ult.wav": {"peak_db": -6.5, "lpf": 7000, "hpf": 60},
    "sfx_poison_splash.wav": {"peak_db": -8.0, "lpf": 5800, "hpf": 100},
    "sfx_combo_milestone.wav": {"peak_db": -7.5, "lpf": 7500, "hpf": 100},
    "sfx_secret_pickup.wav": {"peak_db": -7.5, "lpf": 7500, "hpf": 100},
    "sfx_ult_ready.wav": {"peak_db": -7.5, "lpf": 7500, "hpf": 100},
    "sfx_ui_confirm.wav": {"peak_db": -8.5, "lpf": 6500, "hpf": 120},
    "sfx_ui_error.wav": {"peak_db": -11.0, "lpf": 4800, "hpf": 100},
}

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
KENNEY_ROOT = os.path.join(REPO_ROOT, "Recordings", "AudioRaw", "kenney")
OGA_ROOT = os.path.join(REPO_ROOT, "Recordings", "AudioRaw", "oga")
SFX_DIR = os.path.join(REPO_ROOT, "Assets", "_Audio", "SFX")
LEGACY_DIR = os.path.join(SFX_DIR, "_legacy")
PACK_A_DIR = os.path.join(SFX_DIR, "_pack_a")
DEATH_A_DIR = os.path.join(SFX_DIR, "_death_a")
DEATH_C_DIR = os.path.join(SFX_DIR, "_death_c")


def db_to_lin(db: float) -> float:
    return math.pow(10.0, db / 20.0)


def lin_to_db(lin: float) -> float:
    return 20.0 * math.log10(max(lin, 1e-9))


def decode_ffmpeg(src_path: str, af: str = "") -> list[float]:
    with tempfile.NamedTemporaryFile(suffix=".wav", delete=False) as tf:
        tmp = tf.name
    try:
        cmd = ["ffmpeg", "-y", "-hide_banner", "-loglevel", "error", "-i", src_path]
        if af:
            cmd += ["-af", af]
        cmd += ["-ac", "1", "-ar", str(SAMPLE_RATE), "-c:a", "pcm_s16le", tmp]
        subprocess.run(cmd, check=True)
        with wave.open(tmp, "rb") as w:
            raw = w.readframes(w.getnframes())
            samples = struct.unpack("<" + "h" * (len(raw) // 2), raw)
            return [s / 32768.0 for s in samples]
    finally:
        if os.path.exists(tmp):
            os.remove(tmp)


def write_wav(path: str, samples: list[float]) -> None:
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SAMPLE_RATE)
        packed = bytearray()
        for s in samples:
            v = max(-1.0, min(1.0, s))
            packed += struct.pack("<h", int(round(v * 32767.0)))
        w.writeframes(bytes(packed))


def filter_samples_ffmpeg(samples: list[float], af: str) -> list[float]:
    with tempfile.NamedTemporaryFile(suffix=".wav", delete=False) as tf:
        tmp_in = tf.name
    try:
        write_wav(tmp_in, samples)
        return decode_ffmpeg(tmp_in, af=af)
    finally:
        if os.path.exists(tmp_in):
            os.remove(tmp_in)


def trim_start_and_window(samples: list[float], target_ms: int, fade_in_ms: float, fade_out_ms: float, threshold_ratio: float = 0.03) -> list[float]:
    if not samples:
        return [0.0] * int(SAMPLE_RATE * target_ms / 1000.0)
    peak = max(abs(x) for x in samples)
    if peak < 1e-6:
        return [0.0] * int(SAMPLE_RATE * target_ms / 1000.0)
    thresh = peak * threshold_ratio
    start = 0
    for i, x in enumerate(samples):
        if abs(x) >= thresh:
            start = max(0, i - int(SAMPLE_RATE * 0.0015))
            break
    target_len = max(int(SAMPLE_RATE * 0.025), int(SAMPLE_RATE * target_ms / 1000.0))
    out = samples[start:start + target_len]
    if len(out) < target_len:
        out = out + [0.0] * (target_len - len(out))

    fi = min(len(out) // 3, int(SAMPLE_RATE * fade_in_ms / 1000.0))
    for i in range(fi):
        # Smooth raised-cosine fade-in prevents sample-0 transient click
        gain = 0.5 * (1.0 - math.cos(math.pi * (i + 0.5) / max(1, fi)))
        out[i] *= gain

    fo = min(len(out) // 2, int(SAMPLE_RATE * fade_out_ms / 1000.0))
    for i in range(fo):
        idx = len(out) - 1 - i
        gain = 0.5 * (1.0 - math.cos(math.pi * (i + 0.5) / max(1, fo)))
        out[idx] *= gain
    return out


def trim_silence_edges(samples: list[float], fade_in_ms: float, fade_out_ms: float) -> list[float]:
    if not samples:
        return samples
    peak = max(abs(x) for x in samples)
    if peak < 1e-6:
        return samples
    thresh = peak * 0.008
    start = 0
    end = len(samples)
    for i, x in enumerate(samples):
        if abs(x) >= thresh:
            start = max(0, i - int(SAMPLE_RATE * 0.002))
            break
    for i in range(len(samples) - 1, start, -1):
        if abs(samples[i]) >= thresh:
            end = min(len(samples), i + int(SAMPLE_RATE * 0.008))
            break
    out = list(samples[start:end])
    fi = min(len(out) // 4, int(SAMPLE_RATE * fade_in_ms / 1000.0))
    for i in range(fi):
        out[i] *= 0.5 * (1.0 - math.cos(math.pi * (i + 0.5) / max(1, fi)))
    fo = min(len(out) // 3, int(SAMPLE_RATE * fade_out_ms / 1000.0))
    for i in range(fo):
        out[len(out) - 1 - i] *= 0.5 * (1.0 - math.cos(math.pi * (i + 0.5) / max(1, fo)))
    return out


def normalize_peak(samples: list[float], target_db: float) -> list[float]:
    # Remove tiny DC offset first
    if samples:
        dc = sum(samples) / len(samples)
        samples = [x - dc for x in samples]
    peak = max((abs(x) for x in samples), default=0.0)
    if peak < 1e-7:
        return samples
    scale = db_to_lin(target_db) / peak
    return [x * scale for x in samples]


def mix_layers(layers: list[tuple[list[float], float, int]], total_len: int) -> list[float]:
    out = [0.0] * total_len
    for buf, gain, offset_samples in layers:
        for i, val in enumerate(buf):
            dst = i + offset_samples
            if 0 <= dst < total_len:
                out[dst] += val * gain
    return out


def decode_pitched(src_path: str, pitch_ratio: float, af: str = "") -> list[float]:
    pitch_af = f"asetrate={SAMPLE_RATE}*{pitch_ratio:.4f},aresample={SAMPLE_RATE}"
    full_af = f"{pitch_af},{af}" if af else pitch_af
    return decode_ffmpeg(src_path, af=full_af)


def make_impact_punch(
    seed: int,
    duration_ms: int,
    f_start: float,
    f_end: float,
    decay_rate: float = 58.0,
    sweep_rate: float = 125.0,
    drive: float = 1.50,
) -> list[float]:
    rng = random.Random(seed)
    f0 = f_start * rng.uniform(0.95, 1.05)
    f1 = f_end * rng.uniform(0.95, 1.05)
    n = int(SAMPLE_RATE * duration_ms / 1000.0)
    buf = []
    phase = 0.0
    fi_samples = max(1, int(SAMPLE_RATE * 0.0012))  # 1.2 ms smooth attack prevents sample-0 click
    for i in range(n):
        t = i / SAMPLE_RATE
        freq = f1 + (f0 - f1) * math.exp(-t * sweep_rate)
        phase += 2.0 * math.pi * freq / SAMPLE_RATE
        env = math.exp(-t * decay_rate)
        if i < fi_samples:
            env *= 0.5 * (1.0 - math.cos(math.pi * (i + 0.5) / fi_samples))
        buf.append(math.tanh(drive * math.sin(phase)) * env)
    return buf


def make_taut_cloth_thump(seed: int, duration_ms: int, f_start: float = 148.0, f_end: float = 66.0) -> list[float]:
    rng = random.Random(seed)
    f0 = f_start * rng.uniform(0.93, 1.07)
    f1 = f_end * rng.uniform(0.93, 1.07)
    n = int(SAMPLE_RATE * duration_ms / 1000.0)
    buf = []
    phase = 0.0
    fi_samples = max(1, int(SAMPLE_RATE * 0.0025))
    for i in range(n):
        t = i / SAMPLE_RATE
        # Smooth taut-membrane pitch drop (no hollow wood resonance)
        freq = f1 + (f0 - f1) * math.exp(-t * 48.0)
        phase += 2.0 * math.pi * freq / SAMPLE_RATE
        env = math.exp(-t * 28.0)
        if i < fi_samples:
            env *= 0.5 * (1.0 - math.cos(math.pi * (i + 0.5) / fi_samples))
        buf.append(math.sin(phase) * env)
    return buf


def trim_onset(src_path: str, dur_ms: int, fade_out_ms: float = 14.0, pitch_ratio: float = 1.0) -> list[float]:
    raw = decode_ffmpeg(src_path) if abs(pitch_ratio - 1.0) < 1e-4 else decode_pitched(src_path, pitch_ratio)
    return trim_start_and_window(raw, dur_ms, 1.0, fade_out_ms, threshold_ratio=0.08)


def soft_saturate_crest(samples: list[float], drive: float = 2.6) -> list[float]:
    if not samples or drive <= 1.0:
        return samples
    peak = max((abs(x) for x in samples), default=0.0)
    if peak < 1e-7:
        return samples
    denom = math.tanh(drive)
    out = [math.tanh((x / peak) * drive) / denom for x in samples]
    # Re-apply short 1.5 ms onset/tail fade so soft-saturation never adds edge clicks
    fi = min(len(out) // 4, int(SAMPLE_RATE * FADE_IN_MS_CRUNCH / 1000.0))
    for i in range(fi):
        out[i] *= 0.5 * (1.0 - math.cos(math.pi * (i + 0.5) / max(1, fi)))
    fo = min(len(out) // 4, int(SAMPLE_RATE * 0.008))
    for i in range(fo):
        out[len(out) - 1 - i] *= 0.5 * (1.0 - math.cos(math.pi * (i + 0.5) / max(1, fo)))
    return out


def finalize_hit(
    mixed: list[float],
    dur_ms: int,
    af: str,
    fade_out_ms: float,
    peak_db: float,
    soft_drive: float = 1.0,
) -> list[float]:
    filtered = filter_samples_ffmpeg(mixed, af)
    win = trim_start_and_window(filtered, dur_ms, FADE_IN_MS_CRUNCH, fade_out_ms, threshold_ratio=0.04)
    if soft_drive > 1.0:
        win = soft_saturate_crest(win, soft_drive)
    return normalize_peak(win, peak_db)


def build_arcade_thwack_hits_and_crits() -> None:
    os.makedirs(PACK_A_DIR, exist_ok=True)
    soft_med = [f"impact-sounds/Audio/impactSoft_medium_00{i}.ogg" for i in range(5)]
    generic_light = [f"impact-sounds/Audio/impactGeneric_light_00{i}.ogg" for i in range(5)]
    plate_light = [f"impact-sounds/Audio/impactPlate_light_00{i}.ogg" for i in range(5)]
    knives = ["rpg-audio/Audio/knifeSlice.ogg", "rpg-audio/Audio/knifeSlice2.ogg"]

    # Pack A: 1: Arcade Punch (Thwack) — 6 Hit variants
    for idx in range(6):
        dur = PACK_A_HIT_DUR_MS[0] + (idx * (PACK_A_HIT_DUR_MS[1] - PACK_A_HIT_DUR_MS[0])) // 5
        total_len = int(SAMPLE_RATE * dur / 1000.0)
        punch = make_impact_punch(100 + idx, dur, 580.0, 150.0, decay_rate=55.0, sweep_rate=120.0, drive=1.55)
        soft = trim_onset(os.path.join(KENNEY_ROOT, soft_med[idx % 5]), 55, fade_out_ms=14.0)
        snap = trim_onset(os.path.join(KENNEY_ROOT, generic_light[(idx + 1) % 5]), 24, fade_out_ms=10.0)
        mixed = mix_layers([(punch, 0.78, 0), (soft, 0.55, 0), (snap, 0.24, 0)], total_len)
        af = "highpass=f=115,equalizer=f=480:t=q:w=1.2:g=-3.0,equalizer=f=220:t=q:w=1.0:g=2.0,lowpass=f=4200"
        out = finalize_hit(mixed, dur, af, fade_out_ms=16.0, peak_db=PACK_A_HIT_PEAK_DB)
        write_wav(os.path.join(PACK_A_DIR, f"sfx_hit_0{idx + 1}.wav"), out)

    # Pack A: 4 Crit variants
    for idx in range(4):
        dur = PACK_A_CRIT_DUR_MS[0] + (idx * (PACK_A_CRIT_DUR_MS[1] - PACK_A_CRIT_DUR_MS[0])) // 3
        total_len = int(SAMPLE_RATE * dur / 1000.0)
        punch = make_impact_punch(150 + idx, dur, 660.0, 165.0, decay_rate=48.0, sweep_rate=115.0, drive=1.65)
        soft = trim_onset(os.path.join(KENNEY_ROOT, soft_med[idx]), 65, fade_out_ms=16.0)
        plate = trim_onset(os.path.join(KENNEY_ROOT, plate_light[idx]), 55, fade_out_ms=18.0)
        knife = trim_onset(os.path.join(KENNEY_ROOT, knives[idx % 2]), 35, fade_out_ms=12.0, pitch_ratio=0.95 + 0.06 * idx)
        mixed = mix_layers([
            (punch, 0.70, 0),
            (soft, 0.45, 0),
            (plate, 0.42, int(SAMPLE_RATE * 0.002)),
            (knife, 0.28, 0),
        ], total_len)
        af = "highpass=f=130,equalizer=f=2400:t=q:w=1.1:g=3.0,lowpass=f=6000"
        out = finalize_hit(mixed, dur, af, fade_out_ms=22.0, peak_db=PACK_A_CRIT_PEAK_DB)
        write_wav(os.path.join(PACK_A_DIR, f"sfx_crit_hit_0{idx + 1}.wav"), out)


def build_voxel_crack_hits_and_crits() -> None:
    generic_light = [f"impact-sounds/Audio/impactGeneric_light_00{i}.ogg" for i in range(5)]
    plate_light = [f"impact-sounds/Audio/impactPlate_light_00{i}.ogg" for i in range(5)]
    glasses = [f"impact-sounds/Audio/impactGlass_light_00{i}.ogg" for i in range(5)]
    chop_path = os.path.join(KENNEY_ROOT, "rpg-audio/Audio/chop.ogg")
    chop_pitches_hit = [1.08, 1.12, 1.16, 1.20, 1.24, 1.10]
    chop_pitches_crit = [1.15, 1.20, 1.24, 1.28]

    # Pack B (active default): Voxel Crack — 6 Hit variants
    for idx in range(6):
        dur = PACK_B_HIT_DUR_MS[0] + (idx * (PACK_B_HIT_DUR_MS[1] - PACK_B_HIT_DUR_MS[0])) // 5
        total_len = int(SAMPLE_RATE * dur / 1000.0)
        punch = make_impact_punch(300 + idx, dur, 720.0, 205.0, decay_rate=72.0, sweep_rate=140.0, drive=1.45)
        gen = trim_onset(os.path.join(KENNEY_ROOT, generic_light[idx % 5]), 34, fade_out_ms=12.0)
        chop = trim_onset(chop_path, 36, fade_out_ms=12.0, pitch_ratio=chop_pitches_hit[idx])
        plate = trim_onset(os.path.join(KENNEY_ROOT, plate_light[idx % 4]), 18, fade_out_ms=10.0)
        mixed = mix_layers([
            (punch, 0.50, 0),
            (gen, 0.72, 0),
            (chop, 0.62, 0),
            (plate, 0.30, int(SAMPLE_RATE * 0.003)),
        ], total_len)
        mixed_sc = soft_saturate_crest(mixed, 2.5)
        af = "highpass=f=170,equalizer=f=520:t=q:w=1.3:g=-4.0,equalizer=f=2300:t=q:w=1.0:g=4.0,lowpass=f=5800"
        out = finalize_hit(mixed_sc, dur, af, fade_out_ms=14.0, peak_db=PACK_B_HIT_PEAK_DB, soft_drive=1.4)
        write_wav(os.path.join(SFX_DIR, f"sfx_hit_0{idx + 1}.wav"), out)

    # Pack B (active default): 4 Crit variants
    for idx in range(4):
        dur = PACK_B_CRIT_DUR_MS[0] + (idx * (PACK_B_CRIT_DUR_MS[1] - PACK_B_CRIT_DUR_MS[0])) // 3
        total_len = int(SAMPLE_RATE * dur / 1000.0)
        punch = make_impact_punch(350 + idx, dur, 780.0, 215.0, decay_rate=58.0, sweep_rate=130.0, drive=1.55)
        gen = trim_onset(os.path.join(KENNEY_ROOT, generic_light[idx]), 38, fade_out_ms=12.0)
        chop = trim_onset(chop_path, 45, fade_out_ms=14.0, pitch_ratio=chop_pitches_crit[idx])
        glass = trim_onset(os.path.join(KENNEY_ROOT, glasses[idx]), 42, fade_out_ms=16.0)
        mixed = mix_layers([
            (punch, 0.48, 0),
            (gen, 0.56, 0),
            (chop, 0.48, 0),
            (glass, 0.46, int(SAMPLE_RATE * 0.002)),
        ], total_len)
        mixed_sc = soft_saturate_crest(mixed, 2.2)
        af = "highpass=f=180,equalizer=f=2900:t=q:w=1.1:g=4.0,lowpass=f=6400"
        out = finalize_hit(mixed_sc, dur, af, fade_out_ms=20.0, peak_db=PACK_B_CRIT_PEAK_DB, soft_drive=1.3)
        write_wav(os.path.join(SFX_DIR, f"sfx_crit_hit_0{idx + 1}.wav"), out)


def finalize_death(
    mixed: list[float],
    dur_ms: int,
    af: str,
    fade_out_ms: float,
    peak_db: float,
    soft_drive: float = 1.8,
) -> list[float]:
    mixed_sc = soft_saturate_crest(mixed, soft_drive)
    filtered = filter_samples_ffmpeg(mixed_sc, af)
    win = trim_start_and_window(filtered, dur_ms, 2.0, fade_out_ms, threshold_ratio=0.04)
    return normalize_peak(win, peak_db)


def build_death_crumble(out_dir: str) -> None:
    os.makedirs(out_dir, exist_ok=True)
    generic_light = [f"impact-sounds/Audio/impactGeneric_light_00{i}.ogg" for i in range(5)]
    plate_light = [f"impact-sounds/Audio/impactPlate_light_00{i}.ogg" for i in range(4)]
    plate_med = [f"impact-sounds/Audio/impactPlate_medium_00{i}.ogg" for i in range(5)]
    concrete = [f"impact-sounds/Audio/footstep_concrete_00{i}.ogg" for i in range(5)]
    mining = [f"impact-sounds/Audio/impactMining_00{i}.ogg" for i in range(5)]
    chop_path = os.path.join(KENNEY_ROOT, "rpg-audio/Audio/chop.ogg")

    # Style 1: Voxel Crumble (same material family as Voxel Crack + tumbling cube rubble)
    for idx in range(4):
        dur = 140 + idx * 14
        total_len = int(SAMPLE_RATE * dur / 1000.0)
        punch = make_impact_punch(600 + idx, 65, 420.0, 130.0, decay_rate=58.0, sweep_rate=110.0, drive=1.40)
        chop = trim_onset(chop_path, 48, fade_out_ms=16.0, pitch_ratio=0.86 + idx * 0.04)
        gen0 = trim_onset(os.path.join(KENNEY_ROOT, generic_light[idx]), 32, fade_out_ms=12.0)
        tap1 = trim_onset(os.path.join(KENNEY_ROOT, concrete[idx]), 24, fade_out_ms=10.0)
        tap2 = trim_onset(os.path.join(KENNEY_ROOT, generic_light[(idx + 2) % 5]), 24, fade_out_ms=10.0, pitch_ratio=1.18 + idx * 0.05)
        tap3 = trim_onset(os.path.join(KENNEY_ROOT, plate_light[(idx + 1) % 4]), 22, fade_out_ms=10.0)
        mixed = mix_layers([
            (punch, 0.45, 0),
            (chop, 0.55, 0),
            (gen0, 0.52, 0),
            (tap1, 0.48, int(SAMPLE_RATE * 0.028)),
            (tap2, 0.36, int(SAMPLE_RATE * 0.062)),
            (tap3, 0.24, int(SAMPLE_RATE * 0.102)),
        ], total_len)
        af = "highpass=f=130,equalizer=f=480:t=q:w=1.2:g=-3.5,equalizer=f=2200:t=q:w=1.0:g=3.0,lowpass=f=5400"
        write_wav(os.path.join(out_dir, f"sfx_enemy_death_0{idx + 1}.wav"), finalize_death(mixed, dur, af, 28.0, DEATH_PEAK_DB))

    for idx in range(4):
        dur = 185 + idx * 12
        total_len = int(SAMPLE_RATE * dur / 1000.0)
        punch = make_impact_punch(650 + idx, 90, 320.0, 95.0, decay_rate=42.0, sweep_rate=85.0, drive=1.50)
        mine = trim_onset(os.path.join(KENNEY_ROOT, mining[idx]), 95, fade_out_ms=26.0)
        chop = trim_onset(chop_path, 65, fade_out_ms=18.0, pitch_ratio=0.74 + idx * 0.03)
        pmed = trim_onset(os.path.join(KENNEY_ROOT, plate_med[idx]), 55, fade_out_ms=18.0)
        tap1 = trim_onset(os.path.join(KENNEY_ROOT, concrete[(idx + 1) % 5]), 28, fade_out_ms=12.0)
        tap2 = trim_onset(os.path.join(KENNEY_ROOT, generic_light[(idx + 3) % 5]), 28, fade_out_ms=12.0, pitch_ratio=1.08 + idx * 0.04)
        tap3 = trim_onset(os.path.join(KENNEY_ROOT, concrete[(idx + 3) % 5]), 26, fade_out_ms=12.0)
        mixed = mix_layers([
            (punch, 0.55, 0),
            (mine, 0.42, 0),
            (chop, 0.52, 0),
            (pmed, 0.38, int(SAMPLE_RATE * 0.006)),
            (tap1, 0.44, int(SAMPLE_RATE * 0.042)),
            (tap2, 0.34, int(SAMPLE_RATE * 0.086)),
            (tap3, 0.24, int(SAMPLE_RATE * 0.132)),
        ], total_len)
        af = "highpass=f=95,equalizer=f=480:t=q:w=1.2:g=-3.0,equalizer=f=1900:t=q:w=1.0:g=2.5,lowpass=f=5000"
        write_wav(os.path.join(out_dir, f"sfx_enemy_death_heavy_0{idx + 1}.wav"), finalize_death(mixed, dur, af, 34.0, DEATH_HEAVY_PEAK_DB))


def build_death_shatter_pop(out_dir: str) -> None:
    os.makedirs(out_dir, exist_ok=True)
    generic_light = [f"impact-sounds/Audio/impactGeneric_light_00{i}.ogg" for i in range(5)]
    glass_light = [f"impact-sounds/Audio/impactGlass_light_00{i}.ogg" for i in range(5)]
    glass_med = [f"impact-sounds/Audio/impactGlass_medium_00{i}.ogg" for i in range(5)]
    glass_heavy = [f"impact-sounds/Audio/impactGlass_heavy_00{i}.ogg" for i in range(5)]
    plate_med = [f"impact-sounds/Audio/impactPlate_medium_00{i}.ogg" for i in range(5)]
    chop_path = os.path.join(KENNEY_ROOT, "rpg-audio/Audio/chop.ogg")
    glass_ui = os.path.join(KENNEY_ROOT, "interface-sounds/Audio/glass_002.ogg")

    # Style 2 (Default active): Voxel Shatter-Pop (crisp voxel pop + light crystalline crumble)
    for idx in range(4):
        dur = 135 + idx * 14
        total_len = int(SAMPLE_RATE * dur / 1000.0)
        punch = make_impact_punch(700 + idx, 60, 540.0, 145.0, decay_rate=54.0, sweep_rate=125.0, drive=1.45)
        gmed = trim_onset(os.path.join(KENNEY_ROOT, glass_med[idx]), 65, fade_out_ms=18.0)
        chop = trim_onset(chop_path, 45, fade_out_ms=14.0, pitch_ratio=0.96 + idx * 0.04)
        gen = trim_onset(os.path.join(KENNEY_ROOT, generic_light[idx]), 30, fade_out_ms=12.0)
        gl_ui = trim_onset(glass_ui, 30, fade_out_ms=14.0, pitch_ratio=0.95 + idx * 0.06)
        gl_tail = trim_onset(os.path.join(KENNEY_ROOT, glass_light[(idx + 1) % 5]), 32, fade_out_ms=16.0)
        mixed = mix_layers([
            (punch, 0.52, 0),
            (gmed, 0.48, int(SAMPLE_RATE * 0.002)),
            (chop, 0.46, 0),
            (gen, 0.45, 0),
            (gl_ui, 0.26, int(SAMPLE_RATE * 0.028)),
            (gl_tail, 0.20, int(SAMPLE_RATE * 0.062)),
        ], total_len)
        af = "highpass=f=135,equalizer=f=500:t=q:w=1.2:g=-3.5,equalizer=f=2400:t=q:w=1.1:g=2.5,lowpass=f=5200"
        write_wav(os.path.join(out_dir, f"sfx_enemy_death_0{idx + 1}.wav"), finalize_death(mixed, dur, af, 28.0, DEATH_PEAK_DB))

    for idx in range(4):
        dur = 185 + idx * 12
        total_len = int(SAMPLE_RATE * dur / 1000.0)
        punch = make_impact_punch(750 + idx, 95, 400.0, 105.0, decay_rate=40.0, sweep_rate=95.0, drive=1.55)
        ghvy = trim_onset(os.path.join(KENNEY_ROOT, glass_heavy[idx]), 80, fade_out_ms=22.0)
        pmed = trim_onset(os.path.join(KENNEY_ROOT, plate_med[idx]), 75, fade_out_ms=22.0)
        chop = trim_onset(chop_path, 60, fade_out_ms=18.0, pitch_ratio=0.78 + idx * 0.03)
        tap1 = trim_onset(os.path.join(KENNEY_ROOT, generic_light[(idx + 2) % 5]), 32, fade_out_ms=14.0)
        tap2 = trim_onset(os.path.join(KENNEY_ROOT, glass_light[(idx + 3) % 5]), 36, fade_out_ms=16.0)
        mixed = mix_layers([
            (punch, 0.58, 0),
            (ghvy, 0.46, int(SAMPLE_RATE * 0.004)),
            (pmed, 0.40, 0),
            (chop, 0.46, 0),
            (tap1, 0.34, int(SAMPLE_RATE * 0.052)),
            (tap2, 0.24, int(SAMPLE_RATE * 0.098)),
        ], total_len)
        af = "highpass=f=95,equalizer=f=480:t=q:w=1.2:g=-3.0,equalizer=f=2200:t=q:w=1.1:g=2.5,lowpass=f=5400"
        write_wav(os.path.join(out_dir, f"sfx_enemy_death_heavy_0{idx + 1}.wav"), finalize_death(mixed, dur, af, 34.0, DEATH_HEAVY_PEAK_DB))


def build_death_chitin_break(out_dir: str) -> None:
    os.makedirs(out_dir, exist_ok=True)
    plank_med = [f"impact-sounds/Audio/impactPlank_medium_00{i}.ogg" for i in range(5)]
    concrete = [f"impact-sounds/Audio/footstep_concrete_00{i}.ogg" for i in range(5)]
    grass = [f"impact-sounds/Audio/footstep_grass_00{i}.ogg" for i in range(5)]
    mining = [f"impact-sounds/Audio/impactMining_00{i}.ogg" for i in range(5)]
    book_close = os.path.join(KENNEY_ROOT, "rpg-audio/Audio/bookClose.ogg")
    chop_path = os.path.join(KENNEY_ROOT, "rpg-audio/Audio/chop.ogg")

    # Style 3: Chitin Snap-Break (dry dark-fantasy carapace crunch, no crystal sparkle)
    for idx in range(4):
        dur = 140 + idx * 14
        total_len = int(SAMPLE_RATE * dur / 1000.0)
        punch = make_impact_punch(800 + idx, 62, 460.0, 135.0, decay_rate=60.0, sweep_rate=120.0, drive=1.45)
        book = trim_onset(book_close, 65, fade_out_ms=18.0, pitch_ratio=0.92 + idx * 0.06)
        chop = trim_onset(chop_path, 50, fade_out_ms=15.0, pitch_ratio=0.82 + idx * 0.04)
        plank = trim_onset(os.path.join(KENNEY_ROOT, plank_med[idx]), 42, fade_out_ms=14.0)
        tap1 = trim_onset(os.path.join(KENNEY_ROOT, concrete[(idx + 1) % 5]), 24, fade_out_ms=10.0)
        tap2 = trim_onset(os.path.join(KENNEY_ROOT, grass[idx]), 32, fade_out_ms=14.0)
        mixed = mix_layers([
            (punch, 0.48, 0),
            (book, 0.55, 0),
            (chop, 0.54, int(SAMPLE_RATE * 0.004)),
            (plank, 0.30, int(SAMPLE_RATE * 0.010)),
            (tap1, 0.38, int(SAMPLE_RATE * 0.044)),
            (tap2, 0.26, int(SAMPLE_RATE * 0.082)),
        ], total_len)
        af = "highpass=f=135,equalizer=f=480:t=q:w=1.1:g=-5.0,equalizer=f=1800:t=q:w=1.0:g=3.0,lowpass=f=4800"
        write_wav(os.path.join(out_dir, f"sfx_enemy_death_0{idx + 1}.wav"), finalize_death(mixed, dur, af, 28.0, DEATH_PEAK_DB))

    for idx in range(4):
        dur = 188 + idx * 12
        total_len = int(SAMPLE_RATE * dur / 1000.0)
        punch = make_impact_punch(850 + idx, 95, 340.0, 95.0, decay_rate=42.0, sweep_rate=88.0, drive=1.55)
        mine = trim_onset(os.path.join(KENNEY_ROOT, mining[(idx + 1) % 5]), 100, fade_out_ms=28.0)
        book = trim_onset(book_close, 80, fade_out_ms=22.0, pitch_ratio=0.78 + idx * 0.04)
        chop = trim_onset(chop_path, 65, fade_out_ms=18.0, pitch_ratio=0.72 + idx * 0.03)
        tap1 = trim_onset(os.path.join(KENNEY_ROOT, concrete[(idx + 2) % 5]), 28, fade_out_ms=12.0)
        tap2 = trim_onset(os.path.join(KENNEY_ROOT, grass[(idx + 2) % 5]), 36, fade_out_ms=16.0)
        mixed = mix_layers([
            (punch, 0.55, 0),
            (mine, 0.45, 0),
            (book, 0.50, 0),
            (chop, 0.48, int(SAMPLE_RATE * 0.006)),
            (tap1, 0.36, int(SAMPLE_RATE * 0.058)),
            (tap2, 0.24, int(SAMPLE_RATE * 0.110)),
        ], total_len)
        af = "highpass=f=95,equalizer=f=480:t=q:w=1.1:g=-4.5,equalizer=f=1700:t=q:w=1.0:g=2.5,lowpass=f=4600"
        write_wav(os.path.join(out_dir, f"sfx_enemy_death_heavy_0{idx + 1}.wav"), finalize_death(mixed, dur, af, 34.0, DEATH_HEAVY_PEAK_DB))


def build_deaths_pickups_hero(include_alt: bool = False) -> None:
    if include_alt:
        build_death_crumble(DEATH_A_DIR)
        build_death_chitin_break(DEATH_C_DIR)
    build_death_shatter_pop(SFX_DIR)

    # XP Pickup (4 variants): all soft water/crystal drop sounds ("капля", no string pluck)
    xp_sources = [
        ("interface-sounds/Audio/drop_002.ogg", 3800, 82),
        ("interface-sounds/Audio/drop_003.ogg", 3800, 85),
        ("interface-sounds/Audio/drop_004.ogg", 3600, 92),
        ("interface-sounds/Audio/drop_001.ogg", 3100, 78),
    ]
    for idx, (rel, lpf, dur) in enumerate(xp_sources):
        raw = decode_ffmpeg(os.path.join(KENNEY_ROOT, rel), af=f"highpass=f=220,lowpass=f={lpf}")
        win = trim_start_and_window(raw, dur, FADE_IN_MS_DEFAULT, 22.0)
        norm = normalize_peak(win, XP_PICKUP_PEAK_DB)
        write_wav(os.path.join(SFX_DIR, f"sfx_xp_pickup_0{idx + 1}.wav"), norm)

    # Coin Pickup (3 variants): soft warm coin clink
    coins1 = decode_ffmpeg(os.path.join(KENNEY_ROOT, "rpg-audio/Audio/handleCoins.ogg"), af="highpass=f=420,lowpass=f=5200")
    coins2 = decode_ffmpeg(os.path.join(KENNEY_ROOT, "rpg-audio/Audio/handleCoins2.ogg"), af="highpass=f=420,lowpass=f=5200")
    coin_slices = [
        (coins1, 0, 95),
        (coins2, 0, 105),
        (coins1[int(SAMPLE_RATE * 0.14):], 0, 110),
    ]
    for idx, (buf, _, dur) in enumerate(coin_slices):
        win = trim_start_and_window(buf, dur, FADE_IN_MS_DEFAULT, 22.0)
        norm = normalize_peak(win, COIN_PICKUP_PEAK_DB)
        write_wav(os.path.join(SFX_DIR, f"sfx_coin_pickup_0{idx + 1}.wav"), norm)

    # Hero Hit (3 variants): taut cloth / canvas strike (warm damped membrane + fabric snap, no wood knock)
    cloth_sources = ["rpg-audio/Audio/cloth1.ogg", "rpg-audio/Audio/cloth2.ogg", "rpg-audio/Audio/cloth3.ogg"]
    for idx in range(3):
        soft = decode_ffmpeg(os.path.join(KENNEY_ROOT, f"impact-sounds/Audio/impactSoft_heavy_00{idx}.ogg"))
        cloth = decode_ffmpeg(os.path.join(KENNEY_ROOT, cloth_sources[idx]))
        leather = decode_ffmpeg(os.path.join(KENNEY_ROOT, "rpg-audio/Audio/dropLeather.ogg"))
        dur = HERO_HIT_DUR_MS[0] + idx * 16
        total_len = int(SAMPLE_RATE * dur / 1000.0)
        thump = make_taut_cloth_thump(500 + idx, dur, 148.0 - idx * 6.0, 66.0 - idx * 2.0)
        # Trim cloth and leather right to their active attack before layering
        cloth_snap = trim_start_and_window(cloth, 65, 2.0, 22.0, threshold_ratio=0.10)
        leather_snap = trim_start_and_window(leather, 70, 2.0, 24.0, threshold_ratio=0.10)
        mixed = mix_layers([
            (thump, 0.72, 0),
            (soft[:total_len], 0.45, 0),
            (cloth_snap, 0.42, int(SAMPLE_RATE * 0.002)),
            (leather_snap, 0.24, 0),
        ], total_len)
        filtered = filter_samples_ffmpeg(
            mixed,
            "highpass=f=50,equalizer=f=480:t=q:w=1.1:g=-5.5,equalizer=f=120:t=q:w=1.0:g=2.5,lowpass=f=2400",
        )
        win = trim_start_and_window(filtered, dur, FADE_IN_MS_DEFAULT, 32.0)
        norm = normalize_peak(win, HERO_HIT_PEAK_DB)
        write_wav(os.path.join(SFX_DIR, f"sfx_hero_hit_0{idx + 1}.wav"), norm)


def build_selected_ability_sfx() -> None:
    # Preserve the audition's timing, gain ratios and envelope for the accepted variants.
    effects = (
        ("sfx_lightning_zap.wav", -8.0, 230, 180, 5100, (
            ("tesla/continuousspark.wav", 1.0, 0, 1.0),
            ("tesla/spark.wav", 0.60, 4, 1.0),
        )),
        ("sfx_arrow_whoosh.wav", -10.0, 180, 220, 6000, (
            ("swishes/swishes/swish-7.wav", 1.0, 0, 1.06),
            ("swishes/swishes/swish-9.wav", 0.28, 17, 1.12),
        )),
        ("sfx_ice_shatter.wav", -8.0, 440, 185, 6000, (
            ("icespells/ice.wav", 1.0, 0, 1.22),
            ("sfx100/glass_02.ogg", 0.36, 18, 1.0),
        )),
    )
    for filename, target_db, duration_ms, highpass, lowpass, sources in effects:
        duration = round(SAMPLE_RATE * duration_ms / 1000)
        layers = []
        for source, gain, delay_ms, pitch in sources:
            filters = (f"aresample={SAMPLE_RATE},asetrate={round(SAMPLE_RATE * pitch)},"
                       f"aresample={SAMPLE_RATE},highpass=f={highpass},lowpass=f={lowpass}")
            raw = subprocess.check_output([
                "ffmpeg", "-v", "error", "-i", os.path.join(OGA_ROOT, source),
                "-af", filters, "-ac", "1", "-ar", str(SAMPLE_RATE), "-f", "f32le", "-",
            ])
            samples = array("f", raw)
            window = round(SAMPLE_RATE * 0.005)
            energy = [
                sum(x * x for x in samples[i:i + window])
                for i in range(0, len(samples), window)
            ]
            threshold = max(energy) * 0.0063
            audible_windows = [i for i, value in enumerate(energy) if value >= threshold]
            start = max(0, (audible_windows[0] - 1) * window)
            offset = round(SAMPLE_RATE * delay_ms / 1000)
            end = min((audible_windows[-1] + 3) * window, start + duration - offset)
            clip = samples[start:end]
            for fade_ms, start_index, step in ((3, 0, 1), (24, -1, -1)):
                fade_samples = round(SAMPLE_RATE * fade_ms / 1000)
                for i in range(min(len(clip), fade_samples)):
                    clip[start_index + i * step] *= i / fade_samples
            layers.append((clip, gain / max(map(abs, clip)), offset))

        length = max(len(clip) + offset for clip, _, offset in layers)
        mix = mix_layers(layers, length)
        scale = db_to_lin(target_db) / max(map(abs, mix))
        write_wav(os.path.join(SFX_DIR, filename), array("f", (sample * scale for sample in mix)))


def build_remaining_sfx() -> None:
    # Soft UI click from Kenney CC0 interface pack
    ui_click = decode_ffmpeg(os.path.join(KENNEY_ROOT, "interface-sounds/Audio/click_003.ogg"), af="highpass=f=240,lowpass=f=4400")
    ui_click = trim_start_and_window(ui_click, 42, FADE_IN_MS_DEFAULT, 12.0)
    write_wav(os.path.join(SFX_DIR, "sfx_ui_click.wav"), normalize_peak(ui_click, -9.5))

    for fname, cfg in REMAINING_TARGETS.items():
        src = os.path.join(LEGACY_DIR, fname)
        if not os.path.exists(src):
            raise FileNotFoundError(f"Missing legacy file: {src}")
        af = f"highpass=f={cfg['hpf']},lowpass=f={cfg['lpf']}"
        buf = decode_ffmpeg(src, af=af)
        trimmed = trim_silence_edges(buf, FADE_IN_MS_DEFAULT, 10.0)
        norm = normalize_peak(trimmed, cfg["peak_db"])
        write_wav(os.path.join(SFX_DIR, fname), norm)

    # Remove superseded unnumbered single clips from active SFX/ (still preserved in _legacy/)
    for old in ["sfx_hit.wav", "sfx_crit_hit.wav", "sfx_enemy_death.wav", "sfx_xp_pickup.wav", "sfx_coin_pickup.wav", "sfx_hero_hit.wav"]:
        p = os.path.join(SFX_DIR, old)
        if os.path.exists(p):
            os.remove(p)
        m = p + ".meta"
        if os.path.exists(m):
            os.remove(m)


# Sprint 21.7e: one clip per reaction family + the "new reaction" chime. Each layer:
# (root, relative path, gain, delay ms, pitch ratio, extra ffmpeg filter or "").
REACTION_SFX = (
    # filename, peak dBFS, max length ms, HPF, LPF, fade-in ms, fade-out ms, saturation drive (1 = off), layers
    ("sfx_reaction_explosion.wav", -6.5, 620, 55, 6200, 2.5, 60.0, 1.0, (
        ("legacy", "sfx_explosion.wav", 1.00, 0, 1.15, ""),
        ("legacy", "sfx_poison_splash.wav", 0.34, 12, 0.92, ""),
    )),
    ("sfx_reaction_wildfire.wav", -9.0, 430, 110, 3300, 3.0, 90.0, 1.0, (
        ("oga", "swishes/swishes/swish-3.wav", 1.00, 0, 0.55, ""),
        ("oga", "swishes/swishes/swish-5.wav", 0.62, 45, 0.62, ""),
        ("oga", "sfx100/noise_02.ogg", 0.20, 70, 1.00, "highpass=f=2400"),
    )),
    ("sfx_reaction_steam.wav", -12.0, 520, 2100, 9000, 28.0, 160.0, 1.0, (
        ("oga", "sfx100/noise_01.ogg", 1.00, 0, 1.00, ""),
        ("oga", "sfx100/noise_02.ogg", 0.70, 60, 0.94, ""),
    )),
    ("sfx_reaction_thaw.wav", -12.0, 380, 200, 3200, 2.5, 60.0, 1.0, (
        ("kenney", "interface-sounds/Audio/drop_002.ogg", 1.00, 0, 0.85, ""),
        ("kenney", "interface-sounds/Audio/drop_004.ogg", 0.70, 85, 0.75, ""),
    )),
    ("sfx_reaction_freeze.wav", -10.0, 380, 420, 7500, 3.0, 90.0, 2.2, (
        ("kenney", "impact-sounds/Audio/impactGlass_light_000.ogg", 1.00, 0, 1.25, ""),
        ("oga", "icespells/coldsnap.wav", 0.70, 8, 1.00, ""),
        ("oga", "sfx100/glass_03.ogg", 0.20, 14, 1.40, ""),
    )),
    ("sfx_reaction_shock.wav", -10.0, 175, 300, 6500, 2.0, 40.0, 2.6, (
        ("oga", "tesla/spark.wav", 1.00, 0, 1.12, ""),
        ("oga", "tesla/continuousspark.wav", 0.35, 6, 1.25, ""),
    )),
    ("sfx_reaction_thermal_shock.wav", -9.0, 400, 150, 7000, 2.0, 120.0, 1.0, (
        ("kenney", "impact-sounds/Audio/impactGlass_light_002.ogg", 1.00, 0, 0.90, ""),
        ("oga", "sfx100/noise_01.ogg", 0.36, 30, 1.00, "highpass=f=2500"),
    )),
    ("sfx_reaction_vortex.wav", -10.0, 640, 90, 1800, 8.0, 160.0, 1.0, (
        # A gust, not a hit: pitched-down swishes stretched in time (atempo keeps the pitch).
        ("oga", "swishes/swishes/swish-1.wav", 1.00, 0, 0.45, "atempo=0.6"),
        ("oga", "swishes/swishes/swish-3.wav", 0.85, 110, 0.40, "atempo=0.6"),
        ("oga", "swishes/swishes/swish-11.wav", 0.50, 240, 0.50, "atempo=0.7"),
    )),
    ("sfx_reaction_discovered.wav", -11.0, 560, 300, 6500, 2.5, 120.0, 1.0, (
        ("kenney", "interface-sounds/Audio/confirmation_002.ogg", 1.00, 0, 1.00, ""),
    )),
)


def reaction_layer(root: str, rel: str, pitch: float, highpass: int, lowpass: int, extra: str) -> array:
    base = {"legacy": LEGACY_DIR, "oga": OGA_ROOT, "kenney": KENNEY_ROOT}[root]
    filters = (f"aresample={SAMPLE_RATE},asetrate={round(SAMPLE_RATE * pitch)},"
               f"aresample={SAMPLE_RATE},highpass=f={highpass},lowpass=f={lowpass}")
    if extra:
        filters += "," + extra
    raw = subprocess.check_output([
        "ffmpeg", "-v", "error", "-i", os.path.join(base, rel),
        "-af", filters, "-ac", "1", "-ar", str(SAMPLE_RATE), "-f", "f32le", "-",
    ])
    samples = array("f", raw)
    # Start at the first audible 5 ms window (same rule as build_selected_ability_sfx).
    window = round(SAMPLE_RATE * 0.005)
    energy = [sum(x * x for x in samples[i:i + window]) for i in range(0, len(samples), window)]
    threshold = max(energy) * 0.0063
    audible = [i for i, value in enumerate(energy) if value >= threshold]
    start = max(0, (audible[0] - 1) * window)
    end = min(len(samples), (audible[-1] + 3) * window)
    return samples[start:end]


def apply_fades(clip: array, fade_in_ms: float, fade_out_ms: float) -> None:
    fade_in = min(len(clip), round(SAMPLE_RATE * fade_in_ms / 1000))
    for i in range(fade_in):
        clip[i] *= i / fade_in
    fade_out = min(len(clip), round(SAMPLE_RATE * fade_out_ms / 1000))
    for i in range(fade_out):
        clip[len(clip) - 1 - i] *= i / fade_out


def build_reaction_sfx() -> None:
    for filename, target_db, max_ms, highpass, lowpass, fade_in_ms, fade_out_ms, drive, sources in REACTION_SFX:
        limit = round(SAMPLE_RATE * max_ms / 1000)
        layers = []
        for root, rel, gain, delay_ms, pitch, extra in sources:
            clip = reaction_layer(root, rel, pitch, highpass, lowpass, extra)
            offset = round(SAMPLE_RATE * delay_ms / 1000)
            clip = clip[:max(0, limit - offset)]
            apply_fades(clip, 3.0, 24.0)
            layers.append((clip, gain / max(map(abs, clip)), offset))
        length = min(limit, max(len(clip) + offset for clip, _, offset in layers))
        mix = array("f", soft_saturate_crest(mix_layers(layers, length), drive))
        apply_fades(mix, fade_in_ms, fade_out_ms)
        scale = db_to_lin(target_db) / max(map(abs, mix))
        write_wav(os.path.join(SFX_DIR, filename), array("f", (sample * scale for sample in mix)))
        print(f"built {filename}: {len(mix) * 1000 / SAMPLE_RATE:.0f} ms, peak {target_db} dBFS")


def probe_band_rms_db(path: str, af: str) -> float:
    r = subprocess.run(
        ["ffmpeg", "-hide_banner", "-i", path, "-af", f"{af},volumedetect", "-f", "null", "-"],
        capture_output=True, text=True,
    )
    m = re.search(r"mean_volume:\s+([-\d.]+)\s+dB", r.stderr)
    return float(m.group(1)) if m else -99.0


def probe_file(path: str) -> tuple[float, float, float]:
    r = subprocess.run(
        ["ffmpeg", "-hide_banner", "-i", path, "-af", "volumedetect", "-f", "null", "-"],
        capture_output=True, text=True,
    )
    dur_m = re.search(r"Duration:\s+\d+:\d+:([\d.]+)", r.stderr)
    pk_m = re.search(r"max_volume:\s+([-\d.]+)\s+dB", r.stderr)
    mn_m = re.search(r"mean_volume:\s+([-\d.]+)\s+dB", r.stderr)
    dur_ms = float(dur_m.group(1)) * 1000.0 if dur_m else 0.0
    pk = float(pk_m.group(1)) if pk_m else -99.0
    mn = float(mn_m.group(1)) if mn_m else -99.0
    return dur_ms, pk, mn


def verify_all() -> int:
    failures = []
    print("| Файл | Было пик (dBFS) | Стало длит. (мс) | Стало пик (dBFS) | Саб <90 / Тело 150–500 / ВЧ 1–5к (дБ) |")
    print("|---|---:|---:|---:|---|")

    legacy_map = {
        "sfx_hit_0": "sfx_hit.wav",
        "sfx_crit_hit_0": "sfx_crit_hit.wav",
        "sfx_enemy_death_0": "sfx_enemy_death.wav",
        "sfx_enemy_death_heavy_0": "sfx_enemy_death.wav",
        "sfx_xp_pickup_0": "sfx_xp_pickup.wav",
        "sfx_coin_pickup_0": "sfx_coin_pickup.wav",
        "sfx_hero_hit_0": "sfx_hero_hit.wav",
    }

    legacy_peaks = {}
    for lf in sorted(os.listdir(LEGACY_DIR)):
        if lf.endswith(".wav"):
            _, pk, _ = probe_file(os.path.join(LEGACY_DIR, lf))
            legacy_peaks[lf] = pk

    hit_peaks = []
    crit_peaks = []

    folders = [("SFX", SFX_DIR)]
    if os.path.isdir(DEATH_A_DIR):
        folders.append(("_death_a", DEATH_A_DIR))
    if os.path.isdir(DEATH_C_DIR):
        folders.append(("_death_c", DEATH_C_DIR))
    if os.path.isdir(PACK_A_DIR):
        folders.append(("_pack_a", PACK_A_DIR))
    for folder_label, folder in folders:
        for f in sorted(os.listdir(folder)):
            if not f.endswith(".wav"):
                continue
            p = os.path.join(folder, f)
            dur_ms, pk, _ = probe_file(p)

            # Check no click on sample 0
            with wave.open(p, "rb") as w:
                s0 = abs(struct.unpack("<h", w.readframes(1))[0]) / 32768.0
                if s0 > 0.02:
                    failures.append(f"{folder_label}/{f}: sample[0]={s0:.4f} too high (click)")

            old_name = f
            for prefix, mapped in legacy_map.items():
                if f.startswith(prefix):
                    old_name = mapped
                    break
            old_pk = legacy_peaks.get(old_name, 0.0)

            band_info = "—"
            if f.startswith("sfx_hit_"):
                if not (45.0 <= dur_ms <= 85.0):
                    failures.append(f"{folder_label}/{f}: dur {dur_ms:.1f}ms outside 45-85ms")
                if pk > -12.0:
                    failures.append(f"{folder_label}/{f}: peak {pk:.2f} > -12.0 dBFS")
                sub_rms = probe_band_rms_db(p, "lowpass=f=90,lowpass=f=90")
                body_rms = probe_band_rms_db(p, "highpass=f=150,lowpass=f=500")
                mid_rms = probe_band_rms_db(p, "highpass=f=1000,lowpass=f=5000")
                main_rms = probe_band_rms_db(p, "highpass=f=150,lowpass=f=4500")
                band_info = f"{sub_rms:.1f} / {body_rms:.1f} / {mid_rms:.1f}"
                if main_rms - sub_rms < 12.0:
                    failures.append(f"{folder_label}/{f}: sub-bass (<90Hz) too hot ({sub_rms:.1f} vs main {main_rms:.1f})")
                if folder_label == "SFX":
                    hit_peaks.append(pk)
            elif f.startswith("sfx_crit_hit_"):
                if pk > -9.0:
                    failures.append(f"{folder_label}/{f}: crit peak {pk:.2f} > -9.0 dBFS")
                if folder_label == "SFX":
                    crit_peaks.append(pk)
            elif f.startswith("sfx_enemy_death_"):
                if pk > -10.0:
                    failures.append(f"{folder_label}/{f}: death peak {pk:.2f} > -10.0 dBFS")
            elif f == "sfx_explosion.wav":
                if pk > -3.0:
                    failures.append(f"{folder_label}/{f}: explosion peak {pk:.2f} > -3.0 dBFS")
            else:
                if pk > -6.0:
                    failures.append(f"{folder_label}/{f}: peak {pk:.2f} > -6.0 dBFS")

            label = f if folder_label == "SFX" else f"{folder_label}/{f}"
            print(f"| `{label}` | {old_pk:.1f} | {dur_ms:.0f} | {pk:.1f} | {band_info} |")

    if hit_peaks and crit_peaks:
        diff = max(crit_peaks) - min(hit_peaks)
        if diff > 3.05:
            failures.append(f"Crit exceeds Hit by {diff:.2f} dB (> 3.0 dB)")

    if failures:
        print("\nVERIFICATION FAILED:")
        for msg in failures:
            print(" -", msg)
        return 1
    print("\nALL ACOUSTIC CHECKS PASSED.")
    return 0


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--verify", action="store_true", help="Verify generated WAVs without rebuilding")
    parser.add_argument("--with-alt", action="store_true", help="Also generate Arcade Thwack alternative in _pack_a/")
    parser.add_argument("--reactions-only", action="store_true", help="Only rebuild the Sprint 21.7e reaction clips")
    args = parser.parse_args()

    if args.reactions_only:
        build_reaction_sfx()
    elif not args.verify:
        if args.with_alt:
            build_arcade_thwack_hits_and_crits()
        build_voxel_crack_hits_and_crits()
        build_deaths_pickups_hero(include_alt=args.with_alt)
        build_selected_ability_sfx()
        build_remaining_sfx()
        build_reaction_sfx()
    return verify_all()


if __name__ == "__main__":
    raise SystemExit(main())
