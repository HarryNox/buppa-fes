#!/usr/bin/env python3
# tako:run python3 verify.py
"""納品物を機械的に検証し、画像と文書を書き出す。

  python3 verify.py

1. Library の全ファイルを ffmpeg（ebur128）で計測：統合ラウドネス・最大モーメンタリ・サンプルピーク・真のピーク
2. 形式の確認（効果音 = 44.1 kHz / 16 bit / モノラル、BGM = 44.1 kHz / ステレオ / Vorbis）
3. BGM：ogg をデコードしてループ継ぎ目の不連続を検出、テンポと調を推定（通常戦闘とフィーバーの一致）
4. マシンガン連射試聴ファイルの 1 発ごとのピーク・RMS の偏り
5. 画像：docs/audio-check/*.png、結果：docs/audio-check/results.json、文書：docs/audio-*.md
どれかが基準を外れると終了コード 1。
"""
from __future__ import annotations

import json
import os
import re
import subprocess
import sys

sys.dont_write_bytecode = True  # 担当フォルダに __pycache__ を残さない

import numpy as np
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt  # noqa: E402
from scipy import signal  # noqa: E402
from scipy.io import wavfile  # noqa: E402

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
sys.path.insert(0, HERE)
from buppa_audio import dsp  # noqa: E402
import docs_gen  # noqa: E402

LIB = os.path.join(ROOT, "Assets", "_Project", "Audio", "Library")
CHECK = os.path.join(ROOT, "docs", "audio-check")
FFMPEG = os.environ.get("FFMPEG", "/opt/homebrew/bin/ffmpeg")
FFPROBE = os.path.join(os.path.dirname(FFMPEG), "ffprobe")
SR = 44100

C1, C2, GRID, INK, INK2 = "#257de0", "#f47230", "#e7e7e7", "#1f1f1f", "#6b6b6b"
plt.rcParams.update({"font.size": 8, "axes.edgecolor": "#c8c8c8", "axes.labelcolor": INK2,
                     "xtick.color": INK2, "ytick.color": INK2, "axes.grid": True, "grid.color": GRID,
                     "grid.linewidth": 0.6, "axes.titlesize": 9, "axes.titlecolor": INK,
                     "figure.facecolor": "white", "axes.facecolor": "white"})

SFX_PEAK_MAX = -1.0
BGM_LUFS, BGM_TOL = -16.0, 0.5
FAILS: list[str] = []


def fail(msg):
    FAILS.append(msg)
    print("  NG:", msg)


# ---------------------------------------------------------------- 計測
def ebur128(path: str, pad: bool) -> dict:
    af = ("apad=pad_dur=0.5," if pad else "") + "ebur128=peak=true+sample"
    p = subprocess.run([FFMPEG, "-hide_banner", "-nostats", "-i", path, "-af", af, "-f", "null", "-"],
                       capture_output=True, text=True)
    log = p.stderr
    ms = [float(v) for v in re.findall(r"M:\s*(-?[\d.]+)", log)]
    summ = log[log.rfind("Summary:"):]
    g = lambda pat: float(re.search(pat, summ, re.S).group(1))
    return {"I": g(r"I:\s*(-?[\d.]+) LUFS"), "LRA": g(r"LRA:\s*(-?[\d.]+) LU"),
            "M_max": max(ms) if ms else None,
            "sample_peak": g(r"Sample peak:\s*Peak:\s*(-?[\d.inf]+) dBFS"),
            "true_peak": g(r"True peak:\s*Peak:\s*(-?[\d.inf]+) dBFS")}


def probe(path: str) -> dict:
    p = subprocess.run([FFPROBE, "-v", "error", "-show_streams", "-show_format", "-of", "json", path],
                       capture_output=True, text=True, check=True)
    return json.loads(p.stdout)


def decode(path: str, channels: int) -> np.ndarray:
    p = subprocess.run([FFMPEG, "-v", "error", "-i", path, "-f", "f32le", "-ac", str(channels), "-ar", str(SR), "-"],
                       capture_output=True, check=True)
    x = np.frombuffer(p.stdout, dtype=np.float32).astype(np.float64)
    return x.reshape(-1, channels).T


# ---------------------------------------------------------------- 継ぎ目
def seam_stats(x: np.ndarray) -> dict:
    """ループ継ぎ目（末尾→先頭）の不連続を、曲全体の分布と比べる。

    - step: 隣り合うサンプルの差 |x[n]-x[n-1]|
    - resid: 2 次予測の残差 |x[n]-2x[n-1]+x[n-2]|（クリックに敏感）
    - hf: 8 kHz 以上の成分の 5 ms 窓エネルギー
    継ぎ目の値が全体の何パーセンタイルにあたるかを出す（99.9 未満なら「普段の音の動き」の範囲）。
    """
    X = x if x.ndim == 2 else x[None, :]
    L = X.shape[1]
    step = np.max(np.abs(X - np.roll(X, 1, axis=1)), axis=0)
    resid = np.max(np.abs(X - 2 * np.roll(X, 1, axis=1) + np.roll(X, 2, axis=1)), axis=0)
    seam_step = step[0]
    seam_res = max(resid[0], resid[1])
    hf_sig = dsp.hp(np.concatenate([X, X, X], axis=1), 8000, 4)[:, L:2 * L]
    e = np.sum(hf_sig ** 2, axis=0)
    w = dsp.n_of(0.005)
    cs = np.concatenate(([0], np.cumsum(np.roll(e, w // 2))))
    win = (cs[w:] - cs[:-w])  # 窓 i は [i - w/2, i + w/2)
    hf_db = 10 * np.log10(win + 1e-20)
    seam_hf = hf_db[0]
    pct = lambda arr, v: float(100.0 * np.mean(arr < v))
    return {"samples": L,
            "seam_step": float(seam_step), "step_p50": float(np.percentile(step, 50)),
            "step_p999": float(np.percentile(step, 99.9)), "step_pct": pct(step, seam_step),
            "seam_resid": float(seam_res), "resid_p999": float(np.percentile(resid, 99.9)),
            "resid_pct": pct(resid, seam_res),
            "seam_hf_db": float(seam_hf), "hf_p50_db": float(np.percentile(hf_db, 50)),
            "hf_p999_db": float(np.percentile(hf_db, 99.9)), "hf_pct": pct(hf_db, seam_hf),
            "step_series": step, "resid_series": resid}


def codec_seam(key: str, x: np.ndarray) -> dict | None:
    """ogg 化で継ぎ目だけ音質が落ちていないか：build が保存した原音（全小節頭の前後 1024 サンプル）と
    デコード結果の差から、小節頭ごとの SNR を出し、継ぎ目（0 小節目の頭）がほかの小節頭の分布から外れていないかを見る。"""
    path = os.path.join(HERE, "seam_ref", f"{key}.npz")
    if not os.path.exists(path):
        return None
    ref = np.load(path)
    W = int(ref["W"])
    L = x.shape[1]
    ext = np.concatenate([x[:, -W:], x, x[:, :W]], axis=1)
    rms = lambda v: float(np.sqrt(np.mean(v ** 2)) + 1e-20)
    snr = {"before": [], "after": []}
    for h, r in zip(ref["heads"], ref["segs"]):
        d = ext[:, h:h + 2 * W]
        snr["before"].append(dsp.to_db(rms(r[:, :W]) / rms(d[:, :W] - r[:, :W])))
        snr["after"].append(dsp.to_db(rms(r[:, W:]) / rms(d[:, W:] - r[:, W:])))
    out = {"bars": len(ref["heads"])}
    for side in ("before", "after"):
        v = np.array(snr[side])
        others = v[1:]
        out[f"snr_seam_{side}_db"] = float(v[0])
        out[f"snr_others_{side}_min_db"] = float(others.min())
        out[f"snr_others_{side}_median_db"] = float(np.median(others))
        out[f"snr_seam_{side}_rank"] = int(np.sum(others < v[0]))  # 継ぎ目より SNR が低い小節頭の数
    # 対照：同じ音を「ファイルの真ん中」で符号化した場合の SNR
    r0 = ref["segs"][0]
    rd = ref["rot_dec"]
    out["snr_control_before_db"] = dsp.to_db(rms(r0[:, :W]) / rms(rd[:, :W] - r0[:, :W]))
    out["snr_control_after_db"] = dsp.to_db(rms(r0[:, W:]) / rms(rd[:, W:] - r0[:, W:]))
    out["snr_series"] = {k: [round(float(t), 2) for t in v] for k, v in snr.items()}
    return out


def plot_seam(name: str, x: np.ndarray, st: dict, out: str):
    X = x if x.ndim == 2 else x[None, :]
    L = X.shape[1]
    fig, ax = plt.subplots(3, 1, figsize=(9, 7.2))
    w = dsp.n_of(0.01)
    seg = np.concatenate([X[:, L - w:], X[:, :w]], axis=1)
    t = (np.arange(-w, w)) / SR * 1000
    ax[0].plot(t, seg[0], color=C1, lw=1, label="L" if X.shape[0] == 2 else "mono")
    if X.shape[0] == 2:
        ax[0].plot(t, seg[1], color=C2, lw=1, label="R")
    ax[0].axvline(0, color=INK, lw=0.8, ls="--")
    ax[0].set_title(f"{name}: waveform across the loop seam (end -> start), +/-10 ms")
    ax[0].set_xlabel("ms from seam"); ax[0].legend(loc="upper right", frameon=False)
    wl = SR
    seg2 = np.concatenate([X[:, L - wl:], X[:, :wl]], axis=1).mean(axis=0)
    f, tt, S = signal.spectrogram(seg2, SR, nperseg=1024, noverlap=896)
    ax[1].pcolormesh(tt - 1.0, f / 1000, 10 * np.log10(S + 1e-14), shading="auto", cmap="magma", vmin=-140, vmax=-40)
    ax[1].axvline(0, color="white", lw=0.8, ls="--")
    ax[1].set_ylim(0, 16); ax[1].set_ylabel("kHz"); ax[1].set_xlabel("s from seam")
    ax[1].set_title("spectrogram across the seam (no vertical stripe = no click)"); ax[1].grid(False)
    r = st["resid_series"]
    k = dsp.n_of(0.05)
    rr = np.concatenate([r[L - k:], r[:k]])
    ax[2].plot(np.arange(-k, k) / SR * 1000, rr, color=C1, lw=0.7)
    ax[2].axhline(st["resid_p999"], color=C2, lw=1, ls="--")
    ax[2].text(-k / SR * 1000, st["resid_p999"], " 99.9th pct of whole file", color=INK2, va="bottom")
    ax[2].axvline(0, color=INK, lw=0.8, ls="--")
    ax[2].set_title(f"2nd-order prediction residual (click detector): seam = {st['seam_resid']:.4f}, "
                    f"percentile {st['resid_pct']:.1f}")
    ax[2].set_xlabel("ms from seam")
    fig.tight_layout(); fig.savefig(out, dpi=110); plt.close(fig)


# ---------------------------------------------------------------- テンポと調
KK_MAJ = np.array([6.35, 2.23, 3.48, 2.33, 4.38, 4.09, 2.52, 5.19, 2.39, 3.66, 2.29, 2.88])
KK_MIN = np.array([6.33, 2.68, 3.52, 5.38, 2.60, 3.53, 2.54, 4.75, 3.98, 2.69, 3.34, 3.17])
PCS = ["C", "C#", "D", "Eb", "E", "F", "F#", "G", "Ab", "A", "Bb", "B"]


def chroma(x: np.ndarray) -> np.ndarray:
    """倍音を基音に寄せた音高クラス分布（各フレームで顕著な 6 音だけを数える）。

    単純な FFT の折り畳みでは D の第 3 倍音（A）が強く出て A マイナーと誤判定しやすいので、
    候補音高ごとに 6 次までの倍音を重み付きで足した「顕著さ」を使う。
    """
    m = x.mean(axis=0) if x.ndim == 2 else x
    f, t, S = signal.stft(m, SR, nperseg=8192, noverlap=8192 - 2048)
    M = np.abs(S)
    Lg = np.log1p(1000 * M / (M.max() + 1e-12))
    pitches = np.arange(36, 97)
    fp = 440 * 2 ** ((pitches - 69) / 12)
    sal = np.zeros((len(pitches), Lg.shape[1]))
    for h in range(1, 7):
        idx = np.clip(np.round(fp * h / (SR / 8192)).astype(int), 0, len(f) - 1)
        sal += (0.8 ** (h - 1)) * Lg[idx]
    thr = np.sort(sal, axis=0)[-6]
    sal = np.where(sal >= thr, sal, 0)
    c = np.zeros(12)
    for i, p in enumerate(pitches):
        c[p % 12] += sal[i].sum()
    return c / c.max()


def key_of(c: np.ndarray):
    res = []
    for k in range(12):
        res.append((np.corrcoef(c, np.roll(KK_MAJ, k))[0, 1], f"{PCS[k]} major"))
        res.append((np.corrcoef(c, np.roll(KK_MIN, k))[0, 1], f"{PCS[k]} minor"))
    res.sort(reverse=True)
    return res[0][1], float(res[0][0]), res[1][1], float(res[1][0])


def onset_env(x: np.ndarray, hop: int = 256):
    m = x.mean(axis=0) if x.ndim == 2 else x
    f, t, S = signal.stft(m, SR, nperseg=1024, noverlap=1024 - hop, boundary=None, padded=False)
    lm = np.log1p(1000 * np.abs(S))
    flux = np.maximum(0, np.diff(lm, axis=1)).sum(axis=0)
    flux = flux - signal.medfilt(flux, 31)
    return np.maximum(flux, 0), SR / hop


def tempo_of(x: np.ndarray, lo=90.0, hi=200.0):
    env, fr = onset_env(x)
    env = env - env.mean()
    ac = signal.fftconvolve(env, env[::-1])[len(env) - 1:]
    ac /= ac[0]
    lags = np.arange(len(ac))
    bpms = np.arange(lo, hi, 0.05)
    score = []
    for b in bpms:
        P = 60.0 / b * fr
        score.append(np.mean([np.interp(k * P, lags, ac) for k in (1, 2, 4, 8)]))
    score = np.array(score)
    i = int(np.argmax(score))
    b = float(bpms[i])
    # 拍の位相（0 拍目がサンプル 0 からどれだけずれているか）
    P = 60.0 / b * fr
    env2, _ = onset_env(x)
    phases = np.linspace(0, P, 200, endpoint=False)
    ph_score = [np.sum(np.interp(np.arange(ph, len(env2) - 1, P), np.arange(len(env2)), env2)) for ph in phases]
    ph = phases[int(np.argmax(ph_score))] / fr  # 秒
    # STFT の中心ずれ（nperseg/2）と差分の 1 フレームを補正
    ph = ph + (1024 / 2) / SR + 256 / SR / 2
    period = 60.0 / b
    ph = ((ph + period / 2) % period) - period / 2
    return b, bpms, score, float(ph)


# ---------------------------------------------------------------- 画像
def plot_bgm(name: str, x: np.ndarray, meta: dict, out: str):
    fig, ax = plt.subplots(2, 1, figsize=(10, 5.2), sharex=True)
    t = np.arange(x.shape[1]) / SR
    step = 50
    ax[0].plot(t[::step], x[0, ::step], color=C1, lw=0.3, label="L")
    ax[0].plot(t[::step], -np.abs(x[1, ::step]), color=C2, lw=0.3, alpha=0.6, label="R (mirrored)")
    for y in (dsp.db(-1), -dsp.db(-1)):
        ax[0].axhline(y, color=INK, lw=0.6, ls="--")
    bar = 60.0 / meta["bpm"] * meta["beats_per_bar"]
    for b in range(0, meta["bars"] + 1, 8):
        ax[0].axvline(b * bar, color="#b0b0b0", lw=0.6)
        ax[1].axvline(b * bar, color="white", lw=0.5, alpha=0.6)
    ax[0].set_ylim(-1, 1)
    ax[0].set_title(f"{meta['file']}  {meta['bpm']} BPM, {meta['bars']} bars, loop {meta['samples']} samples "
                    f"| dashed = -1 dBFS | grey = every 8 bars")
    ax[0].legend(loc="upper right", frameon=False, ncol=2)
    f, tt, S = signal.spectrogram(x.mean(axis=0), SR, nperseg=2048, noverlap=1024)
    ax[1].pcolormesh(tt, f / 1000, 10 * np.log10(S + 1e-14), shading="auto", cmap="magma", vmin=-130, vmax=-40)
    ax[1].set_yscale("symlog", linthresh=1.0); ax[1].set_ylim(0.03, 20)
    ax[1].set_ylabel("kHz"); ax[1].set_xlabel("seconds"); ax[1].grid(False)
    fig.tight_layout(); fig.savefig(out, dpi=110); plt.close(fig)


def plot_sfx_sheet(title: str, items: list, out: str):
    n = len(items)
    cols = 4
    rows = int(np.ceil(n / cols))
    fig, axes = plt.subplots(rows * 2, cols, figsize=(12, 2.3 * rows + 0.6),
                             gridspec_kw={"height_ratios": [1, 1] * rows})
    axes = np.atleast_2d(axes)
    for i in range(rows * cols):
        r, c = divmod(i, cols)
        aw, asp = axes[2 * r, c], axes[2 * r + 1, c]
        if i >= n:
            aw.axis("off"); asp.axis("off"); continue
        name, x, m = items[i]
        t = np.arange(len(x)) / SR
        aw.plot(t, x, color=C1, lw=0.4)
        aw.axhline(dsp.db(-1), color=C2, lw=0.7, ls="--"); aw.axhline(-dsp.db(-1), color=C2, lw=0.7, ls="--")
        aw.set_ylim(-1, 1); aw.set_xlim(0, t[-1])
        aw.set_title(f"{name}\nM {m['M_max']:.1f} LUFS | TP {m['true_peak']:.1f} dB", fontsize=7)
        aw.tick_params(labelsize=6)
        f, tt, S = signal.spectrogram(x, SR, nperseg=512, noverlap=448)
        asp.pcolormesh(tt, f / 1000, 10 * np.log10(S + 1e-14), shading="auto", cmap="magma", vmin=-130, vmax=-30)
        asp.set_ylim(0, 20); asp.grid(False); asp.tick_params(labelsize=6)
    fig.suptitle(title + "  (top: waveform, orange dashed = -1 dBFS | bottom: spectrogram 0-20 kHz)", fontsize=9)
    fig.tight_layout(); fig.savefig(out, dpi=100); plt.close(fig)


# ---------------------------------------------------------------- 本体
def main():
    os.makedirs(CHECK, exist_ok=True)
    for fn in os.listdir(CHECK):  # 前回の画像を消してから書き直す（残骸を残さない）
        if fn.endswith(".png"):
            os.remove(os.path.join(CHECK, fn))
    with open(os.path.join(HERE, "manifest.json")) as f:
        man = json.load(f)
    results = {"sfx": [], "bgm": [], "mg_preview": {}, "fails": []}

    # ---- 効果音
    print("効果音を計測")
    cats: dict[str, list] = {}
    for e in man["sfx"]:
        path = os.path.join(LIB, e["file"])
        sr, y = wavfile.read(path)
        pr = probe(path)["streams"][0]
        if sr != SR or y.ndim != 1 or y.dtype != np.int16 or pr["channels"] != 1:
            fail(f"{e['file']}: 形式が違う（{sr} Hz, ch={pr['channels']}, {y.dtype}）")
        x = y.astype(np.float64) / 32768.0
        m = ebur128(path, pad=True)
        if m["sample_peak"] > SFX_PEAK_MAX or m["true_peak"] > SFX_PEAK_MAX:
            fail(f"{e['file']}: ピーク超過（sample {m['sample_peak']}, true {m['true_peak']}）")
        lead = int(np.argmax(np.abs(x) > np.max(np.abs(x)) * dsp.db(-40)))
        row = dict(e, **{"ff": m, "lead_silence_ms": round(lead / SR * 1000, 2)})
        if lead / SR > 0.002:
            fail(f"{e['file']}: 頭の無音が {lead / SR * 1000:.1f} ms")
        if e["loop"]:
            st = seam_stats(x)
            row["seam"] = {k: v for k, v in st.items() if not k.endswith("series")}
            plot_seam(e["file"], x, st, os.path.join(CHECK, f"loop_seam_{e['file'][:-4]}.png"))
            if st["resid_pct"] >= 99.9 or st["step_pct"] >= 99.9:
                fail(f"{e['file']}: ループ継ぎ目が不連続（resid pct {st['resid_pct']:.2f}）")
        results["sfx"].append(row)
        cats.setdefault(e["category"], []).append((e["file"][:-4], x, m))
    for cat, items in cats.items():
        for k in range(0, len(items), 16):
            suffix = f"_{k // 16 + 1}" if len(items) > 16 else ""
            plot_sfx_sheet(f"SFX category: {cat}", items[k:k + 16], os.path.join(CHECK, f"sfx_{cat}{suffix}.png"))

    # 種類ごとの相対バランス：爆発 > 発射 > ヒット > UI
    lv = {c: [r["ff"]["M_max"] for r in results["sfx"] if r["category"] == c]
          for c in ("explosion", "weapon", "hit", "ui")}
    order = ["explosion", "weapon", "hit", "ui"]
    for a, b in zip(order, order[1:]):
        if min(lv[a]) <= max(lv[b]):
            fail(f"相対バランス：{a} の最小 {min(lv[a]):.1f} が {b} の最大 {max(lv[b]):.1f} 以下")
    results["balance"] = {c: {"min": min(v), "max": max(v), "mean": float(np.mean(v)), "n": len(v)} for c, v in lv.items()}
    fig, ax = plt.subplots(figsize=(8, 3.6))
    allc = sorted({r["category"] for r in results["sfx"]},
                  key=lambda c: -np.mean([r["ff"]["M_max"] for r in results["sfx"] if r["category"] == c]))
    for i, c in enumerate(allc):
        v = [r["ff"]["M_max"] for r in results["sfx"] if r["category"] == c]
        col = C1 if c in order else "#9a9a9a"
        ax.scatter(np.full(len(v), i) + np.linspace(-0.15, 0.15, len(v)), v, s=22, color=col, edgecolor="white", lw=1)
        ax.text(i, max(v) + 0.8, f"{np.mean(v):.1f}", ha="center", color=INK2, fontsize=7)
    ax.set_xticks(range(len(allc))); ax.set_xticklabels(allc)
    ax.set_ylabel("max momentary loudness (LUFS)")
    ax.set_title("SFX loudness by category (blue = ranked categories: explosion > weapon > hit > ui; label = mean)")
    fig.tight_layout(); fig.savefig(os.path.join(CHECK, "sfx_loudness_by_category.png"), dpi=110); plt.close(fig)

    # ---- マシンガンの連射試聴
    print("マシンガン連射を計測")
    for rps, mp in man["mg_preview"].items():
        sr, y = wavfile.read(os.path.join(ROOT, mp["file"]))
        x = y.astype(np.float64) / 32768.0
        step = int(round(SR / int(rps)))
        pk, rms = [], []
        for o in mp["onsets"]:
            seg = x[o:o + step]
            pk.append(dsp.to_db(np.max(np.abs(seg))))
            rms.append(dsp.to_db(np.sqrt(np.mean(seg ** 2))))
        m = ebur128(os.path.join(ROOT, mp["file"]), pad=False)
        res = {"rps": int(rps), "shots": len(pk), "peak_max": max(pk), "peak_min": min(pk),
               "peak_spread": max(pk) - min(pk), "rms_spread": max(rms) - min(rms),
               "rms_std": float(np.std(rms)), "I": m["I"], "true_peak": m["true_peak"],
               "sample_peak": m["sample_peak"], "clipped_samples": int(np.sum(np.abs(y.astype(int)) >= 32767))}
        results["mg_preview"][rps] = res
        if m["true_peak"] > -1.0 or res["clipped_samples"] > 0:
            fail(f"マシンガン {rps} 発/秒：ピーク {m['true_peak']}")
        if res["peak_spread"] > 1.5 or res["rms_spread"] > 1.5:
            fail(f"マシンガン {rps} 発/秒：音量の偏り（peak {res['peak_spread']:.2f} dB, rms {res['rms_spread']:.2f} dB）")
        fig, ax = plt.subplots(2, 1, figsize=(10, 5))
        t = np.arange(len(x)) / SR
        ax[0].plot(t, x, color=C1, lw=0.4)
        for yv in (dsp.db(-1), -dsp.db(-1)):
            ax[0].axhline(yv, color=C2, lw=0.8, ls="--")
        ax[0].set_ylim(-1.05, 1.05); ax[0].set_xlabel("seconds")
        ax[0].set_title(f"machine gun, {rps} shots/s, 5 variations, no immediate repeats | orange = -1 dBFS | "
                        f"true peak {m['true_peak']:.1f} dBTP, clipped samples {res['clipped_samples']}")
        idx = np.arange(len(pk))
        ax[1].plot(idx, pk, color=C1, lw=2, marker="o", ms=4, label="peak per shot (dBFS)")
        ax[1].plot(idx, rms, color=C2, lw=2, marker="o", ms=4, label="RMS per shot (dBFS)")
        for i, v in enumerate(mp["order"]):
            ax[1].text(i, max(pk) + 0.6, str(v), ha="center", fontsize=6, color=INK2)
        ax[1].set_ylim(min(rms) - 4, max(pk) + 2)
        ax[1].set_xlabel("shot index (digit above = variation number)")
        ax[1].set_title(f"per-shot spread: peak {res['peak_spread']:.2f} dB, RMS {res['rms_spread']:.2f} dB")
        ax[1].legend(loc="lower right", frameon=False)
        fig.tight_layout(); fig.savefig(os.path.join(CHECK, f"mg_preview_{rps}rps.png"), dpi=110); plt.close(fig)

    # ---- BGM
    print("BGM を計測")
    decoded = {}
    for e in man["bgm"]:
        path = os.path.join(LIB, e["file"])
        pr = probe(path)
        stv = pr["streams"][0]
        tags = {**pr["format"].get("tags", {}), **stv.get("tags", {})}
        if stv["codec_name"] != "vorbis" or int(stv["sample_rate"]) != SR or stv["channels"] != 2:
            fail(f"{e['file']}: 形式が違う")
        x = decode(path, 2)
        decoded[e["key"]] = x
        m = ebur128(path, pad=False)
        st = seam_stats(x)
        tb, bpms, score, phase = tempo_of(x)
        ck = chroma(x)
        key, kr, key2, kr2 = key_of(ck)
        row = dict(e, **{"ff": m, "decoded_samples": x.shape[1], "tags": tags,
                         "seam": {k: v for k, v in st.items() if not k.endswith("series")},
                         "tempo_est": round(tb, 2), "beat_phase_ms": round(phase * 1000, 1),
                         "key_est": key, "key_r": round(kr, 3), "key_2nd": key2, "key2_r": round(kr2, 3),
                         "chroma": [round(v, 4) for v in ck]})
        results["bgm"].append(row)
        print(f"  {e['file']}: I={m['I']} TP={m['true_peak']} len={x.shape[1]}/{e['samples']} "
              f"tempo={tb:.2f} phase={phase * 1000:.1f}ms key={key} seam pct={st['resid_pct']:.2f}/{st['hf_pct']:.2f}")
        if x.shape[1] != e["samples"]:
            fail(f"{e['file']}: デコード後の長さ {x.shape[1]} がループ長 {e['samples']} と違う")
        if abs(m["I"] - BGM_LUFS) > BGM_TOL:
            fail(f"{e['file']}: ラウドネス {m['I']} LUFS")
        if m["true_peak"] > -1.0:
            fail(f"{e['file']}: 真のピーク {m['true_peak']} dBTP")
        if st["resid_pct"] >= 99.9 or st["step_pct"] >= 99.9:
            fail(f"{e['file']}: ループ継ぎ目が不連続（step {st['step_pct']:.2f} / resid {st['resid_pct']:.2f}）")
        cs = codec_seam(e["key"], x)
        row["codec_seam"] = cs
        if cs is None:
            fail(f"{e['file']}: 継ぎ目の原音参照が無い")
        else:
            for side in ("before", "after"):
                if cs[f"snr_seam_{side}_db"] < cs[f"snr_control_{side}_db"] - 1.5:
                    fail(f"{e['file']}: 継ぎ目の{side}側の符号化 SNR {cs[f'snr_seam_{side}_db']:.1f} dB が、"
                         f"同じ音をファイルの真ん中で符号化した場合（{cs[f'snr_control_{side}_db']:.1f} dB）より低い")
        plot_bgm(e["file"], x, e, os.path.join(CHECK, f"bgm_{e['key']}.png"))
        plot_seam(e["file"], x, st, os.path.join(CHECK, f"loop_seam_bgm_{e['key']}.png"))

    # 通常戦闘とフィーバーの一致
    bn = next(r for r in results["bgm"] if r["key"] == "battle_normal")
    bf = next(r for r in results["bgm"] if r["key"] == "battle_fever")
    cn, cf = np.array(bn["chroma"]), np.array(bf["chroma"])
    sim = float(np.dot(cn, cf) / np.linalg.norm(cn) / np.linalg.norm(cf))
    results["battle_pair"] = {"key_normal": bn["key_est"], "key_fever": bf["key_est"], "chroma_cosine": sim,
                              "bpm_normal": bn["bpm"], "bpm_fever": bf["bpm"], "bars": [bn["bars"], bf["bars"]],
                              "samples_per_bar": [bn["samples"] // bn["bars"], bf["samples"] // bf["bars"]],
                              "phase_ms": [bn["beat_phase_ms"], bf["beat_phase_ms"]]}
    if bn["key_est"] != bf["key_est"] or bn["key_est"] != "D minor":
        fail(f"通常戦闘とフィーバーの調：{bn['key_est']} / {bf['key_est']}")
    if bn["bars"] != bf["bars"]:
        fail("通常戦闘とフィーバーの小節数が違う")
    if sim < 0.97:
        fail(f"通常戦闘とフィーバーのクロマの類似度が低い {sim:.3f}")
    for r in (bn, bf):
        if abs(r["beat_phase_ms"]) > 15:
            fail(f"{r['file']}: 拍頭がサンプル 0 から {r['beat_phase_ms']} ms ずれている")
    fig, ax = plt.subplots(1, 2, figsize=(11, 4.4))
    xs = np.arange(12)
    ax[0].bar(xs - 0.2, cn, width=0.38, color=C1, label=f"normal ({bn['key_est']})")
    ax[0].bar(xs + 0.2, cf, width=0.38, color=C2, label=f"fever ({bf['key_est']})")
    ax[0].set_xticks(xs); ax[0].set_xticklabels(PCS)
    ax[0].set_title(f"pitch-class profile, cosine similarity {sim:.3f}"); ax[0].legend(frameon=False)
    for r, col in ((bn, C1), (bf, C2)):
        _, bpms, score, _ = tempo_of(decoded[r["key"]])
        ax[1].plot(bpms, score / score.max(), color=col, lw=2,
                   label=f"{r['file']}: est {r['tempo_est']:.2f} BPM (set {r['bpm']})")
    ax[1].set_xlabel("BPM"); ax[1].set_ylabel("tempo score (normalized)")
    ax[1].set_title("onset-autocorrelation tempo estimate")
    ax[1].legend(frameon=False, loc="upper center", bbox_to_anchor=(0.5, -0.2), ncol=1)
    fig.tight_layout(); fig.savefig(os.path.join(CHECK, "battle_normal_vs_fever.png"), dpi=110); plt.close(fig)

    results["fails"] = FAILS
    with open(os.path.join(CHECK, "results.json"), "w") as f:
        json.dump(results, f, ensure_ascii=False, indent=1, default=float)
    docs_gen.write_all(ROOT, man, results)
    print("NG なし" if not FAILS else f"NG {len(FAILS)} 件")
    sys.exit(1 if FAILS else 0)


if __name__ == "__main__":
    main()
