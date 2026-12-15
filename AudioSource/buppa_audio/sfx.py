"""効果音の定義。すべて 44.1 kHz モノラル。

各エントリは (ファイル名の本体, 分類, ラウドネス目標[LUFS, 最大モーメンタリ], 生成関数)。
ラウドネス目標は種類ごとの相対バランス（爆発 > 発射 > ヒット > UI）を決めるもので、
ピークは全ファイル -1 dBFS（真のピーク）以下に抑える。
"""
from __future__ import annotations

import numpy as np

from . import dsp, instruments as ins
from .dsp import SR, n_of, midi_hz
from .song import N


# ================================================================ 共通の部品
def _t(n):
    return np.arange(n) / SR


def noise_burst(rng, dur, lo, hi, decay, attack=0.0005, order=2):
    n = n_of(dur)
    x = dsp.bp(dsp.white(n, rng), lo, hi, order) if lo > 0 else dsp.lp(dsp.white(n, rng), hi, order)
    return x * dsp.env_exp(n, decay, attack)


def thump(dur, f_hi, f_lo, bend_t, decay, attack=0.0008):
    n = n_of(dur)
    f = f_lo + (f_hi - f_lo) * np.exp(-_t(n) / bend_t)
    return dsp.sine(f, n) * dsp.env_exp(n, decay, attack)


def metal(rng, dur, f0, ratios, decay, spread=0.01, amp_fall=0.3, attack=0.0002):
    n = n_of(dur)
    out = np.zeros(n)
    for i, r in enumerate(ratios):
        f = f0 * r * (1 + rng.uniform(-spread, spread))
        if f > SR * 0.45:
            continue
        out += dsp.sine(f, n, rng.random()) * dsp.env_exp(n, decay / (1 + 0.35 * i), attack) / (1 + amp_fall * i)
    return out


def crackle(rng, dur, count, t_scale, f_lo=2000, f_hi=9000, amp=1.0, start=0.0):
    """パチパチ：ランダムな時刻の短いクリック群（時間とともにまばらに）。"""
    n = n_of(dur + start)
    out = np.zeros(n)
    times = start + rng.exponential(t_scale, count)
    for tt in times:
        if tt >= dur + start - 0.02:
            continue
        L = n_of(rng.uniform(0.002, 0.008))
        g = noise_burst(rng, L / SR + 0.001, f_lo, f_hi, L / SR, 0.0001)
        dsp.mix_into(out, g * amp * rng.uniform(0.3, 1.0) * np.exp(-(tt - start) / (t_scale * 3)), n_of(tt))
    return out


def S(*xs):
    """長さの違う配列を、長い方に合わせて足す。"""
    n = max(len(x) for x in xs)
    out = np.zeros(n)
    for x in xs:
        out[:len(x)] += x
    return out


def place(dst, src, t, gain=1.0):
    dsp.mix_into(dst, src, n_of(t), gain)


def buf(dur):
    return np.zeros(n_of(dur))


def mono(x):
    return np.mean(x, axis=0) if x.ndim == 2 else x


def small_verb(x, rng, decay=0.6, mix=0.18, dur=None):
    ir = dsp.reverb_ir(decay * 1.3, rng, decay=decay, damp_hz=5000, predelay=0.008, stereo=False)
    wet = dsp.convolve(x, ir)[:len(x)]
    return x + mix * wet / (np.max(np.abs(wet)) + 1e-9) * np.max(np.abs(x))


# ================================================================ 武器
def mg_shot(variant: int):
    """マシンガン：重めの芯（低い打撃）＋中域の破裂、耳に刺さる 3〜6 kHz は控えめ。"""
    rng = np.random.default_rng(1000 + variant)
    p = [1.0, 0.93, 1.07, 0.965, 1.035][variant]
    d = 0.30
    x = buf(d)
    place(x, thump(0.16, 210 * p, 72 * p, 0.012, 0.09), 0, 1.0)
    place(x, noise_burst(rng, 0.1, 350 * p, 2600 * p, 0.045, 0.0003), 0, 0.9)
    place(x, noise_burst(rng, 0.02, 2500, 8000, 0.006, 0.0001), 0, 0.45)
    place(x, metal(rng, 0.05, 2900 * p, [1, 1.41, 2.1], 0.02), 0.002, 0.10)
    place(x, noise_burst(rng, 0.3, 0, 900 * p, 0.12, 0.004), 0.004, 0.5)
    place(x, thump(0.12, 120 * p, 60 * p, 0.02, 0.1, 0.002), 0.003, 0.5)
    x = dsp.softclip(x * 2.4, 2.0)
    x = dsp.eq(x, "highshelf", 5000, 0.7, -5)
    x = dsp.eq(x, "peak", 160 * p, 1.0, 2)
    return dsp.fade(x, 0, 0.03)


def shotgun_shot(variant: int):
    rng = np.random.default_rng(1100 + variant)
    p = [1.0, 0.94, 1.05][variant]
    d = 1.1
    x = buf(d)
    place(x, thump(0.5, 160 * p, 44 * p, 0.02, 0.32), 0, 1.0)
    place(x, noise_burst(rng, 0.3, 150, 4200 * p, 0.13, 0.0003), 0, 1.0)
    place(x, noise_burst(rng, 0.03, 2500, 10000, 0.01, 0.0001), 0, 0.5)
    place(x, noise_burst(rng, 1.1, 0, 1300 * p, 0.65, 0.006), 0.005, 0.35)
    # 屋台の壁からの返り（軽いスラップバック）
    place(x, noise_burst(rng, 0.25, 200, 1800, 0.12, 0.002), 0.11, 0.12)
    x = dsp.asym_clip(x * 2.2, drive=1.6, bias=0.05)
    x = dsp.eq(x, "highshelf", 6000, 0.7, -3)
    return dsp.fade(x, 0, 0.1)


def shotgun_pump():
    rng = np.random.default_rng(1150)
    x = buf(0.42)
    for t0, f0, a in [(0.0, 1800, 1.0), (0.04, 1100, 0.6), (0.2, 2300, 0.9), (0.235, 1400, 0.7)]:
        place(x, S(metal(rng, 0.06, f0, [1, 1.6, 2.3, 3.7], 0.035), noise_burst(rng, 0.03, 1000, 6000, 0.01)), t0, a)
        place(x, noise_burst(rng, 0.08, 100, 700, 0.03), t0, 0.5 * a)
    return dsp.fade(x, 0, 0.02)


def rocket_shot(variant: int):
    rng = np.random.default_rng(1200 + variant)
    p = [1.0, 0.92][variant]
    d = 1.4
    n = n_of(d)
    x = np.zeros(n)
    place(x, thump(0.7, 150 * p, 38, 0.035, 0.5), 0, 1.6)
    place(x, noise_burst(rng, 0.3, 120, 2500, 0.12), 0, 0.9)
    place(x, noise_burst(rng, 0.03, 2000, 9000, 0.008, 0.0001), 0, 0.4)
    # 推進の噴射：帯域が上がって離れていく
    t = _t(n)
    cut = 700 + 2600 * (1 - np.exp(-t / 0.08)) * np.exp(-t / 0.9)
    jet = dsp.vlp(dsp.white(n, rng), cut, q=1.4, kind="bp")
    flutter = 1 + 0.35 * np.sin(2 * np.pi * 31 * t + rng.random() * 6) * np.exp(-t / 0.5)
    env = (1 - np.exp(-t / 0.03)) * np.exp(-t / 0.45)
    jet = dsp.lp(jet, 5000, 2)
    place(x, jet * env * flutter, 0.01, 0.55)
    place(x, dsp.bp(dsp.white(n, rng), 3000, 7000, 2) * env * 0.5, 0.01, 0.06)
    x = dsp.softclip(x * 1.5, 1.3)
    return dsp.fade(x, 0, 0.15)


def laser_shot(variant: int):
    rng = np.random.default_rng(1300 + variant)
    p = [1.0, 1.12, 0.9][variant]
    d = 0.5
    n = n_of(d)
    t = _t(n)
    f = 300 * p + 2600 * p * np.exp(-t / 0.06)
    mod = (3.5 * np.exp(-t / 0.12)) * np.sin(2 * np.pi * np.cumsum(f * 1.5) / SR)
    car = np.sin(2 * np.pi * np.cumsum(f) / SR + mod)
    x = car * dsp.env_exp(n, 0.35, 0.001)
    x += 0.5 * dsp.saw(f * 0.5, None, 0) * dsp.env_exp(n, 0.2, 0.001)
    x = dsp.lp(x, 7000, 2)
    x += 0.7 * thump(d, 180, 60, 0.02, 0.12)
    x += 0.3 * noise_burst(rng, d, 3000, 12000, 0.03)
    # 軽いコーラスで太く
    dl = n_of(0.007)
    x = x + 0.5 * np.concatenate((np.zeros(dl), x[:-dl]))
    return dsp.fade(dsp.softclip(x, 1.3), 0.0002, 0.05)


def laser_beam_loop():
    """レーザー照射中のループ（2.0 秒、全成分の周期がループ長の約数なので継ぎ目なし）。"""
    rng = np.random.default_rng(1350)
    d = 2.0
    n = n_of(d)
    t = _t(n)
    x = np.zeros(n)
    for f, a in [(110.0, 1.0), (165.0, 0.5), (220.5, 0.6), (330.0, 0.3), (441.0, 0.2)]:
        x += a * dsp.saw(f, n, rng.random())
    # 15 Hz のうなり（2 秒に 30 周期）
    x *= 0.75 + 0.25 * np.sin(2 * np.pi * 15 * t)
    x = dsp.lp(np.concatenate([x, x, x]), 2500, 2)[n:2 * n]
    shimmer = np.zeros(n)
    for f in (2205.0, 2756.5, 3307.5):
        shimmer += np.sin(2 * np.pi * f * t + rng.random() * 6) * (0.5 + 0.5 * np.sin(2 * np.pi * 4 * t))
    nz = dsp.white(n, rng)
    hiss = dsp.bp(np.concatenate([nz, nz, nz]), 3000, 9000, 2)[n:2 * n]
    y = x + 0.12 * shimmer + 0.08 * hiss
    return dsp.softclip(y * 0.7, 1.2)


def hanabi_shot(variant: int):
    """花火砲の発射：筒の「ポンッ」＋打ち上げの笛（ヒュ〜）。"""
    rng = np.random.default_rng(1400 + variant)
    p = [1.0, 1.08][variant]
    d = 1.1
    n = n_of(d)
    x = np.zeros(n)
    place(x, thump(0.4, 240 * p, 70, 0.015, 0.2), 0, 1.0)
    place(x, noise_burst(rng, 0.25, 0, 1800, 0.1), 0, 0.9)
    place(x, noise_burst(rng, 0.03, 2000, 8000, 0.01), 0, 0.3)
    m = n_of(0.85)
    t = _t(m)
    f = (1300 + 1500 * (t / 0.85) ** 0.7) * p
    f *= 1 + 0.01 * np.sin(2 * np.pi * 9 * t)
    wh = dsp.sine(f, m) + 0.2 * dsp.sine(2 * f, m)
    wh = wh * np.minimum(t / 0.06, 1) * np.exp(-t / 0.5) * 0.25
    wh += 0.06 * dsp.vlp(dsp.white(m, rng), f, q=8, kind="bp") * np.exp(-t / 0.5)
    place(x, wh, 0.05, 1.0)
    return dsp.fade(dsp.softclip(x * 1.3, 1.2), 0, 0.1)


def hanabi_burst(variant: int, scale: float = 1.0):
    """花火の炸裂「パーン」＋星が散るパチパチ。"""
    rng = np.random.default_rng(1450 + variant)
    d = 2.6 * scale
    x = buf(d)
    place(x, noise_burst(rng, 0.05, 800, 12000, 0.012, 0.0001), 0, 1.0)
    place(x, thump(1.4 * scale, 130, 40, 0.03, 0.8 * scale), 0, 0.9)
    place(x, noise_burst(rng, 1.6 * scale, 0, 2200, 0.7 * scale, 0.002), 0, 0.6)
    place(x, crackle(rng, 2.0 * scale, int(160 * scale), 0.35 * scale, 2500, 11000, 0.5, 0.25), 0, 1.0)
    # 余韻の広がり（夜空の反響）
    x = small_verb(x, rng, decay=1.6 * scale, mix=0.25)
    x = dsp.softclip(x * 1.4, 1.3)
    return dsp.fade(x, 0, 0.3)


# ================================================================ 薬莢・ヒット・爆発・破片
def shell(variant: int):
    """真鍮の薬莢が石畳で跳ねる。"""
    rng = np.random.default_rng(2000 + variant)
    p = [1.0, 1.09, 0.93, 1.16][variant]
    x = buf(0.55)
    t0 = 0.0
    gaps = [0.0, rng.uniform(0.09, 0.13), rng.uniform(0.05, 0.08), rng.uniform(0.03, 0.045)]
    amp = [1.0, 0.55, 0.32, 0.18]
    for g, a in zip(gaps, amp):
        t0 += g
        f0 = 3400 * p * rng.uniform(0.97, 1.03)
        hit = S(metal(rng, 0.12, f0, [1, 1.73, 2.61, 3.92], 0.07 * a + 0.02, spread=0.02),
                0.5 * noise_burst(rng, 0.01, 3000, 12000, 0.003, 0.0001))
        place(x, hit, t0, a)
    x = dsp.hp(x, 1500, 2)
    return dsp.fade(x, 0, 0.03)


def hit(variant: int):
    """ロボットの装甲に当たる：硬い金属の「キンッ」＋小さな打撃。"""
    rng = np.random.default_rng(2100 + variant)
    p = [1.0, 1.12, 0.9, 1.05][variant]
    x = buf(0.28)
    place(x, noise_burst(rng, 0.02, 1500, 9000, 0.006, 0.0001), 0, 0.8)
    place(x, metal(rng, 0.25, 1050 * p, [1, 1.48, 2.31, 3.07, 4.2, 5.4], 0.11, spread=0.015), 0, 0.55)
    place(x, thump(0.08, 300, 140, 0.01, 0.04), 0, 0.6)
    x = dsp.eq(x, "highshelf", 7000, 0.7, -3)
    return dsp.fade(dsp.softclip(x * 1.2, 1.2), 0, 0.03)


def hit_heavy(variant: int):
    rng = np.random.default_rng(2150 + variant)
    p = [1.0, 0.88][variant]
    x = buf(0.45)
    place(x, noise_burst(rng, 0.03, 800, 7000, 0.01, 0.0001), 0, 0.8)
    place(x, metal(rng, 0.4, 420 * p, [1, 1.52, 2.27, 2.93, 3.8], 0.22, spread=0.02), 0, 0.6)
    place(x, thump(0.2, 180, 70, 0.015, 0.1), 0, 1.0)
    return dsp.fade(dsp.softclip(x * 1.3, 1.3), 0, 0.05)


def explosion(size: str, variant: int):
    """ロボ撃破の爆発。芯の「ポンッ」（気持ちよさの核）→ 低い爆風 → 破片と火花。"""
    rng = np.random.default_rng({"small": 3000, "medium": 3100, "large": 3200}[size] + variant)
    if size == "small":
        d, boom_f, boom_dec, body_dec, deb, sp = 1.1, (110, 42), 0.4, 0.35, 10, 1.0
    elif size == "medium":
        d, boom_f, boom_dec, body_dec, deb, sp = 1.8, (95, 36), 0.75, 0.6, 18, 0.9
    else:
        d, boom_f, boom_dec, body_dec, deb, sp = 3.4, (85, 28), 1.5, 1.3, 30, 0.8
    pv = [1.0, 0.92, 1.08][variant]
    n = n_of(d)
    t = _t(n)
    x = np.zeros(n)
    # 1. 破裂の瞬間
    place(x, noise_burst(rng, 0.03, 1000, 12000, 0.008, 0.0001), 0, 0.9)
    place(x, thump(0.12, 520 * pv * sp, 160 * pv * sp, 0.01, 0.07), 0, 0.9)  # 「ポン」
    # 2. 低い爆風
    place(x, thump(d, boom_f[0] * pv, boom_f[1], 0.04, boom_dec, 0.002), 0, 1.0)
    # 3. 火炎の本体：低域へ閉じていくノイズ
    body = dsp.pink(n, rng)
    cut = 250 + 5000 * np.exp(-t / (body_dec * 0.35))
    body = dsp.vlp(body, cut, q=0.8) * dsp.env_exp(n, body_dec, 0.003)
    place(x, body, 0, 1.1)
    # 4. 大きいものは二次爆発
    if size != "small":
        k = 1 if size == "medium" else 3
        for i in range(k):
            tt = rng.uniform(0.12, 0.3) + i * 0.22
            place(x, thump(0.8, 90, 40, 0.03, 0.5 * sp), tt, 0.6)
            place(x, noise_burst(rng, 0.6, 0, 2500, 0.3), tt, 0.5)
    # 5. 破片（金属片）と火花
    for _ in range(deb):
        tt = rng.exponential(0.18 * (d / 1.1)) + 0.05
        if tt > d - 0.15:
            continue
        f0 = rng.uniform(1800, 5200)
        place(x, metal(rng, 0.1, f0, [1, 1.7, 2.6], 0.05), tt, rng.uniform(0.04, 0.12))
    place(x, crackle(rng, d * 0.7, deb * 4, 0.12 * d, 3000, 10000, 0.25, 0.04), 0, 1.0)
    x = dsp.asym_clip(x * 1.6, drive=1.8, bias=0.04)
    x = small_verb(x, rng, decay=0.9 if size == "small" else 1.5, mix=0.12)
    return dsp.fade(x, 0, 0.25)


def debris(variant: int):
    """ロボの破片が地面に散らばる。"""
    rng = np.random.default_rng(3300 + variant)
    d = 1.3
    x = buf(d)
    count = [18, 24, 14][variant]
    for i in range(count):
        tt = rng.exponential(0.22) + 0.02
        if tt > d - 0.2:
            continue
        a = rng.uniform(0.25, 1.0) * np.exp(-tt / 0.6)
        if rng.random() < 0.75:
            f0 = rng.uniform(1500, 4800)
            hitn = S(metal(rng, 0.15, f0, [1, 1.62, 2.43, 3.5], rng.uniform(0.03, 0.09)),
                     0.4 * noise_burst(rng, 0.01, 2000, 9000, 0.003))
        else:
            hitn = S(noise_burst(rng, 0.08, 100, 900, 0.03), 0.3 * thump(0.06, 200, 90, 0.01, 0.03))
        place(x, hitn, tt, a)
    return dsp.fade(x, 0, 0.05)


# ================================================================ 祭り・コンボ・ジングル
MINYO = ["D5", "F5", "G5", "A5", "C6", "D6", "F6", "G6"]


def combo_step(level: int):
    """コンボの段階音（1〜8）。民謡音階で 1 段ずつ上がる。上の段ほど音が厚い。"""
    rng = np.random.default_rng(4000 + level)
    m = N(MINYO[level - 1])
    x = buf(0.6)
    place(x, ins.shamisen(rng, m - 12, 0.9, 0.5), 0, 0.8)
    place(x, ins.fm_bell(m, 0.55, 0.9, index=2.0, ratio=3.0), 0, 0.9)
    place(x, ins.kane(rng, 0.6, False, f0=1240 * 2 ** ((level - 1) / 12)), 0, 0.5)
    if level >= 4:
        place(x, ins.fm_bell(m + 12, 0.4, 0.5, index=1.5, ratio=2.0), 0.0, 0.4)
    if level >= 7:
        place(x, ins.shime(rng, 0.8), 0, 0.5)
    return dsp.fade(x, 0, 0.05)


def _brass_mono(rng, midis, dur, vel=1.0):
    return mono(ins.brass(rng, midis, dur, vel))


def jingle_kill(tier: int):
    """「10 KILL!」などの節目。tier 1 = 小、2 = 中、3 = 大。"""
    rng = np.random.default_rng(4100 + tier)
    spb = 60 / 160
    if tier == 1:
        x = buf(1.2)
        place(x, ins.taiko(rng, 1.0), 0, 0.9)
        place(x, ins.kane(rng, 1.0, True), 0, 0.6)
        for i, nm in enumerate(["D5", "A5", "D6"]):
            place(x, ins.fm_bell(N(nm), 0.6, 0.9), i * spb / 2, 0.6)
            place(x, ins.shamisen(rng, N(nm) - 12, 0.8, 0.4), i * spb / 2, 0.5)
    elif tier == 2:
        x = buf(1.7)
        for i, t0 in enumerate([0, spb / 2]):
            place(x, ins.taiko(rng, 0.9 + 0.1 * i), t0, 0.9)
        place(x, ins.kane(rng, 1.0, True), spb / 2, 0.6)
        place(x, _brass_mono(rng, [N("D4"), N("A4"), N("D5")], spb * 0.4), 0, 0.7)
        place(x, _brass_mono(rng, [N("F4"), N("C5"), N("F5")], spb * 1.5), spb / 2, 0.8)
        st, fl = ins.shinobue_phrase([(1, .25, N("C6"), 1, None), (1.25, .25, N("D6"), 1, None),
                                      (1.5, 1.5, N("F6"), 1, "uchi")], rng, spb)
        dsp.mix_into(x, fl, st, 0.9)
    else:
        x = buf(2.6)
        for i, t0 in enumerate([0, spb / 2, spb]):
            place(x, ins.taiko(rng, 0.85 + 0.075 * i, f0=64 if i == 2 else 74, dur=1.8), t0, 0.9)
        place(x, ins.kane(rng, 1.0, True), spb, 0.6)
        place(x, ins.crash(rng, 0.9, 1.8), spb, 0.7)
        place(x, _brass_mono(rng, [N("Bb3"), N("F4"), N("Bb4")], spb * 0.4), 0, 0.7)
        place(x, _brass_mono(rng, [N("C4"), N("G4"), N("C5")], spb * 0.4), spb / 2, 0.75)
        place(x, _brass_mono(rng, [N("D4"), N("A4"), N("D5"), N("F5")], spb * 3), spb, 0.85)
        st, fl = ins.shinobue_phrase([(1, .25, N("D6"), 1, None), (1.25, .25, N("F6"), 1, None),
                                      (1.5, .25, N("G6"), 1, None), (1.75, 2.0, N("A6"), 1, "uchi")], rng, spb)
        dsp.mix_into(x, fl, st, 0.9)
    x = small_verb(x, rng, 1.2, 0.2)
    return dsp.fade(x, 0, 0.2)


def gauge_full():
    rng = np.random.default_rng(4200)
    x = buf(1.6)
    n = n_of(0.5)
    t = _t(n)
    f = 600 * (2400 / 600) ** (t / 0.5)
    sw = dsp.sine(f, n) * (t / 0.5) ** 2 * 0.3 + dsp.vlp(dsp.white(n, rng), f * 2, q=3, kind="bp") * (t / 0.5) ** 2 * 0.3
    place(x, sw, 0, 1.0)
    for i, nm in enumerate(["D6", "A6", "D7"]):
        place(x, ins.fm_bell(N(nm), 1.0, 0.8, index=2.5, ratio=3.5), 0.5 + i * 0.06, 0.6)
    place(x, ins.kane(rng, 1.0, True, dur=1.0), 0.5, 0.7)
    place(x, ins.shime(rng, 1.0), 0.5, 0.5)
    x = small_verb(x, rng, 1.0, 0.25)
    return dsp.fade(x, 0, 0.2)


def bomb_launch():
    """祭り爆弾の打ち上げ：大きい筒の音 → 長い笛（ヒュ〜〜）。1.4 秒。"""
    rng = np.random.default_rng(4300)
    d = 1.45
    n = n_of(d)
    x = np.zeros(n)
    place(x, thump(0.6, 200, 50, 0.02, 0.35), 0, 1.0)
    place(x, noise_burst(rng, 0.4, 0, 1600, 0.18), 0, 0.9)
    m = n_of(1.35)
    t = _t(m)
    f = 900 + 2200 * (t / 1.35) ** 0.8
    f *= 1 + 0.012 * np.sin(2 * np.pi * 7 * t)
    wh = (dsp.sine(f, m) + 0.25 * dsp.sine(2 * f, m)) * np.minimum(t / 0.1, 1) * (0.6 + 0.4 * t / 1.35)
    wh += 0.15 * dsp.vlp(dsp.white(m, rng), f, q=6, kind="bp") * np.minimum(t / 0.1, 1)
    place(x, wh * 0.35, 0.08, 1.0)
    return dsp.fade(x, 0, 0.06)


def bomb_burst():
    """祭り爆弾の炸裂：特大の花火＋画面全体が吹き飛ぶ大爆発＋星の降るパチパチ。"""
    rng = np.random.default_rng(4310)
    d = 4.5
    x = buf(d)
    place(x, noise_burst(rng, 0.06, 500, 14000, 0.02, 0.0001), 0, 1.0)
    place(x, thump(3.0, 90, 24, 0.06, 2.2, 0.002), 0, 1.2)
    place(x, explosion("large", 0), 0.02, 0.9)
    place(x, hanabi_burst(2, 1.5), 0.0, 0.8)
    for tt in (0.35, 0.6, 0.9):
        place(x, hanabi_burst(int(tt * 10) % 3, 0.8), tt, 0.35)
    place(x, crackle(rng, 3.5, 600, 0.9, 3000, 12000, 0.45, 0.5), 0, 1.0)
    x = dsp.asym_clip(x * 1.3, drive=1.5, bias=0.03)
    return dsp.fade(x, 0, 0.5)


def bomb_full():
    x = buf(1.35 + 4.5)
    place(x, bomb_launch(), 0, 1.0)
    place(x, bomb_burst(), 1.35, 1.0)
    return x


def fever_start():
    rng = np.random.default_rng(4400)
    d = 2.6
    x = buf(d)
    rs = mono(ins.noise_riser(rng, 0.5, 600, 10000))
    place(x, rs, 0, 1.2)
    t1 = 0.5
    place(x, ins.taiko(rng, 1.0, f0=60, dur=2.0), t1, 1.0)
    place(x, ins.impact(rng, 2.0, 0.8), t1, 0.8)
    place(x, ins.kane(rng, 1.0, True, dur=1.2), t1, 0.6)
    place(x, ins.crash(rng, 1.0, 2.0), t1, 0.6)
    place(x, _brass_mono(rng, [N("D4"), N("A4"), N("D5"), N("F5"), N("A5")], 1.2), t1, 0.9)
    st, fl = ins.shinobue_phrase([(0, .12, N("A5"), 1, None), (0.12, .12, N("C6"), 1, None),
                                  (0.24, .12, N("D6"), 1, None), (0.36, .12, N("F6"), 1, None),
                                  (0.48, 1.6, N("A6"), 1, "uchi")], rng, 0.5)
    dsp.mix_into(x, fl, n_of(t1 - 0.25), 0.9)
    x = small_verb(x, rng, 1.4, 0.2)
    return dsp.fade(x, 0, 0.3)


# ================================================================ 武器の取得・時間切れ
def weapon_pickup():
    rng = np.random.default_rng(5000)
    x = buf(0.75)
    # 装填の「ガチャッ」
    place(x, S(metal(rng, 0.06, 1900, [1, 1.6, 2.4, 3.3], 0.03), noise_burst(rng, 0.03, 1500, 8000, 0.01)), 0, 0.7)
    place(x, S(metal(rng, 0.08, 1300, [1, 1.5, 2.2, 3.1], 0.04), noise_burst(rng, 0.05, 300, 3000, 0.02)), 0.07, 0.8)
    # 明るい 2 音
    place(x, ins.fm_bell(N("A5"), 0.5, 0.9, 2.0, 2.0), 0.08, 0.6)
    place(x, ins.fm_bell(N("D6"), 0.6, 1.0, 2.0, 2.0), 0.17, 0.7)
    place(x, ins.shamisen(rng, N("D5"), 0.8, 0.5), 0.17, 0.4)
    return dsp.fade(x, 0, 0.05)


def weapon_expire():
    rng = np.random.default_rng(5100)
    d = 0.9
    n = n_of(d)
    t = _t(n)
    f = 520 * (110 / 520) ** (t / 0.7)
    s = dsp.saw(f, None, 0) + 0.5 * dsp.square(f * 1.01, None, 0.3)
    s = dsp.vlp(s, 300 + 3500 * np.exp(-t / 0.25), q=2.0)
    s *= dsp.env_exp(n, 0.8, 0.002)
    x = s * 0.6
    for i, nm in enumerate(["D6", "A5", "D5"]):
        place(x, ins.fm_bell(N(nm), 0.3, 0.6, 1.5, 2.0), i * 0.09, 0.4)
    return dsp.fade(x, 0, 0.1)


def weapon_expire_warn():
    x = buf(0.22)
    for i, t0 in enumerate([0, 0.1]):
        n = n_of(0.06)
        b = dsp.square(1760, n, 0, 0.5) * dsp.env_exp(n, 0.05, 0.001)
        place(x, dsp.lp(b, 5000, 2), t0, 0.5)
    return dsp.fade(x, 0, 0.01)


# ================================================================ プレイヤー
def player_hurt(variant: int):
    rng = np.random.default_rng(6000 + variant)
    p = [1.0, 0.9, 1.1][variant]
    x = buf(0.5)
    place(x, thump(0.3, 140 * p, 48, 0.02, 0.22), 0, 1.0)
    crunch = noise_burst(rng, 0.15, 250, 3500, 0.06)
    place(x, dsp.asym_clip(crunch * 4, 2.5, 0.2), 0, 0.5)
    place(x, metal(rng, 0.2, 620 * p, [1, 1.33, 1.97], 0.08), 0.005, 0.2)
    # 低くこもった余韻（衝撃で耳がつまる感じ）
    place(x, noise_burst(rng, 0.45, 0, 500, 0.3, 0.01), 0.01, 0.4)
    x = dsp.softclip(x * 1.4, 1.3)
    return dsp.fade(x, 0, 0.05)


def player_lowhealth_loop():
    """体力低下の警告：心音「ドクン」（1.0 秒でループ。末尾は無音に収まる）。"""
    x = buf(1.0)
    for t0, a in [(0.0, 1.0), (0.24, 0.7)]:
        place(x, thump(0.4, 75, 42, 0.02, 0.22, 0.004), t0, a)
        place(x, dsp.lp(thump(0.1, 160, 80, 0.01, 0.05), 400, 2), t0, 0.3 * a)
    x = dsp.lp(x, 600, 2)
    x[-n_of(0.05):] *= np.linspace(1, 0, n_of(0.05)) ** 2
    return x


def player_jump():
    rng = np.random.default_rng(6100)
    d = 0.32
    n = n_of(d)
    t = _t(n)
    w = dsp.vlp(dsp.white(n, rng), 300 + 1400 * (t / d), q=1.2, kind="bp")
    w *= np.sin(np.pi * np.minimum(t / d, 1)) ** 1.5
    x = 0.6 * w
    # 踏み切りの砂利
    place(x, footstep_core(rng, 0.7), 0, 0.6)
    return dsp.fade(x, 0, 0.03)


def footstep_core(rng, vel=1.0):
    x = buf(0.2)
    grains = rng.integers(10, 20)
    for _ in range(grains):
        tt = abs(rng.normal(0.012, 0.012))
        place(x, noise_burst(rng, 0.012, rng.uniform(1500, 3000), rng.uniform(5000, 9000), 0.003, 0.0001),
              tt, rng.uniform(0.15, 0.5))
    place(x, thump(0.12, 140, 70, 0.008, 0.05), 0, 0.6)
    place(x, noise_burst(rng, 0.1, 100, 800, 0.035), 0, 0.5)
    return x * vel


def player_land(variant: int):
    rng = np.random.default_rng(6200 + variant)
    x = buf(0.45)
    place(x, thump(0.35, 120 * [1, 0.9][variant], 42, 0.015, 0.16), 0, 1.0)
    place(x, footstep_core(rng, 1.0), 0, 0.9)
    place(x, footstep_core(rng, 0.5), 0.035, 0.6)
    return dsp.fade(x, 0, 0.03)


def player_footstep(variant: int):
    rng = np.random.default_rng(6300 + variant)
    return dsp.fade(footstep_core(rng, 1.0), 0, 0.02)


# ================================================================ UI・進行
def ui_cursor():
    rng = np.random.default_rng(7000)
    x = buf(0.12)
    place(x, metal(rng, 0.12, 1900, [1, 2.76], 0.05, amp_fall=1.5), 0, 0.5)
    place(x, dsp.sine(1900, n_of(0.12)) * dsp.env_exp(n_of(0.12), 0.06, 0.001), 0, 0.5)
    return dsp.fade(x, 0, 0.02)


def ui_select():
    rng = np.random.default_rng(7100)
    x = buf(0.5)
    place(x, ins.kane(rng, 0.7, False), 0, 0.5)
    place(x, ins.fm_bell(N("D6"), 0.35, 0.8, 1.8, 2.0), 0, 0.6)
    place(x, ins.fm_bell(N("A6"), 0.45, 0.9, 1.8, 2.0), 0.065, 0.7)
    return dsp.fade(x, 0, 0.04)


def ui_back():
    rng = np.random.default_rng(7200)
    x = buf(0.3)
    place(x, ins.fm_bell(N("A5"), 0.2, 0.7, 1.2, 2.0), 0, 0.5)
    place(x, ins.fm_bell(N("D5"), 0.25, 0.7, 1.2, 2.0), 0.06, 0.5)
    place(x, ins.taiko_ka(rng, 0.5), 0, 0.3)
    return dsp.fade(x, 0, 0.03)


def wave_start():
    rng = np.random.default_rng(7300)
    spb = 60 / 150
    x = buf(2.2)
    for t0, v in [(0, 0.9), (spb, 0.9), (spb * 2, 0.8), (spb * 2.5, 1.0)]:
        place(x, ins.taiko(rng, v), t0, 0.9)
    place(x, ins.kane(rng, 1.0, True), spb * 2.5, 0.6)
    st, fl = ins.shinobue_phrase([(2.5, .5, N("A5"), 1, "uchi"), (3, .5, N("C6"), 1, None),
                                  (3.5, 1.5, N("D6"), 1, "scoop")], rng, spb)
    dsp.mix_into(x, fl, st, 0.8)
    x = small_verb(x, rng, 1.2, 0.2)
    return dsp.fade(x, 0, 0.2)


def boss_appear():
    rng = np.random.default_rng(7400)
    d = 4.2
    n = n_of(d)
    t = _t(n)
    x = np.zeros(n)
    # 低いうなり（上がっていく）
    f = 36 * (1 + 0.25 * t / d)
    drone = sum(dsp.saw(f * r, None, rng.random()) for r in (1, 1.006, 2.003, 1.5))
    drone = dsp.vlp(drone, 120 + 900 * (t / d) ** 2, q=1.5)
    x += 0.4 * drone * np.minimum(t / 1.0, 1) * np.minimum((d - t) / 0.6, 1)
    # 大太鼓が間を詰めて 3 発
    for t0 in (0.0, 1.2, 2.0, 2.5):
        place(x, ins.taiko(rng, 1.0, f0=52, dur=2.0), t0, 1.0)
    place(x, ins.kane(rng, 1.0, True, f0=820, dur=1.5), 2.5, 0.6)
    place(x, _brass_mono(rng, [N("D2"), N("A2"), N("D3"), N("Eb3")], 1.4), 2.5, 1.0)
    place(x, ins.impact(rng, 1.7, 1.0), 2.5, 0.8)
    x = small_verb(x, rng, 1.8, 0.2)
    x = dsp.softclip(x, 1.2)
    return dsp.fade(x, 0, 0.3)


def gameover():
    rng = np.random.default_rng(7500)
    spb = 60 / 84
    x = buf(4.0)
    st, fl = ins.shinobue_phrase([(0, .5, N("A5"), 1, "uchi"), (.5, .5, N("G5"), 1, None),
                                  (1, .5, N("F5"), 1, None), (1.5, .5, N("E5"), 1, None),
                                  (2, 2.5, N("D5"), 1, "scoop")], rng, spb)
    dsp.mix_into(x, fl, st, 0.9)
    place(x, ins.taiko(rng, 0.8, f0=60, dur=2.0), 0, 0.7)
    place(x, ins.taiko(rng, 0.7, f0=56, dur=2.5), 2 * spb, 0.7)
    place(x, ins.kane(rng, 0.6, True, f0=900, dur=2.0), 2 * spb, 0.4)
    pad = mono(ins.saw_pad(rng, [N("D3"), N("A3"), N("F4")], 2.8, 0.8, cutoff=1200, attack=0.4, release=0.8))
    place(x, pad, 0, 0.5)
    x = small_verb(x, rng, 2.0, 0.3)
    return dsp.fade(x, 0, 0.4)


def highscore():
    rng = np.random.default_rng(7600)
    spb = 60 / 150
    x = buf(3.2)
    seq = [("D5", 0), ("F#5", .5), ("A5", 1), ("D6", 1.5)]
    for nm, b in seq:
        place(x, _brass_mono(rng, [N(nm), N(nm) - 12], spb * 0.45), b * spb, 0.7)
        place(x, ins.taiko(rng, 0.8), b * spb, 0.6)
    place(x, _brass_mono(rng, [N("D4"), N("F#4"), N("A4"), N("D5"), N("F#5")], spb * 3.5), 2 * spb, 0.9)
    place(x, ins.taiko(rng, 1.0, f0=64, dur=1.8), 2 * spb, 0.9)
    place(x, ins.kane(rng, 1.0, True, dur=1.2), 2 * spb, 0.6)
    place(x, ins.crash(rng, 0.9, 2.0), 2 * spb, 0.6)
    for i in range(10):
        place(x, ins.fm_bell(N(["D6", "F#6", "A6", "D7"][i % 4]), 0.4, 0.4), 2 * spb + 0.08 * i, 0.3)
    x = small_verb(x, rng, 1.4, 0.2)
    return dsp.fade(x, 0, 0.3)


# ================================================================ 一覧
def registry():
    """(名前, 分類, 目標ラウドネス, 生成関数, ループするか)"""
    R = []
    def add(name, cat, lufs, fn, loop=False):
        R.append((name, cat, lufs, fn, loop))
    for v in range(5):
        add(f"sfx_weapon_mg_{v + 1:02d}", "weapon", -18.5, lambda v=v: mg_shot(v))
    for v in range(3):
        add(f"sfx_weapon_shotgun_{v + 1:02d}", "weapon", -14.0, lambda v=v: shotgun_shot(v))
    add("sfx_weapon_shotgun_pump_01", "foley", -21.0, shotgun_pump)
    for v in range(2):
        add(f"sfx_weapon_rocket_{v + 1:02d}", "weapon", -13.5, lambda v=v: rocket_shot(v))
    for v in range(3):
        add(f"sfx_weapon_laser_{v + 1:02d}", "weapon", -15.5, lambda v=v: laser_shot(v))
    add("sfx_weapon_laser_beam_loop_01", "weapon", -19.0, laser_beam_loop, True)
    for v in range(2):
        add(f"sfx_weapon_hanabi_{v + 1:02d}", "weapon", -15.0, lambda v=v: hanabi_shot(v))
    for v in range(3):
        add(f"sfx_weapon_hanabi_burst_{v + 1:02d}", "explosion", -12.5, lambda v=v: hanabi_burst(v))
    for v in range(4):
        add(f"sfx_shell_{v + 1:02d}", "shell", -28.0, lambda v=v: shell(v))
    for v in range(4):
        add(f"sfx_hit_{v + 1:02d}", "hit", -21.0, lambda v=v: hit(v))
    for v in range(2):
        add(f"sfx_hit_heavy_{v + 1:02d}", "hit", -20.0, lambda v=v: hit_heavy(v))
    for v in range(3):
        add(f"sfx_explosion_small_{v + 1:02d}", "explosion", -13.0, lambda v=v: explosion("small", v))
    for v in range(2):
        add(f"sfx_explosion_medium_{v + 1:02d}", "explosion", -11.0, lambda v=v: explosion("medium", v))
    for v in range(2):
        add(f"sfx_explosion_large_{v + 1:02d}", "explosion", -9.0, lambda v=v: explosion("large", v))
    for v in range(3):
        add(f"sfx_debris_{v + 1:02d}", "debris", -22.0, lambda v=v: debris(v))
    for lv in range(1, 9):
        add(f"sfx_combo_step_{lv:02d}", "fest", -21.0 + 0.25 * lv, lambda lv=lv: combo_step(lv))
    for tier in (1, 2, 3):
        add(f"sfx_jingle_kill_{tier:02d}", "fest", -17.0 + 0.75 * tier, lambda tier=tier: jingle_kill(tier))
    add("sfx_gauge_full_01", "fest", -17.0, gauge_full)
    add("sfx_bomb_matsuri_01", "explosion", -9.0, bomb_full)
    add("sfx_bomb_launch_01", "fest", -15.0, bomb_launch)
    add("sfx_bomb_burst_01", "explosion", -9.0, bomb_burst)
    add("sfx_fever_start_01", "fest", -14.0, fever_start)
    add("sfx_weapon_pickup_01", "player", -18.0, weapon_pickup)
    add("sfx_weapon_expire_01", "player", -20.0, weapon_expire)
    add("sfx_weapon_expire_warn_01", "player", -23.0, weapon_expire_warn)
    for v in range(3):
        add(f"sfx_player_hurt_{v + 1:02d}", "player", -16.0, lambda v=v: player_hurt(v))
    add("sfx_player_lowhealth_loop_01", "player", -22.0, player_lowhealth_loop, True)
    add("sfx_player_jump_01", "player", -25.0, player_jump)
    for v in range(2):
        add(f"sfx_player_land_{v + 1:02d}", "player", -22.0, lambda v=v: player_land(v))
    for v in range(6):
        add(f"sfx_player_footstep_{v + 1:02d}", "player", -28.0, lambda v=v: player_footstep(v))
    add("sfx_ui_cursor_01", "ui", -26.0, ui_cursor)
    add("sfx_ui_select_01", "ui", -22.5, ui_select)
    add("sfx_ui_back_01", "ui", -24.0, ui_back)
    add("sfx_event_wave_start_01", "event", -16.0, wave_start)
    add("sfx_event_boss_appear_01", "event", -13.0, boss_appear)
    add("sfx_event_gameover_01", "event", -16.0, gameover)
    add("sfx_event_highscore_01", "event", -16.0, highscore)
    return R
