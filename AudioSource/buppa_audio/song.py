"""ループ BGM 用のシーケンサとミキサ。

すべての発音・残響・ディレイ・コンプは「円環」として処理する：ループ末尾からはみ出した音は先頭に
回り込んで足され、状態を持つ処理は 2〜3 周ぶん並べて中央を切り出す。これでループの継ぎ目は、
曲の途中のどの位置とも同じように連続する。
"""
from __future__ import annotations

import numpy as np

from . import dsp
from .dsp import SR, n_of

NOTE_BASE = {"C": 0, "D": 2, "E": 4, "F": 5, "G": 7, "A": 9, "B": 11}


def N(name: str) -> int:
    """'D5' / 'Bb3' / 'C#6' → MIDI 番号。"""
    letter = name[0]
    i = 1
    acc = 0
    while i < len(name) and name[i] in "#b":
        acc += 1 if name[i] == "#" else -1
        i += 1
    octv = int(name[i:])
    return 12 * (octv + 1) + NOTE_BASE[letter] + acc


def circ(fn, x: np.ndarray, reps: int = 3) -> np.ndarray:
    """状態を持つ処理 fn を円環として適用する（reps 周並べて中央の 1 周を返す）。"""
    L = x.shape[-1]
    tiled = np.concatenate([x] * reps, axis=-1)
    y = fn(tiled)
    mid = reps // 2
    return y[..., mid * L:(mid + 1) * L]


def circ_convolve(x: np.ndarray, ir: np.ndarray) -> np.ndarray:
    """円環畳み込み（残響の尾をループ先頭に回り込ませる）。"""
    L = x.shape[-1]
    y = dsp.convolve(x, ir)
    out = np.zeros((2, L))
    for s in range(0, y.shape[-1], L):
        seg = y[:, s:s + L]
        out[:, :seg.shape[-1]] += seg
    return out


class Song:
    def __init__(self, name: str, bpm: float, bars: int, seed: int, beats_per_bar: int = 4,
                 loop: bool = True):
        self.name = name
        self.bpm = bpm
        self.bars = bars
        self.bpb = beats_per_bar
        self.spb = 60.0 / bpm
        exact = bars * beats_per_bar * self.spb * SR
        self.L = int(round(exact))
        if loop:
            assert abs(exact - self.L) < 1e-6, f"{name}: ループ長が整数サンプルにならない ({exact})"
        self.loop = loop
        self.rng = np.random.default_rng(seed)
        self.buses: dict[str, np.ndarray] = {}
        self.kicks: list[float] = []  # サイドチェイン用のキックの時刻（拍）

    # ------------------------------------------------------------ 配置
    def bus(self, name: str) -> np.ndarray:
        if name not in self.buses:
            self.buses[name] = np.zeros((2, self.L))
        return self.buses[name]

    def smp(self, beat: float) -> int:
        return int(round(beat * self.spb * SR))

    def beat_of(self, bar: int, beat: float = 0.0) -> float:
        return bar * self.bpb + beat

    def place(self, bus: str, audio: np.ndarray, beat: float, gain: float = 1.0, pan: float = 0.0,
              jitter_ms: float = 0.0) -> None:
        if audio.ndim == 1:
            audio = dsp.pan(audio, pan)
        st = self.smp(beat)
        if jitter_ms:
            st += int(self.rng.normal(0, jitter_ms / 1000 * SR))
        if self.loop:
            dsp.mix_wrap(self.bus(bus), audio, st, gain)
        else:
            dsp.mix_into(self.bus(bus), audio, st, gain)

    def place_at_sample(self, bus: str, audio: np.ndarray, start: int, gain: float = 1.0, pan: float = 0.0):
        if audio.ndim == 1:
            audio = dsp.pan(audio, pan)
        if self.loop:
            dsp.mix_wrap(self.bus(bus), audio, start, gain)
        else:
            dsp.mix_into(self.bus(bus), audio, start, gain)

    # ------------------------------------------------------------ サイドチェイン
    def sidechain_curve(self, depth: float = 0.5, recover: float = 0.16) -> np.ndarray:
        L = self.L
        g = np.ones(L)
        k = n_of(recover * 2.5)
        t = np.arange(k) / SR
        shape = 1 - depth * np.exp(-((t / recover) ** 2) * 2.5)
        att = n_of(0.004)
        shape[:att] = 1 - depth * np.linspace(0, 1, att)  # 急な減衰はクリックになるので 4ms で入る
        for b in self.kicks:
            s = self.smp(b) % L
            idx = (s + np.arange(k)) % L if self.loop else s + np.arange(min(k, L - s))
            g[idx] = np.minimum(g[idx], shape[:len(idx)])
        return g


def mixdown(song: Song, targets: dict[str, float], sends: dict[str, float],
            sidechain: dict[str, float], ir_hall: np.ndarray, delay_bus: str | None = None,
            delay_beats: float = 0.75, delay_fb: float = 0.32, delay_mix: float = 0.18,
            master_lufs: float = -16.0, bus_eq: dict | None = None, glue: bool = True) -> np.ndarray:
    """バスごとに目標ラウドネスへ合わせ、残響・ディレイ・サイドチェインを掛けてマスタリングする。"""
    L = song.L
    proc = (lambda f, x: circ(f, x)) if song.loop else (lambda f, x: f(x))
    mix = np.zeros((2, L))
    send = np.zeros((2, L))
    levels = {}
    for name, x in song.buses.items():
        if name not in targets:
            raise KeyError(f"バス {name} の目標ラウドネスが無い")
        if np.max(np.abs(x)) < 1e-9:
            continue
        if bus_eq and name in bus_eq:
            for kind, f, q, g in bus_eq[name]:
                x = proc(lambda v, kind=kind, f=f, q=q, g=g: dsp.eq(v, kind, f, q, g), x)
        lv = dsp.integrated_lufs(x)
        gain = dsp.db(targets[name] - lv)
        x = x * gain
        if name in sidechain:
            x = x * song.sidechain_curve(sidechain[name])[None, :]
        if delay_bus == name:
            x = x + delay_mix * _pingpong(song, x, delay_beats, delay_fb)
        levels[name] = dsp.integrated_lufs(x)
        mix += x
        if sends.get(name, 0) > 0:
            send += x * sends[name]
    if np.max(np.abs(send)) > 0:
        if song.loop:
            wet = circ_convolve(send, ir_hall)
        else:
            wet = dsp.convolve(send, ir_hall)[:, :L]
        wet = proc(lambda v: dsp.hp(v, 180, 2), wet)
        mix += wet
    mix = proc(lambda v: dsp.hp(v, 28, 2), mix)
    if glue:
        lv = dsp.integrated_lufs(mix)
        mix = proc(lambda v: dsp.compress(v, thresh_db=lv + 4, ratio=2.0, attack=0.01,
                                          release=0.15, knee_db=6), mix)
    # 目標ラウドネスへ：リミッタ後に測り直して補正を繰り返す
    mix = mix * dsp.db(master_lufs - dsp.integrated_lufs(mix))
    for _ in range(5):
        lim = proc(lambda v: dsp.limiter(v, ceiling_db=-1.2, lookahead=0.003, release=0.06), mix)
        err = master_lufs - dsp.integrated_lufs(lim)
        if abs(err) < 0.05:
            break
        mix = mix * dsp.db(err)
    song.levels = levels
    return lim


def _pingpong(song: Song, x: np.ndarray, beats: float, fb: float) -> np.ndarray:
    """付点 8 分などのピンポン・ディレイ（円環）。帰還ごとに高域を少し削る。"""
    d = song.smp(beats)
    L = song.L
    out = np.zeros_like(x)
    lpf = (lambda v, f: circ(lambda u: dsp.lp(u, f, 1), v)) if song.loop else (lambda v, f: dsp.lp(v, f, 1))
    cur = lpf(np.mean(x, axis=0), 5000)
    for i in range(1, 7):
        shifted = np.roll(cur, d) if song.loop else np.concatenate((np.zeros(d), cur[:-d]))
        side = 0 if i % 2 == 1 else 1
        out[side] += shifted * (fb ** (i - 1))
        cur = lpf(shifted, 4500)
    return out
