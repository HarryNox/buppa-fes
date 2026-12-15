"""合成の基礎部品：発振器・エンベロープ・フィルタ・残響・ダイナミクス・ラウドネス。

すべて決定的（乱数は呼び出し側が seed 付きの Generator を渡す）。
"""
from __future__ import annotations

import numpy as np
from scipy import signal

SR = 44100


# ---------------------------------------------------------------- 基本
def secs(n: int) -> float:
    return n / SR


def n_of(t: float) -> int:
    return int(round(t * SR))


def tvec(dur: float) -> np.ndarray:
    return np.arange(n_of(dur)) / SR


def db(x: float) -> float:
    return 10 ** (x / 20.0)


def to_db(x: float) -> float:
    return 20 * np.log10(max(abs(x), 1e-12))


def midi_hz(m: float) -> float:
    return 440.0 * 2 ** ((m - 69) / 12.0)


def pad_to(x: np.ndarray, n: int) -> np.ndarray:
    if x.shape[-1] >= n:
        return x[..., :n]
    pad = [(0, 0)] * (x.ndim - 1) + [(0, n - x.shape[-1])]
    return np.pad(x, pad)


def mix_into(dst: np.ndarray, src: np.ndarray, start: int, gain: float = 1.0) -> None:
    """dst[..., start:] += src（はみ出しは切り捨て、負の start も可）。"""
    if start < 0:
        src = src[..., -start:]
        start = 0
    n = min(src.shape[-1], dst.shape[-1] - start)
    if n <= 0:
        return
    dst[..., start:start + n] += gain * src[..., :n]


def mix_wrap(dst: np.ndarray, src: np.ndarray, start: int, gain: float = 1.0) -> None:
    """ループ用：はみ出した分を先頭へ回り込ませて足す（継ぎ目の連続性を保証）。"""
    L = dst.shape[-1]
    start %= L
    pos = 0
    total = src.shape[-1]
    while pos < total:
        idx = (start + pos) % L
        n = min(total - pos, L - idx)
        dst[..., idx:idx + n] += gain * src[..., pos:pos + n]
        pos += n


# ---------------------------------------------------------------- 発振器
def phase_from_freq(freq, n: int | None = None, phase0: float = 0.0) -> np.ndarray:
    """周波数（定数 or 配列, Hz）から位相（周期単位）を作る。"""
    if np.isscalar(freq):
        return phase0 + np.arange(n) * (freq / SR)
    f = np.asarray(freq, dtype=np.float64)
    ph = np.cumsum(f) / SR
    return phase0 + np.concatenate(([0.0], ph[:-1]))


def sine(freq, n: int | None = None, phase0: float = 0.0) -> np.ndarray:
    return np.sin(2 * np.pi * phase_from_freq(freq, n, phase0))


def _poly_blep(t: np.ndarray, dt: np.ndarray) -> np.ndarray:
    out = np.zeros_like(t)
    m1 = t < dt
    x = t[m1] / dt[m1]
    out[m1] = x + x - x * x - 1.0
    m2 = t > 1.0 - dt
    x = (t[m2] - 1.0) / dt[m2]
    out[m2] = x * x + x + x + 1.0
    return out


def saw(freq, n: int | None = None, phase0: float = 0.0) -> np.ndarray:
    """polyBLEP によるエイリアスの少ないノコギリ波。"""
    ph = phase_from_freq(freq, n, phase0)
    t = ph % 1.0
    dt = np.broadcast_to(np.abs(np.asarray(freq, dtype=np.float64)) / SR, t.shape).copy()
    dt = np.clip(dt, 1e-9, 0.5)
    return 2.0 * t - 1.0 - _poly_blep(t, dt)


def square(freq, n: int | None = None, phase0: float = 0.0, pw: float = 0.5) -> np.ndarray:
    ph = phase_from_freq(freq, n, phase0)
    dt = np.broadcast_to(np.abs(np.asarray(freq, dtype=np.float64)) / SR, ph.shape).copy()
    dt = np.clip(dt, 1e-9, 0.5)
    t1 = ph % 1.0
    t2 = (ph + (1 - pw)) % 1.0
    s1 = 2.0 * t1 - 1.0 - _poly_blep(t1, dt)
    s2 = 2.0 * t2 - 1.0 - _poly_blep(t2, dt)
    return 0.5 * (s1 - s2)


def triangle(freq, n: int | None = None, phase0: float = 0.0) -> np.ndarray:
    ph = phase_from_freq(freq, n, phase0) % 1.0
    return 4.0 * np.abs(ph - 0.5) - 1.0


def supersaw(freq: float, n: int, rng: np.random.Generator, voices: int = 7,
             detune_cents: float = 22.0, stereo: bool = True) -> np.ndarray:
    """デチューンした複数のノコギリ波（ステレオに広げる）。戻り値 (2, n)。"""
    out = np.zeros((2, n))
    for i in range(voices):
        frac = (i / (voices - 1)) * 2 - 1 if voices > 1 else 0.0
        cents = detune_cents * frac * (0.85 + 0.3 * rng.random())
        f = freq * 2 ** (cents / 1200)
        v = saw(f, n, rng.random())
        pan = 0.5 + 0.45 * frac if stereo else 0.5
        g = 1.0 if i == voices // 2 else 0.75
        out[0] += v * g * np.sqrt(1 - pan)
        out[1] += v * g * np.sqrt(pan)
    return out / np.sqrt(voices)


# ---------------------------------------------------------------- ノイズ
def white(n: int, rng: np.random.Generator) -> np.ndarray:
    return rng.standard_normal(n)


def pink(n: int, rng: np.random.Generator) -> np.ndarray:
    w = rng.standard_normal(n)
    b = [0.049922035, -0.095993537, 0.050612699, -0.004408786]
    a = [1, -2.494956002, 2.017265875, -0.522189400]
    p = signal.lfilter(b, a, w)
    return p / (np.std(p) + 1e-12)


def brown(n: int, rng: np.random.Generator) -> np.ndarray:
    w = rng.standard_normal(n)
    b = signal.lfilter([1.0], [1.0, -0.995], w)
    b = hp(b, 20)
    return b / (np.std(b) + 1e-12)


# ---------------------------------------------------------------- エンベロープ
def env_exp(n: int, decay: float, attack: float = 0.001) -> np.ndarray:
    """指数減衰（decay = 60 dB 下がるまでの秒数）。"""
    t = np.arange(n) / SR
    e = np.exp(-6.9078 * t / max(decay, 1e-5))
    na = max(1, n_of(attack))
    if na > 1:
        e[:na] *= np.linspace(0, 1, na) ** 0.5
    return e


def env_adsr(n: int, a: float, d: float, s: float, r: float, gate: float) -> np.ndarray:
    """gate 秒で鍵盤を離す ADSR。n は全長（リリース込み）。"""
    t = np.arange(n) / SR
    e = np.zeros(n)
    a = max(a, 1e-4)
    m = t < a
    e[m] = t[m] / a
    m = (t >= a) & (t < gate)
    e[m] = s + (1 - s) * np.exp(-(t[m] - a) / max(d, 1e-4) * 3)
    lvl = e[min(max(n_of(gate) - 1, 0), n - 1)] if n_of(gate) < n else 0
    if gate < a:
        lvl = gate / a
    m = t >= gate
    e[m] = lvl * np.exp(-(t[m] - gate) / max(r, 1e-4) * 6.9078 / 1.0)
    return e


def fade(x: np.ndarray, fin: float = 0.0005, fout: float = 0.005) -> np.ndarray:
    x = x.copy()
    ni, no = n_of(fin), n_of(fout)
    n = x.shape[-1]
    if ni > 0:
        x[..., :ni] *= np.linspace(0, 1, ni) ** 2
    if no > 0 and no < n:
        x[..., -no:] *= np.linspace(1, 0, no) ** 2
    return x


def sweep(n: int, f0: float, f1: float, curve: float = 1.0, time: float | None = None) -> np.ndarray:
    """f0→f1 の指数的な掃引。time を与えるとその秒数で到達し以降一定。"""
    if time is None:
        u = np.linspace(0, 1, n)
    else:
        u = np.clip(np.arange(n) / max(n_of(time), 1), 0, 1)
    u = u ** curve
    return f0 * (f1 / f0) ** u


# ---------------------------------------------------------------- フィルタ
def _sos(kind: str, f, order: int = 2):
    nyq = SR / 2
    if isinstance(f, (list, tuple)):
        wn = [min(max(x / nyq, 1e-4), 0.999) for x in f]
    else:
        wn = min(max(f / nyq, 1e-4), 0.999)
    return signal.butter(order, wn, btype=kind, output="sos")


def lp(x, f, order=2):
    return signal.sosfilt(_sos("lowpass", f, order), x, axis=-1)


def hp(x, f, order=2):
    return signal.sosfilt(_sos("highpass", f, order), x, axis=-1)


def bp(x, f_lo, f_hi, order=2):
    return signal.sosfilt(_sos("bandpass", [f_lo, f_hi], order), x, axis=-1)


def biquad(kind: str, f: float, q: float = 0.707, gain_db: float = 0.0):
    """RBJ のクックブック式の 2 次フィルタ係数 (b, a)。"""
    A = 10 ** (gain_db / 40)
    w0 = 2 * np.pi * min(f, SR * 0.49) / SR
    cw, sw = np.cos(w0), np.sin(w0)
    al = sw / (2 * q)
    if kind == "lp":
        b = [(1 - cw) / 2, 1 - cw, (1 - cw) / 2]; a = [1 + al, -2 * cw, 1 - al]
    elif kind == "hp":
        b = [(1 + cw) / 2, -(1 + cw), (1 + cw) / 2]; a = [1 + al, -2 * cw, 1 - al]
    elif kind == "bp":
        b = [al, 0, -al]; a = [1 + al, -2 * cw, 1 - al]
    elif kind == "peak":
        b = [1 + al * A, -2 * cw, 1 - al * A]; a = [1 + al / A, -2 * cw, 1 - al / A]
    elif kind == "lowshelf":
        sA = np.sqrt(A)
        b = [A * ((A + 1) - (A - 1) * cw + 2 * sA * al), 2 * A * ((A - 1) - (A + 1) * cw),
             A * ((A + 1) - (A - 1) * cw - 2 * sA * al)]
        a = [(A + 1) + (A - 1) * cw + 2 * sA * al, -2 * ((A - 1) + (A + 1) * cw),
             (A + 1) + (A - 1) * cw - 2 * sA * al]
    elif kind == "highshelf":
        sA = np.sqrt(A)
        b = [A * ((A + 1) + (A - 1) * cw + 2 * sA * al), -2 * A * ((A - 1) + (A + 1) * cw),
             A * ((A + 1) + (A - 1) * cw - 2 * sA * al)]
        a = [(A + 1) - (A - 1) * cw + 2 * sA * al, 2 * ((A - 1) - (A + 1) * cw),
             (A + 1) - (A - 1) * cw - 2 * sA * al]
    else:
        raise ValueError(kind)
    b = np.array(b) / a[0]
    a = np.array(a) / a[0]
    return b, a


def eq(x, kind, f, q=0.707, gain_db=0.0):
    b, a = biquad(kind, f, q, gain_db)
    return signal.lfilter(b, a, x, axis=-1)


def vlp(x: np.ndarray, cutoff: np.ndarray, q: float = 0.707, kind: str = "lp",
        block: int = 64) -> np.ndarray:
    """時間変化するカットオフの 2 次フィルタ（ブロックごとに係数を更新し状態は引き継ぐ）。"""
    mono = x.ndim == 1
    X = x[None, :] if mono else x
    out = np.zeros_like(X)
    zi = np.zeros((X.shape[0], 2))
    n = X.shape[-1]
    cutoff = np.broadcast_to(np.asarray(cutoff, dtype=np.float64), (n,))
    for s in range(0, n, block):
        e = min(n, s + block)
        b, a = biquad(kind, float(cutoff[s]), q)
        for c in range(X.shape[0]):
            out[c, s:e], zi[c] = signal.lfilter(b, a, X[c, s:e], zi=zi[c])
    return out[0] if mono else out


def comb_resonator(x: np.ndarray, freq: float, fb: float = 0.9) -> np.ndarray:
    d = max(1, int(round(SR / freq)))
    a = np.zeros(d + 1); a[0] = 1; a[d] = -fb
    return signal.lfilter([1.0], a, x)


# ---------------------------------------------------------------- 物理モデル（撥弦）
def karplus(freq: float, dur: float, rng: np.random.Generator, decay: float = 0.996,
            bright: float = 0.5, excite: np.ndarray | None = None, damp: float = 0.5) -> np.ndarray:
    """Karplus-Strong 撥弦。帰還路 = 2 タップ低域フィルタ [1-damp, damp] ＋ 線形補間の分数遅延。

    帰還のタップはすべて遅延 N 以上なので、N サンプルずつベクトル化して計算できる。
    """
    n = n_of(dur)
    P = SR / freq
    D = P - damp
    N = int(np.floor(D))
    f = D - N
    h = np.array([(1 - damp) * (1 - f), (1 - damp) * f + damp * (1 - f), damp * f]) * decay
    if excite is None:
        burst = rng.uniform(-1, 1, N + 2)
        burst = lp(burst, 600 + 10000 * bright, 1)
        burst -= burst.mean()
        excite = burst
    y = np.zeros(n + N + 2)
    x = np.zeros(n + N + 2)
    m = min(len(excite), n)
    x[N + 2:N + 2 + m] = excite[:m]
    off = N + 2
    for s in range(off, n + off, N):
        e = min(s + N, n + off)
        k = e - s
        y[s:e] = x[s:e] + h[0] * y[s - N:s - N + k] + h[1] * y[s - N - 1:s - N - 1 + k] \
            + h[2] * y[s - N - 2:s - N - 2 + k]
    return y[off:]


# ---------------------------------------------------------------- 歪み・ダイナミクス
def softclip(x, drive=1.0):
    return np.tanh(x * drive) / np.tanh(drive)


def asym_clip(x, drive=3.0, bias=0.15):
    y = np.tanh(drive * (x + bias)) - np.tanh(drive * bias)
    return y / (np.max(np.abs(y)) + 1e-12)


def envelope_follow(x: np.ndarray, attack: float, release: float) -> np.ndarray:
    """ピーク追従（attack / release は秒）。ブロック近似で高速化。"""
    a = np.exp(-1 / (attack * SR))
    r = np.exp(-1 / (release * SR))
    rect = np.abs(x) if x.ndim == 1 else np.max(np.abs(x), axis=0)
    # attack 側：単純な 1 次 LPF（上昇）と release 側（下降）を max で近似
    up = signal.lfilter([1 - a], [1, -a], rect)
    down = signal.lfilter([1 - r], [1, -r], rect)
    # ピーク保持付きの減衰：移動最大＋release
    env = np.maximum(up, down)
    return env


def compress(x: np.ndarray, thresh_db: float = -18, ratio: float = 3.0,
             attack: float = 0.005, release: float = 0.12, makeup_db: float = 0.0,
             knee_db: float = 6.0) -> np.ndarray:
    """RMS 検出のフィードフォワード・コンプレッサ（ステレオはリンク）。"""
    mono = x if x.ndim == 1 else np.mean(x, axis=0)
    p = mono ** 2
    a = np.exp(-1 / (attack * SR)); r = np.exp(-1 / (release * SR))
    # 2 段の平滑化で attack/release を近似
    fast = signal.lfilter([1 - a], [1, -a], p)
    slow = signal.lfilter([1 - r], [1, -r], p)
    lvl = 10 * np.log10(np.maximum(fast, slow) + 1e-12)
    over = lvl - thresh_db
    gr = np.where(over <= -knee_db / 2, 0.0,
                  np.where(over >= knee_db / 2, over * (1 - 1 / ratio),
                           (1 - 1 / ratio) * (over + knee_db / 2) ** 2 / (2 * knee_db)))
    g = 10 ** ((-gr + makeup_db) / 20)
    return x * g


def limiter(x: np.ndarray, ceiling_db: float = -1.0, lookahead: float = 0.003,
            release: float = 0.08) -> np.ndarray:
    """先読みブリックウォール・リミッタ（オフライン処理、4 倍オーバーサンプリングで真のピークを抑える）。

    g1 = 中心 ±la の最小値、release で上昇だけ遅らせ、幅 la+1 の中心移動平均で滑らかにする。
    移動平均の窓内のどの g1 も対象サンプルの必要減衰を含むので、ゲインは常に必要量以下になる。
    """
    from scipy.ndimage import minimum_filter1d
    ceil = db(ceiling_db)
    X = x[None, :] if x.ndim == 1 else x
    n = X.shape[-1]
    up = signal.resample_poly(X, 4, 1, axis=-1)
    peak = np.max(np.abs(up), axis=0)[:n * 4]
    peak = pad_to(peak, n * 4).reshape(n, 4).max(axis=1)
    peak = np.maximum(peak, np.max(np.abs(X), axis=0))
    need = np.minimum(1.0, ceil * 0.995 / np.maximum(peak, 1e-12))
    la = max(2, n_of(lookahead))
    g1 = minimum_filter1d(need, size=2 * la + 1, mode="nearest")
    rel = np.exp(-1 / (release * SR))
    sm = g1.copy()
    idx = np.nonzero(g1 < 1.0)[0]
    if len(idx):
        cur = 1.0
        last = -1
        for i in range(idx[0], n):
            v = g1[i]
            cur = v if v < cur else rel * cur + (1 - rel) * v
            sm[i] = cur
            if cur > 0.99999 and i > idx[-1]:
                sm[i:] = 1.0
                break
    w = la if la % 2 == 1 else la + 1
    k = np.ones(w) / w
    sm = np.convolve(np.pad(sm, (w // 2, w // 2), mode="edge"), k, mode="valid")
    y = X * sm[None, :]
    tp = np.max(np.abs(signal.resample_poly(y, 4, 1, axis=-1)))
    if tp > ceil:
        y = y * (ceil / tp)
    return y[0] if x.ndim == 1 else y


# ---------------------------------------------------------------- 空間
def reverb_ir(dur: float, rng: np.random.Generator, decay: float = 1.8,
              damp_hz: float = 5000, predelay: float = 0.012, stereo: bool = True,
              early: int = 14) -> np.ndarray:
    """合成インパルス応答：初期反射＋高域ほど早く減衰する拡散残響。"""
    n = n_of(dur)
    ch = 2 if stereo else 1
    ir = np.zeros((ch, n))
    t = np.arange(n) / SR
    for c in range(ch):
        nz = rng.standard_normal(n)
        lo = lp(nz, damp_hz * 0.35, 2) * np.exp(-6.9 * t / decay)
        hi = hp(nz, damp_hz * 0.35, 2) * np.exp(-6.9 * t / (decay * 0.45))
        tail = (lo + 0.6 * hi)
        tail *= np.clip(t / 0.03, 0, 1)  # 拡散音の立ち上がり
        ir[c] = tail * 0.25
        for k in range(early):
            d = predelay + rng.uniform(0.003, 0.07)
            i = n_of(d)
            if i < n:
                ir[c, i] += rng.uniform(0.3, 0.9) * (1 if rng.random() > 0.5 else -1) * np.exp(-d * 8)
    pd = n_of(predelay)
    ir = np.concatenate((np.zeros((ch, pd)), ir[:, :n - pd]), axis=1)
    ir /= np.sqrt(np.sum(ir ** 2) / ch) + 1e-12
    return ir if stereo else ir[0]


def convolve(x: np.ndarray, ir: np.ndarray) -> np.ndarray:
    """x: (n,) か (2,n)。ir: (n,) か (2,n)。出力は x の長さ + ir の長さ - 1。"""
    if x.ndim == 1 and ir.ndim == 1:
        return signal.fftconvolve(x, ir)
    X = x if x.ndim == 2 else np.vstack((x, x))
    I = ir if ir.ndim == 2 else np.vstack((ir, ir))
    return np.vstack([signal.fftconvolve(X[c], I[c]) for c in range(2)])


def pan(x: np.ndarray, p: float) -> np.ndarray:
    """p: -1 (左) 〜 +1 (右)。等パワー。"""
    th = (p + 1) * np.pi / 4
    return np.vstack((x * np.cos(th), x * np.sin(th)))


# ---------------------------------------------------------------- ラウドネス（ITU-R BS.1770 の K 特性）
def _kweight_coeffs(fs=SR):
    """BS.1770 の 2 段フィルタを任意のサンプリング周波数で設計（48 kHz の規格値と一致する形）。"""
    G = 3.99984385397; Q = 0.7071752369554193; fc = 1681.9744509555319
    K = np.tan(np.pi * fc / fs); Vh = 10 ** (G / 20); Vb = Vh ** 0.4996667741545416
    a0 = 1 + K / Q + K * K
    b1 = np.array([(Vh + Vb * K / Q + K * K), 2 * (K * K - Vh), (Vh - Vb * K / Q + K * K)]) / a0
    a1 = np.array([a0, 2 * (K * K - 1), 1 - K / Q + K * K]) / a0
    Q = 0.5003270373253953; fc = 38.13547087613982
    K = np.tan(np.pi * fc / fs)
    a0 = 1 + K / Q + K * K
    b2 = np.array([1.0, -2.0, 1.0])
    a2 = np.array([a0, 2 * (K * K - 1), 1 - K / Q + K * K]) / a0
    return (b1, a1), (b2, a2)


def kweight(x: np.ndarray) -> np.ndarray:
    (b1, a1), (b2, a2) = _kweight_coeffs()
    return signal.lfilter(b2, a2, signal.lfilter(b1, a1, x, axis=-1), axis=-1)


def momentary_max(x: np.ndarray, win: float = 0.4) -> float:
    """最大モーメンタリ・ラウドネス（LUFS 相当）。前後に無音を足して測る。"""
    X = x[None, :] if x.ndim == 1 else x
    pad = n_of(0.5)
    X = np.pad(X, ((0, 0), (pad, pad)))
    k = kweight(X)
    p = np.sum(k ** 2, axis=0)
    w = n_of(win)
    cs = np.concatenate(([0.0], np.cumsum(p)))
    ms = (cs[w:] - cs[:-w]) / w
    return -0.691 + 10 * np.log10(np.max(ms) + 1e-15)


def integrated_lufs(x: np.ndarray) -> float:
    """BS.1770-4 の統合ラウドネス（ゲーティング付き）。"""
    X = x[None, :] if x.ndim == 1 else x
    k = kweight(X)
    p = np.sum(k ** 2, axis=0)
    w = n_of(0.4); hop = n_of(0.1)
    cs = np.concatenate(([0.0], np.cumsum(p)))
    starts = np.arange(0, len(p) - w + 1, hop)
    ms = (cs[starts + w] - cs[starts]) / w
    l = -0.691 + 10 * np.log10(ms + 1e-15)
    ms = ms[l > -70]
    if len(ms) == 0:
        return -70.0
    rel = -0.691 + 10 * np.log10(np.mean(ms)) - 10
    l = -0.691 + 10 * np.log10(ms + 1e-15)
    ms = ms[l > rel]
    return -0.691 + 10 * np.log10(np.mean(ms))


def true_peak_db(x: np.ndarray) -> float:
    X = x[None, :] if x.ndim == 1 else x
    up = signal.resample_poly(X, 4, 1, axis=-1)
    return to_db(np.max(np.abs(up)))
