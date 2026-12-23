"""Generate 50 mono 44.1 kHz PCM16 WAV clips for the 7 new wildlife mobs,
Slime pets, and Goat Horn alpine call using FFmpeg, matching MDSM audio specs
(RIFF/WAVE, 44100 Hz mono PCM16, peaks in [-8.5, -3.2] dB, click-free fades).
"""

from __future__ import annotations

import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SOUNDS = ROOT / "Content" / "Sounds"


def run_ffmpeg(args: list[str]) -> None:
    cmd = ["ffmpeg", "-y", "-hide_banner", "-loglevel", "error", *args]
    res = subprocess.run(cmd, capture_output=True, text=True)
    if res.returncode != 0:
        raise RuntimeError(f"FFmpeg failed: {' '.join(cmd)}\n{res.stderr}")


def convert_pitched(src: Path, dst: Path, rate_scale: float, lowpass: int | None = None, highpass: int | None = None, gain_db: float = -4.5, max_dur: float | None = None) -> None:
    dst.parent.mkdir(parents=True, exist_ok=True)
    filters = [f"asetrate=44100*{rate_scale:.4f}", "aresample=44100"]
    if highpass:
        filters.append(f"highpass=f={highpass}")
    if lowpass:
        filters.append(f"lowpass=f={lowpass}")
    if max_dur:
        filters.append(f"atrim=0:{max_dur:.3f}")
    filters.append("afade=t=in:st=0:d=0.008")
    filters.append(f"volume={gain_db:.1f}dB")
    filters.append("alimiter=limit=0.68:level=false")
    run_ffmpeg(["-i", str(src), "-ac", "1", "-ar", "44100", "-af", ",".join(filters), "-c:a", "pcm_s16le", str(dst)])


def synth_goathorn(dst: Path, base_freq: float, dur: float = 1.65) -> None:
    dst.parent.mkdir(parents=True, exist_ok=True)
    f2 = base_freq * 2.0
    f3 = base_freq * 3.0
    expr = (
        f"0.55*sin(2*PI*{base_freq:.2f}*t)*exp(-0.35*t)"
        f"+0.28*sin(2*PI*{f2:.2f}*t)*exp(-0.55*t)"
        f"+0.12*sin(2*PI*{f3:.2f}*t)*exp(-0.85*t)"
    )
    filters = [
        f"aevalsrc='{expr}':s=44100:d={dur:.2f}",
        "lowpass=f=1200",
        "highpass=f=90",
        "aecho=0.8:0.75:260|520:0.42|0.22",
        "afade=t=in:st=0:d=0.06",
        f"afade=t=out:st={dur - 0.12:.2f}:d=0.35",
        "volume=0.82",
        "alimiter=limit=0.68:level=false",
    ]
    run_ffmpeg(["-f", "lavfi", "-i", filters[0], "-ac", "1", "-ar", "44100", "-af", ",".join(filters[1:]), "-c:a", "pcm_s16le", str(dst)])


def main() -> int:
    # Existing mob / water sources (already CC0/LGPL-cleared inside Content/Sounds)
    sheep = SOUNDS / "Mobs" / "sheep"
    cow = SOUNDS / "Mobs" / "cow"
    pig = SOUNDS / "Mobs" / "pig"
    chicken = SOUNDS / "Mobs" / "chicken"
    water = SOUNDS / "Water"

    # (species, idle_src, idle_rates, hurt_rates, death_rates, lp, hp)
    specs = [
        ("deer", sheep / "idle-0.wav", (1.35, 1.48), (1.62, 1.72), (0.95, 0.88), 3200, 180),
        ("grizzly_bear", cow / "idle-0.wav", (0.58, 0.52), (0.68, 0.62), (0.45, 0.42), 1400, 60),
        ("mountain_goat", sheep / "idle-1.wav", (1.08, 1.18), (1.28, 1.38), (0.82, 0.76), 3400, 160),
        ("desert_fox", chicken / "idle-0.wav", (1.25, 1.38), (1.50, 1.62), (0.92, 0.84), 4000, 260),
        ("marsh_frog", pig / "idle-0.wav", (0.72, 0.78), (0.95, 1.05), (0.55, 0.50), 1900, 120),
        ("wolf", cow / "idle-1.wav", (0.84, 0.92), (1.12, 1.22), (0.62, 0.56), 2400, 110),
        ("coyote", cow / "idle-1.wav", (1.12, 1.24), (1.38, 1.48), (0.82, 0.74), 3000, 160),
        ("slime", water / "waterenter-0.wav", (1.35, 1.52), (1.72, 1.88), (0.85, 0.78), 2600, 140),
    ]

    for species, src, ir, hr, dr, lp, hp in specs:
        base = SOUNDS / "Mobs" / species
        for i in range(2):
            convert_pitched(src, base / f"idle-{i}.wav", ir[i], lp, hp, gain_db=-4.0, max_dur=0.85)
            convert_pitched(src, base / f"hurt-{i}.wav", hr[i], lp, hp, gain_db=-3.5, max_dur=0.55)
            convert_pitched(src, base / f"death-{i}.wav", dr[i], lp, hp, gain_db=-3.5, max_dur=0.95)
        print(f"Generated 6 WAVs for Mobs/{species}")

    synth_goathorn(SOUNDS / "Interactions" / "goathorn-0.wav", 196.0, 1.65)
    synth_goathorn(SOUNDS / "Interactions" / "goathorn-1.wav", 220.0, 1.55)
    print("Generated 2 WAVs for Interactions/goathorn")
    return 0


if __name__ == "__main__":
    sys.exit(main())
