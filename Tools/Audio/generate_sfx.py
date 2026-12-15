#!/usr/bin/env python3
# tako:run python3 Tools/Audio/generate_sfx.py
"""Procedurally synthesize the M0 placeholder sound effects.

All sounds are generated from scratch (sine/noise synthesis), so they carry no
third-party license. Output: Assets/_Project/Audio/*.wav (44.1 kHz, 16-bit mono).

Usage: python3 Tools/Audio/generate_sfx.py
Requires: numpy
"""
from __future__ import annotations

import pathlib
import wave

import numpy as np

SR = 44100
OUT = pathlib.Path(__file__).resolve().parents[2] / "Assets" / "_Project" / "Audio"


def t_axis(seconds: float) -> np.ndarray:
    return np.arange(int(SR * seconds)) / SR


def env_exp(t: np.ndarray, tau: float, attack: float = 0.0015) -> np.ndarray:
    a = np.clip(t / attack, 0.0, 1.0) if attack > 0 else 1.0
    return a * np.exp(-t / tau)


def sweep(t: np.ndarray, f0: float, f1: float, tau: float) -> np.ndarray:
    """Sine whose frequency glides exponentially from f0 to f1."""
    f = f1 + (f0 - f1) * np.exp(-t / tau)
    phase = 2 * np.pi * np.cumsum(f) / SR
    return np.sin(phase)


def lowpass(x: np.ndarray, cutoff) -> np.ndarray:
    """One-pole low-pass. cutoff may be a scalar or a per-sample array (Hz)."""
    cutoff = np.broadcast_to(np.asarray(cutoff, dtype=float), x.shape)
    alpha = 1.0 - np.exp(-2 * np.pi * cutoff / SR)
    y = np.empty_like(x)
    acc = 0.0
    for i in range(len(x)):
        acc += alpha[i] * (x[i] - acc)
        y[i] = acc
    return y


def highpass(x: np.ndarray, cutoff: float) -> np.ndarray:
    return x - lowpass(x, cutoff)


def normalize(x: np.ndarray, peak: float = 0.89) -> np.ndarray:
    m = np.max(np.abs(x))
    return x if m == 0 else x * (peak / m)


def fade_out(x: np.ndarray, seconds: float = 0.01) -> np.ndarray:
    n = min(len(x), int(SR * seconds))
    x = x.copy()
    x[-n:] *= np.linspace(1.0, 0.0, n)
    return x


def write(name: str, x: np.ndarray, peak: float = 0.89) -> None:
    x = fade_out(normalize(np.tanh(x * 1.2), peak))
    pcm = (x * 32767).astype(np.int16)
    OUT.mkdir(parents=True, exist_ok=True)
    with wave.open(str(OUT / f"{name}.wav"), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())
    print(f"wrote {name}.wav ({len(x) / SR:.2f}s)")


def shot(rng: np.random.Generator) -> np.ndarray:
    """Heavy machine-gun report: click + noise body + low thump."""
    t = t_axis(0.24)
    noise = rng.uniform(-1, 1, len(t))
    click = highpass(noise, 3000) * env_exp(t, 0.004, attack=0.0002) * 0.9
    body = lowpass(noise, 2600 * np.exp(-t / 0.05) + 400) * env_exp(t, 0.035) * 1.6
    thump = sweep(t, 190 * rng.uniform(0.95, 1.05), 52, 0.025) * env_exp(t, 0.06) * 1.3
    tail = lowpass(noise, 700) * env_exp(t, 0.09) * 0.5
    return click + body + thump + tail


def hit(rng: np.random.Generator) -> np.ndarray:
    """Metallic 'tink' for a bullet hitting a robot."""
    t = t_axis(0.11)
    base = rng.uniform(0.94, 1.06)
    partials = [(2350, 1.0), (3710, 0.7), (5230, 0.5), (7900, 0.25)]
    ring = sum(a * np.sin(2 * np.pi * f * base * t + rng.uniform(0, 6.28)) for f, a in partials)
    noise = highpass(rng.uniform(-1, 1, len(t)), 2500) * env_exp(t, 0.006, attack=0.0002)
    knock = sweep(t, 600, 180, 0.01) * env_exp(t, 0.012) * 0.8
    return ring * env_exp(t, 0.022, attack=0.0003) * 0.6 + noise * 0.8 + knock


def explode(rng: np.random.Generator) -> np.ndarray:
    """Punchy robot explosion: pop + boom + crackling debris."""
    t = t_axis(1.0)
    noise = rng.uniform(-1, 1, len(t))
    boom = sweep(t, 120 * rng.uniform(0.9, 1.1), 34, 0.09) * env_exp(t, 0.28, attack=0.002) * 1.6
    roar = lowpass(noise, 4500 * np.exp(-t / 0.12) + 250) * env_exp(t, 0.32, attack=0.001) * 1.7
    pop = highpass(noise, 1800) * env_exp(t, 0.012, attack=0.0002) * 1.2
    crackle = np.zeros_like(t)
    for _ in range(36):
        start = int(SR * rng.uniform(0.04, 0.6) ** 1.6)
        length = int(SR * rng.uniform(0.002, 0.006))
        seg = rng.uniform(-1, 1, length) * np.exp(-np.arange(length) / (length / 3))
        end = min(len(t), start + length)
        crackle[start:end] += seg[: end - start] * rng.uniform(0.2, 0.6)
    crackle = highpass(crackle, 1200) * np.exp(-t / 0.45)
    return boom + roar + pop + crackle


def kill_pop(rng: np.random.Generator) -> np.ndarray:
    """Bright festival 'pon!' layered on top of the explosion."""
    t = t_axis(0.32)
    f = 1046.5 * rng.uniform(0.98, 1.02)
    tone = sweep(t, f * 1.5, f, 0.012)
    tone2 = sweep(t, f * 3.0, f * 2.0, 0.012) * 0.35
    bell = np.sin(2 * np.pi * f * 2.76 * t) * 0.18
    return (tone + tone2 + bell) * env_exp(t, 0.07, attack=0.001)


def shell(rng: np.random.Generator) -> np.ndarray:
    """Tiny brass casing clink."""
    t = t_axis(0.16)
    base = rng.uniform(0.9, 1.12)
    ring = (np.sin(2 * np.pi * 4300 * base * t) + 0.6 * np.sin(2 * np.pi * 6650 * base * t)
            + 0.3 * np.sin(2 * np.pi * 9100 * base * t))
    second = np.zeros_like(t)
    d = int(SR * rng.uniform(0.045, 0.07))
    second[d:] = ring[: len(t) - d] * 0.45 * np.exp(-t[: len(t) - d] / 0.02)
    return ring * env_exp(t, 0.025, attack=0.0002) + second


def hurt(rng: np.random.Generator) -> np.ndarray:
    """Player gets body-slammed: dull thud + short buzz."""
    t = t_axis(0.4)
    thud = sweep(t, 140, 45, 0.04) * env_exp(t, 0.12) * 1.4
    buzz = np.sign(np.sin(2 * np.pi * 92 * t)) * env_exp(t, 0.09) * 0.35
    noise = lowpass(rng.uniform(-1, 1, len(t)), 900) * env_exp(t, 0.05) * 0.8
    return thud + buzz + noise


def chime(notes: list[float], step: float, length: float, tau: float) -> np.ndarray:
    t = t_axis(length)
    out = np.zeros_like(t)
    for i, f in enumerate(notes):
        start = int(SR * step * i)
        tt = t[: len(t) - start]
        tone = (np.sin(2 * np.pi * f * tt) + 0.4 * np.sin(2 * np.pi * f * 2 * tt)
                + 0.15 * np.sin(2 * np.pi * f * 3.01 * tt))
        out[start:] += tone * env_exp(tt, tau, attack=0.002)
    return out


def main() -> None:
    rng = np.random.default_rng(20261215)
    for i in range(3):
        write(f"sfx_shot_{i}", shot(rng), 0.85)
    for i in range(3):
        write(f"sfx_hit_{i}", hit(rng), 0.7)
    for i in range(3):
        write(f"sfx_explode_{i}", explode(rng), 0.9)
    write("sfx_kill_pop", kill_pop(rng), 0.6)
    for i in range(3):
        write(f"sfx_shell_{i}", shell(rng), 0.45)
    write("sfx_hurt", hurt(rng), 0.85)
    write("sfx_wave_start", chime([1046.5, 1318.5, 1568.0, 2093.0], 0.09, 0.9, 0.18), 0.7)
    write("sfx_game_over", chime([784.0, 659.3, 523.3, 392.0], 0.16, 1.4, 0.3), 0.75)


if __name__ == "__main__":
    main()
