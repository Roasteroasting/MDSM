#!/usr/bin/env python3
"""Deterministic stdlib DSP synthesizer for MDSM custom sound effects (44.1 kHz mono PCM16 WAV)."""

from __future__ import annotations

import argparse
import math
import random
import struct
import wave
from pathlib import Path

SR = 44100
TAU = math.tau
ROOT = Path(__file__).resolve().parent.parent
SOUNDS_DIR = ROOT / "Content" / "Sounds"


# ---------------------------------------------------------------------------
# Basic utilities & RBJ biquad filters
# ---------------------------------------------------------------------------

def clamp(x: float, lo: float = -1.0, hi: float = 1.0) -> float:
    return lo if x < lo else hi if x > hi else x


def lerp(a: float, b: float, t: float) -> float:
    return a + (b - a) * t


def smoothstep(t: float) -> float:
    t = clamp(t, 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def make_rng(key: str, var: int) -> random.Random:
    seed = 0x811C9DC5
    for ch in key:
        seed = ((seed ^ ord(ch)) * 0x01000193) & 0xFFFFFFFF
    seed ^= ((var + 1) * 0x9E3779B9) & 0xFFFFFFFF
    return random.Random(seed)


class Biquad:
    def __init__(self, b0: float, b1: float, b2: float, a1: float, a2: float):
        self.b0 = b0
        self.b1 = b1
        self.b2 = b2
        self.a1 = a1
        self.a2 = a2
        self.x1 = self.x2 = self.y1 = self.y2 = 0.0

    def reset(self) -> None:
        self.x1 = self.x2 = self.y1 = self.y2 = 0.0

    def process(self, x: float) -> float:
        y = self.b0 * x + self.b1 * self.x1 + self.b2 * self.x2 - self.a1 * self.y1 - self.a2 * self.y2
        self.x2 = self.x1
        self.x1 = x
        self.y2 = self.y1
        self.y1 = y
        return y

    def process_buf(self, buf: list[float]) -> list[float]:
        out = [0.0] * len(buf)
        b0, b1, b2, a1, a2 = self.b0, self.b1, self.b2, self.a1, self.a2
        x1 = self.x1
        x2 = self.x2
        y1 = self.y1
        y2 = self.y2
        for i, x in enumerate(buf):
            y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2
            x2 = x1
            x1 = x
            y2 = y1
            y1 = y
            out[i] = y
        self.x1, self.x2, self.y1, self.y2 = x1, x2, y1, y2
        return out

    @staticmethod
    def _norm(b0, b1, b2, a0, a1, a2) -> "Biquad":
        inv = 1.0 / a0
        return Biquad(b0 * inv, b1 * inv, b2 * inv, a1 * inv, a2 * inv)

    @staticmethod
    def lowpass(fc: float, q: float = 0.707) -> "Biquad":
        fc = clamp(fc, 20.0, SR * 0.46)
        w = TAU * fc / SR
        c = math.cos(w)
        alpha = math.sin(w) / (2.0 * max(0.05, q))
        return Biquad._norm((1.0 - c) * 0.5, 1.0 - c, (1.0 - c) * 0.5, 1.0 + alpha, -2.0 * c, 1.0 - alpha)

    @staticmethod
    def highpass(fc: float, q: float = 0.707) -> "Biquad":
        fc = clamp(fc, 20.0, SR * 0.46)
        w = TAU * fc / SR
        c = math.cos(w)
        alpha = math.sin(w) / (2.0 * max(0.05, q))
        return Biquad._norm((1.0 + c) * 0.5, -(1.0 + c), (1.0 + c) * 0.5, 1.0 + alpha, -2.0 * c, 1.0 - alpha)

    @staticmethod
    def bandpass(fc: float, q: float = 1.2) -> "Biquad":
        fc = clamp(fc, 20.0, SR * 0.46)
        w = TAU * fc / SR
        c = math.cos(w)
        alpha = math.sin(w) / (2.0 * max(0.05, q))
        return Biquad._norm(alpha, 0.0, -alpha, 1.0 + alpha, -2.0 * c, 1.0 - alpha)

    @staticmethod
    def peaking(fc: float, q: float, gain_db: float) -> "Biquad":
        fc = clamp(fc, 20.0, SR * 0.46)
        a = 10.0 ** (gain_db / 40.0)
        w = TAU * fc / SR
        c = math.cos(w)
        alpha = math.sin(w) / (2.0 * max(0.05, q))
        return Biquad._norm(1.0 + alpha * a, -2.0 * c, 1.0 - alpha * a, 1.0 + alpha / a, -2.0 * c, 1.0 - alpha / a)


class FormantBank:
    """Parallel resonant bandpass formant bank (vocal tract approximation)."""

    def __init__(self, formants: list[tuple[float, float, float]]):
        # Each tuple: (freq_hz, q, gain)
        self.filters = [(Biquad.bandpass(f, q), g) for f, q, g in formants]

    def process(self, x: float) -> float:
        s = 0.0
        for flt, g in self.filters:
            s += flt.process(x) * g
        return s


def white_noise(rng: random.Random, n: int) -> list[float]:
    return [rng.uniform(-1.0, 1.0) for _ in range(n)]


def pink_noise(rng: random.Random, n: int) -> list[float]:
    # Paul Kellet 3-pole approximation
    b0 = b1 = b2 = 0.0
    out = [0.0] * n
    for i in range(n):
        w = rng.uniform(-1.0, 1.0)
        b0 = 0.99765 * b0 + w * 0.0990460
        b1 = 0.96300 * b1 + w * 0.2965164
        b2 = 0.57000 * b2 + w * 1.0526913
        out[i] = (b0 + b1 + b2 + w * 0.1848) * 0.22
    return out


def env_ad(t: float, attack: float, decay: float, p: float = 1.6) -> float:
    if t < 0.0:
        return 0.0
    if t < attack:
        return t / max(1e-6, attack)
    d = t - attack
    if d >= decay:
        return 0.0
    return (1.0 - d / max(1e-6, decay)) ** p


def env_bell(u: float, attack_frac: float = 0.12, release_frac: float = 0.35) -> float:
    if u <= 0.0 or u >= 1.0:
        return 0.0
    if u < attack_frac:
        return smoothstep(u / max(1e-6, attack_frac))
    if u > 1.0 - release_frac:
        return smoothstep((1.0 - u) / max(1e-6, release_frac))
    return 1.0


def glottal_pulse(phase: float, open_quotient: float = 0.42) -> float:
    """Smooth Rosenberg glottal pulse (band-limited compared to a raw sawtooth)."""
    p = phase % 1.0
    if p < open_quotient:
        u = p / open_quotient
        return 0.5 * (1.0 - math.cos(math.pi * u)) - 0.15
    if p < open_quotient + 0.16:
        u = (p - open_quotient) / 0.16
        return math.cos(math.pi * 0.5 * u) - 0.15
    return -0.15


def add_bubble(buf: list[float], start_s: float, f0: float, dur_s: float, rise: float, amp: float) -> None:
    """Minnaert acoustic bubble: rising-pitch exponentially damped sine."""
    start = int(start_s * SR)
    length = int(dur_s * SR)
    end = min(len(buf), start + length)
    if start >= len(buf) or end <= start:
        return
    phase = 0.0
    for i in range(start, end):
        t = (i - start) / SR
        u = t / max(1e-6, dur_s)
        f = f0 * (1.0 + rise * u)
        phase += TAU * f / SR
        env = min(1.0, t / 0.002) * math.exp(-t * (6.2 / max(0.015, dur_s)))
        buf[i] += math.sin(phase) * env * amp


def add_grain_burst(
    buf: list[float], rng: random.Random, start_s: float, dur_s: float,
    fc: float, q: float, amp: float, hp_fc: float = 120.0
) -> None:
    start = int(start_s * SR)
    length = int(dur_s * SR)
    end = min(len(buf), start + length)
    if start >= len(buf) or end <= start:
        return
    bp = Biquad.bandpass(fc, q)
    hp = Biquad.highpass(hp_fc, 0.7)
    for i in range(start, end):
        t = (i - start) / SR
        u = t / max(1e-6, dur_s)
        env = min(1.0, t / 0.0018) * ((1.0 - u) ** 2.2)
        s = hp.process(bp.process(rng.uniform(-1.0, 1.0)))
        buf[i] += s * env * amp


def karplus_strong(rng: random.Random, n: int, freq: float, damping: float = 0.996, brightness: float = 0.5) -> list[float]:
    period = max(2, int(round(SR / max(30.0, freq))))
    ring = [rng.uniform(-1.0, 1.0) for _ in range(period)]
    # Soften initial pluck slightly for taut bowstring rather than metal guitar
    lp = Biquad.lowpass(freq * 6.5, 0.7)
    ring = lp.process_buf(ring)
    out = [0.0] * n
    idx = 0
    for i in range(n):
        nxt = (idx + 1) % period
        val = damping * (brightness * ring[idx] + (1.0 - brightness) * ring[nxt])
        ring[idx] = val
        out[i] = val
        idx = nxt
    return out


def mix_at(dst: list[float], src: list[float], start_s: float, gain: float = 1.0) -> None:
    start = int(start_s * SR)
    end = min(len(dst), start + len(src))
    for i in range(max(0, start), end):
        dst[i] += src[i - start] * gain


def finalize_and_write(rel_out: str, samples: list[float], peak_db: float = -3.5, drive: float = 1.15,
                       fade_in_ms: float = 2.0, fade_out_ms: float = 6.0) -> tuple[str, float, float]:
    n = len(samples)
    if n < 2:
        raise RuntimeError(f"Buffer too short for {rel_out}")
    mean = sum(samples) / n
    out = [math.tanh((x - mean) * drive) for x in samples]
    # Remove any slight DC offset introduced by asymmetric saturation
    mean2 = sum(out) / n
    out = [x - mean2 for x in out]

    fin = min(int(round(SR * fade_in_ms / 1000.0)), n // 2)
    fout = min(int(round(SR * fade_out_ms / 1000.0)), n // 2)
    for i in range(fin):
        out[i] *= smoothstep(i / max(1, fin))
    for i in range(fout):
        out[n - 1 - i] *= smoothstep(i / max(1, fout))
    out[0] = 0.0
    out[-1] = 0.0

    peak = max(abs(x) for x in out)
    if peak < 1e-6:
        raise RuntimeError(f"Effectively silent buffer for {rel_out}")
    target = 10.0 ** (peak_db / 20.0)
    scale = target / peak
    pcm = [max(-32767, min(32767, int(round(x * scale * 32767.0)))) for x in out]

    dst = SOUNDS_DIR / rel_out
    dst.parent.mkdir(parents=True, exist_ok=True)
    with wave.open(str(dst), "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(struct.pack(f"<{len(pcm)}h", *pcm))
    actual_peak_db = 20.0 * math.log10(max(abs(s) for s in pcm) / 32767.0)
    return rel_out, n / SR, actual_peak_db


# ---------------------------------------------------------------------------
# Core non-mob sounds (17 groups)
# ---------------------------------------------------------------------------

def synth_explode(rng: random.Random, var: int) -> tuple[list[float], dict]:
    dur = 1.05 + var * 0.12
    n = int(dur * SR)
    buf = [0.0] * n
    p_noise = pink_noise(rng, n)
    w_noise = white_noise(rng, n)
    rumble_lp = Biquad.lowpass(140.0 + var * 18.0, 0.9)
    mid_lp = Biquad.lowpass(520.0, 0.7)
    crack_bp = Biquad.bandpass(1850.0 + var * 160.0, 0.85)
    phase = 0.0
    for i in range(n):
        t = i / SR
        # Shockwave sub-bass boom drop
        sub_f = 30.0 + 98.0 * math.exp(-t * 14.0)
        phase += TAU * sub_f / SR
        sub = math.sin(phase) * math.exp(-t * 4.4) * min(1.0, t / 0.002)
        # Sharp initial detonation crack
        crack = crack_bp.process(w_noise[i]) * math.exp(-t * 36.0) * 1.4
        # Rolling low-mid blast roar
        roar_env = min(1.0, t / 0.005) * math.exp(-t * 2.8)
        roar = (rumble_lp.process(p_noise[i]) * 2.2 + mid_lp.process(p_noise[i]) * 0.75) * roar_env
        buf[i] = sub * 0.95 + crack * 0.85 + roar * 1.1
    # Scattered debris pops / gravel tail
    for k in range(10 + var * 2):
        st = 0.09 + rng.uniform(0.0, 0.62)
        fade = math.exp(-st * 2.6)
        add_grain_burst(buf, rng, st, rng.uniform(0.015, 0.055),
                        rng.uniform(450.0, 2200.0), rng.uniform(1.0, 2.6), fade * rng.uniform(0.18, 0.42))
    return buf, {"peak_db": -2.4, "drive": 1.45, "fade_in_ms": 0.8, "fade_out_ms": 40.0}


def synth_drink(rng: random.Random, var: int) -> tuple[list[float], dict]:
    dur = 0.56 + var * 0.04
    n = int(dur * SR)
    buf = [0.0] * n
    p = pink_noise(rng, n)
    # Three crisp liquid gulps: wet slosh + tight pharyngeal swallow (minimal sine tone)
    gulps = [0.025, 0.205 + var * 0.015, 0.385 + var * 0.02]
    for idx, st in enumerate(gulps):
        gdur = 0.130 + rng.uniform(-0.008, 0.012)
        start = int(st * SR)
        end = min(n, int((st + gdur) * SR))
        bp_throat = Biquad.bandpass(420.0 + idx * 40.0 + var * 25.0, 2.2)
        bp_wet = Biquad.bandpass(1050.0 + idx * 80.0, 1.35)
        phase = 0.0
        for i in range(start, end):
            t = (i - start) / SR
            u = t / gdur
            if i % 64 == 0:
                bp_throat = Biquad.bandpass(320.0 + 340.0 * u + idx * 30.0, 2.4)
            f = (170.0 + idx * 14.0) * (1.0 + 0.65 * (u ** 1.1))
            phase += TAU * f / SR
            env = smoothstep(u / 0.15) * ((1.0 - u) ** 1.45)
            body = math.sin(phase) * 0.08 * env
            throat = bp_throat.process(p[i]) * 1.45 * env
            wet = bp_wet.process(p[i]) * 0.85 * env
            buf[i] += body + throat + wet
        # Soft wet swallow bubbles right as the gulp closes
        add_bubble(buf, st + 0.055, 310.0 + idx * 40.0, 0.042, 0.85, 0.28)
        add_bubble(buf, st + 0.085, 490.0 + idx * 50.0, 0.032, 0.70, 0.16)
    return buf, {"peak_db": -4.0, "drive": 1.10, "fade_in_ms": 2.0, "fade_out_ms": 14.0}


def synth_eat(rng: random.Random, var: int) -> tuple[list[float], dict]:
    dur = 0.52 + var * 0.05
    n = int(dur * SR)
    buf = [0.0] * n
    bites = [0.015, 0.14 + var * 0.012, 0.28 + var * 0.018, 0.40 + var * 0.02]
    for b_idx, st in enumerate(bites):
        amp = 0.95 - b_idx * 0.14
        # Crisp multi-fracture crunch cluster
        for c in range(rng.randint(3, 5)):
            off = c * rng.uniform(0.010, 0.019)
            add_grain_burst(buf, rng, st + off, rng.uniform(0.016, 0.034),
                            rng.uniform(1400.0, 4600.0), rng.uniform(0.85, 1.7),
                            amp * rng.uniform(0.45, 0.90), hp_fc=500.0)
        # Subtle lower mouth/jaw crunch body
        add_grain_burst(buf, rng, st + 0.005, 0.055, rng.uniform(320.0, 560.0), 1.3, amp * 0.55, hp_fc=140.0)
    return buf, {"peak_db": -3.8, "drive": 1.25, "fade_in_ms": 1.0}


def synth_feed(rng: random.Random, var: int) -> tuple[list[float], dict]:
    dur = 0.40 + var * 0.04
    n = int(dur * SR)
    buf = [0.0] * n
    # Soft gentle animal nibbles / hay rustle
    nibbles = [0.015, 0.13 + var * 0.01, 0.25 + var * 0.02]
    for idx, st in enumerate(nibbles):
        amp = 0.85 - idx * 0.12
        for c in range(3):
            add_grain_burst(buf, rng, st + c * rng.uniform(0.012, 0.020),
                            rng.uniform(0.014, 0.028), rng.uniform(1100.0, 3200.0), 1.1,
                            amp * rng.uniform(0.35, 0.65), hp_fc=380.0)
        add_grain_burst(buf, rng, st, 0.045, rng.uniform(360.0, 540.0), 1.6, amp * 0.42, hp_fc=160.0)
    # Soft breathy muzzle sniff at the end
    add_grain_burst(buf, rng, 0.30, 0.08, 950.0, 1.1, 0.24, hp_fc=320.0)
    return buf, {"peak_db": -5.0, "drive": 1.05}


def synth_milk(rng: random.Random, var: int) -> tuple[list[float], dict]:
    dur = 0.56 + var * 0.04
    n = int(dur * SR)
    buf = [0.0] * n
    p = pink_noise(rng, n)
    # Two soft warm rhythmic milk squirts into a wooden/tin pail (NO harsh white-noise spray)
    squirts = [(0.02, 0.21), (0.28 + var * 0.015, 0.22)]
    for s_idx, (st, sdur) in enumerate(squirts):
        start = int(st * SR)
        end = min(n, int((st + sdur) * SR))
        bp_stream = Biquad.bandpass(1150.0 + s_idx * 180.0 + var * 80.0, 1.5)
        lp_warm = Biquad.lowpass(1850.0, 0.75)
        bp_pail = Biquad.bandpass(360.0 + s_idx * 70.0, 2.2)
        for i in range(start, end):
            t = (i - start) / SR
            u = t / sdur
            env = smoothstep(u / 0.16) * ((1.0 - u) ** 1.1)
            w = p[i]
            stream = lp_warm.process(bp_stream.process(w)) * 1.15
            pail = bp_pail.process(w) * 0.85
            buf[i] += (stream + pail) * env
        # Warm soft milky foam bubbles
        for k in range(7):
            bst = st + 0.02 + k * rng.uniform(0.022, 0.032)
            add_bubble(buf, bst, 280.0 + s_idx * 100.0 + k * 62.0, rng.uniform(0.030, 0.052), 0.95, 0.30)
    return buf, {"peak_db": -4.2, "drive": 1.05, "fade_out_ms": 18.0}


def synth_water_pour(rng: random.Random, var: int) -> tuple[list[float], dict]:
    dur = 0.68 + var * 0.04
    n = int(dur * SR)
    buf = [0.0] * n
    p = pink_noise(rng, n)
    bp_stream = Biquad.bandpass(640.0 + var * 60.0, 1.1)
    lp = Biquad.lowpass(1350.0, 0.75)
    for i in range(n):
        t = i / SR
        u = t / dur
        env = env_bell(u, 0.12, 0.28) * (0.80 + 0.20 * math.sin(t * 19.0 + var))
        buf[i] = lp.process(bp_stream.process(p[i])) * env * 0.62
    # Prominent natural Minnaert bubble stream so it clearly reads as pouring water
    for k in range(38):
        bst = rng.uniform(0.02, dur - 0.09)
        f0 = rng.uniform(220.0, 1020.0)
        bdur = rng.uniform(0.026, 0.068)
        add_bubble(buf, bst, f0, bdur, rng.uniform(0.65, 1.35), rng.uniform(0.22, 0.48))
    return buf, {"peak_db": -3.8, "drive": 1.08, "fade_out_ms": 22.0}


def synth_water_scoop(rng: random.Random, var: int) -> tuple[list[float], dict]:
    dur = 0.50 + var * 0.04
    n = int(dur * SR)
    buf = [0.0] * n
    p = pink_noise(rng, n)
    bp = Biquad.bandpass(420.0, 1.6)
    lp = Biquad.lowpass(1150.0, 0.75)
    for i in range(n):
        t = i / SR
        u = t / dur
        if i % 64 == 0:
            fc = 260.0 + 480.0 * math.sin(math.pi * min(1.0, u * 1.1))
            bp = Biquad.bandpass(fc, 1.65)
        env = env_bell(u, 0.10, 0.38)
        buf[i] = lp.process(bp.process(p[i])) * env * 0.70
    # Rich submerged glug-bubble cluster filling bucket
    for k in range(20):
        bst = 0.03 + k * rng.uniform(0.017, 0.024)
        f0 = 200.0 + k * 42.0 + rng.uniform(-35.0, 35.0)
        add_bubble(buf, bst, f0, rng.uniform(0.034, 0.064), rng.uniform(0.75, 1.35), rng.uniform(0.28, 0.52))
    return buf, {"peak_db": -3.8, "drive": 1.08, "fade_out_ms": 18.0}


def synth_water_flow(rng: random.Random, var: int) -> tuple[list[float], dict]:
    dur = 1.05
    n = int(dur * SR)
    buf = [0.0] * n
    p = pink_noise(rng, n)
    lp = Biquad.lowpass(540.0 + var * 45.0, 0.85)
    hp = Biquad.highpass(150.0, 0.7)
    for i in range(n):
        t = i / SR
        u = t / dur
        env = env_bell(u, 0.16, 0.18) * (0.82 + 0.18 * math.sin(TAU * 2.5 * t + var * 1.3))
        buf[i] = hp.process(lp.process(p[i])) * env * 0.42
    # Clear soft babbling creek bubbles
    for k in range(28):
        bst = rng.uniform(0.04, dur - 0.12)
        add_bubble(buf, bst, rng.uniform(280.0, 980.0), rng.uniform(0.032, 0.072),
                   rng.uniform(0.55, 1.15), rng.uniform(0.22, 0.44))
    return buf, {"peak_db": -7.2, "drive": 1.05, "fade_in_ms": 25.0, "fade_out_ms": 30.0}


def synth_lava_pour(rng: random.Random, var: int) -> tuple[list[float], dict]:
    dur = 0.76 + var * 0.05
    n = int(dur * SR)
    buf = [0.0] * n
    p = pink_noise(rng, n)
    lp = Biquad.lowpass(195.0 + var * 20.0, 1.1)
    for i in range(n):
        t = i / SR
        u = t / dur
        env = env_bell(u, 0.12, 0.28)
        buf[i] = lp.process(p[i]) * 1.25 * env
    # Prominent slow heavy molten gloops
    for k in range(8):
        bst = 0.03 + k * rng.uniform(0.075, 0.095)
        add_bubble(buf, bst, rng.uniform(72.0, 175.0), rng.uniform(0.095, 0.16),
                   rng.uniform(0.85, 1.45), rng.uniform(0.68, 1.05))
    return buf, {"peak_db": -3.5, "drive": 1.30, "fade_out_ms": 22.0}


def synth_lava_scoop(rng: random.Random, var: int) -> tuple[list[float], dict]:
    dur = 0.60 + var * 0.04
    n = int(dur * SR)
    buf = [0.0] * n
    p = pink_noise(rng, n)
    lp = Biquad.lowpass(180.0, 1.2)
    for i in range(n):
        t = i / SR
        u = t / dur
        env = env_bell(u, 0.10, 0.35)
        buf[i] = lp.process(p[i]) * 1.2 * env
    add_bubble(buf, 0.05, 76.0 + var * 10.0, 0.13, 1.15, 0.95)
    add_bubble(buf, 0.22, 108.0 + var * 12.0, 0.15, 1.40, 1.05)
    add_bubble(buf, 0.39, 148.0, 0.10, 0.95, 0.65)
    return buf, {"peak_db": -3.6, "drive": 1.30, "fade_out_ms": 20.0}


def synth_punch_swing(rng: random.Random, var: int) -> tuple[list[float], dict]:
    dur = 0.19 + var * 0.02
    n = int(dur * SR)
    buf = [0.0] * n
    p = pink_noise(rng, n)
    bp = Biquad.bandpass(360.0 + var * 40.0, 0.9)
    for i in range(n):
        t = i / SR
        u = t / dur
        if i % 64 == 0:
            fc = 240.0 + 460.0 * math.sin(math.pi * u) + var * 30.0
            bp = Biquad.bandpass(fc, 1.0)
        env = math.sin(math.pi * u) ** 1.35
        buf[i] = bp.process(p[i]) * env * 1.4
    return buf, {"peak_db": -6.0, "drive": 1.05, "fade_in_ms": 4.0, "fade_out_ms": 12.0}


def synth_bow_draw(rng: random.Random, var: int) -> tuple[list[float], dict]:
    dur = 0.48 + var * 0.04
    n = int(dur * SR)
    buf = [0.0] * n
    p = pink_noise(rng, n)
    # Deep smooth taut bowstring pull + gentle wooden limb flex groan (NO buzzy rattle)
    string_bp = Biquad.bandpass(520.0 + var * 40.0, 1.2)
    wood_bp = Biquad.bandpass(215.0 + var * 20.0, 3.2)
    for i in range(n):
        t = i / SR
        u = t / dur
        env = smoothstep(u / 0.18) * smoothstep((1.0 - u) / 0.28)
        if i % 64 == 0:
            string_bp = Biquad.bandpass(420.0 + 420.0 * u + var * 30.0, 1.35)
        drag = string_bp.process(p[i]) * 0.85 * env
        # Two soft wooden flex creaks mid-draw
        creak_env = math.exp(-((u - 0.38) / 0.11) ** 2) + 0.7 * math.exp(-((u - 0.72) / 0.10) ** 2)
        wood_tone = math.sin(TAU * (165.0 + 95.0 * u) * t) * 0.18 * creak_env
        wood = wood_bp.process(p[i]) * 1.15 * creak_env
        buf[i] = drag + wood + wood_tone
    return buf, {"peak_db": -5.5, "drive": 1.08, "fade_in_ms": 6.0, "fade_out_ms": 20.0}


def synth_bow_shoot(rng: random.Random, var: int) -> tuple[list[float], dict]:
    dur = 0.34 + var * 0.03
    n = int(dur * SR)
    buf = [0.0] * n
    # Karplus-Strong taut bowstring twang
    f_str = 112.0 + var * 14.0
    twang = karplus_strong(rng, n, f_str, damping=0.986, brightness=0.62)
    body = Biquad.peaking(220.0, 2.5, 6.0).process_buf(twang)
    lp = Biquad.lowpass(1800.0, 0.75)
    body = lp.process_buf(body)
    # Feathered arrow zip / air release
    bp_whoosh = Biquad.bandpass(1900.0 + var * 200.0, 0.9)
    for i in range(n):
        t = i / SR
        u = t / dur
        if i % 64 == 0:
            bp_whoosh = Biquad.bandpass(2600.0 - 1700.0 * u, 1.05)
        w_env = min(1.0, t / 0.004) * math.exp(-t * 16.0)
        s_env = min(1.0, t / 0.002) * math.exp(-t * 9.5)
        # Subtle wood grip release snap
        snap = math.sin(TAU * 380.0 * t) * math.exp(-t * 55.0) * 0.25
        buf[i] = body[i] * s_env * 1.1 + bp_whoosh.process(rng.uniform(-1.0, 1.0)) * w_env * 0.95 + snap
    return buf, {"peak_db": -3.2, "drive": 1.25, "fade_in_ms": 0.6}


def synth_glass_door_open(rng: random.Random, var: int) -> tuple[list[float], dict]:
    dur = 0.28 + var * 0.03
    n = int(dur * SR)
    buf = [0.0] * n
    # Short architectural glass latch tick (fast decay, inharmonic, NOT a ringing bell)
    freqs = (2310.0 + var * 130.0, 3490.0 + var * 150.0, 4930.0)
    amps = (0.28, 0.18, 0.11)
    for i in range(int(0.08 * SR)):
        t = i / SR
        s = sum(math.sin(TAU * f * t) * a * math.exp(-t * 72.0) for f, a in zip(freqs, amps))
        buf[i] += s * min(1.0, t / 0.001)
    add_grain_burst(buf, rng, 0.0, 0.018, 3600.0, 2.2, 0.65, hp_fc=1200.0)
    # Soft smooth glass pane slide glide
    p = pink_noise(rng, n)
    bp = Biquad.bandpass(1350.0, 1.6)
    for i in range(int(0.025 * SR), n):
        t = (i - int(0.025 * SR)) / SR
        u = t / max(1e-6, dur - 0.025)
        buf[i] += bp.process(p[i]) * (math.sin(math.pi * u) ** 1.2) * 0.55
    return buf, {"peak_db": -5.0, "drive": 1.08, "fade_in_ms": 0.8}


def synth_glass_door_close(rng: random.Random, var: int) -> tuple[list[float], dict]:
    dur = 0.21 + var * 0.02
    n = int(dur * SR)
    buf = [0.0] * n
    # Crisp short tempered-glass tap + light frame seal thud (no lingering ring)
    freqs = (1940.0 + var * 110.0, 3070.0 + var * 140.0, 4610.0)
    amps = (0.32, 0.20, 0.12)
    for i in range(n):
        t = i / SR
        tap = sum(math.sin(TAU * f * t) * a * math.exp(-t * 68.0) for f, a in zip(freqs, amps))
        thud = math.sin(TAU * (170.0 + var * 15.0) * t) * math.exp(-t * 48.0) * 0.72
        buf[i] = (tap + thud) * min(1.0, t / 0.001)
    add_grain_burst(buf, rng, 0.0, 0.020, 3100.0, 2.3, 0.70, hp_fc=900.0)
    add_grain_burst(buf, rng, 0.012, 0.016, 1650.0, 1.8, 0.40, hp_fc=500.0)
    return buf, {"peak_db": -4.6, "drive": 1.1, "fade_in_ms": 0.6}


def synth_switch_click(rng: random.Random, var: int) -> tuple[list[float], dict]:
    dur = 0.085
    n = int(dur * SR)
    buf = [0.0] * n
    # Crisp dual mechanical rocker click (detent + snap contact)
    add_grain_burst(buf, rng, 0.002, 0.014, 2400.0 + var * 220.0, 2.2, 0.65, hp_fc=700.0)
    add_grain_burst(buf, rng, 0.016, 0.020, 3700.0 + var * 280.0, 2.5, 0.95, hp_fc=1100.0)
    for i in range(int(0.04 * SR)):
        t = i / SR
        pop = math.sin(TAU * (520.0 + var * 55.0) * t) * math.exp(-t * 140.0) * 0.42
        t2 = t - 0.014
        pop2 = math.sin(TAU * (820.0 + var * 65.0) * t2) * math.exp(-t2 * 160.0) * 0.55 if t2 >= 0 else 0.0
        buf[i] += pop + pop2
    return buf, {"peak_db": -5.0, "drive": 1.1, "fade_in_ms": 0.5, "fade_out_ms": 4.0}


def synth_power_on(rng: random.Random, var: int) -> tuple[list[float], dict]:
    dur = 0.62 + var * 0.04
    n = int(dur * SR)
    buf = [0.0] * n
    # Heavy contactor clunk at t=0
    add_grain_burst(buf, rng, 0.0, 0.04, 1300.0 + var * 90.0, 1.8, 0.85, hp_fc=240.0)
    phase = 0.0
    lp = Biquad.lowpass(520.0, 0.9)
    for i in range(n):
        t = i / SR
        u = t / dur
        clunk = math.sin(TAU * 135.0 * t) * math.exp(-t * 36.0) * 0.65
        # Subtle spool-up hum rising to steady 60 Hz mains tone
        f = 38.0 + (22.0 + var * 3.0) * smoothstep(min(1.0, u * 1.4))
        phase += TAU * f / SR
        h_env = smoothstep(u / 0.16) * smoothstep((1.0 - u) / 0.35)
        hum = (math.sin(phase) * 0.55 + math.sin(phase * 2.0) * 0.28 + math.sin(phase * 3.0) * 0.14) * h_env * 0.55
        air = lp.process(rng.uniform(-1.0, 1.0)) * h_env * 0.18
        buf[i] += clunk + hum + air
    return buf, {"peak_db": -4.2, "drive": 1.15}


# ---------------------------------------------------------------------------
# Bird species synthesizers (9 species x idle/hurt/death)
# ---------------------------------------------------------------------------

def _add_fm_note(buf: list[float], start_s: float, dur_s: float, f0: float, f1: float,
                 amp: float = 0.7, vib_hz: float = 0.0, vib_depth: float = 0.0,
                 mod_ratio: float = 2.0, mod_idx: float = 0.25, bend: float = 1.0) -> None:
    start = int(start_s * SR)
    end = min(len(buf), int((start_s + dur_s) * SR))
    if start >= len(buf) or end <= start:
        return
    phase = 0.0
    mphase = 0.0
    for i in range(start, end):
        t = (i - start) / SR
        u = t / max(1e-6, dur_s)
        f = lerp(f0, f1, u ** bend)
        if vib_hz > 0.0:
            f *= 1.0 + vib_depth * math.sin(TAU * vib_hz * t)
        phase += TAU * f / SR
        mphase += TAU * f * mod_ratio / SR
        env = smoothstep(u / 0.10) * smoothstep((1.0 - u) / 0.22)
        s = math.sin(phase + math.sin(mphase) * mod_idx * (1.0 - 0.5 * u)) + 0.14 * math.sin(phase * 2.0)
        buf[i] += s * env * amp


def synth_robin(rng: random.Random, action: str, var: int) -> tuple[list[float], dict]:
    if action == "idle":
        dur = 0.78 + var * 0.08
        buf = [0.0] * int(dur * SR)
        notes = [(0.02, 0.16, 2050, 2950), (0.20, 0.15, 2850, 2250), (0.40, 0.17, 2350, 3250), (0.59, 0.14, 3000, 2500)]
        if var == 1:
            notes = [(0.02, 0.15, 2250, 3100), (0.21, 0.18, 2900, 2100), (0.44, 0.20, 2500, 3350)]
        for st, d, f0, f1 in notes:
            _add_fm_note(buf, st, d, f0, f1, 0.65, vib_hz=26.0, vib_depth=0.025, mod_ratio=1.0, mod_idx=0.18)
        return buf, {"peak_db": -4.5, "drive": 1.0}
    if action == "hurt":
        buf = [0.0] * int(0.30 * SR)
        _add_fm_note(buf, 0.01, 0.12, 3400 + var * 150, 4450, 0.72, mod_ratio=1.5, mod_idx=0.55)
        _add_fm_note(buf, 0.14, 0.12, 3900, 2800, 0.62, mod_ratio=1.5, mod_idx=0.45)
        return buf, {"peak_db": -4.0, "drive": 1.05}
    buf = [0.0] * int(0.55 * SR)
    _add_fm_note(buf, 0.01, 0.42, 3200 + var * 140, 1750, 0.65, vib_hz=18.0, vib_depth=0.03, mod_ratio=1.0, mod_idx=0.22, bend=0.7)
    return buf, {"peak_db": -4.5, "drive": 1.0}


def synth_cardinal(rng: random.Random, action: str, var: int) -> tuple[list[float], dict]:
    if action == "idle":
        dur = 0.85
        buf = [0.0] * int(dur * SR)
        # Clear bold slurred whistles ("cheer-cheer-birdie")
        p = 1.0 + var * 0.06
        _add_fm_note(buf, 0.02, 0.20, 3950 * p, 2450 * p, 0.75, mod_ratio=1.0, mod_idx=0.10, bend=0.8)
        _add_fm_note(buf, 0.27, 0.20, 4050 * p, 2500 * p, 0.78, mod_ratio=1.0, mod_idx=0.10, bend=0.8)
        _add_fm_note(buf, 0.54, 0.24, 3400 * p, 4550 * p, 0.68, vib_hz=20.0, vib_depth=0.018, mod_ratio=1.0, mod_idx=0.08)
        return buf, {"peak_db": -4.5, "drive": 1.0}
    if action == "hurt":
        buf = [0.0] * int(0.28 * SR)
        _add_fm_note(buf, 0.01, 0.11, 4900, 3500, 0.75, mod_ratio=1.5, mod_idx=0.4)
        _add_fm_note(buf, 0.13, 0.11, 4700, 3200, 0.65, mod_ratio=1.5, mod_idx=0.35)
        return buf, {"peak_db": -4.2, "drive": 1.05}
    buf = [0.0] * int(0.58 * SR)
    _add_fm_note(buf, 0.02, 0.45, 4200 - var * 150, 2100, 0.65, vib_hz=16.0, vib_depth=0.025, mod_idx=0.2)
    return buf, {"peak_db": -4.5, "drive": 1.0}


def synth_blue_jay(rng: random.Random, action: str, var: int) -> tuple[list[float], dict]:
    # Raspy airy nasal "jay! jay!" (softened high resonance)
    def jay_call(buf: list[float], st: float, d: float, f0: float, f1: float, amp: float) -> None:
        start = int(st * SR)
        end = min(len(buf), int((st + d) * SR))
        fb = FormantBank([(1480.0, 1.7, 1.0), (2250.0, 1.9, 0.48), (820.0, 1.6, 0.42)])
        phase = 0.0
        for i in range(start, end):
            t = (i - start) / SR
            u = t / d
            f = lerp(f0, f1, u) * (1.0 + 0.035 * math.sin(TAU * 36.0 * t))
            phase += f / SR
            exc = glottal_pulse(phase, 0.40) * 0.72 + rng.uniform(-0.34, 0.34)
            env = smoothstep(u / 0.12) * smoothstep((1.0 - u) / 0.28)
            buf[i] += fb.process(exc) * env * amp

    if action == "idle":
        buf = [0.0] * int(0.84 * SR)
        jay_call(buf, 0.02, 0.30, 1340 + var * 50, 1120 + var * 40, 0.85)
        jay_call(buf, 0.44, 0.32, 1300 + var * 50, 1060 + var * 40, 0.80)
        return buf, {"peak_db": -5.2, "drive": 1.10}
    if action == "hurt":
        buf = [0.0] * int(0.32 * SR)
        jay_call(buf, 0.01, 0.27, 1680 + var * 70, 1260, 0.92)
        return buf, {"peak_db": -4.6, "drive": 1.12}
    buf = [0.0] * int(0.62 * SR)
    jay_call(buf, 0.02, 0.50, 1460 + var * 60, 680, 0.84)
    return buf, {"peak_db": -4.8, "drive": 1.10}


def synth_goldfinch(rng: random.Random, action: str, var: int) -> tuple[list[float], dict]:
    if action == "idle":
        buf = [0.0] * int(0.76 * SR)
        # Bright delicate canary twitter ("per-chic-o-ree")
        seq = [(0.02, 0.09, 3600, 4800), (0.13, 0.09, 4400, 5600), (0.24, 0.10, 5300, 4100),
               (0.37, 0.09, 4000, 5200), (0.49, 0.19, 4600, 5950)]
        for st, d, f0, f1 in seq:
            p = 1.0 + var * 0.05
            _add_fm_note(buf, st, d, f0 * p, f1 * p, 0.62, vib_hz=36.0, vib_depth=0.035, mod_ratio=1.0, mod_idx=0.14)
        return buf, {"peak_db": -5.0, "drive": 1.0}
    if action == "hurt":
        buf = [0.0] * int(0.24 * SR)
        _add_fm_note(buf, 0.01, 0.18, 5600 + var * 200, 3900, 0.68, vib_hz=45.0, vib_depth=0.05, mod_idx=0.35)
        return buf, {"peak_db": -4.8, "drive": 1.05}
    buf = [0.0] * int(0.48 * SR)
    _add_fm_note(buf, 0.01, 0.40, 4800 + var * 180, 2600, 0.60, vib_hz=28.0, vib_depth=0.04, mod_idx=0.18)
    return buf, {"peak_db": -5.0, "drive": 1.0}


def synth_corvid(rng: random.Random, action: str, var: int, deep: bool) -> tuple[list[float], dict]:
    def caw(buf: list[float], st: float, d: float, f0: float, f1: float, amp: float) -> None:
        start = int(st * SR)
        end = min(len(buf), int((st + d) * SR))
        formants = (
            [(640.0, 2.0, 1.0), (1260.0, 2.2, 0.68), (2050.0, 2.4, 0.30)]
            if deep else
            [(940.0, 1.45, 1.0), (1680.0, 1.65, 0.65), (2450.0, 2.0, 0.22)]
        )
        fb = FormantBank(formants)
        phase = 0.0
        for i in range(start, end):
            t = (i - start) / SR
            u = t / d
            # Rough vocal-fry rasp characteristic of crows/ravens
            jitter = 1.0 + (0.075 if deep else 0.042) * math.sin(TAU * (34.0 if deep else 44.0) * t)
            f = lerp(f0, f1, u ** 0.85) * jitter
            phase += f / SR
            # Asymmetric pulse + generous breathy rasp noise for outdoor naturalness
            exc = glottal_pulse(phase, 0.36) * 0.72 + rng.uniform(-0.42 if not deep else -0.28, 0.42 if not deep else 0.28)
            env = smoothstep(u / 0.12) * smoothstep((1.0 - u) / 0.25)
            buf[i] += fb.process(exc) * env * amp

    if action == "idle":
        if deep:
            buf = [0.0] * int(0.88 * SR)
            caw(buf, 0.02, 0.44, 245 + var * 18, 175 + var * 10, 0.95)
            if var == 1:
                caw(buf, 0.50, 0.30, 230, 165, 0.75)
        else:
            buf = [0.0] * int(0.92 * SR)
            caw(buf, 0.02, 0.34, 490 + var * 28, 390 + var * 18, 0.90)
            caw(buf, 0.46, 0.36, 470 + var * 25, 365 + var * 18, 0.86)
        return buf, {"peak_db": -3.8, "drive": 1.25}
    if action == "hurt":
        buf = [0.0] * int(0.36 * SR)
        f = 340.0 if deep else 680.0
        caw(buf, 0.01, 0.30, f + var * 30, f * 0.68, 1.0)
        return buf, {"peak_db": -3.5, "drive": 1.3}
    buf = [0.0] * int(0.72 * SR)
    f = 240.0 if deep else 480.0
    caw(buf, 0.02, 0.60, f + var * 20, f * 0.48, 0.92)
    return buf, {"peak_db": -3.8, "drive": 1.25}


def synth_owl(rng: random.Random, action: str, var: int) -> tuple[list[float], dict]:
    def hoot(buf: list[float], st: float, d: float, f0: float, f1: float, amp: float) -> None:
        start = int(st * SR)
        end = min(len(buf), int((st + d) * SR))
        bp = Biquad.bandpass((f0 + f1) * 0.5, 2.2)
        phase = 0.0
        for i in range(start, end):
            t = (i - start) / SR
            u = t / d
            f = lerp(f0, f1, u) * (1.0 + 0.012 * math.sin(TAU * 6.5 * t))
            phase += TAU * f / SR
            env = smoothstep(u / 0.16) * smoothstep((1.0 - u) / 0.28)
            tone = math.sin(phase) * 0.82 + math.sin(phase * 2.0) * 0.08
            breath = bp.process(rng.uniform(-1.0, 1.0)) * 0.32
            buf[i] += (tone + breath) * env * amp

    if action == "idle":
        buf = [0.0] * int(1.18 * SR)
        p = 1.0 + var * 0.07
        hoot(buf, 0.04, 0.24, 385 * p, 355 * p, 0.80)
        hoot(buf, 0.36, 0.16, 390 * p, 365 * p, 0.68)
        hoot(buf, 0.60, 0.42, 375 * p, 320 * p, 0.90)
        return buf, {"peak_db": -4.0, "drive": 1.05}
    if action == "hurt":
        buf = [0.0] * int(0.36 * SR)
        hoot(buf, 0.01, 0.28, 620 + var * 40, 440, 0.90)
        add_grain_burst(buf, rng, 0.01, 0.22, 1850.0, 1.1, 0.25, hp_fc=500.0)
        return buf, {"peak_db": -3.8, "drive": 1.1}
    buf = [0.0] * int(0.75 * SR)
    hoot(buf, 0.02, 0.62, 390 + var * 20, 215, 0.85)
    return buf, {"peak_db": -4.2, "drive": 1.05}


def synth_pheasant(rng: random.Random, action: str, var: int) -> tuple[list[float], dict]:
    # Raspy natural two-note "kork-KORK" crow + soft wing flutter
    def crow_note(buf: list[float], st: float, d: float, f0: float, f1: float, amp: float) -> None:
        start = int(st * SR)
        end = min(len(buf), int((st + d) * SR))
        fb = FormantBank([(980.0, 1.7, 1.0), (1880.0, 2.0, 0.52), (560.0, 1.6, 0.55)])
        phase = 0.0
        for i in range(start, end):
            t = (i - start) / SR
            u = t / d
            f = lerp(f0, f1, u) * (1.0 + 0.03 * math.sin(TAU * 38.0 * t))
            phase += f / SR
            exc = glottal_pulse(phase, 0.36) * 0.72 + rng.uniform(-0.34, 0.34)
            env = smoothstep(u / 0.11) * smoothstep((1.0 - u) / 0.28)
            buf[i] += fb.process(exc) * env * amp

    if action == "idle":
        buf = [0.0] * int(0.76 * SR)
        crow_note(buf, 0.02, 0.19, 540 + var * 30, 680 + var * 25, 0.85)
        crow_note(buf, 0.26, 0.24, 510 + var * 28, 630 + var * 25, 0.76)
        for w in range(3):
            add_grain_burst(buf, rng, 0.53 + w * 0.065, 0.050, 310.0 + w * 28.0, 0.95, 0.45, hp_fc=85.0)
        return buf, {"peak_db": -4.4, "drive": 1.12}
    if action == "hurt":
        buf = [0.0] * int(0.32 * SR)
        crow_note(buf, 0.01, 0.24, 820 + var * 50, 520, 0.92)
        return buf, {"peak_db": -4.0, "drive": 1.14}
    buf = [0.0] * int(0.62 * SR)
    crow_note(buf, 0.02, 0.50, 660 + var * 35, 290, 0.86)
    return buf, {"peak_db": -4.4, "drive": 1.12}


def synth_turkey(rng: random.Random, action: str, var: int) -> tuple[list[float], dict]:
    # Classic rapid warbling "gobble-obble-obble"
    def gobble(buf: list[float], st: float, d: float, base_f: float, amp: float) -> None:
        start = int(st * SR)
        end = min(len(buf), int((st + d) * SR))
        fb = FormantBank([(950.0, 2.5, 1.0), (1680.0, 2.8, 0.65), (480.0, 2.0, 0.5)])
        phase = 0.0
        for i in range(start, end):
            t = (i - start) / SR
            u = t / d
            warble_rate = 16.5 + var * 1.5
            mod = math.sin(TAU * warble_rate * t)
            f = base_f * (1.0 - 0.16 * u) * (1.0 + 0.22 * mod)
            phase += f / SR
            exc = glottal_pulse(phase, 0.38) + rng.uniform(-0.12, 0.12)
            env = smoothstep(u / 0.07) * smoothstep((1.0 - u) / 0.20) * (0.72 + 0.28 * mod)
            buf[i] += fb.process(exc) * env * amp

    if action == "idle":
        buf = [0.0] * int(0.88 * SR)
        gobble(buf, 0.03, 0.72, 680 + var * 35, 0.95)
        return buf, {"peak_db": -3.8, "drive": 1.18}
    if action == "hurt":
        buf = [0.0] * int(0.36 * SR)
        gobble(buf, 0.01, 0.28, 920 + var * 45, 0.98)
        return buf, {"peak_db": -3.8, "drive": 1.2}
    buf = [0.0] * int(0.66 * SR)
    gobble(buf, 0.02, 0.54, 620 + var * 30, 0.90)
    return buf, {"peak_db": -4.0, "drive": 1.15}


# ---------------------------------------------------------------------------
# Mammal & amphibian synthesizers (9 species x idle/hurt/death)
# ---------------------------------------------------------------------------

def synth_marsh_frog(rng: random.Random, action: str, var: int) -> tuple[list[float], dict]:
    # Resonant Helmholtz vocal-sac croak / "rib-bit"
    def croak(buf: list[float], st: float, d: float, f0: float, f1: float, trill_hz: float, amp: float) -> None:
        start = int(st * SR)
        end = min(len(buf), int((st + d) * SR))
        fb = FormantBank([(520.0, 3.2, 1.0), (1040.0, 3.6, 0.65)])
        phase = 0.0
        for i in range(start, end):
            t = (i - start) / SR
            u = t / d
            f = lerp(f0, f1, u)
            phase += f / SR
            trill = 0.5 + 0.5 * math.sin(TAU * trill_hz * t)
            exc = glottal_pulse(phase, 0.30) * (0.3 + 0.7 * (trill ** 1.4))
            env = smoothstep(u / 0.08) * smoothstep((1.0 - u) / 0.20)
            buf[i] += fb.process(exc) * env * amp

    if action == "idle":
        buf = [0.0] * int(0.56 * SR)
        if var == 0:
            croak(buf, 0.03, 0.16, 130, 185, 34.0, 0.90)
            croak(buf, 0.24, 0.22, 115, 160, 28.0, 0.95)
        else:
            croak(buf, 0.04, 0.38, 98, 128, 22.0, 0.98)
        return buf, {"peak_db": -3.8, "drive": 1.2}
    if action == "hurt":
        buf = [0.0] * int(0.28 * SR)
        croak(buf, 0.01, 0.22, 240 + var * 25, 360, 42.0, 0.95)
        return buf, {"peak_db": -4.0, "drive": 1.18}
    buf = [0.0] * int(0.52 * SR)
    croak(buf, 0.02, 0.42, 180 + var * 15, 78, 24.0, 0.88)
    return buf, {"peak_db": -4.2, "drive": 1.15}


def synth_rabbit(rng: random.Random, action: str, var: int) -> tuple[list[float], dict]:
    if action == "idle":
        buf = [0.0] * int(0.32 * SR)
        # Very soft inquisitive nose-squeak / gentle thump
        _add_fm_note(buf, 0.02, 0.07, 1350 + var * 120, 1620 + var * 100, 0.35, mod_ratio=1.0, mod_idx=0.08)
        add_grain_burst(buf, rng, 0.09, 0.06, 900.0, 1.4, 0.28, hp_fc=260.0)
        # Faint soft paw pat
        add_grain_burst(buf, rng, 0.20, 0.04, 180.0, 1.2, 0.35, hp_fc=60.0)
        return buf, {"peak_db": -8.5, "drive": 1.0}
    if action == "hurt":
        buf = [0.0] * int(0.28 * SR)
        _add_fm_note(buf, 0.01, 0.20, 1850 + var * 150, 2650, 0.72, vib_hz=32.0, vib_depth=0.03, mod_ratio=1.5, mod_idx=0.32)
        return buf, {"peak_db": -4.2, "drive": 1.08}
    buf = [0.0] * int(0.52 * SR)
    _add_fm_note(buf, 0.01, 0.40, 2200 + var * 120, 980, 0.62, vib_hz=20.0, vib_depth=0.035, mod_ratio=1.2, mod_idx=0.22)
    return buf, {"peak_db": -5.5, "drive": 1.05}


def synth_desert_fox(rng: random.Random, action: str, var: int) -> tuple[list[float], dict]:
    # Husky sharp fox bark-yip (lower, breathier, natural)
    def yip(buf: list[float], st: float, d: float, f0: float, f_peak: float, f1: float, amp: float) -> None:
        start = int(st * SR)
        end = min(len(buf), int((st + d) * SR))
        fb = FormantBank([(980.0, 1.75, 1.0), (1850.0, 1.9, 0.45), (520.0, 1.5, 0.52)])
        phase = 0.0
        for i in range(start, end):
            t = (i - start) / SR
            u = t / d
            f = lerp(f0, f_peak, u / 0.35) if u < 0.35 else lerp(f_peak, f1, (u - 0.35) / 0.65)
            phase += f / SR
            exc = glottal_pulse(phase, 0.40) * 0.72 + rng.uniform(-0.34, 0.34)
            env = smoothstep(u / 0.12) * smoothstep((1.0 - u) / 0.30)
            buf[i] += fb.process(exc) * env * amp

    if action == "idle":
        buf = [0.0] * int(0.64 * SR)
        yip(buf, 0.02, 0.19, 580 + var * 40, 1020 + var * 60, 520, 0.86)
        yip(buf, 0.29, 0.22, 540 + var * 35, 940 + var * 50, 480, 0.78)
        return buf, {"peak_db": -4.6, "drive": 1.12}
    if action == "hurt":
        buf = [0.0] * int(0.32 * SR)
        yip(buf, 0.01, 0.25, 760 + var * 50, 1480, 680, 0.94)
        return buf, {"peak_db": -4.2, "drive": 1.14}
    if action == "grumble":
        dur = 0.28 + var * 0.04
        buf = [0.0] * int(dur * SR)
        fb = FormantBank([(460.0, 2.0, 1.0), (960.0, 2.1, 0.55), (260.0, 1.6, 0.65)])
        phase = 0.0
        for i in range(len(buf)):
            t = i / SR
            u = t / dur
            f = lerp(300.0 + var * 25.0, 185.0 - var * 15.0, smoothstep(u)) + 16.0 * math.sin(TAU * 28.0 * t)
            phase += f / SR
            flutter = 0.72 + 0.28 * math.sin(TAU * 24.0 * t)
            exc = (glottal_pulse(phase, 0.48) * 0.76 + rng.uniform(-0.26, 0.26)) * flutter
            env = smoothstep(u / 0.14) * smoothstep((1.0 - u) / 0.34)
            buf[i] = fb.process(exc) * env
        return buf, {"peak_db": -4.8, "drive": 1.12}
    buf = [0.0] * int(0.64 * SR)
    yip(buf, 0.02, 0.52, 920 + var * 50, 780, 340, 0.82)
    return buf, {"peak_db": -4.6, "drive": 1.10}


def synth_wolf(rng: random.Random, action: str, var: int) -> tuple[list[float], dict]:
    if action == "idle":
        if var == 0:
            # Smooth haunting lone howl
            dur = 1.25
            buf = [0.0] * int(dur * SR)
            fb = FormantBank([(520.0, 2.8, 1.0), (1050.0, 3.0, 0.55), (1950.0, 3.2, 0.18)])
            bp = Biquad.bandpass(720.0, 1.4)
            phase = 0.0
            for i in range(len(buf)):
                t = i / SR
                u = t / dur
                if u < 0.22:
                    f = lerp(240.0, 445.0, smoothstep(u / 0.22))
                elif u < 0.65:
                    f = 445.0 + 18.0 * math.sin(TAU * 1.6 * t)
                else:
                    f = lerp(445.0, 315.0, smoothstep((u - 0.65) / 0.35))
                phase += f / SR
                exc = glottal_pulse(phase, 0.52) * 0.85 + rng.uniform(-0.08, 0.08)
                env = smoothstep(u / 0.16) * smoothstep((1.0 - u) / 0.28)
                buf[i] = (fb.process(exc) + bp.process(rng.uniform(-1.0, 1.0)) * 0.14) * env
            return buf, {"peak_db": -4.0, "drive": 1.08}
        # Low warning breathy growl
        dur = 0.82
        buf = [0.0] * int(dur * SR)
        fb = FormantBank([(280.0, 2.0, 1.0), (620.0, 2.2, 0.65), (1250.0, 2.4, 0.25)])
        phase = 0.0
        for i in range(len(buf)):
            t = i / SR
            u = t / dur
            f = 96.0 + 14.0 * math.sin(TAU * 5.0 * t)
            phase += f / SR
            flutter = 0.65 + 0.35 * math.sin(TAU * 31.0 * t)
            exc = glottal_pulse(phase, 0.35) * flutter + rng.uniform(-0.28, 0.28)
            env = env_bell(u, 0.15, 0.28)
            buf[i] = fb.process(exc) * env
        return buf, {"peak_db": -4.2, "drive": 1.25}
    if action == "hurt":
        # Sharp canine yelp
        buf = [0.0] * int(0.32 * SR)
        fb = FormantBank([(950.0, 2.2, 1.0), (1950.0, 2.6, 0.6)])
        phase = 0.0
        for i in range(len(buf)):
            t = i / SR
            u = t / 0.32
            f = lerp(520 + var * 40, 1180, u / 0.3) if u < 0.3 else lerp(1180, 420, (u - 0.3) / 0.7)
            phase += f / SR
            buf[i] = fb.process(glottal_pulse(phase, 0.42) + rng.uniform(-0.15, 0.15)) * env_bell(u, 0.08, 0.32)
        return buf, {"peak_db": -3.8, "drive": 1.15}
    # Mournful descending whimper
    buf = [0.0] * int(0.76 * SR)
    fb = FormantBank([(620.0, 2.4, 1.0), (1280.0, 2.8, 0.45)])
    phase = 0.0
    for i in range(len(buf)):
        t = i / SR
        u = t / 0.76
        f = lerp(620 + var * 30, 195, u ** 0.85) * (1.0 + 0.025 * math.sin(TAU * 9.0 * t))
        phase += f / SR
        buf[i] = fb.process(glottal_pulse(phase, 0.50) + rng.uniform(-0.12, 0.12)) * env_bell(u, 0.08, 0.25)
    return buf, {"peak_db": -4.2, "drive": 1.08}


def synth_coyote(rng: random.Random, action: str, var: int) -> tuple[list[float], dict]:
    # Distinct desert coyote: lower sharp yips + breathy gliding nasal howl
    def yip_howl(buf: list[float], st: float, d: float, f0: float, f1: float, amp: float, breath: float = 0.28) -> None:
        start = int(st * SR)
        end = min(len(buf), int((st + d) * SR))
        fb = FormantBank([(740.0, 1.9, 1.0), (1460.0, 2.2, 0.52), (420.0, 1.6, 0.45)])
        phase = 0.0
        for i in range(start, end):
            t = (i - start) / SR
            u = t / d
            f = lerp(f0, f1, smoothstep(u)) * (1.0 + 0.022 * math.sin(TAU * 9.0 * t))
            phase += f / SR
            env = smoothstep(u / 0.14) * smoothstep((1.0 - u) / 0.26)
            buf[i] += fb.process(glottal_pulse(phase, 0.44) * 0.78 + rng.uniform(-breath, breath)) * env * amp

    if action == "idle":
        buf = [0.0] * int(1.06 * SR)
        yip_howl(buf, 0.02, 0.14, 460 + var * 25, 860, 0.82, 0.30)
        yip_howl(buf, 0.20, 0.13, 510 + var * 25, 920, 0.78, 0.30)
        yip_howl(buf, 0.38, 0.58, 780, 460 + var * 20, 0.90, 0.22)
        return buf, {"peak_db": -4.4, "drive": 1.10}
    if action == "hurt":
        buf = [0.0] * int(0.30 * SR)
        yip_howl(buf, 0.01, 0.24, 680 + var * 40, 1280, 0.94, 0.26)
        return buf, {"peak_db": -4.0, "drive": 1.12}
    buf = [0.0] * int(0.68 * SR)
    yip_howl(buf, 0.02, 0.58, 760 + var * 35, 290, 0.86, 0.24)
    return buf, {"peak_db": -4.4, "drive": 1.08}


def synth_deer(rng: random.Random, action: str, var: int) -> tuple[list[float], dict]:
    if action == "idle":
        if var == 0:
            # Soft warm nasal forest grunt
            dur = 0.46
            buf = [0.0] * int(dur * SR)
            fb = FormantBank([(390.0, 2.2, 1.0), (880.0, 2.6, 0.55), (1650.0, 2.8, 0.22)])
            phase = 0.0
            for i in range(len(buf)):
                t = i / SR
                u = t / dur
                f = lerp(175, 130, u)
                phase += f / SR
                env = env_bell(u, 0.15, 0.30)
                buf[i] = fb.process(glottal_pulse(phase, 0.40) + rng.uniform(-0.18, 0.18)) * env
            return buf, {"peak_db": -5.2, "drive": 1.08}
        # Soft alert breathy snort
        dur = 0.38
        buf = [0.0] * int(dur * SR)
        bp = Biquad.bandpass(1150.0, 1.1)
        bp2 = Biquad.bandpass(420.0, 1.6)
        p = pink_noise(rng, len(buf))
        for i in range(len(buf)):
            t = i / SR
            u = t / dur
            env = smoothstep(u / 0.12) * math.exp(-t * 8.0)
            buf[i] = (bp.process(p[i]) * 0.85 + bp2.process(p[i]) * 0.65) * env
        return buf, {"peak_db": -4.8, "drive": 1.1}
    if action == "hurt":
        buf = [0.0] * int(0.36 * SR)
        fb = FormantBank([(680.0, 2.6, 1.0), (1450.0, 2.8, 0.65)])
        phase = 0.0
        for i in range(len(buf)):
            t = i / SR
            u = t / 0.36
            f = lerp(520 + var * 40, 320, u) * (1.0 + 0.025 * math.sin(TAU * 14.0 * t))
            phase += f / SR
            buf[i] = fb.process(glottal_pulse(phase, 0.42) + rng.uniform(-0.15, 0.15)) * env_bell(u, 0.08, 0.25)
        return buf, {"peak_db": -4.0, "drive": 1.1}
    buf = [0.0] * int(0.66 * SR)
    fb = FormantBank([(520.0, 2.4, 1.0), (1120.0, 2.8, 0.5)])
    phase = 0.0
    for i in range(len(buf)):
        t = i / SR
        u = t / 0.66
        f = lerp(380 + var * 25, 165, u)
        phase += f / SR
        buf[i] = fb.process(glottal_pulse(phase, 0.44) + rng.uniform(-0.20, 0.20)) * env_bell(u, 0.10, 0.25)
    return buf, {"peak_db": -4.5, "drive": 1.08}


def synth_mountain_goat(rng: random.Random, action: str, var: int) -> tuple[list[float], dict]:
    # Organic alpine goat bleat (gentler vibrato, softer nasal breath)
    def bleat(buf: list[float], d: float, f0: float, f1: float, vib_hz: float, amp: float) -> None:
        fb = FormantBank([(740.0, 1.9, 1.0), (1480.0, 2.1, 0.55), (360.0, 1.6, 0.52)])
        phase = 0.0
        for i in range(len(buf)):
            t = i / SR
            u = t / d
            vib = math.sin(TAU * vib_hz * t)
            f = lerp(f0, f1, u) * (1.0 + 0.052 * vib)
            phase += f / SR
            trem = 0.80 + 0.20 * vib
            exc = glottal_pulse(phase, 0.36) * 0.78 * trem + rng.uniform(-0.24, 0.24)
            env = env_bell(u, 0.11, 0.25)
            buf[i] += fb.process(exc) * env * amp

    if action == "idle":
        buf = [0.0] * int((0.60 + var * 0.06) * SR)
        bleat(buf, len(buf) / SR, 290 + var * 22, 235 + var * 18, 16.0 + var * 1.5, 0.92)
        return buf, {"peak_db": -4.4, "drive": 1.12}
    if action == "hurt":
        buf = [0.0] * int(0.36 * SR)
        bleat(buf, 0.36, 420 + var * 30, 310, 18.0, 0.95)
        return buf, {"peak_db": -4.0, "drive": 1.14}
    buf = [0.0] * int(0.72 * SR)
    bleat(buf, 0.72, 320 + var * 22, 138, 14.0, 0.88)
    return buf, {"peak_db": -4.4, "drive": 1.12}


def synth_grizzly_bear(rng: random.Random, action: str, var: int) -> tuple[list[float], dict]:
    # Deep chesty rumbling growl / bass huff
    def growl(buf: list[float], d: float, f0: float, f1: float, rough_hz: float, amp: float, roar: float = 0.0) -> None:
        fb = FormantBank([(195.0, 1.8, 1.1), (420.0, 2.0, 0.75), (860.0, 2.2, 0.30 + roar * 0.35)])
        lp = Biquad.lowpass(360.0 + roar * 480.0, 0.9)
        p = pink_noise(rng, len(buf))
        phase = 0.0
        for i in range(len(buf)):
            t = i / SR
            u = t / d
            f = lerp(f0, f1, u) * (1.0 + 0.07 * math.sin(TAU * 6.5 * t))
            phase += f / SR
            fry = 0.55 + 0.45 * math.sin(TAU * rough_hz * t)
            exc = glottal_pulse(phase, 0.34) * fry + lp.process(p[i]) * (0.95 + roar * 0.7)
            env = env_bell(u, 0.14, 0.28)
            buf[i] += fb.process(exc) * env * amp

    if action == "idle":
        buf = [0.0] * int((0.88 + var * 0.08) * SR)
        growl(buf, len(buf) / SR, 78 + var * 6, 62 + var * 4, 24.0 + var * 3.0, 0.95)
        return buf, {"peak_db": -3.5, "drive": 1.35}
    if action == "hurt":
        buf = [0.0] * int(0.50 * SR)
        growl(buf, 0.50, 132 + var * 10, 82, 32.0, 1.0, roar=0.8)
        return buf, {"peak_db": -3.0, "drive": 1.45}
    buf = [0.0] * int(0.95 * SR)
    growl(buf, 0.95, 112 + var * 8, 46, 20.0, 0.96, roar=0.3)
    return buf, {"peak_db": -3.2, "drive": 1.38}


def synth_tiger(rng: random.Random, action: str, var: int) -> tuple[list[float], dict]:
    if action == "idle":
        if var == 0:
            # Signature big-cat "chuff" (prusten): smooth breathy nasal bursts + deep chest rumble
            dur = 0.72
            buf = [0.0] * int(dur * SR)
            p = pink_noise(rng, len(buf))
            bp1 = Biquad.bandpass(250.0, 1.15)
            bp2 = Biquad.bandpass(780.0, 1.25)
            phase = 0.0
            for i in range(len(buf)):
                t = i / SR
                u = t / dur
                pulse = 0.28 + 0.72 * (max(0.0, math.sin(TAU * 6.4 * t)) ** 1.05)
                phase += 78.0 / SR
                env = env_bell(u, 0.14, 0.28) * pulse
                buf[i] = (bp1.process(p[i]) * 1.45 + bp2.process(p[i]) * 0.42 + math.sin(TAU * phase) * 0.26) * env
            return buf, {"peak_db": -4.0, "drive": 1.2}
        # Deep feline rumble-purr / low warning growl
        dur = 0.86
        buf = [0.0] * int(dur * SR)
        fb = FormantBank([(240.0, 1.9, 1.0), (540.0, 2.2, 0.65), (1120.0, 2.5, 0.25)])
        phase = 0.0
        for i in range(len(buf)):
            t = i / SR
            u = t / dur
            f = 92.0 + 10.0 * math.sin(TAU * 3.8 * t)
            phase += f / SR
            trem = 0.58 + 0.42 * math.sin(TAU * 28.0 * t)
            exc = glottal_pulse(phase, 0.32) * trem + rng.uniform(-0.22, 0.22)
            buf[i] = fb.process(exc) * env_bell(u, 0.14, 0.28)
        return buf, {"peak_db": -3.8, "drive": 1.32}
    if action == "hurt":
        # Fierce roaring snarl
        dur = 0.54
        buf = [0.0] * int(dur * SR)
        fb = FormantBank([(340.0, 1.8, 1.0), (780.0, 2.1, 0.85), (1580.0, 2.4, 0.55)])
        phase = 0.0
        for i in range(len(buf)):
            t = i / SR
            u = t / dur
            f = lerp(240 + var * 18, 130, u) * (1.0 + 0.07 * math.sin(TAU * 34.0 * t))
            phase += f / SR
            exc = glottal_pulse(phase, 0.28) + rng.uniform(-0.42, 0.42)
            buf[i] = fb.process(exc) * env_bell(u, 0.08, 0.25)
        return buf, {"peak_db": -2.8, "drive": 1.48}
    dur = 0.92
    buf = [0.0] * int(dur * SR)
    fb = FormantBank([(220.0, 1.8, 1.0), (520.0, 2.1, 0.72), (1080.0, 2.5, 0.35)])
    phase = 0.0
    for i in range(len(buf)):
        t = i / SR
        u = t / dur
        f = lerp(165 + var * 12, 58, u) * (1.0 + 0.05 * math.sin(TAU * 22.0 * t))
        phase += f / SR
        exc = glottal_pulse(phase, 0.32) + rng.uniform(-0.30, 0.30)
        buf[i] = fb.process(exc) * env_bell(u, 0.10, 0.28)
    return buf, {"peak_db": -3.2, "drive": 1.38}


# ---------------------------------------------------------------------------
# Registry & CLI
# ---------------------------------------------------------------------------

CORE_RECIPES = {
    "Interactions/explode": synth_explode,
    "Player/drink": synth_drink,
    "Player/eat": synth_eat,
    "Interactions/feed": synth_feed,
    "Interactions/milk": synth_milk,
    "Water/pour": synth_water_pour,
    "Water/scoop": synth_water_scoop,
    "Water/waterflow": synth_water_flow,
    "Water/lavapour": synth_lava_pour,
    "Water/lavascoop": synth_lava_scoop,
    "Interactions/punchswing": synth_punch_swing,
    "Interactions/bowdraw": synth_bow_draw,
    "Interactions/bowshoot": synth_bow_shoot,
    "Interactions/glassdooropen": synth_glass_door_open,
    "Interactions/glassdoorclose": synth_glass_door_close,
    "Interactions/switchclick": synth_switch_click,
    "Interactions/poweron": synth_power_on,
}

BIRD_SPECIES = {
    "robin": synth_robin,
    "cardinal": synth_cardinal,
    "blue_jay": synth_blue_jay,
    "goldfinch": synth_goldfinch,
    "crow": lambda rng, act, var: synth_corvid(rng, act, var, deep=False),
    "raven": lambda rng, act, var: synth_corvid(rng, act, var, deep=True),
    "owl": synth_owl,
    "pheasant": synth_pheasant,
    "turkey": synth_turkey,
}

MAMMAL_SPECIES = {
    "marsh_frog": synth_marsh_frog,
    "rabbit": synth_rabbit,
    "desert_fox": synth_desert_fox,
    "wolf": synth_wolf,
    "coyote": synth_coyote,
    "deer": synth_deer,
    "mountain_goat": synth_mountain_goat,
    "grizzly_bear": synth_grizzly_bear,
    "tiger": synth_tiger,
}


def build_all_recipes() -> dict[str, tuple[str, object]]:
    out: dict[str, tuple[str, object]] = {}
    for k, fn in CORE_RECIPES.items():
        out[k] = ("core", fn)
    for sp, fn in BIRD_SPECIES.items():
        for act in ("idle", "hurt", "death"):
            out[f"Mobs/{sp}/{act}"] = ("birds", lambda rng, var, _fn=fn, _act=act: _fn(rng, _act, var))
    for sp, fn in MAMMAL_SPECIES.items():
        for act in ("idle", "hurt", "death"):
            out[f"Mobs/{sp}/{act}"] = ("mammals", lambda rng, var, _fn=fn, _act=act: _fn(rng, _act, var))
    out["Mobs/desert_fox/grumble"] = ("mammals", lambda rng, var: synth_desert_fox(rng, "grumble", var))
    return out


def main() -> int:
    parser = argparse.ArgumentParser(description="Synthesize custom MDSM 44.1 kHz PCM16 WAV sound effects.")
    parser.add_argument("--category", choices=("core", "birds", "mammals", "all"), default="all")
    parser.add_argument("--group", action="append", help="Specific group path (e.g. Water/pour or Mobs/crow/idle)")
    args = parser.parse_args()

    recipes = build_all_recipes()
    selected = []
    if args.group:
        for g in args.group:
            g_norm = g.replace("\\", "/")
            if g_norm not in recipes:
                print(f"Unknown group: {g_norm}", flush=True)
                return 2
            selected.append(g_norm)
    else:
        for k, (cat, _) in recipes.items():
            if args.category == "all" or cat == args.category:
                selected.append(k)

    count = 0
    for key in selected:
        _, fn = recipes[key]
        for var in (0, 1):
            rng = make_rng(key, var)
            buf, opts = fn(rng, var)  # type: ignore[operator]
            rel_out = f"{key}-{var}.wav"
            path, dur, pk = finalize_and_write(rel_out, buf, **opts)
            print(f"  {path}: {dur:.2f}s peak={pk:.2f}dB")
            count += 1
    print(f"Synthesized {count} WAVs across {len(selected)} groups.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
