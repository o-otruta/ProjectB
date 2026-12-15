"""Map music loops for Starlit Horde, synthesized from scratch (no samples).

Usage:  python ArtSources/Audio/build_music.py [--out DIR] [--only swamp_march,ice_crystal]

Every track is a seamless loop: note tails and reverb wrap around the loop end
(notes are rendered into a longer buffer that is folded back onto the start, and
reverb is a circular convolution). Output: mono 16-bit WAV at 22 050 Hz, like the
existing Assets/_Audio/Music clips, RMS levelled to the gameplay track.

Instruments are additive (sums of decaying partials) so no filters run per sample:
pads, a formant "oo" choir, glass and celesta bells, marimba, kalimba, music box,
plucked bass, and drums from shaped sine sweeps and FFT-filtered noise.
"""
import argparse
import os
import wave

import numpy as np

SR = 22050
NYQ = SR * 0.45
TARGET_RMS = 0.105  # music_gameplay.wav measures 0.107

NOTE = {"C": 0, "C#": 1, "Db": 1, "D": 2, "D#": 3, "Eb": 3, "E": 4, "F": 5, "F#": 6, "Gb": 6,
        "G": 7, "G#": 8, "Ab": 8, "A": 9, "A#": 10, "Bb": 10, "B": 11}


def m(name):
    """'E4' -> MIDI 64."""
    pitch, octave = (name[:2], name[2:]) if len(name) > 2 and name[1] in "#b" else (name[:1], name[1:])
    return 12 * (int(octave) + 1) + NOTE[pitch]


def chord(*names):
    return [m(n) for n in names]


def hz(midi):
    return 440.0 * 2 ** ((midi - 69) / 12)


# ---------------------------------------------------------------- signal helpers

def envelope(n, attack, hold, release, curve=2.0):
    """Linear attack, flat hold, power-curve release; n samples total."""
    e = np.ones(n)
    a = min(n, max(1, int(attack * SR)))
    e[:a] = np.linspace(0, 1, a)
    h = int((attack + hold) * SR)
    if h < n:
        r = n - h
        e[h:] = e[h:] * (1 - np.linspace(0, 1, r)) ** curve
    return e


def additive(freq, dur, partials, attack=0.004, release=0.08, vib_rate=0.0, vib_depth=0.0,
             detune_cents=0.0, rng=None, phase_random=True):
    """partials: (ratio, amp, decay per second). dur = held time before release."""
    n = int((dur + release) * SR)
    t = np.arange(n) / SR
    f = freq * 2 ** (detune_cents / 1200)
    out = np.zeros(n)
    vib = 0.0
    if vib_depth > 0 and vib_rate > 0:
        vib = (vib_depth / vib_rate) * (1 - np.cos(2 * np.pi * vib_rate * t))
    for ratio, amp, decay in partials:
        fr = f * ratio
        if fr >= NYQ or amp <= 0:
            continue
        ph = rng.uniform(0, 2 * np.pi) if (rng is not None and phase_random) else 0.0
        out += amp * np.exp(-decay * t) * np.sin(2 * np.pi * fr * t + fr * vib + ph)
    return out * envelope(n, attack, dur - attack if dur > attack else 0.0, release)


def bandpass(x, lo, hi, soft=0.25):
    """FFT band-pass with soft log-frequency edges (circular: fine for loops and short hits)."""
    X = np.fft.rfft(x)
    f = np.fft.rfftfreq(len(x), 1 / SR) + 1e-3
    lf = np.log2(f)
    mask = 1 / (1 + np.exp(-(lf - np.log2(lo)) / soft)) if lo > 0 else 1.0
    if hi < SR / 2:
        mask = mask * (1 / (1 + np.exp((lf - np.log2(hi)) / soft)))
    return np.fft.irfft(X * mask, len(x))


def noise_hit(rng, dur, lo, hi, decay, attack=0.001):
    n = int(dur * SR)
    t = np.arange(n) / SR
    x = bandpass(rng.standard_normal(n), lo, hi)
    x /= np.max(np.abs(x)) + 1e-9
    a = max(1, int(attack * SR))
    env = np.exp(-decay * t)
    env[:a] *= np.linspace(0, 1, a)
    return x * env


def sweep(f0, f1, sweep_time, dur, decay):
    n = int(dur * SR)
    t = np.arange(n) / SR
    k = np.log(f1 / f0) / sweep_time
    f = np.where(t < sweep_time, f0 * np.exp(k * t), f1)
    phase = 2 * np.pi * np.cumsum(f) / SR
    return np.sin(phase) * np.exp(-decay * t)


def over(*parts):
    """Sum signals of different lengths."""
    n = max(len(x) for x in parts)
    out = np.zeros(n)
    for x in parts:
        out[: len(x)] += x
    return out


# ---------------------------------------------------------------- instruments

class Kit:
    def __init__(self, seed):
        self.rng = np.random.default_rng(seed)

    # tonal
    def pad(self, midi, dur, bright=1.4, voices=2, spread=7.0, attack=0.7, release=1.6):
        parts = [(k, k ** -bright, 0.0) for k in range(1, 14)]
        sig = None
        for v in range(voices):
            cents = spread * (v - (voices - 1) / 2) * 2 / max(1, voices - 1) if voices > 1 else 0
            x = additive(hz(midi), dur, parts, attack, release, 0.21 + 0.07 * v, 0.0009, cents, self.rng)
            sig = x if sig is None else over(sig, x)
        return sig / voices

    def choir(self, midi, dur, vowel="oo", attack=0.5, release=1.4):
        formants = {"oo": [(320, 90, 1.0), (800, 120, 0.45), (2300, 200, 0.08)],
                    "ah": [(730, 110, 1.0), (1090, 120, 0.6), (2440, 200, 0.15)],
                    "oh": [(500, 100, 1.0), (900, 120, 0.5), (2400, 200, 0.1)]}[vowel]
        f0 = hz(midi)
        parts = []
        for k in range(1, 40):
            fk = f0 * k
            if fk > NYQ:
                break
            w = sum(a * np.exp(-((fk - F) / bw) ** 2 / 2) for F, bw, a in formants) + 0.02 / k
            parts.append((k, w, 0.0))
        sig = None
        for cents, rate in ((-9, 5.1), (0, 5.5), (8, 4.8)):
            x = additive(f0, dur, parts, attack, release, rate, 0.0045, cents, self.rng)
            sig = x if sig is None else over(sig, x)
        return sig / 3

    def glass(self, midi, dur=0.0, decay_scale=1.0):
        p = [(1, 1.0, 1.1), (2.32, 0.42, 2.4), (4.25, 0.22, 4.2), (6.63, 0.11, 6.5), (9.38, 0.05, 9)]
        p = [(r, a, d * decay_scale) for r, a, d in p]
        return additive(hz(midi), max(dur, 0.02), p, 0.002, 2.4 / decay_scale, rng=self.rng)

    def celesta(self, midi, decay_scale=1.0):
        p = [(1, 1.0, 2.0), (2, 0.32, 4.0), (3, 0.12, 7.0), (4.02, 0.05, 11.0)]
        p = [(r, a, d * decay_scale) for r, a, d in p]
        s = additive(hz(midi), 0.02, p, 0.0015, 1.6 / decay_scale, rng=self.rng)
        click = noise_hit(self.rng, 0.01, 3000, 9000, 400) * 0.06
        s[: len(click)] += click
        return s

    def musicbox(self, midi, cents=0.0):
        p = [(1, 1.0, 1.8), (3.0, 0.28, 5.0), (5.92, 0.12, 9.0), (8.1, 0.04, 14)]
        return additive(hz(midi), 0.02, p, 0.001, 1.9, detune_cents=cents, rng=self.rng)

    def marimba(self, midi):
        p = [(1, 1.0, 4.5), (3.93, 0.32, 13), (9.2, 0.08, 28)]
        return additive(hz(midi), 0.02, p, 0.0015, 0.9, rng=self.rng)

    def kalimba(self, midi):
        p = [(1, 1.0, 3.2), (2.0, 0.08, 7), (5.4, 0.22, 12), (8.8, 0.05, 20)]
        return additive(hz(midi), 0.02, p, 0.001, 1.0, rng=self.rng)

    def bass(self, midi, dur, pluck=1.0, sub=0.6):
        p = [(k, 1.0 / k, 0.6 * k * pluck) for k in range(1, 9)]
        s = additive(hz(midi), dur, p, 0.004, 0.12, rng=self.rng)
        return over(s, sub * additive(hz(midi), dur, [(1, 1.0, 0.4)], 0.006, 0.12, rng=self.rng))

    def drone(self, midi, dur):
        p = [(1, 1.0, 0), (2, 0.25, 0), (3, 0.08, 0)]
        return additive(hz(midi), dur, p, 1.5, 2.0, 0.11, 0.0006, rng=self.rng)

    # drums
    def kick(self, punch=1.0):
        s = sweep(140, 46, 0.07, 0.45, 7.5)
        s[: int(0.004 * SR)] += noise_hit(self.rng, 0.004, 1500, 6000, 800) * 0.3 * punch
        return s

    def tom(self, f=150):
        return over(sweep(f * 1.5, f, 0.05, 0.5, 6.5) * 0.9, noise_hit(self.rng, 0.06, 300, 2500, 60) * 0.12)

    def snare(self, body=180):
        return over(noise_hit(self.rng, 0.25, 1400, 7000, 22) * 0.7, sweep(body * 1.3, body, 0.03, 0.15, 30) * 0.45)

    def hat(self, open_=False):
        return noise_hit(self.rng, 0.3 if open_ else 0.06, 6500, 11000, 9 if open_ else 70)

    def shaker(self):
        return noise_hit(self.rng, 0.09, 4500, 9500, 45, attack=0.012)

    def tick(self):
        """Ice tick: a tiny high glass click."""
        return over(additive(hz(m("E7")), 0.01, [(1, 1, 60), (1.51, 0.6, 80), (2.76, 0.3, 120)], 0.0005, 0.05,
                             rng=self.rng), noise_hit(self.rng, 0.02, 5000, 10000, 200) * 0.3)

    def knock(self):
        """Hollow wood knock (swamp)."""
        return over(additive(520, 0.01, [(1, 1, 38), (2.7, 0.4, 60)], 0.0008, 0.12, rng=self.rng),
                    noise_hit(self.rng, 0.03, 800, 3500, 140) * 0.25)

    def crack(self):
        """Ice crack: noisy snap with a short glassy ring."""
        return over(noise_hit(self.rng, 0.18, 2500, 9000, 30) * 0.7, self.glass(m("B6"), decay_scale=6) * 0.25)

    def bubble(self, f0):
        return sweep(f0, f0 * 2.6, 0.07, 0.14, 26)

    # soft set (second pass: calm background music)
    def ocarina(self, midi, dur):
        """Round, breathy lead: almost a sine with a little second harmonic."""
        p = [(1, 1.0, 0.5), (2, 0.16, 0.9), (3, 0.05, 1.4)]
        tone = additive(hz(midi), dur, p, 0.035, 0.35, 4.6, 0.0035, rng=self.rng)
        breath = noise_hit(self.rng, min(0.12, dur + 0.1), 900, 3000, 30, attack=0.02) * 0.025
        return over(tone, breath)

    def soft_bass(self, midi, dur):
        """Pulsing round bass: fundamental, a touch of second and third harmonic, quick fade of the overtones."""
        p = [(1, 1.0, 1.2), (2, 0.32, 5.0), (3, 0.1, 9.0)]
        return additive(hz(midi), dur, p, 0.01, 0.07, rng=self.rng)

    def soft_kick(self):
        return sweep(105, 47, 0.06, 0.4, 9.0)


# ---------------------------------------------------------------- arrangement

class Track:
    def __init__(self, name, bpm, bars, seed, beats=4):
        self.name = name
        self.spb = 60.0 / bpm
        self.bar = self.spb * beats
        self.bars = bars
        self.L = int(round(bars * self.bar * SR))
        self.tail = int(8 * SR)
        self.kit = Kit(seed)
        self.rng = np.random.default_rng(seed + 1)
        self.buses = {}

    def at(self, bar, beat=0.0):
        return bar * self.bar + beat * self.spb

    def add(self, bus, t, sig, gain=1.0, jitter=0.004):
        b = self.buses.setdefault(bus, np.zeros(self.L + self.tail))
        t = t + (self.rng.uniform(-jitter, jitter) if jitter else 0.0)
        i = int(round(t * SR)) % self.L
        n = min(len(sig), len(b) - i)
        b[i:i + n] += sig[:n] * gain

    def fold(self, x):
        out = x[: self.L].copy()
        rest = x[self.L:]
        k = 0
        while k < len(rest):
            n = min(self.L, len(rest) - k)
            out[:n] += rest[k:k + n]
            k += n
        return out

    def lfo(self, cycles, phase=0.0):
        """Loop-periodic LFO in [0, 1] with a whole number of cycles per loop."""
        t = np.arange(self.L) / self.L
        return 0.5 - 0.5 * np.cos(2 * np.pi * (cycles * t + phase))


def reverb_ir(rng, rt, lo_cut=200, hi_cut=4500, pre=0.012):
    n = int(rt * SR)
    t = np.arange(n) / SR
    ir = bandpass(rng.standard_normal(n), lo_cut, hi_cut, 0.35) * np.exp(-6.9 * t / rt)
    ir[: int(pre * SR)] = 0
    return ir / np.sqrt(np.sum(ir ** 2))


def circular_convolve(x, ir):
    h = np.zeros(len(x))
    h[: len(ir)] = ir
    return np.fft.irfft(np.fft.rfft(x) * np.fft.rfft(h), len(x))


def mixdown(track, mix, rt=2.2, hi_cut=4500):
    """mix: bus -> (gain, reverb send)."""
    dry = np.zeros(track.L)
    send = np.zeros(track.L)
    for bus, x in track.buses.items():
        gain, wet = mix.get(bus, (1.0, 0.2))
        y = track.fold(x) * gain
        dry += y
        send += y * wet
    ir = reverb_ir(np.random.default_rng(99), rt, hi_cut=hi_cut)
    out = dry + circular_convolve(send, ir) * 0.55
    out = bandpass(out, 38, 9500, 0.2)
    out -= out.mean()
    out *= TARGET_RMS / np.sqrt(np.mean(out ** 2))
    out = 0.92 * np.tanh(out / 0.92)          # soft ceiling for the rare peak
    out *= TARGET_RMS / np.sqrt(np.mean(out ** 2))
    return out


def write_wav(path, x):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    pcm = np.clip(x, -1, 1)
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes((pcm * 32767).astype("<i2").tobytes())


def arp(track, bus, chords, pattern, steps_per_beat, play, gain=1.0, octave=12, bars=None, accent=None):
    """Plays chord tones by index pattern; -1 is a rest. play(midi) -> signal."""
    steps = int(4 * steps_per_beat)
    for bar in (bars if bars is not None else range(track.bars)):
        tones = sorted(chords[bar % len(chords)])
        tones = tones + [t + 12 for t in tones]
        for s in range(steps):
            idx = pattern[(bar * steps + s) % len(pattern)]
            if idx < 0:
                continue
            g = gain * (accent[s % len(accent)] if accent else 1.0) * track.rng.uniform(0.85, 1.0)
            track.add(bus, track.at(bar, s / steps_per_beat), play(tones[idx % len(tones)] + octave), g)


def melody(track, bus, notes, play, gain=1.0):
    """notes: (bar, beat, beats, name)."""
    for bar, beat, beats, name in notes:
        track.add(bus, track.at(bar, beat), play(m(name), beats * track.spb), gain * track.rng.uniform(0.9, 1.0))


def drums(track, bus, pattern, hit, gain=1.0, bars=None, steps_per_beat=4, humanize=0.12):
    """pattern: string per bar of steps, 'x' accent, 'o' normal, '.' ghost, '-' rest."""
    steps = int(4 * steps_per_beat)
    level = {"x": 1.0, "o": 0.7, ".": 0.35}
    for bar in (bars if bars is not None else range(track.bars)):
        p = pattern[bar % len(pattern)] if isinstance(pattern, list) else pattern
        for s in range(steps):
            c = p[s % len(p)]
            if c in level:
                g = gain * level[c] * (1 - humanize * track.rng.random())
                track.add(bus, track.at(bar, s / steps_per_beat), hit(), g)


def pads(track, bus, chords, play, gain=1.0, overlap=0.35):
    for bar in range(track.bars):
        for note in chords[bar % len(chords)]:
            track.add(bus, track.at(bar), play(note, track.bar + overlap), gain / len(chords[bar % len(chords)]),
                      jitter=0)


def roots(chords):
    return [min(c) for c in chords]


# ---------------------------------------------------------------- tracks: Ice Waste

def ice_crystal():
    """Ice A — 'Crystal': celesta arpeggios, glass-bell melody, soft kick and ice ticks. E minor, 112 bpm."""
    tr = Track("ice_crystal", 112, 24, 301)
    k = tr.kit
    A = [chord("E3", "B3", "D4", "F#4", "G4"), chord("C3", "G3", "B3", "E4"), chord("G3", "B3", "D4", "E4"),
         chord("D3", "A3", "D4", "E4"), chord("E3", "B3", "D4", "F#4", "G4"), chord("C3", "G3", "B3", "E4"),
         chord("G3", "B3", "D4", "A4"), chord("F#3", "A3", "D4", "E4")]
    B = [chord("A2", "E3", "G3", "B3", "C4"), chord("E3", "B3", "D4", "F#4", "G4"), chord("C3", "G3", "B3", "E4"),
         chord("B2", "F#3", "A3", "D#4"), chord("A2", "E3", "G3", "B3", "C4"), chord("E3", "B3", "D4", "F#4", "G4"),
         chord("C3", "G3", "B3", "E4"), chord("B2", "F#3", "A3", "D#4")]
    chords = A + B + A
    pads(tr, "pad", chords, lambda n, d: k.pad(n, d, bright=1.7, attack=0.9), 1.0)
    arp(tr, "arp", chords, [0, 2, 4, 3, 1, 3, 4, 2], 2, lambda n: k.celesta(n), 0.55, octave=12,
        accent=[1, 0.6, 0.8, 0.6, 0.9, 0.6, 0.8, 0.6])
    for bar, r in enumerate(roots(chords)):
        tr.add("bass", tr.at(bar), k.bass(r - 12, tr.spb * 1.8, pluck=0.6), 1.0)
        tr.add("bass", tr.at(bar, 2.5), k.bass(r - 12, tr.spb * 1.3, pluck=0.6), 0.7)
    melody(tr, "lead", [(8, 0, 4, "E6"), (9, 0, 4, "B5"), (10, 0, 4, "G5"), (11, 0, 4, "F#5"),
                        (12, 0, 4, "C6"), (13, 0, 4, "B5"), (14, 0, 4, "E6"), (15, 0, 4, "D#6"),
                        (16, 0, 1.5, "B5"), (16, 1.5, .5, "A5"), (16, 2, 1, "G5"), (16, 3, 1, "E5"),
                        (17, 0, 1.5, "G5"), (17, 1.5, .5, "F#5"), (17, 2, 2, "E5"),
                        (18, 0, 1, "D5"), (18, 1, 1, "E5"), (18, 2, 1, "G5"), (18, 3, 1, "B5"),
                        (19, 0, 3, "A5"), (19, 3, 1, "F#5"),
                        (20, 0, 1.5, "B5"), (20, 1.5, .5, "D6"), (20, 2, 1, "B5"), (20, 3, 1, "A5"),
                        (21, 0, 2, "G5"), (21, 2, 2, "E5"),
                        (22, 0, 1, "D5"), (22, 1, 1, "G5"), (22, 2, 1, "A5"), (22, 3, 1, "B5"),
                        (23, 0, 4, "F#5")],
           lambda n, d: k.glass(n, d), 0.8)
    drums(tr, "kick", "x-------o-o-----", k.kick, 1.0)
    drums(tr, "tick", "----x-------x---", k.tick, 0.5)
    drums(tr, "shaker", ".-o-.-o-.-o-.-oo", k.shaker, 0.45)
    out = mixdown(tr, {"pad": (0.55, 0.35), "arp": (0.55, 0.45), "bass": (0.75, 0.05), "lead": (0.6, 0.6),
                       "kick": (0.9, 0.02), "tick": (0.35, 0.5), "shaker": (0.25, 0.15)}, rt=2.8, hi_cut=6000)
    return tr.name, out


def ice_blizzard():
    """Ice B — 'Blizzard': driving eighth-note bass, four-on-the-floor kick, wind swells, glass lead. E minor, 124 bpm."""
    tr = Track("ice_blizzard", 124, 24, 302)
    k = tr.kit
    A = [chord("E3", "G3", "B3", "D4"), chord("E3", "G3", "B3", "F#4"), chord("C3", "G3", "B3", "E4"),
         chord("D3", "A3", "D4", "F#4")] * 2
    B = [chord("A2", "E3", "A3", "C4"), chord("C3", "G3", "C4", "E4"), chord("E3", "G3", "B3", "E4"),
         chord("B2", "F#3", "B3", "D#4")] * 2
    C = [chord("E3", "G3", "B3", "D4"), chord("G3", "B3", "D4", "F#4"), chord("D3", "A3", "D4", "F#4"),
         chord("C3", "G3", "B3", "E4"), chord("A2", "E3", "A3", "C4"), chord("C3", "G3", "C4", "E4"),
         chord("B2", "F#3", "B3", "D#4"), chord("B2", "F#3", "A3", "D#4")]
    chords = A + B + C
    pads(tr, "pad", chords, lambda n, d: k.pad(n, d, bright=1.5, attack=0.3, release=0.9), 1.0)
    for bar, r in enumerate(roots(chords)):
        for s in range(8):
            note = r - 12 + (12 if s == 7 else 0)
            tr.add("bass", tr.at(bar, s / 2), k.bass(note, tr.spb * 0.38, pluck=1.4, sub=0.5),
                   1.0 if s % 2 == 0 else 0.75)
    motif = [(0, .5, "E5"), (.5, .5, "G5"), (1, 1, "B5"), (2, .5, "A5"), (2.5, .5, "G5"), (3, 1, "F#5"),
             (4, 2, "E5"), (6, .5, "D5"), (6.5, 1.5, "E5")]
    motif_b = [(0, .5, "A5"), (.5, .5, "C6"), (1, 1, "E6"), (2, .5, "D6"), (2.5, .5, "C6"), (3, 1, "B5"),
               (4, 2, "C6"), (6, .5, "B5"), (6.5, 1.5, "G5")]
    motif_b2 = [(0, 1, "G5"), (1, 1, "B5"), (2, 1, "E6"), (3, 1, "D6"), (4, 3, "D#6"), (7, 1, "F#5")]
    notes = []
    for start, mot in ((0, motif), (4, motif), (8, motif_b), (10, motif_b2), (12, motif_b), (14, motif_b2),
                       (16, motif), (20, motif_b), (22, motif_b2)):
        for beat, beats, name in mot:
            notes.append((start + int(beat // 4), beat % 4, beats, name))
    melody(tr, "lead", notes, lambda n, d: k.glass(n, d, 1.3), 0.75)
    drums(tr, "kick", "x---x---x---x---", lambda: k.kick(1.2), 1.0)
    drums(tr, "snare", "----x-------x---", k.snare, 0.55)
    drums(tr, "hat", "..o...o...o...o.", k.hat, 0.4)
    wind = bandpass(tr.rng.standard_normal(tr.L), 350, 2200, 0.4)
    wind /= np.max(np.abs(wind))
    tr.add("wind", 0, wind * (0.15 + 0.85 * tr.lfo(6) ** 2), 1.0, jitter=0)
    out = mixdown(tr, {"pad": (0.5, 0.3), "bass": (0.8, 0.03), "lead": (0.55, 0.5), "kick": (0.85, 0.0),
                       "snare": (0.5, 0.3), "hat": (0.22, 0.1), "wind": (0.25, 0.2)}, rt=2.2, hi_cut=5500)
    return tr.name, out


def ice_temple():
    """Ice C — 'Frozen Temple': choir 'oo', slow glass bells, half-time kick, ice cracks. D dorian, 92 bpm."""
    tr = Track("ice_temple", 92, 20, 303)
    k = tr.kit
    Dm9 = chord("D3", "A3", "C4", "E4", "F4")
    GD = chord("D3", "G3", "B3", "D4")
    F = chord("F3", "A3", "C4", "E4")
    Bb = chord("Bb2", "F3", "A3", "D4")
    C6 = chord("C3", "G3", "A3", "E4")
    A7 = chord("A2", "E3", "G3", "D4")
    Gm = chord("G2", "D3", "F3", "A3", "Bb3")
    chords = [Dm9, GD, Dm9, F, Bb, C6, Dm9, A7, Bb, F, Gm, Dm9, Bb, C6, A7, chord("A2", "E3", "G3", "C#4"),
              Dm9, GD, Dm9, A7]
    pads(tr, "choir", chords, lambda n, d: k.choir(n, d, "oo", attack=0.8, release=1.6), 1.1)
    for bar, r in enumerate(roots(chords)):
        tr.add("drone", tr.at(bar), k.drone(r - 12, tr.bar + 0.2), 0.6, jitter=0)
    arp(tr, "bells", chords, [0, 2, 3, 4, -1, 3, 2, -1], 1 / 1 * 2, lambda n: k.glass(n, 0, 0.8), 0.5,
        octave=12, accent=[1, .7, .8, .7, 1, .6, .8, .6])
    melody(tr, "lead", [(4, 0, 3, "D6"), (4, 3, 1, "C6"), (5, 0, 4, "E6"), (6, 0, 2, "F6"), (6, 2, 2, "E6"),
                        (7, 0, 4, "C#6"), (12, 0, 3, "F6"), (12, 3, 1, "E6"), (13, 0, 4, "G6"),
                        (14, 0, 2, "E6"), (14, 2, 2, "C#6"), (15, 0, 4, "E6"),
                        (16, 0, 2, "A5"), (16, 2, 2, "D6"), (17, 0, 4, "B5"), (18, 0, 4, "F6"),
                        (19, 0, 4, "E6")],
           lambda n, d: k.celesta(n, 0.6), 0.7)
    drums(tr, "kick", "x---------o-----", k.kick, 0.95)
    drums(tr, "crack", ["--------x-------", "----------------", "--------x-------", "------------o---"],
          k.crack, 0.5)
    drums(tr, "tick", "--.---.---.---.-", k.tick, 0.3)
    out = mixdown(tr, {"choir": (0.6, 0.5), "drone": (0.45, 0.2), "bells": (0.5, 0.6), "lead": (0.55, 0.7),
                       "kick": (0.9, 0.08), "crack": (0.35, 0.5), "tick": (0.3, 0.5)}, rt=3.6, hi_cut=5500)
    return tr.name, out


# ---------------------------------------------------------------- tracks: Poison Swamp

def swamp_march():
    """Swamp A — 'Bog March': low marimba ostinato, toms and wood knocks, 'oo' choir, poison bubbles. D minor, 100 bpm."""
    tr = Track("swamp_march", 100, 20, 201)
    k = tr.kit
    Dm, Bb, Gm, A = chord("D3", "A3", "D4", "F4"), chord("Bb2", "F3", "Bb3", "D4"), chord("G2", "D3", "G3", "Bb3"), \
        chord("A2", "E3", "A3", "C#4")
    F, C, Eb, A7 = chord("F2", "C3", "F3", "A3"), chord("C3", "G3", "C4", "E4"), chord("Eb3", "Bb3", "Eb4", "G4"), \
        chord("A2", "E3", "G3", "C#4")
    chords = [Dm, Bb, Gm, A] * 2 + [Dm, F, C, A, Gm, Dm, Eb, A7] + [Dm, Bb, Gm, A]
    pads(tr, "choir", chords, lambda n, d: k.choir(n, d, "oo", attack=0.6), 1.0)
    arp(tr, "marimba", chords, [0, 1, 2, 1, 3, 2, 1, 2], 2, k.marimba, 0.6, octave=0,
        accent=[1, .6, .8, .6, .9, .6, .8, .7])
    for bar, r in enumerate(roots(chords)):
        for beat, g in ((0, 1.0), (1.5, 0.6), (2, 0.85), (3.5, 0.6)):
            tr.add("bass", tr.at(bar, beat), k.bass(r - 12 if r > 45 else r, tr.spb * 0.45, pluck=1.0), g)
    melody(tr, "lead", [(8, 0, 1.5, "A5"), (8, 1.5, .5, "G5"), (8, 2, 2, "F5"), (9, 0, 2, "A5"), (9, 2, 2, "C6"),
                        (10, 0, 1.5, "E5"), (10, 1.5, .5, "G5"), (10, 2, 2, "C6"), (11, 0, 4, "C#6"),
                        (12, 0, 1.5, "D6"), (12, 1.5, .5, "Bb5"), (12, 2, 2, "G5"), (13, 0, 2, "F5"),
                        (13, 2, 2, "A5"), (14, 0, 1.5, "G5"), (14, 1.5, .5, "Bb5"), (14, 2, 2, "Eb6"),
                        (15, 0, 4, "C#6")],
           lambda n, d: k.musicbox(n), 0.7)
    drums(tr, "tom", "x-------o-o---o-", lambda: k.tom(110), 0.9)
    drums(tr, "tomhi", "------x-----x---", lambda: k.tom(175), 0.45)
    drums(tr, "knock", "----x-------x--.", k.knock, 0.55)
    for bar in range(tr.bars):
        for _ in range(2):
            tr.add("bubble", tr.at(bar, tr.rng.uniform(0, 4)), k.bubble(tr.rng.uniform(240, 520)),
                   tr.rng.uniform(0.15, 0.3))
    out = mixdown(tr, {"choir": (0.55, 0.45), "marimba": (0.7, 0.25), "bass": (0.75, 0.04), "lead": (0.5, 0.5),
                       "tom": (0.9, 0.12), "tomhi": (0.5, 0.2), "knock": (0.4, 0.3), "bubble": (0.35, 0.4)},
                  rt=2.4, hi_cut=3800)
    return tr.name, out


def swamp_fog():
    """Swamp B — 'Fog': detuned music box, dark pad, heartbeat kick, drone and bubbles. A minor, 84 bpm."""
    tr = Track("swamp_fog", 84, 16, 202)
    k = tr.kit
    Am, F, Dm, E, E7, C = chord("A2", "E3", "A3", "C4"), chord("F2", "C3", "F3", "A3"), chord("D3", "A3", "D4", "F4"), \
        chord("E2", "B2", "E3", "G#3"), chord("E2", "B2", "D3", "G#3"), chord("C3", "G3", "C4", "E4")
    chords = [Am, F, Dm, E, Am, F, Dm, E7, F, C, Dm, Am, F, Dm, E, E7]
    pads(tr, "pad", chords, lambda n, d: k.pad(n, d, bright=2.3, attack=1.0, release=2.0), 1.0)
    for bar, r in enumerate(roots(chords)):
        tr.add("drone", tr.at(bar), k.drone(r - 12 if r > 40 else r, tr.bar + 0.3), 0.8, jitter=0)
    wobble = lambda: tr.rng.uniform(-22, 22)
    arp(tr, "box", chords, [4, -1, 2, 3, -1, 2, 1, -1], 2, lambda n: k.musicbox(n, wobble()), 0.5, octave=12)
    melody(tr, "lead", [(8, 0, 2, "E5"), (8, 2, 1, "F5"), (8, 3, 1, "E5"), (9, 0, 4, "G5"),
                        (10, 0, 2, "F5"), (10, 2, 2, "A5"), (11, 0, 4, "E5"), (12, 0, 2, "C6"), (12, 2, 2, "A5"),
                        (13, 0, 4, "F5"), (14, 0, 2, "G#5"), (14, 2, 2, "B5"), (15, 0, 4, "E5")],
           lambda n, d: k.musicbox(n, wobble()), 0.75)
    drums(tr, "kick", "x--o----x--o----", lambda: k.kick(0.6), 0.9)
    drums(tr, "knock", "------------.-.-", k.knock, 0.35)
    for bar in range(tr.bars):
        for _ in range(3):
            tr.add("bubble", tr.at(bar, tr.rng.uniform(0, 4)), k.bubble(tr.rng.uniform(200, 460)),
                   tr.rng.uniform(0.15, 0.32))
    out = mixdown(tr, {"pad": (0.55, 0.4), "drone": (0.5, 0.15), "box": (0.6, 0.55), "lead": (0.6, 0.6),
                       "kick": (0.95, 0.05), "knock": (0.35, 0.4), "bubble": (0.4, 0.45)}, rt=3.2, hi_cut=3500)
    return tr.name, out


def swamp_necro():
    """Swamp C — 'Necro Drive': kalimba sixteenths, staccato bass, full beat, choir stabs. E phrygian, 118 bpm."""
    tr = Track("swamp_necro", 118, 24, 203)
    k = tr.kit
    Em, F, Dm, G, Am, E, C = chord("E3", "B3", "E4", "G4"), chord("F3", "C4", "F4", "A4"), \
        chord("D3", "A3", "D4", "F4"), chord("G3", "D4", "G4", "B4"), chord("A2", "E3", "A3", "C4"), \
        chord("E3", "B3", "E4", "G#4"), chord("C3", "G3", "C4", "E4")
    chords = [Em, F, Em, Dm, Em, F, G, F] + [Am, F, Dm, E] * 2 + [Em, F, Em, Dm, C, Dm, F, E]
    arp(tr, "kalimba", chords, [0, 2, 1, 2, 0, 2, 1, 3], 4, k.kalimba, 0.42, octave=0,
        accent=[1, .55, .7, .55, .9, .55, .7, .6])
    for bar, r in enumerate(roots(chords)):
        root = r - 12 if r > 45 else r
        for s in range(8):
            if s in (3,):
                continue
            tr.add("bass", tr.at(bar, s / 2), k.bass(root + (12 if s in (5,) else 0), tr.spb * 0.28, pluck=1.6),
                   1.0 if s % 2 == 0 else 0.7)
        if bar % 2 == 0:
            for note in chords[bar]:
                tr.add("choir", tr.at(bar), k.choir(note + 12, tr.spb * 1.2, "ah", attack=0.05, release=0.6),
                       0.35, jitter=0)
    drums(tr, "kick", "x-----x-x-------", lambda: k.kick(1.2), 1.0)
    drums(tr, "snare", "----x-------x--.", k.snare, 0.6)
    drums(tr, "hat", "o-.-o-.-o-.-o-.o", k.hat, 0.4)
    for bar in range(tr.bars):
        tr.add("bubble", tr.at(bar, tr.rng.uniform(0, 4)), k.bubble(tr.rng.uniform(260, 520)), 0.25)
    out = mixdown(tr, {"kalimba": (0.7, 0.3), "bass": (0.8, 0.03), "choir": (0.55, 0.5), "kick": (0.9, 0.0),
                       "snare": (0.55, 0.3), "hat": (0.22, 0.1), "bubble": (0.35, 0.4)}, rt=2.0, hi_cut=4200)
    return tr.name, out


# ---------------------------------------------------------------- second pass: calm background (author 16.12.2026)
# The forest gameplay loop is the reference: a steady pulse at ~120 bpm, pulsing eighth-note bass, a soft kick on
# every beat, one round lead note per beat or slower, nothing bright. The map flavour rides on top quietly.

def pulse_bass(tr, chords, gain=1.0, fifth_on=(), octave=-12):
    for bar, r in enumerate(roots(chords)):
        root = r + octave if r + octave >= 33 else r
        for s in range(8):
            note = root + (7 if s in fifth_on else 0)
            tr.add("bass", tr.at(bar, s / 2), tr.kit.soft_bass(note, tr.spb * 0.42),
                   gain * (1.0 if s % 2 == 0 else 0.62), jitter=0.002)


def calm_mix(tr, extra, rt=2.6, hi_cut=4200):
    mix = {"bass": (0.85, 0.02), "kick": (0.55, 0.0), "pad": (0.42, 0.45), "lead": (0.5, 0.45)}
    mix.update(extra)
    out = mixdown(tr, mix, rt=rt, hi_cut=hi_cut)
    out = bandpass(out, 38, 6500, 0.25)
    return out * (TARGET_RMS / np.sqrt(np.mean(out ** 2)))


def ice_snowdrift():
    """Ice D — 'Snowdrift' (from Blizzard, calmer): pulsing bass, soft kick, ocarina melody, celesta, light wind.
    E minor, 120 bpm."""
    tr = Track("ice_snowdrift", 120, 24, 311)
    k = tr.kit
    Em, C, G, D, DF = chord("E3", "B3", "D4", "G4"), chord("C3", "G3", "B3", "E4"), chord("G3", "B3", "D4", "E4"), \
        chord("D3", "A3", "D4", "F#4"), chord("F#3", "A3", "D4", "E4")
    Am, B, B7 = chord("A2", "E3", "G3", "C4"), chord("B2", "F#3", "B3", "D#4"), chord("B2", "F#3", "A3", "D#4")
    chords = [Em, C, G, D, Em, C, G, DF, Am, C, Em, B, Am, C, Em, B7, C, D, Em, Em, C, D, B, B]
    pads(tr, "pad", chords, lambda n, d: k.pad(n, d, bright=2.2, attack=1.0, release=1.8), 1.0)
    pulse_bass(tr, chords, fifth_on=(7,))
    drums(tr, "kick", "x---x---x---x---", k.soft_kick, 1.0, humanize=0.05)
    drums(tr, "tick", "----o-------o---", k.tick, 0.35)
    arp(tr, "arp", chords, [0, 2, 3, 2, 1, 2, 3, 2], 2, lambda n: k.celesta(n, 1.4), 0.3, octave=12,
        accent=[1, .6, .8, .6, .9, .6, .8, .6])
    melody(tr, "lead", [
        (0, 0, 1, "B4"), (0, 1, 1, "E5"), (0, 2, 2, "G5"), (1, 0, 1, "G5"), (1, 1, 1, "E5"), (1, 2, 2, "C5"),
        (2, 0, 1, "D5"), (2, 1, 1, "G5"), (2, 2, 2, "B5"), (3, 0, 1, "A5"), (3, 1, 1, "F#5"), (3, 2, 2, "D5"),
        (4, 0, 1, "B4"), (4, 1, 1, "E5"), (4, 2, 1, "G5"), (4, 3, 1, "B5"), (5, 0, 2, "C6"), (5, 2, 1, "B5"),
        (5, 3, 1, "G5"), (6, 0, 1, "B5"), (6, 1, 1, "A5"), (6, 2, 2, "G5"), (7, 0, 4, "F#5"),
        (16, 0, 1, "E5"), (16, 1, 1, "G5"), (16, 2, 2, "C6"), (17, 0, 1, "D6"), (17, 1, 1, "A5"), (17, 2, 2, "F#5"),
        (18, 0, 1, "G5"), (18, 1, 1, "B5"), (18, 2, 2, "E6"), (19, 0, 2, "D6"), (19, 2, 2, "B5"),
        (20, 0, 1, "C6"), (20, 1, 1, "B5"), (20, 2, 2, "G5"), (21, 0, 1, "A5"), (21, 1, 1, "F#5"), (21, 2, 2, "D5"),
        (22, 0, 2, "D#5"), (22, 2, 2, "F#5"), (23, 0, 4, "B4")], k.ocarina, 0.8)
    melody(tr, "bells", [(8, 0, 2, "E6"), (8, 2, 2, "C6"), (9, 0, 4, "G6"), (10, 0, 2, "B6"), (10, 2, 2, "G6"),
                         (11, 0, 2, "F#6"), (11, 2, 2, "D#6"), (12, 0, 2, "A6"), (12, 2, 2, "E6"), (13, 0, 2, "G6"),
                         (13, 2, 2, "C7"), (14, 0, 4, "B6"), (15, 0, 2, "A6"), (15, 2, 2, "F#6")],
           lambda n, d: k.glass(n - 12, d, 0.9), 0.55)
    wind = bandpass(tr.rng.standard_normal(tr.L), 300, 1400, 0.45)
    wind /= np.max(np.abs(wind))
    tr.add("wind", 0, wind * (0.1 + 0.9 * tr.lfo(3) ** 2), 1.0, jitter=0)
    out = calm_mix(tr, {"tick": (0.22, 0.5), "arp": (0.45, 0.45), "bells": (0.42, 0.6), "wind": (0.12, 0.25)})
    return tr.name, out


def ice_aurora():
    """Ice E — 'Aurora': B minor, vi-IV-I-V warmth, celesta eighths, pulsing bass, soft kick on 1 and 3. 116 bpm."""
    tr = Track("ice_aurora", 116, 24, 312)
    k = tr.kit
    Bm, G, D, A = chord("B2", "F#3", "B3", "D4"), chord("G2", "D3", "B3", "D4"), chord("D3", "A3", "D4", "F#4"), \
        chord("A2", "E3", "A3", "C#4")
    Em, FSm, FS = chord("E3", "B3", "D4", "G4"), chord("F#2", "C#3", "A3", "C#4"), chord("F#2", "C#3", "A#3", "C#4")
    chords = [Bm, G, D, A] * 2 + [Em, G, Bm, A] * 2 + [G, A, Bm, Bm, G, A, FSm, FS]
    pads(tr, "pad", chords, lambda n, d: k.pad(n, d, bright=2.0, attack=1.2, release=2.0), 1.0)
    pulse_bass(tr, chords)
    drums(tr, "kick", "x-------x-------", k.soft_kick, 1.0, humanize=0.05)
    drums(tr, "shaker", "--.---.---.---.-", k.shaker, 0.25)
    arp(tr, "arp", chords, [0, 1, 2, 3, 4, 3, 2, 1], 2, lambda n: k.celesta(n, 1.3), 0.32, octave=12)
    melody(tr, "lead", [
        (0, 0, 2, "F#5"), (0, 2, 2, "D5"), (1, 0, 2, "B4"), (1, 2, 2, "D5"), (2, 0, 3, "A5"), (2, 3, 1, "F#5"),
        (3, 0, 4, "E5"), (4, 0, 2, "F#5"), (4, 2, 2, "B5"), (5, 0, 2, "D6"), (5, 2, 2, "B5"), (6, 0, 3, "A5"),
        (6, 3, 1, "F#5"), (7, 0, 4, "E5"),
        (16, 0, 2, "B5"), (16, 2, 2, "D6"), (17, 0, 2, "C#6"), (17, 2, 2, "A5"), (18, 0, 3, "F#5"),
        (18, 3, 1, "D5"), (19, 0, 4, "B4"), (20, 0, 2, "D5"), (20, 2, 2, "G5"), (21, 0, 2, "E5"), (21, 2, 2, "A5"),
        (22, 0, 4, "F#5"), (23, 0, 4, "A#5")], k.ocarina, 0.75)
    melody(tr, "bells", [(8, 0, 4, "B5"), (9, 0, 4, "D6"), (10, 0, 4, "F#6"), (11, 0, 4, "E6"),
                         (12, 0, 4, "G6"), (13, 0, 4, "B5"), (14, 0, 4, "D6"), (15, 0, 4, "C#6")],
           lambda n, d: k.glass(n, d, 0.9), 0.45)
    out = calm_mix(tr, {"shaker": (0.15, 0.1), "arp": (0.45, 0.45), "bells": (0.4, 0.65)}, rt=3.0)
    return tr.name, out


def swamp_drift():
    """Swamp D — 'Bog Drift' (from Necro Drive, calmer): kalimba eighths, pulsing bass, soft kick, low ocarina,
    rare bubbles. E phrygian / A minor, 114 bpm."""
    tr = Track("swamp_drift", 114, 24, 211)
    k = tr.kit
    Em, F, Dm, G, Am, E, C = chord("E3", "B3", "E4", "G4"), chord("F3", "C4", "F4", "A4"), \
        chord("D3", "A3", "D4", "F4"), chord("G3", "D4", "G4", "B4"), chord("A2", "E3", "A3", "C4"), \
        chord("E3", "B3", "E4", "G#4"), chord("C3", "G3", "C4", "E4")
    chords = [Em, F, Em, Dm, Em, F, G, F] + [Am, F, Dm, E] * 2 + [Em, F, Em, Dm, C, Dm, F, E]
    pads(tr, "pad", chords, lambda n, d: k.choir(n, d, "oo", attack=1.0, release=1.8), 0.8)
    pulse_bass(tr, chords)
    drums(tr, "kick", "x---x---x---x---", k.soft_kick, 1.0, humanize=0.05)
    drums(tr, "knock", "----o-------o---", k.knock, 0.4)
    arp(tr, "kalimba", chords, [0, 2, 1, 2, 0, 3, 1, 2], 2, k.kalimba, 0.38, octave=0,
        accent=[1, .6, .75, .6, .9, .6, .75, .6])
    melody(tr, "lead", [
        (0, 0, 2, "B4"), (0, 2, 2, "G4"), (1, 0, 2, "A4"), (1, 2, 2, "C5"), (2, 0, 4, "B4"), (3, 0, 2, "A4"),
        (3, 2, 2, "F4"), (4, 0, 1, "E4"), (4, 1, 1, "G4"), (4, 2, 2, "B4"), (5, 0, 1, "C5"), (5, 1, 1, "B4"),
        (5, 2, 2, "A4"), (6, 0, 1, "B4"), (6, 1, 1, "D5"), (6, 2, 2, "G4"), (7, 0, 4, "A4"),
        (16, 0, 2, "E5"), (16, 2, 2, "B4"), (17, 0, 2, "C5"), (17, 2, 2, "A4"), (18, 0, 1, "G4"), (18, 1, 1, "A4"),
        (18, 2, 2, "B4"), (19, 0, 4, "F4"), (20, 0, 1, "E4"), (20, 1, 1, "G4"), (20, 2, 2, "C5"), (21, 0, 2, "D5"),
        (21, 2, 2, "A4"), (22, 0, 2, "C5"), (22, 2, 2, "A4"), (23, 0, 4, "G#4")], k.ocarina, 0.8)
    for bar in range(0, tr.bars, 2):
        tr.add("bubble", tr.at(bar, tr.rng.uniform(0, 8)), k.bubble(tr.rng.uniform(220, 420)), 0.18)
    out = calm_mix(tr, {"bass": (0.72, 0.02), "pad": (0.35, 0.5), "knock": (0.3, 0.3), "kalimba": (0.6, 0.3), "bubble": (0.3, 0.45)})
    return tr.name, out


def swamp_mire():
    """Swamp E — 'Quiet Mire': soft marimba eighths, choir pad, gentle music box, pulsing bass. A minor, 110 bpm."""
    tr = Track("swamp_mire", 110, 22, 212)
    k = tr.kit
    Am, F, C, G = chord("A2", "E3", "A3", "C4"), chord("F2", "C3", "A3", "C4"), chord("C3", "G3", "C4", "E4"), \
        chord("G2", "D3", "B3", "D4")
    Dm, E, E7 = chord("D3", "A3", "D4", "F4"), chord("E2", "B2", "G#3", "B3"), chord("E2", "B2", "D3", "G#3")
    chords = [Am, F, C, G] * 2 + [Dm, Am, E, E, F, C, Dm, E7] + [Am, F, C, G, F, E7]
    pads(tr, "pad", chords, lambda n, d: k.choir(n, d, "oo", attack=1.0, release=1.8), 0.9)
    pulse_bass(tr, chords)
    drums(tr, "kick", "x---x---x---x---", k.soft_kick, 1.0, humanize=0.05)
    drums(tr, "knock", "------o-------o-", k.knock, 0.3)
    arp(tr, "marimba", chords, [0, 1, 2, 1, 3, 2, 1, 2], 2, k.marimba, 0.42, octave=0)
    melody(tr, "lead", [
        (0, 0, 2, "E5"), (0, 2, 2, "C5"), (1, 0, 2, "A4"), (1, 2, 2, "C5"), (2, 0, 2, "G5"), (2, 2, 2, "E5"),
        (3, 0, 4, "D5"), (4, 0, 2, "E5"), (4, 2, 2, "A5"), (5, 0, 2, "C6"), (5, 2, 2, "A5"), (6, 0, 2, "G5"),
        (6, 2, 2, "E5"), (7, 0, 4, "D5"),
        (16, 0, 2, "A5"), (16, 2, 2, "E5"), (17, 0, 2, "F5"), (17, 2, 2, "C5"), (18, 0, 2, "E5"), (18, 2, 2, "G5"),
        (19, 0, 4, "B4"), (20, 0, 2, "C5"), (20, 2, 2, "A4"), (21, 0, 4, "G#4")],
           lambda n, d: k.musicbox(n, tr.rng.uniform(-6, 6)), 0.65)
    for bar in range(0, tr.bars, 2):
        tr.add("bubble", tr.at(bar, tr.rng.uniform(0, 8)), k.bubble(tr.rng.uniform(220, 420)), 0.18)
    out = calm_mix(tr, {"bass": (0.62, 0.02), "pad": (0.38, 0.5), "knock": (0.28, 0.3), "marimba": (0.62, 0.3), "lead": (0.45, 0.55),
                        "bubble": (0.3, 0.45)})
    return tr.name, out


TRACKS = {f.__name__: f for f in (swamp_march, swamp_fog, swamp_necro, ice_crystal, ice_blizzard, ice_temple,
                                  swamp_drift, swamp_mire, ice_snowdrift, ice_aurora)}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default="Screenshots/Sprint22/music")
    ap.add_argument("--only", default="")
    args = ap.parse_args()
    names = [n for n in args.only.split(",") if n] or list(TRACKS)
    for name in names:
        title, x = TRACKS[name]()
        path = os.path.join(args.out, f"music_{title}.wav")
        write_wav(path, x)
        print(f"{title}: {len(x) / SR:.1f} s, rms {np.sqrt(np.mean(x ** 2)):.3f}, peak {np.max(np.abs(x)):.3f} -> {path}")


if __name__ == "__main__":
    main()
