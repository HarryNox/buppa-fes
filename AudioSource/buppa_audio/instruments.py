"""楽器：和楽器（和太鼓・締太鼓・鉦・篠笛・三味線風撥弦）と、ロック／EDM の楽器。

各関数は 1 音ぶんのモノラル配列（または (2, n) のステレオ）を返す。
"""
from __future__ import annotations

import numpy as np

from . import dsp
from .dsp import SR, n_of, midi_hz


# ================================================================ 和太鼓
def taiko(rng: np.random.Generator, vel: float = 1.0, f0: float = 72.0, dur: float = 1.4,
          rim: float = 0.0) -> np.ndarray:
    """長胴太鼓の「ドン」。膜の非整数倍音、打撃直後の音程の下がり、皮の打撃音。"""
    n = n_of(dur)
    t = np.arange(n) / SR
    # 張力変調：叩いた瞬間は音程が高く、すぐ落ち着く
    bend = 1 + 0.32 * vel * np.exp(-t / 0.035) + 0.04 * np.exp(-t / 0.25)
    out = np.zeros(n)
    modes = [(1.0, 1.0, 0.95), (1.59, 0.45, 0.45), (2.14, 0.28, 0.3), (2.30, 0.22, 0.25),
             (2.65, 0.14, 0.18), (2.92, 0.10, 0.15), (3.50, 0.07, 0.1), (4.06, 0.05, 0.07)]
    for ratio, amp, dec in modes:
        fr = f0 * ratio * (1 + rng.uniform(-0.006, 0.006))
        out += amp * dsp.sine(fr * bend, n, rng.random()) * dsp.env_exp(n, dec * dur, 0.0008)
    # 胴の共鳴（低いうなり）
    out += 0.35 * dsp.sine(f0 * 0.5 * (1 + 0.1 * np.exp(-t / 0.05)), n) * dsp.env_exp(n, 0.55 * dur, 0.004)
    # 撥が皮を叩く音
    nz = dsp.white(n, rng)
    slap = dsp.bp(nz, 180, 1600, 2) * dsp.env_exp(n, 0.05, 0.0004)
    out += 0.9 * vel * slap
    crack = dsp.bp(nz, 2000, 6000, 2) * dsp.env_exp(n, 0.012, 0.0002)
    out += 0.25 * vel * crack
    if rim > 0:
        out += rim * taiko_ka(rng, vel, dur=min(dur, 0.25), n_out=n)
    out = dsp.softclip(out * 0.8 * (0.6 + 0.4 * vel), 1.3)
    return dsp.fade(out * vel, 0.0, 0.05)


def taiko_ka(rng: np.random.Generator, vel: float = 1.0, dur: float = 0.25,
             n_out: int | None = None) -> np.ndarray:
    """太鼓の縁打ち「カッ」。乾いた木の音。"""
    n = n_of(dur) if n_out is None else n_out
    t = np.arange(n) / SR
    out = np.zeros(n)
    for fr, a, d in [(1150, 1.0, 0.05), (1730, 0.6, 0.035), (2650, 0.35, 0.025), (620, 0.4, 0.06)]:
        fr *= 1 + rng.uniform(-0.02, 0.02)
        out += a * dsp.sine(fr, n, rng.random()) * dsp.env_exp(n, d, 0.0002)
    nz = dsp.bp(dsp.white(n, rng), 1500, 7000, 2) * dsp.env_exp(n, 0.015, 0.0001)
    out += 0.8 * nz
    return dsp.fade(out * vel * 0.6, 0.0, 0.01)


def shime(rng: np.random.Generator, vel: float = 1.0, f0: float = 420.0, dur: float = 0.3) -> np.ndarray:
    """締太鼓「テン」：高く張った小太鼓。短く鋭い。"""
    n = n_of(dur)
    t = np.arange(n) / SR
    bend = 1 + 0.12 * np.exp(-t / 0.012)
    out = np.zeros(n)
    for ratio, amp, dec in [(1.0, 1.0, 0.16), (1.59, 0.5, 0.09), (2.14, 0.3, 0.06), (2.65, 0.2, 0.045)]:
        out += amp * dsp.sine(f0 * ratio * bend, n, rng.random()) * dsp.env_exp(n, dec, 0.0003)
    nz = dsp.white(n, rng)
    out += 0.9 * dsp.bp(nz, 1200, 8000, 2) * dsp.env_exp(n, 0.025, 0.0001)
    return dsp.fade(dsp.softclip(out * vel * 0.7, 1.2), 0.0, 0.02)


def kane(rng: np.random.Generator, vel: float = 1.0, open_: bool = True, f0: float = 1240.0,
         dur: float | None = None) -> np.ndarray:
    """当たり鉦（チャンチキ）。open_=True で「チャン」、False で押さえた「チキ」。"""
    if dur is None:
        dur = 0.7 if open_ else 0.12
    n = n_of(dur)
    out = np.zeros(n)
    ratios = [1.0, 1.47, 2.09, 2.56, 3.18, 3.91, 4.72, 5.63]
    base_dec = 0.55 if open_ else 0.05
    for i, r in enumerate(ratios):
        fr = f0 * r * (1 + rng.uniform(-0.004, 0.004))
        a = 1.0 / (1 + 0.35 * i)
        d = base_dec / (1 + 0.25 * i)
        out += a * dsp.sine(fr, n, rng.random()) * dsp.env_exp(n, d, 0.0002)
    # 撞木（鹿の角）が当たる音
    nz = dsp.hp(dsp.white(n, rng), 3000, 2) * dsp.env_exp(n, 0.006, 0.0001)
    out += 1.2 * nz
    out = dsp.hp(out, 500, 2)
    return dsp.fade(out * vel * 0.35, 0.0, 0.01)


# ================================================================ 篠笛（フレーズ単位で描く）
def shinobue_phrase(notes, rng: np.random.Generator, spb: float, breath: float = 0.12,
                    vib_depth: float = 18.0, bright: float = 1.0, tail: float = 0.6):
    """notes: [(start_beat, len_beat, midi, vel, ornament)] を連続した息で吹く。

    ornament: None / "uchi"（上の音から打つ装飾）/ "scoop"（下からしゃくる）。
    戻り値 (start_sample, mono 配列)。音どうしの隙間が短ければレガートでつなぐ。
    """
    if not notes:
        return 0, np.zeros(1)
    notes = sorted(notes, key=lambda x: x[0])
    t0 = notes[0][0] * spb
    t_end = max(s + l for s, l, *_ in notes) * spb + tail
    n = n_of(t_end - t0)
    pitch = np.full(n, np.nan)
    amp = np.zeros(n)
    chiff = np.zeros(n)
    for i, (s, l, m, v, orn) in enumerate(notes):
        a = n_of(s * spb - t0)
        b = n_of((s + l) * spb - t0)
        nxt = notes[i + 1] if i + 1 < len(notes) else None
        legato_next = nxt is not None and (nxt[0] - (s + l)) * spb < 0.03
        prev = notes[i - 1] if i > 0 else None
        legato_prev = prev is not None and (s - (prev[0] + prev[1])) * spb < 0.03
        seg = np.arange(b - a) / SR
        p = np.full(b - a, float(m))
        # 音の入り：しゃくり（わずかに低いところから）
        if orn == "scoop":
            p += -1.0 * np.exp(-seg / 0.04)
        elif not legato_prev:
            p += -0.25 * np.exp(-seg / 0.02)
        elif prev is not None:
            # レガート：前の音から素早くすべる
            gl = 0.018
            p += (prev[2] - m) * np.exp(-seg / gl)
        if orn == "uchi":
            k = min(len(p), n_of(0.035))
            p[:k] = m + 2 if (m % 12) not in (0, 5) else m + 1
            if k < len(p):
                p[k:] += 0
        # ビブラート：伸ばした音にだけ遅れてかかる
        if l * spb > 0.28:
            vib = np.clip((seg - 0.22) / 0.3, 0, 1) * np.sin(2 * np.pi * 5.6 * seg + rng.random() * 6)
            p += (vib_depth / 100.0) * vib
        pitch[a:b] = p
        # 音量
        e = np.ones(b - a) * v
        if not legato_prev:
            k = n_of(0.012)
            e[:k] *= np.linspace(0, 1, k) ** 0.7
            chiff[a:a + n_of(0.03)] += v * np.exp(-np.arange(n_of(0.03)) / SR / 0.008)
        else:
            k = n_of(0.02)
            e[:k] *= 0.82 + 0.18 * np.linspace(0, 1, k)
            chiff[a:a + n_of(0.02)] += 0.35 * v * np.exp(-np.arange(n_of(0.02)) / SR / 0.006)
        # 長い音はふくらませる
        if l * spb > 0.35:
            sw = np.clip(seg / (l * spb), 0, 1)
            e *= 0.88 + 0.22 * np.sin(np.pi * np.minimum(sw * 1.2, 1.0))
        if not legato_next:
            k = min(len(e), n_of(0.05))
            e[-k:] *= np.linspace(1, 0, k) ** 1.3
        amp[a:b] = np.maximum(amp[a:b], e)
    # 音の無い所の音程は直前の値で埋める（位相の連続のため）
    idx = np.where(~np.isnan(pitch), np.arange(n), 0)
    np.maximum.accumulate(idx, out=idx)
    pitch = pitch[idx]
    pitch[np.isnan(pitch)] = notes[0][2]
    # 息の揺らぎ
    drift = dsp.lp(dsp.white(n, rng), 3, 1)
    drift = drift / (np.std(drift) + 1e-9) * 0.04
    freq = 440 * 2 ** ((pitch + drift - 69) / 12)
    amp = dsp.lp(amp, 120, 1)
    ph = dsp.phase_from_freq(freq)
    out = np.zeros(n)
    harm = [(1, 1.0), (2, 0.28 * bright), (3, 0.16 * bright), (4, 0.05 * bright), (5, 0.03 * bright)]
    for h, a in harm:
        out += a * np.sin(2 * np.pi * h * ph + h * 0.7)
    # 息の音：基音付近の帯域ノイズ（音程に追従）＋高域の空気音
    nz = dsp.white(n, rng)
    band = dsp.vlp(nz, freq * 1.0, q=6.0, kind="bp", block=128)
    air = dsp.hp(nz, 4500, 2)
    out = out * amp + breath * (3.0 * band + 0.35 * air) * amp
    out += 0.25 * dsp.bp(nz, 1500, 7000, 2) * chiff
    out = dsp.hp(out, 250, 2)
    return n_of(t0), out * 0.5


# ================================================================ 撥弦（三味線風・琴風）
def shamisen(rng: np.random.Generator, midi: float, vel: float = 1.0, dur: float = 1.0) -> np.ndarray:
    """三味線風：撥の鋭いアタックと「さわり」のジリジリした響き。"""
    f = midi_hz(midi)
    x = dsp.karplus(f, dur, rng, decay=0.997, bright=0.95, damp=0.32)
    # さわり：振幅に依存してわずかに歪ませ、高い倍音を持続させる
    x = x + 0.25 * np.tanh(3 * x) * np.abs(x)
    n = len(x)
    bachi = dsp.bp(dsp.white(n, rng), 800, 5000, 2) * dsp.env_exp(n, 0.012, 0.0001)
    x = x + 0.6 * bachi
    x = dsp.eq(x, "peak", 2400, 1.2, 4)
    x = dsp.hp(x, 120, 2)
    return dsp.fade(x * vel * 0.5, 0.0, 0.03)


def koto(rng: np.random.Generator, midi: float, vel: float = 1.0, dur: float = 2.0) -> np.ndarray:
    f = midi_hz(midi)
    x = dsp.karplus(f, dur, rng, decay=0.9985, bright=0.7, damp=0.42)
    n = len(x)
    x += 0.3 * dsp.bp(dsp.white(n, rng), 1500, 6000, 2) * dsp.env_exp(n, 0.008, 0.0001)
    x = dsp.eq(x, "peak", 900, 1.0, 3)
    x = dsp.hp(x, 100, 2)
    return dsp.fade(x * vel * 0.5, 0.0, 0.05)


# ================================================================ ギター（歪み）
def _cab(x: np.ndarray) -> np.ndarray:
    x = dsp.hp(x, 85, 2)
    x = dsp.eq(x, "peak", 110, 1.0, 3.0)
    x = dsp.eq(x, "peak", 420, 1.2, -3.0)
    x = dsp.eq(x, "peak", 1900, 1.4, 3.0)
    x = dsp.eq(x, "peak", 3500, 2.0, -2.0)
    x = dsp.lp(x, 5200, 4)
    return x


def guitar_chord(rng: np.random.Generator, midis, dur: float, mute: bool = False,
                 vel: float = 1.0, gain: float = 22.0) -> np.ndarray:
    """パワーコードの歪みギター。mute=True でブリッジミュート（短く、低域が締まる）。"""
    n = n_of(dur + (0.05 if mute else 0.25))
    x = np.zeros(n)
    for i, m in enumerate(midis):
        f = midi_hz(m)
        k = dsp.karplus(f * (1 + rng.uniform(-0.0012, 0.0012)), secs_n(n), rng,
                        decay=0.985 if mute else 0.9992, bright=0.45 if mute else 0.8,
                        damp=0.5 if mute else 0.35)
        st = n_of(0.004 * i)  # ピッキングのずれ
        dsp.mix_into(x, k, st, 1.0)
    if mute:
        x *= dsp.env_exp(n, 0.45 * dur + 0.12, 0.001)
    else:
        g = np.ones(n)
        k = n_of(dur)
        if k < n:
            g[k:] = np.exp(-np.arange(n - k) / SR / 0.04)
        x *= g
    x = dsp.hp(x, 120 if not mute else 90, 1)
    y = dsp.asym_clip(x * gain * vel, drive=2.2, bias=0.12)
    y = _cab(y)
    if mute:
        y = dsp.lp(y, 3200, 2)
    return dsp.fade(y * 0.5, 0.0, 0.01)


def secs_n(n: int) -> float:
    return n / SR


# ================================================================ ドラム（EDM / ロック）
def kick(rng: np.random.Generator, vel: float = 1.0, punch: float = 1.0, dur: float = 0.45,
         f_hi: float = 170.0, f_lo: float = 48.0) -> np.ndarray:
    n = n_of(dur)
    t = np.arange(n) / SR
    f = f_lo + (f_hi - f_lo) * np.exp(-t / 0.028)
    body = dsp.sine(f, n) * dsp.env_exp(n, dur * 0.95, 0.0005)
    click = dsp.bp(dsp.white(n, rng), 2500, 9000, 2) * dsp.env_exp(n, 0.004, 0.00005)
    thump = dsp.sine(110, n) * dsp.env_exp(n, 0.03, 0.0002)
    x = body + 0.35 * punch * click + 0.3 * punch * thump
    x = dsp.softclip(x * 1.6, 1.5)
    return dsp.fade(x * vel, 0.0, 0.02)


def snare(rng: np.random.Generator, vel: float = 1.0, dur: float = 0.35, tone: float = 1.0) -> np.ndarray:
    n = n_of(dur)
    t = np.arange(n) / SR
    body = (dsp.sine(185 * (1 + 0.1 * np.exp(-t / 0.01)), n) * dsp.env_exp(n, 0.12, 0.0003)
            + 0.5 * dsp.sine(330, n) * dsp.env_exp(n, 0.07, 0.0003))
    nz = dsp.white(n, rng)
    wires = dsp.bp(nz, 1800, 9500, 2) * dsp.env_exp(n, 0.22, 0.0003)
    snap = dsp.hp(nz, 4000, 2) * dsp.env_exp(n, 0.02, 0.0001)
    x = tone * 0.8 * body + 0.9 * wires + 0.5 * snap
    return dsp.fade(dsp.softclip(x * vel, 1.2), 0.0, 0.02)


def clap(rng: np.random.Generator, vel: float = 1.0, dur: float = 0.4) -> np.ndarray:
    n = n_of(dur)
    nz = dsp.bp(dsp.white(n, rng), 900, 3200, 2)
    e = np.zeros(n)
    for i, off in enumerate([0.0, 0.009, 0.018, 0.027]):
        k = n_of(off)
        seg = dsp.env_exp(n - k, 0.03 if i < 3 else 0.25, 0.0002)
        e[k:] = np.maximum(e[k:], seg * (0.8 if i < 3 else 1.0))
    x = nz * e
    x += 0.3 * dsp.hp(dsp.white(n, rng), 5000, 2) * dsp.env_exp(n, 0.05)
    return dsp.fade(x * vel, 0.0, 0.02)


_HAT_FREQS = [205.3, 304.4, 369.6, 522.7, 540.0, 800.0]


def hat(rng: np.random.Generator, vel: float = 1.0, open_: bool = False) -> np.ndarray:
    dur = 0.45 if open_ else 0.07
    n = n_of(dur)
    x = np.zeros(n)
    for f in _HAT_FREQS:
        x += dsp.square(f * 1.6, n, rng.random())
    x = 0.6 * x + 0.8 * dsp.white(n, rng)
    x = dsp.hp(x, 7000, 4)
    x = dsp.eq(x, "peak", 10000, 1.0, 3)
    x *= dsp.env_exp(n, 0.35 if open_ else 0.045, 0.0002)
    return dsp.fade(x * vel * 0.35, 0.0, 0.01)


def shaker(rng: np.random.Generator, vel: float = 1.0) -> np.ndarray:
    n = n_of(0.12)
    t = np.arange(n) / SR
    e = (t / 0.03) * np.exp(1 - t / 0.03)
    x = dsp.bp(dsp.white(n, rng), 4000, 12000, 2) * e
    return dsp.fade(x * vel * 0.3, 0.0, 0.01)


def crash(rng: np.random.Generator, vel: float = 1.0, dur: float = 2.4) -> np.ndarray:
    n = n_of(dur)
    x = np.zeros(n)
    for f in _HAT_FREQS:
        x += dsp.square(f * 1.17 * (1 + rng.uniform(-0.01, 0.01)), n, rng.random())
    x = 0.4 * x + dsp.white(n, rng)
    x = dsp.hp(x, 3500, 2)
    x = dsp.eq(x, "peak", 6500, 0.8, 3)
    x *= dsp.env_exp(n, dur * 0.9, 0.001) * (0.6 + 0.4 * np.exp(-np.arange(n) / SR / 0.15))
    return dsp.fade(x * vel * 0.25, 0.0, 0.1)


# ================================================================ シンセ
def sub_bass(midi: float, dur: float, vel: float = 1.0) -> np.ndarray:
    n = n_of(dur + 0.03)
    f = midi_hz(midi)
    x = dsp.sine(f, n) + 0.15 * dsp.sine(2 * f, n)
    e = dsp.env_adsr(n, 0.004, 0.2, 0.85, 0.03, dur)
    return x * e * vel


def rock_bass(rng: np.random.Generator, midi: float, dur: float, vel: float = 1.0) -> np.ndarray:
    """ピック弾きのベース：ノコギリ波を絞った音＋サイン波の芯、軽く歪ませる。"""
    n = n_of(dur + 0.04)
    f = midi_hz(midi)
    s = dsp.saw(f * (1 + rng.uniform(-0.001, 0.001)), n, rng.random())
    t = np.arange(n) / SR
    cut = 300 + 2200 * np.exp(-t / 0.06)
    x = dsp.vlp(s, cut, q=1.1)
    x = 0.8 * x + 0.8 * dsp.sine(f, n)
    x = dsp.softclip(x * 1.8, 1.5)
    e = dsp.env_adsr(n, 0.002, 0.25, 0.7, 0.03, dur)
    return x * e * vel * 0.6


def saw_pad(rng: np.random.Generator, midis, dur: float, vel: float = 1.0, cutoff: float = 3500,
            attack: float = 0.01, release: float = 0.25, voices: int = 7, detune: float = 20) -> np.ndarray:
    n = n_of(dur + release * 1.5)
    out = np.zeros((2, n))
    for m in midis:
        out += dsp.supersaw(midi_hz(m), n, rng, voices=voices, detune_cents=detune)
    out = dsp.lp(out, cutoff, 2)
    out = dsp.hp(out, 140, 1)
    e = dsp.env_adsr(n, attack, 0.4, 0.8, release, dur)
    return out * e * vel / np.sqrt(len(midis)) * 0.5


def saw_lead(rng: np.random.Generator, freq: np.ndarray, amp: np.ndarray, cutoff: float = 5000) -> np.ndarray:
    """周波数軌跡と音量軌跡からステレオのリード（3 声のデチューン）。"""
    n = len(freq)
    out = np.zeros((2, n))
    for i, c in enumerate([-9, 0, 9]):
        v = dsp.saw(freq * 2 ** (c / 1200), None, rng.random())
        p = [-0.5, 0, 0.5][i]
        out += dsp.pan(v, p) * (0.8 if c else 1.0)
    out += 0.3 * dsp.pan(dsp.square(freq * 0.5, None, rng.random()), 0)
    out = dsp.lp(out, cutoff, 2)
    return out * amp[None, :] * 0.3


def pluck_synth(rng: np.random.Generator, midi: float, dur: float = 0.4, vel: float = 1.0,
                cutoff: float = 6000) -> np.ndarray:
    n = n_of(dur)
    f = midi_hz(midi)
    x = dsp.saw(f, n, rng.random()) + 0.5 * dsp.square(f * 1.003, n, rng.random(), 0.3)
    t = np.arange(n) / SR
    x = dsp.vlp(x, 200 + cutoff * np.exp(-t / 0.05), q=1.5)
    return dsp.fade(x * dsp.env_exp(n, dur, 0.001) * vel * 0.3, 0.0, 0.01)


def brass(rng: np.random.Generator, midis, dur: float, vel: float = 1.0) -> np.ndarray:
    """シンセブラスのスタブ（フィルタが開いて閉じる）。ステレオ。"""
    n = n_of(dur + 0.2)
    t = np.arange(n) / SR
    out = np.zeros((2, n))
    for m in midis:
        out += dsp.supersaw(midi_hz(m), n, rng, voices=5, detune_cents=12)
    cut = 800 + 4500 * (1 - np.exp(-t / 0.03)) * np.exp(-t / 0.35)
    out = dsp.vlp(out, cut, q=1.2)
    e = dsp.env_adsr(n, 0.015, 0.2, 0.7, 0.12, dur)
    return out * e * vel / np.sqrt(len(midis)) * 0.7


def fm_bell(midi: float, dur: float = 1.2, vel: float = 1.0, index: float = 3.0,
            ratio: float = 3.5) -> np.ndarray:
    n = n_of(dur)
    f = midi_hz(midi)
    t = np.arange(n) / SR
    mod = index * np.exp(-t / 0.25) * np.sin(2 * np.pi * f * ratio * t)
    x = np.sin(2 * np.pi * f * t + mod)
    x += 0.25 * np.sin(2 * np.pi * f * 2.01 * t) * np.exp(-t / 0.2)
    return dsp.fade(x * dsp.env_exp(n, dur, 0.001) * vel * 0.4, 0.0, 0.02)


def noise_riser(rng: np.random.Generator, dur: float, f0: float = 300, f1: float = 9000,
                stereo: bool = True) -> np.ndarray:
    n = n_of(dur)
    nz = np.vstack((dsp.white(n, rng), dsp.white(n, rng))) if stereo else dsp.white(n, rng)
    cut = dsp.sweep(n, f0, f1, 1.6)
    x = dsp.vlp(nz, cut, q=2.5, kind="bp", block=128)
    e = np.linspace(0, 1, n) ** 2.2
    return x * e * 0.6


def impact(rng: np.random.Generator, dur: float = 2.0, vel: float = 1.0) -> np.ndarray:
    """セクション頭の「ドーン」（低い掃引＋残響的なノイズ）。"""
    n = n_of(dur)
    t = np.arange(n) / SR
    boom = dsp.sine(30 + 70 * np.exp(-t / 0.08), n) * dsp.env_exp(n, dur * 0.8, 0.001)
    nz = dsp.lp(dsp.white(n, rng), 1800, 2) * dsp.env_exp(n, dur * 0.4, 0.002)
    return dsp.softclip(boom + 0.25 * nz, 1.2) * vel
