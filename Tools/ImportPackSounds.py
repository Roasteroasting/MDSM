#!/usr/bin/env python3
"""Convert selected Minetest Game default and Kenney CC0 OGG sounds into MDSM mono 44.1 kHz PCM16 WAV assets."""

from __future__ import annotations

import math
import struct
import subprocess
import sys
import wave
from pathlib import Path

SAMPLE_RATE = 44100
TARGET_PEAK_DB = -3.2
MAX_GAIN_DB = 20.0
MIN_PEAK_LINEAR = 1e-5
FADE_IN_MS = 3.0
FADE_OUT_MS = 3.0

ROOT = Path(__file__).resolve().parent.parent
SOUNDS_DIR = ROOT / "Content" / "Sounds"
MINETEST_PREFIX = "default_sounds_for_other_games/sounds/"
KENNEY_IFACE = "kenney_interface-sounds/Audio/"
KENNEY_IMPACT = "kenney_impact-sounds/Audio/"
KENNEY_RPG = "kenney_rpg-audio/Audio/"
BONES_RATTLE = "bones_rattle/"


def resolve_src(src_name: str) -> Path:
    if "/" in src_name:
        return SOUNDS_DIR / src_name
    return SOUNDS_DIR / MINETEST_PREFIX / src_name


def decode_pcm(src: Path, pitch: float = 1.0, start_s: float | None = None, duration_s: float | None = None) -> list[int]:
    """Decode an OGG file via ffmpeg into mono 44.1 kHz signed 16-bit PCM samples."""
    cmd = ["ffmpeg", "-v", "error", "-nostdin"]
    if start_s is not None:
        cmd += ["-ss", f"{start_s:.6f}"]
    cmd += ["-i", str(src)]
    if duration_s is not None:
        cmd += ["-t", f"{duration_s:.6f}"]
    if abs(pitch - 1.0) > 1e-4:
        cmd += ["-af", f"asetrate={SAMPLE_RATE * pitch:.3f},aresample={SAMPLE_RATE}"]
    cmd += ["-ac", "1", "-ar", str(SAMPLE_RATE), "-f", "s16le", "-acodec", "pcm_s16le", "-map_metadata", "-1", "-fflags", "+bitexact", "-"]
    raw = subprocess.check_output(cmd)
    count = len(raw) // 2
    if count == 0:
        raise RuntimeError(f"Decoded zero samples from {src}")
    return list(struct.unpack(f"<{count}h", raw[: count * 2]))


def trim_silence(samples: list[int], trim_lead: bool = False, trim_trail: bool = False, threshold_db: float = -45.0, pad_ms: float = 15.0) -> list[int]:
    if not samples or (not trim_lead and not trim_trail):
        return samples
    peak = max(abs(s) for s in samples)
    if peak == 0:
        return samples
    rel_thresh = peak * (10.0 ** (-32.0 / 20.0))
    abs_thresh = 32767.0 * (10.0 ** (threshold_db / 20.0))
    thresh = min(rel_thresh, abs_thresh) if peak > abs_thresh * 2 else rel_thresh
    pad = int(SAMPLE_RATE * pad_ms / 1000.0)
    start = 0
    end = len(samples)
    if trim_lead:
        for i, s in enumerate(samples):
            if abs(s) >= thresh:
                start = max(0, i - int(SAMPLE_RATE * 0.005))
                break
    if trim_trail:
        for i in range(len(samples) - 1, start - 1, -1):
            if abs(samples[i]) >= thresh:
                end = min(len(samples), i + 1 + pad)
                break
    return samples[start:end] if end > start else samples


def cap_duration(samples: list[int], max_s: float, fade_out_s: float) -> list[int]:
    max_n = int(round(SAMPLE_RATE * max_s))
    if len(samples) > max_n:
        samples = samples[:max_n]
    fade_n = min(int(round(SAMPLE_RATE * fade_out_s)), len(samples))
    if fade_n > 0:
        start = len(samples) - fade_n
        for i in range(fade_n):
            gain = 0.5 * (1.0 + math.cos(math.pi * (i / max(1, fade_n - 1))))
            samples[start + i] = int(round(samples[start + i] * gain))
    return samples


def remove_dc_and_normalize(samples: list[int], target_peak_db: float = TARGET_PEAK_DB, fade_in_ms: float = 0.8, fade_out_ms: float = FADE_OUT_MS, enforce_zero_ends: bool = True) -> list[int]:
    if not samples:
        raise RuntimeError("Empty sample buffer")
    mean = sum(samples) / len(samples)
    out = [s - mean for s in samples]
    n = len(out)
    # Apply short click-free fades before peak detection so sharp transients still reach target peak.
    fin = min(int(round(SAMPLE_RATE * fade_in_ms / 1000.0)), n // 2)
    fout = min(int(round(SAMPLE_RATE * fade_out_ms / 1000.0)), n // 2)
    for i in range(fin):
        out[i] *= i / max(1, fin)
    for i in range(fout):
        out[n - 1 - i] *= i / max(1, fout)
    peak = max(abs(x) for x in out) / 32767.0
    if peak < MIN_PEAK_LINEAR:
        raise RuntimeError("Audio buffer is effectively silent")
    target_linear = 10.0 ** (target_peak_db / 20.0)
    max_gain = 10.0 ** (MAX_GAIN_DB / 20.0)
    gain = min(target_linear / peak, max_gain)
    out = [x * gain for x in out]
    if enforce_zero_ends and n >= 2:
        out[0] = 0.0
        out[-1] = 0.0
    return [max(-32767, min(32767, int(round(x)))) for x in out]


def make_seamless_loop(samples: list[int], crossfade_s: float = 0.12) -> list[int]:
    """Fold tail into head with an equal-power crossfade for click-free looping."""
    xfade = int(round(SAMPLE_RATE * crossfade_s))
    if len(samples) <= xfade * 2:
        return samples
    body_len = len(samples) - xfade
    result = samples[:body_len]
    for i in range(xfade):
        t = i / max(1, xfade - 1)
        w_head = math.sin(t * math.pi * 0.5)
        w_tail = math.cos(t * math.pi * 0.5)
        result[i] = int(round(samples[i] * w_head + samples[body_len + i] * w_tail))
    return result


def write_wav(dst: Path, samples: list[int]) -> None:
    dst.parent.mkdir(parents=True, exist_ok=True)
    with wave.open(str(dst), "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(SAMPLE_RATE)
        wf.writeframes(struct.pack(f"<{len(samples)}h", *samples))


def convert_one(
    rel_out: str,
    src_name: str,
    *,
    pitch: float = 1.0,
    trim_lead: bool = False,
    trim_trail: bool = False,
    max_s: float | None = None,
    fade_out_s: float = 0.12,
    peak_db: float = TARGET_PEAK_DB,
) -> tuple[str, float, float]:
    src = resolve_src(src_name)
    if not src.exists():
        raise FileNotFoundError(src)
    samples = decode_pcm(src, pitch=pitch)
    samples = trim_silence(samples, trim_lead=trim_lead, trim_trail=trim_trail)
    if max_s is not None:
        samples = cap_duration(samples, max_s, fade_out_s)
    samples = remove_dc_and_normalize(samples, target_peak_db=peak_db)
    dst = SOUNDS_DIR / rel_out
    write_wav(dst, samples)
    dur = len(samples) / SAMPLE_RATE
    max_abs = max(abs(s) for s in samples) / 32767.0
    return rel_out, dur, 20.0 * math.log10(max_abs)


def convert_loop(rel_out: str, src_name: str, start_s: float, duration_s: float, crossfade_s: float = 0.12, peak_db: float = -3.5) -> tuple[str, float, float]:
    src = resolve_src(src_name)
    if not src.exists():
        raise FileNotFoundError(src)
    samples = decode_pcm(src, start_s=start_s, duration_s=duration_s + crossfade_s)
    samples = make_seamless_loop(samples, crossfade_s=crossfade_s)
    samples = remove_dc_and_normalize(samples, target_peak_db=peak_db, fade_in_ms=0.0, fade_out_ms=0.0, enforce_zero_ends=False)
    dst = SOUNDS_DIR / rel_out
    write_wav(dst, samples)
    dur = len(samples) / SAMPLE_RATE
    max_abs = max(abs(s) for s in samples) / 32767.0
    return rel_out, dur, 20.0 * math.log10(max_abs)


def build_jobs():
    jobs: list[tuple[str, str, dict]] = []

    def mat(name: str, action: str, items: list[tuple[str, dict]]):
        for i, (src, kw) in enumerate(items):
            jobs.append((f"Blocks/{name}/{action}-{i}.wav", src, kw))

    # Stone (Kenney concrete footsteps/placement; deeper default_dig_cracky fractures for break)
    mat("stone", "hit", [("default_dig_cracky.1.ogg", {}), ("default_dig_cracky.2.ogg", {}), ("default_dig_cracky.3.ogg", {})])
    mat("stone", "break", [("default_dig_cracky.1.ogg", {"pitch": 0.84}), ("default_dig_cracky.2.ogg", {"pitch": 0.88}), ("default_dig_cracky.3.ogg", {"pitch": 0.80})])
    mat("stone", "place", [(KENNEY_IMPACT + "footstep_concrete_003.ogg", {"pitch": 0.94}), (KENNEY_IMPACT + "footstep_concrete_004.ogg", {"pitch": 0.98}), (KENNEY_IMPACT + "footstep_concrete_001.ogg", {"pitch": 0.88})])
    mat("stone", "step", [(KENNEY_IMPACT + "footstep_concrete_000.ogg", {}), (KENNEY_IMPACT + "footstep_concrete_001.ogg", {}), (KENNEY_IMPACT + "footstep_concrete_002.ogg", {})])
    mat("stone", "land", [(KENNEY_IMPACT + "footstep_concrete_002.ogg", {"pitch": 0.90}), (KENNEY_IMPACT + "footstep_concrete_003.ogg", {"pitch": 0.90}), (KENNEY_IMPACT + "footstep_concrete_004.ogg", {"pitch": 0.90})])

    # Dirt (cohesive earthy crumbly/dirt-footstep variations; no generic node thuds)
    mat("dirt", "hit", [("default_dig_crumbly.ogg", {"pitch": 1.00}), ("default_dig_crumbly.ogg", {"pitch": 0.95}), ("default_dig_crumbly.ogg", {"pitch": 1.04})])
    mat("dirt", "break", [("default_dig_crumbly.ogg", {"pitch": 0.88}), ("default_dig_crumbly.ogg", {"pitch": 0.93}), ("default_dig_crumbly.ogg", {"pitch": 0.84})])
    mat("dirt", "place", [("default_dirt_footstep.1.ogg", {"pitch": 0.94, "trim_trail": True}), ("default_dirt_footstep.2.ogg", {"pitch": 0.94, "trim_trail": True}), ("default_dig_crumbly.ogg", {"pitch": 0.92})])
    mat("dirt", "step", [("default_dirt_footstep.1.ogg", {"trim_trail": True}), ("default_dirt_footstep.2.ogg", {"trim_trail": True}), ("default_dirt_footstep.1.ogg", {"pitch": 0.96, "trim_trail": True})])
    mat("dirt", "land", [("default_dirt_footstep.1.ogg", {"pitch": 0.93, "trim_trail": True}), ("default_dirt_footstep.2.ogg", {"pitch": 0.93, "trim_trail": True}), ("default_dirt_footstep.1.ogg", {"pitch": 0.89, "trim_trail": True})])

    # Grass (cohesive crumbly turf break + crisp Kenney grass footsteps/placement)
    mat("grass", "hit", [("default_dig_crumbly.ogg", {"pitch": 1.02}), ("default_dig_crumbly.ogg", {"pitch": 1.07}), ("default_dig_crumbly.ogg", {"pitch": 0.97})])
    mat("grass", "break", [("default_dig_crumbly.ogg", {"pitch": 0.91}), ("default_dig_crumbly.ogg", {"pitch": 0.96}), ("default_dig_crumbly.ogg", {"pitch": 0.87})])
    mat("grass", "place", [(KENNEY_IMPACT + "footstep_grass_000.ogg", {"pitch": 0.96, "trim_trail": True, "max_s": 0.30, "fade_out_s": 0.06}), (KENNEY_IMPACT + "footstep_grass_001.ogg", {"pitch": 1.00, "trim_trail": True, "max_s": 0.30, "fade_out_s": 0.06}), (KENNEY_IMPACT + "footstep_grass_002.ogg", {"pitch": 0.92, "trim_trail": True, "max_s": 0.30, "fade_out_s": 0.06})])
    mat("grass", "step", [(KENNEY_IMPACT + "footstep_grass_000.ogg", {"trim_trail": True, "max_s": 0.35, "fade_out_s": 0.06, "peak_db": -3.5}), (KENNEY_IMPACT + "footstep_grass_001.ogg", {"trim_trail": True, "max_s": 0.35, "fade_out_s": 0.06, "peak_db": -3.5}), (KENNEY_IMPACT + "footstep_grass_002.ogg", {"trim_trail": True, "max_s": 0.35, "fade_out_s": 0.06, "peak_db": -3.5})])
    mat("grass", "land", [(KENNEY_IMPACT + "footstep_grass_002.ogg", {"pitch": 0.92, "trim_trail": True, "max_s": 0.35, "fade_out_s": 0.06}), (KENNEY_IMPACT + "footstep_grass_003.ogg", {"pitch": 0.92, "trim_trail": True, "max_s": 0.35, "fade_out_s": 0.06}), (KENNEY_IMPACT + "footstep_grass_004.ogg", {"pitch": 0.92, "trim_trail": True, "max_s": 0.35, "fade_out_s": 0.06})])

    # Wood (Kenney solid wood placement + hollow wood footsteps)
    mat("wood", "hit", [("default_dig_choppy.1.ogg", {}), ("default_dig_choppy.2.ogg", {}), ("default_dig_choppy.3.ogg", {})])
    mat("wood", "break", [("default_dig_choppy.1.ogg", {"pitch": 0.90}), ("default_dig_choppy.2.ogg", {"pitch": 0.90}), ("default_dig_choppy.3.ogg", {"pitch": 0.90})])
    mat("wood", "place", [(KENNEY_IMPACT + "impactWood_light_002.ogg", {"pitch": 0.96, "trim_trail": True}), (KENNEY_IMPACT + "impactWood_light_003.ogg", {"pitch": 1.00, "trim_trail": True}), (KENNEY_IMPACT + "impactWood_light_004.ogg", {"pitch": 0.92, "trim_trail": True})])
    mat("wood", "step", [(KENNEY_IMPACT + "footstep_wood_000.ogg", {}), (KENNEY_IMPACT + "footstep_wood_001.ogg", {}), (KENNEY_IMPACT + "footstep_wood_002.ogg", {})])
    mat("wood", "land", [(KENNEY_IMPACT + "footstep_wood_002.ogg", {"pitch": 0.90}), (KENNEY_IMPACT + "footstep_wood_003.ogg", {"pitch": 0.90}), (KENNEY_IMPACT + "footstep_wood_004.ogg", {"pitch": 0.90})])

    # Sand
    mat("sand", "hit", [("default_sand_footstep.1.ogg", {"pitch": 1.06}), ("default_sand_footstep.2.ogg", {"pitch": 1.06}), ("default_sand_footstep.3.ogg", {"pitch": 1.06})])
    mat("sand", "break", [("default_sand_footstep.1.ogg", {"pitch": 0.94}), ("default_sand_footstep.2.ogg", {"pitch": 0.94}), ("default_sand_footstep.3.ogg", {"pitch": 0.94})])
    mat("sand", "place", [("default_sand_footstep.1.ogg", {"pitch": 0.97}), ("default_sand_footstep.2.ogg", {"pitch": 0.97}), ("default_sand_footstep.3.ogg", {"pitch": 0.97})])
    mat("sand", "step", [("default_sand_footstep.1.ogg", {}), ("default_sand_footstep.2.ogg", {}), ("default_sand_footstep.3.ogg", {})])
    mat("sand", "land", [("default_sand_footstep.1.ogg", {"pitch": 0.92}), ("default_sand_footstep.2.ogg", {"pitch": 0.92}), ("default_sand_footstep.3.ogg", {"pitch": 0.92})])

    # Gravel
    mat("gravel", "hit", [("default_gravel_dig.1.ogg", {}), ("default_gravel_dig.2.ogg", {}), ("default_gravel_dig.1.ogg", {"pitch": 1.05})])
    mat("gravel", "break", [("default_gravel_dug.1.ogg", {}), ("default_gravel_dug.2.ogg", {}), ("default_gravel_dug.3.ogg", {})])
    mat("gravel", "place", [("default_gravel_footstep.1.ogg", {}), ("default_gravel_footstep.2.ogg", {}), ("default_gravel_footstep.4.ogg", {})])
    mat("gravel", "step", [("default_gravel_footstep.1.ogg", {}), ("default_gravel_footstep.2.ogg", {}), ("default_gravel_footstep.3.ogg", {})])
    mat("gravel", "land", [("default_gravel_footstep.2.ogg", {"pitch": 0.94}), ("default_gravel_footstep.3.ogg", {"pitch": 0.94}), ("default_gravel_footstep.4.ogg", {"pitch": 0.94})])

    # Glass
    mat("glass", "hit", [("default_glass_footstep.ogg", {"pitch": 1.05}), ("default_glass_footstep.ogg", {"pitch": 1.00}), ("default_glass_footstep.ogg", {"pitch": 0.95})])
    mat("glass", "break", [("default_break_glass.1.ogg", {}), ("default_break_glass.2.ogg", {}), ("default_break_glass.3.ogg", {})])
    mat("glass", "place", [(KENNEY_IMPACT + "impactGlass_light_000.ogg", {"trim_trail": True}), (KENNEY_IMPACT + "impactGlass_light_001.ogg", {"trim_trail": True}), (KENNEY_IMPACT + "impactGlass_light_002.ogg", {"trim_trail": True})])
    mat("glass", "step", [("default_glass_footstep.ogg", {"pitch": 1.00}), ("default_glass_footstep.ogg", {"pitch": 1.04}), ("default_glass_footstep.ogg", {"pitch": 0.96})])
    mat("glass", "land", [("default_glass_footstep.ogg", {"pitch": 0.93}), ("default_glass_footstep.ogg", {"pitch": 0.97}), ("default_glass_footstep.ogg", {"pitch": 0.90})])

    # Metal
    mat("metal", "hit", [("default_dig_metal.ogg", {"pitch": 1.00}), ("default_dig_metal.ogg", {"pitch": 1.04}), ("default_dig_metal.ogg", {"pitch": 0.96})])
    mat("metal", "break", [("default_dug_metal.1.ogg", {}), ("default_dug_metal.2.ogg", {}), ("default_dug_metal.1.ogg", {"pitch": 0.95})])
    mat("metal", "place", [("default_place_node_metal.1.ogg", {}), ("default_place_node_metal.2.ogg", {}), ("default_place_node_metal.1.ogg", {"pitch": 1.04})])
    mat("metal", "step", [("default_metal_footstep.1.ogg", {}), ("default_metal_footstep.2.ogg", {}), ("default_metal_footstep.3.ogg", {})])
    mat("metal", "land", [("default_metal_footstep.1.ogg", {"pitch": 0.93}), ("default_metal_footstep.2.ogg", {"pitch": 0.93}), ("default_metal_footstep.3.ogg", {"pitch": 0.93})])

    # Wool (Kenney Impact + RPG Audio replacing the last synthesized block material)
    mat("wool", "hit", [(KENNEY_IMPACT + "impactSoft_medium_000.ogg", {}), (KENNEY_IMPACT + "impactSoft_medium_001.ogg", {}), (KENNEY_IMPACT + "impactSoft_medium_002.ogg", {})])
    mat("wool", "break", [(KENNEY_RPG + "cloth1.ogg", {"trim_trail": True}), (KENNEY_RPG + "cloth2.ogg", {"trim_trail": True}), (KENNEY_RPG + "cloth3.ogg", {"trim_trail": True})])
    mat("wool", "place", [(KENNEY_IMPACT + "impactSoft_medium_003.ogg", {}), (KENNEY_IMPACT + "impactSoft_medium_004.ogg", {}), (KENNEY_RPG + "cloth4.ogg", {"trim_trail": True})])
    mat("wool", "step", [(KENNEY_IMPACT + "footstep_carpet_000.ogg", {}), (KENNEY_IMPACT + "footstep_carpet_001.ogg", {}), (KENNEY_IMPACT + "footstep_carpet_002.ogg", {})])
    mat("wool", "land", [(KENNEY_IMPACT + "footstep_carpet_003.ogg", {"pitch": 0.92}), (KENNEY_IMPACT + "footstep_carpet_004.ogg", {"pitch": 0.92}), (KENNEY_IMPACT + "impactSoft_heavy_000.ogg", {"pitch": 0.96, "trim_trail": True})])

    # Leaves (cohesive snappy foliage + crisp Kenney grass footsteps)
    mat("leaves", "hit", [("default_dig_snappy.ogg", {"pitch": 1.00}), ("default_dig_snappy.ogg", {"pitch": 1.05}), ("default_dig_snappy.ogg", {"pitch": 0.95})])
    mat("leaves", "break", [("default_dig_snappy.ogg", {"pitch": 0.94}), ("default_dig_snappy.ogg", {"pitch": 0.90}), ("default_dig_snappy.ogg", {"pitch": 0.98})])
    mat("leaves", "place", [("default_dig_snappy.ogg", {"pitch": 1.04}), ("default_dig_snappy.ogg", {"pitch": 1.08}), ("default_dig_snappy.ogg", {"pitch": 0.99})])
    mat("leaves", "step", [(KENNEY_IMPACT + "footstep_grass_000.ogg", {"pitch": 1.10, "trim_trail": True, "max_s": 0.30, "fade_out_s": 0.06, "peak_db": -3.5}), (KENNEY_IMPACT + "footstep_grass_001.ogg", {"pitch": 1.10, "trim_trail": True, "max_s": 0.30, "fade_out_s": 0.06, "peak_db": -3.5}), (KENNEY_IMPACT + "footstep_grass_002.ogg", {"pitch": 1.10, "trim_trail": True, "max_s": 0.30, "fade_out_s": 0.06, "peak_db": -3.5})])
    mat("leaves", "land", [(KENNEY_IMPACT + "footstep_grass_002.ogg", {"pitch": 1.02, "trim_trail": True, "max_s": 0.30, "fade_out_s": 0.06}), (KENNEY_IMPACT + "footstep_grass_003.ogg", {"pitch": 1.02, "trim_trail": True, "max_s": 0.30, "fade_out_s": 0.06}), (KENNEY_IMPACT + "footstep_grass_004.ogg", {"pitch": 1.02, "trim_trail": True, "max_s": 0.30, "fade_out_s": 0.06})])

    # Plant (cohesive snappy plant break/place + crisp Kenney grass footsteps)
    mat("plant", "hit", [("default_dig_snappy.ogg", {"pitch": 1.06}), ("default_dig_snappy.ogg", {"pitch": 1.00}), ("default_dig_snappy.ogg", {"pitch": 0.96})])
    mat("plant", "break", [("default_dig_snappy.ogg", {"pitch": 0.96}), ("default_dig_snappy.ogg", {"pitch": 1.00}), ("default_dig_snappy.ogg", {"pitch": 1.06})])
    mat("plant", "place", [("default_dig_snappy.ogg", {"pitch": 1.08}), ("default_dig_snappy.ogg", {"pitch": 1.12}), ("default_dig_snappy.ogg", {"pitch": 1.03})])
    mat("plant", "step", [(KENNEY_IMPACT + "footstep_grass_000.ogg", {"pitch": 1.14, "trim_trail": True, "max_s": 0.28, "fade_out_s": 0.06, "peak_db": -3.8}), (KENNEY_IMPACT + "footstep_grass_001.ogg", {"pitch": 1.14, "trim_trail": True, "max_s": 0.28, "fade_out_s": 0.06, "peak_db": -3.8}), (KENNEY_IMPACT + "footstep_grass_002.ogg", {"pitch": 1.14, "trim_trail": True, "max_s": 0.28, "fade_out_s": 0.06, "peak_db": -3.8})])
    mat("plant", "land", [(KENNEY_IMPACT + "footstep_grass_002.ogg", {"pitch": 1.06, "trim_trail": True, "max_s": 0.28, "fade_out_s": 0.06}), (KENNEY_IMPACT + "footstep_grass_003.ogg", {"pitch": 1.06, "trim_trail": True, "max_s": 0.28, "fade_out_s": 0.06}), (KENNEY_IMPACT + "footstep_grass_004.ogg", {"pitch": 1.06, "trim_trail": True, "max_s": 0.28, "fade_out_s": 0.06})])

    # Snow (Kenney crisp snow crunch footsteps; Minetest snow hit/break/place)
    mat("snow", "hit", [("default_snow_footstep.1.ogg", {"pitch": 1.05}), ("default_snow_footstep.2.ogg", {"pitch": 1.05}), ("default_snow_footstep.3.ogg", {"pitch": 1.05})])
    mat("snow", "break", [("default_snow_footstep.3.ogg", {"pitch": 0.95}), ("default_snow_footstep.4.ogg", {"pitch": 0.95}), ("default_snow_footstep.5.ogg", {"pitch": 0.95})])
    mat("snow", "place", [("default_snow_footstep.1.ogg", {}), ("default_snow_footstep.4.ogg", {}), ("default_snow_footstep.5.ogg", {})])
    mat("snow", "step", [(KENNEY_IMPACT + "footstep_snow_000.ogg", {"trim_trail": True}), (KENNEY_IMPACT + "footstep_snow_001.ogg", {"trim_trail": True}), (KENNEY_IMPACT + "footstep_snow_002.ogg", {"trim_trail": True})])
    mat("snow", "land", [(KENNEY_IMPACT + "footstep_snow_002.ogg", {"pitch": 0.92, "trim_trail": True}), (KENNEY_IMPACT + "footstep_snow_003.ogg", {"pitch": 0.92, "trim_trail": True}), (KENNEY_IMPACT + "footstep_snow_004.ogg", {"pitch": 0.92, "trim_trail": True})])

    # Ice
    mat("ice", "hit", [("default_ice_dig.1.ogg", {}), ("default_ice_dig.2.ogg", {}), ("default_ice_dig.3.ogg", {})])
    mat("ice", "break", [("default_ice_dug.ogg", {"pitch": 1.00}), ("default_ice_dug.ogg", {"pitch": 1.04}), ("default_ice_dug.ogg", {"pitch": 0.96})])
    mat("ice", "place", [("default_ice_footstep.1.ogg", {"pitch": 0.96}), ("default_ice_footstep.2.ogg", {"pitch": 0.96}), ("default_ice_dig.1.ogg", {"pitch": 0.95})])
    mat("ice", "step", [("default_ice_footstep.1.ogg", {}), ("default_ice_footstep.2.ogg", {}), ("default_ice_footstep.3.ogg", {})])
    mat("ice", "land", [("default_ice_footstep.1.ogg", {"pitch": 0.94}), ("default_ice_footstep.2.ogg", {"pitch": 0.94}), ("default_ice_footstep.3.ogg", {"pitch": 0.94})])

    # Interface (all 7 groups replaced with Kenney Interface / RPG / Impact CC0)
    jobs += [
        ("Interface/click-0.wav", KENNEY_IFACE + "click_001.ogg", {"pitch": 1.00, "trim_trail": True}),
        ("Interface/click-1.wav", KENNEY_IFACE + "click_001.ogg", {"pitch": 1.06, "trim_trail": True}),
        ("Interface/inventoryopen-0.wav", KENNEY_RPG + "bookOpen.ogg", {"pitch": 1.00, "trim_trail": True}),
        ("Interface/inventoryopen-1.wav", KENNEY_RPG + "bookOpen.ogg", {"pitch": 1.05, "trim_trail": True}),
        ("Interface/inventoryclose-0.wav", KENNEY_RPG + "bookOpen.ogg", {"pitch": 0.84, "trim_trail": True, "max_s": 0.24, "fade_out_s": 0.04}),
        ("Interface/inventoryclose-1.wav", KENNEY_RPG + "bookOpen.ogg", {"pitch": 0.80, "trim_trail": True, "max_s": 0.24, "fade_out_s": 0.04}),
        ("Interface/inventorymove-0.wav", KENNEY_RPG + "handleSmallLeather.ogg", {"trim_trail": True, "max_s": 0.20, "fade_out_s": 0.04}),
        ("Interface/inventorymove-1.wav", KENNEY_RPG + "handleSmallLeather2.ogg", {"trim_trail": True, "max_s": 0.20, "fade_out_s": 0.04}),
        ("Interface/craft-0.wav", KENNEY_IMPACT + "impactWood_light_000.ogg", {"trim_trail": True}),
        ("Interface/craft-1.wav", KENNEY_IMPACT + "impactWood_light_001.ogg", {"trim_trail": True}),
        ("Interface/equip-0.wav", KENNEY_RPG + "beltHandle1.ogg", {"trim_trail": True}),
        ("Interface/equip-1.wav", KENNEY_RPG + "beltHandle2.ogg", {"trim_trail": True}),
        ("Interface/drop-0.wav", KENNEY_IFACE + "drop_002.ogg", {"pitch": 0.93, "trim_trail": True}),
        ("Interface/drop-1.wav", KENNEY_IFACE + "drop_002.ogg", {"trim_trail": True}),
    ]

    # Interactions (Minetest + Kenney RPG/Impact CC0)
    jobs += [
        ("Interactions/chestopen-0.wav", "default_chest_open.ogg", {"pitch": 1.00}),
        ("Interactions/chestopen-1.wav", "default_chest_open.ogg", {"pitch": 1.03}),
        ("Interactions/chestclose-0.wav", "default_chest_close.ogg", {"pitch": 1.00}),
        ("Interactions/chestclose-1.wav", "default_chest_close.ogg", {"pitch": 0.97}),
        ("Interactions/toolbreak-0.wav", "default_tool_breaks.1.ogg", {}),
        ("Interactions/toolbreak-1.wav", "default_tool_breaks.2.ogg", {}),
        ("Interactions/fizz-0.wav", "default_cool_lava.1.ogg", {}),
        ("Interactions/fizz-1.wav", "default_cool_lava.2.ogg", {}),
        ("Interactions/till-0.wav", "default_dig_crumbly.ogg", {"pitch": 0.96}),
        ("Interactions/till-1.wav", "default_dirt_footstep.1.ogg", {"pitch": 1.06, "trim_trail": True}),
        ("Interactions/plant-0.wav", "default_dig_snappy.ogg", {"pitch": 1.04}),
        ("Interactions/plant-1.wav", "default_dig_snappy.ogg", {"pitch": 1.10}),
        ("Interactions/dooropen-0.wav", KENNEY_RPG + "doorOpen_1.ogg", {"trim_trail": True}),
        ("Interactions/dooropen-1.wav", KENNEY_RPG + "doorOpen_2.ogg", {"trim_trail": True}),
        ("Interactions/doorclose-0.wav", KENNEY_RPG + "doorClose_1.ogg", {"trim_trail": True}),
        ("Interactions/doorclose-1.wav", KENNEY_RPG + "doorClose_2.ogg", {"trim_trail": True}),
        ("Interactions/gateopen-0.wav", KENNEY_RPG + "creak1.ogg", {"trim_trail": True, "max_s": 0.45, "fade_out_s": 0.08, "pitch": 1.12}),
        ("Interactions/gateopen-1.wav", KENNEY_RPG + "creak2.ogg", {"trim_trail": True, "max_s": 0.45, "fade_out_s": 0.08, "pitch": 1.12}),
        ("Interactions/gateclose-0.wav", KENNEY_RPG + "doorClose_3.ogg", {"trim_trail": True, "pitch": 1.12}),
        ("Interactions/gateclose-1.wav", KENNEY_RPG + "doorClose_4.ogg", {"trim_trail": True, "pitch": 1.12}),
        ("Interactions/swing-0.wav", KENNEY_RPG + "knifeSlice.ogg", {"trim_trail": True, "max_s": 0.30, "fade_out_s": 0.06}),
        ("Interactions/swing-1.wav", KENNEY_RPG + "knifeSlice2.ogg", {"trim_trail": True, "max_s": 0.30, "fade_out_s": 0.06}),
        ("Interactions/shear-0.wav", KENNEY_RPG + "metalClick.ogg", {"trim_trail": True, "pitch": 1.12}),
        ("Interactions/shear-1.wav", KENNEY_RPG + "knifeSlice.ogg", {"trim_trail": True, "max_s": 0.22, "fade_out_s": 0.05, "pitch": 1.22}),
        ("Interactions/arrowhit-0.wav", KENNEY_IMPACT + "impactWood_medium_000.ogg", {"trim_trail": True}),
        ("Interactions/arrowhit-1.wav", KENNEY_IMPACT + "impactWood_medium_001.ogg", {"trim_trail": True}),
        ("Interactions/bowdraw-0.wav", KENNEY_RPG + "creak3.ogg", {"pitch": 1.00, "trim_trail": True}),
        ("Interactions/bowdraw-1.wav", KENNEY_RPG + "creak3.ogg", {"pitch": 1.06, "trim_trail": True}),
        ("Interactions/bowshoot-0.wav", KENNEY_RPG + "knifeSlice.ogg", {"pitch": 1.25, "trim_trail": True, "max_s": 0.25, "fade_out_s": 0.05}),
        ("Interactions/bowshoot-1.wav", KENNEY_RPG + "knifeSlice2.ogg", {"pitch": 1.25, "trim_trail": True, "max_s": 0.25, "fade_out_s": 0.05}),
        ("Interactions/ignite-0.wav", KENNEY_IMPACT + "impactMining_000.ogg", {"trim_trail": True, "max_s": 0.35, "fade_out_s": 0.07, "pitch": 1.18}),
        ("Interactions/ignite-1.wav", KENNEY_IMPACT + "impactMining_001.ogg", {"trim_trail": True, "max_s": 0.35, "fade_out_s": 0.07, "pitch": 1.18}),
        ("Interactions/smelt-0.wav", KENNEY_RPG + "metalLatch.ogg", {"trim_trail": True}),
        ("Interactions/smelt-1.wav", KENNEY_RPG + "metalClick.ogg", {"trim_trail": True}),
    ]

    # Player
    jobs += [
        ("Player/playerhurt-0.wav", "player_damage.ogg", {"pitch": 1.00}),
        ("Player/playerhurt-1.wav", "player_damage.ogg", {"pitch": 0.95}),
        ("Player/pickup-0.wav", KENNEY_IFACE + "drop_002.ogg", {"pitch": 1.38, "trim_trail": True}),
        ("Player/pickup-1.wav", KENNEY_IFACE + "drop_002.ogg", {"pitch": 1.48, "trim_trail": True}),
        ("Player/jump-0.wav", KENNEY_RPG + "cloth1.ogg", {"trim_trail": True, "max_s": 0.22, "fade_out_s": 0.05, "peak_db": -8.5}),
        ("Player/jump-1.wav", KENNEY_RPG + "cloth4.ogg", {"trim_trail": True, "max_s": 0.22, "fade_out_s": 0.05, "peak_db": -8.5}),
        ("Player/playerdeath-0.wav", KENNEY_IMPACT + "impactPunch_heavy_000.ogg", {"trim_trail": True}),
        ("Player/playerdeath-1.wav", KENNEY_IMPACT + "impactPunch_heavy_001.ogg", {"trim_trail": True}),
    ]

    # Water
    jobs += [
        ("Water/waterenter-0.wav", "default_water_footstep.1.ogg", {"trim_lead": True, "max_s": 0.65, "fade_out_s": 0.15}),
        ("Water/waterenter-1.wav", "default_water_footstep.2.ogg", {"trim_lead": True, "max_s": 0.65, "fade_out_s": 0.15}),
        ("Water/waterexit-0.wav", "default_water_footstep.3.ogg", {"trim_lead": True, "max_s": 0.55, "fade_out_s": 0.15, "pitch": 1.06}),
        ("Water/waterexit-1.wav", "default_water_footstep.2.ogg", {"trim_lead": True, "max_s": 0.55, "fade_out_s": 0.15, "pitch": 1.06}),
        ("Water/swim-0.wav", "default_water_footstep.1.ogg", {"trim_lead": True, "max_s": 0.40, "fade_out_s": 0.12, "pitch": 1.03}),
        ("Water/swim-1.wav", "default_water_footstep.3.ogg", {"trim_lead": True, "max_s": 0.40, "fade_out_s": 0.12, "pitch": 1.03}),
    ]

    # Skeleton (bones_rattle CC0 by congusbongus: normal pitch idles, pitched-up hurts, pitched-down deaths)
    jobs += [
        ("Mobs/skeleton/idle-0.wav", BONES_RATTLE + "6.ogg", {"pitch": 1.00, "trim_trail": True}),
        ("Mobs/skeleton/idle-1.wav", BONES_RATTLE + "0.ogg", {"pitch": 1.00, "trim_trail": True}),
        ("Mobs/skeleton/hurt-0.wav", BONES_RATTLE + "6.ogg", {"pitch": 1.24, "trim_trail": True}),
        ("Mobs/skeleton/hurt-1.wav", BONES_RATTLE + "0.ogg", {"pitch": 1.22, "trim_trail": True}),
        ("Mobs/skeleton/death-0.wav", BONES_RATTLE + "6.ogg", {"pitch": 0.72, "trim_trail": True}),
        ("Mobs/skeleton/death-1.wav", BONES_RATTLE + "0.ogg", {"pitch": 0.74, "trim_trail": True}),
    ]

    return jobs


def main() -> int:
    if not SOUNDS_DIR.is_dir():
        print(f"Sounds directory not found: {SOUNDS_DIR}", file=sys.stderr)
        return 1

    results = []
    for rel_out, src_name, kw in build_jobs():
        results.append(convert_one(rel_out, src_name, **kw))

    results.append(convert_loop("Ambient/firecrackle-0.wav", "default_furnace_active.ogg", start_s=0.2, duration_s=3.0, crossfade_s=0.12, peak_db=-3.5))
    results.append(convert_loop("Ambient/firecrackle-1.wav", "default_furnace_active.ogg", start_s=4.0, duration_s=3.0, crossfade_s=0.12, peak_db=-3.5))

    min_db = min(r[2] for r in results)
    max_db = max(r[2] for r in results)
    total_bytes = sum((SOUNDS_DIR / r[0]).stat().st_size for r in results)
    print(f"Converted {len(results)} mono 44.1 kHz PCM16 WAVs ({total_bytes:,} bytes); peak range [{min_db:.2f} dB, {max_db:.2f} dB].")
    bad = [r for r in results if not (-12.0 <= r[2] <= -2.0)]
    if bad:
        print(f"WARNING: {len(bad)} files outside [-12, -2] dB peak range: {bad[:10]}", file=sys.stderr)
        return 2
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
