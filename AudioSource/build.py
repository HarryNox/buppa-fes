#!/usr/bin/env python3
# tako:run python3 build.py
"""ぶっぱフェスのサウンド一式を生成する。

  python3 build.py            # 効果音と BGM をすべて生成
  python3 build.py sfx        # 効果音だけ
  python3 build.py bgm        # BGM だけ（名前を続けると、その曲だけ。例: bgm battle_normal）

出力
  Assets/_Project/Audio/Library/sfx_*.wav   44.1 kHz / 16 bit / モノラル
  Assets/_Project/Audio/Library/bgm_*.ogg   44.1 kHz / ステレオ / Vorbis q8（VBR 約 256 kbps）
  AudioSource/preview/                      マシンガンの連射試聴用（ゲームには取り込まない）
  AudioSource/manifest.json                 生成結果の一覧（検証スクリプトと文書の元データ）

すべて決定的（乱数は固定 seed）なので、何度実行しても同じ音になる。
"""
from __future__ import annotations

import json
import os
import subprocess
import sys
import tempfile

sys.dont_write_bytecode = True  # 担当フォルダに __pycache__ を残さない
import time

import numpy as np
from scipy.io import wavfile

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

from buppa_audio import dsp, sfx  # noqa: E402
from buppa_audio.song import circ  # noqa: E402

ROOT = os.path.dirname(HERE)
LIB = os.path.join(ROOT, "Assets", "_Project", "Audio", "Library")
PREVIEW = os.path.join(HERE, "preview")
MANIFEST = os.path.join(HERE, "manifest.json")
FFMPEG = os.environ.get("FFMPEG", "/opt/homebrew/bin/ffmpeg")
SR = dsp.SR

PEAK_CEILING_DB = -1.0     # 効果音の真のピークの上限
BGM_LUFS = -16.0


# ---------------------------------------------------------------- 書き出し
def write_pcm16(path: str, x: np.ndarray, seed: int = 0) -> None:
    """TPDF ディザ付きで 16 bit に量子化して書く（ヘッダは最小限の RIFF/fmt/data のみ）。"""
    rng = np.random.default_rng(seed)
    d = (rng.random(x.shape) - rng.random(x.shape)) / 32768.0
    y = np.clip(np.round((x + d) * 32767.0), -32768, 32767).astype(np.int16)
    wavfile.write(path, SR, y.T if y.ndim == 2 else y)


def finish_sfx(x: np.ndarray, target: float, loop: bool) -> np.ndarray:
    """直流除去・前後の無音処理・ラウドネス正規化・ピーク制限。"""
    x = np.asarray(x, dtype=np.float64)
    if loop:
        x = circ(lambda v: dsp.hp(v, 20, 2), x)
    else:
        x = dsp.hp(x, 20, 2)
        # 頭の無音を除く（アタックが 0 サンプル目から立つように）
        thr = np.max(np.abs(x)) * dsp.db(-40)
        first = int(np.argmax(np.abs(x) > thr))
        if first > dsp.n_of(0.001):
            x = x[first - dsp.n_of(0.0005):]
        # 尾の無音を除く（-66 dB 以下が続く所まで）
        thr = np.max(np.abs(x)) * dsp.db(-66)
        idx = np.nonzero(np.abs(x) > thr)[0]
        end = min(len(x), idx[-1] + dsp.n_of(0.02))
        x = dsp.fade(x[:end], 0.0, min(0.02, end / SR / 4))
    lim = (lambda v: circ(lambda u: dsp.limiter(u, PEAK_CEILING_DB - 0.6, 0.0015, 0.05), v)) if loop \
        else (lambda v: dsp.limiter(v, PEAK_CEILING_DB - 0.6, 0.0015, 0.05))
    meas = (lambda v: dsp.momentary_max(np.concatenate([v, v, v]))) if loop else dsp.momentary_max
    for _ in range(10):
        x = x * dsp.db(target - meas(x))
        if dsp.true_peak_db(x) > PEAK_CEILING_DB - 0.6:
            x = lim(x)
        if abs(meas(x) - target) < 0.05 and dsp.true_peak_db(x) <= PEAK_CEILING_DB - 0.55:
            break
    # 目標に届かない（ピーク制限が効きすぎる）場合でもピーク上限は守る
    tp = dsp.true_peak_db(x)
    if tp > PEAK_CEILING_DB - 0.55:
        x = x * dsp.db(PEAK_CEILING_DB - 0.55 - tp)
    return x


def build_sfx(manifest: dict) -> None:
    os.makedirs(LIB, exist_ok=True)
    entries = []
    for i, (name, cat, target, fn, loop) in enumerate(sfx.registry()):
        t = time.time()
        x = finish_sfx(fn(), target, loop)
        path = os.path.join(LIB, name + ".wav")
        write_pcm16(path, x, seed=i)
        entries.append({"file": name + ".wav", "category": cat, "target_lufs_m": target, "loop": loop,
                        "seconds": round(len(x) / SR, 4), "samples": len(x),
                        "lufs_m": round(dsp.momentary_max(x), 2), "true_peak_db": round(dsp.true_peak_db(x), 2)})
        print(f"  {name:34s} {len(x) / SR:5.2f}s  M={entries[-1]['lufs_m']:6.1f}  TP={entries[-1]['true_peak_db']:5.1f}"
              f"  ({time.time() - t:.1f}s)", flush=True)
    manifest["sfx"] = entries
    build_mg_preview(manifest)


def build_mg_preview(manifest: dict) -> None:
    """マシンガンのバリエーションを毎秒 12 発（と 15 発）で連結した試聴用ファイル。"""
    os.makedirs(PREVIEW, exist_ok=True)
    shots = []
    for k in range(1, 6):
        sr, y = wavfile.read(os.path.join(LIB, f"sfx_weapon_mg_{k:02d}.wav"))
        shots.append(y.astype(np.float64) / 32768.0)
    out = {}
    for rps in (12, 15):
        rng = np.random.default_rng(rps)
        count = rps * 4
        order, last = [], -1
        for _ in range(count):  # 同じバリエーションを連続させない
            c = int(rng.integers(0, 5))
            while c == last:
                c = int(rng.integers(0, 5))
            order.append(c); last = c
        step = SR / rps
        L = int(count * step) + max(len(s) for s in shots)
        buf = np.zeros(L)
        onsets = []
        for i, c in enumerate(order):
            st = int(round(i * step))
            onsets.append(st)
            buf[st:st + len(shots[c])] += shots[c]
        name = f"preview_mg_{rps}rps.wav"
        write_pcm16(os.path.join(PREVIEW, name), buf, seed=rps)
        out[str(rps)] = {"file": f"AudioSource/preview/{name}", "order": [o + 1 for o in order],
                         "onsets": onsets, "rps": rps}
    manifest["mg_preview"] = out


# ---------------------------------------------------------------- BGM
def bgm_jobs():
    from buppa_audio import music_battle, music_others
    return {
        "title": ("bgm_title", music_others.title),
        "battle_normal": ("bgm_battle_normal", lambda: music_battle.build(False)),
        "battle_fever": ("bgm_battle_fever", lambda: music_battle.build(True)),
        "boss": ("bgm_boss", music_others.boss),
        "result": ("bgm_result", music_others.result),
    }


def encode_ogg(x: np.ndarray, path: str, loop_len: int) -> None:
    with tempfile.TemporaryDirectory() as td:
        tmp = os.path.join(td, "in.wav")
        wavfile.write(tmp, SR, x.T.astype(np.float32))
        cmd = [FFMPEG, "-hide_banner", "-loglevel", "error", "-y", "-i", tmp,
               "-map_metadata", "-1", "-fflags", "+bitexact", "-flags:a", "+bitexact",
               "-c:a", "libvorbis", "-q:a", "8", "-metadata:s:a:0", "encoder=",
               "-metadata", "LOOPSTART=0", "-metadata", f"LOOPLENGTH={loop_len}",
               path]
        subprocess.run(cmd, check=True)
    _neutral_vendor(path)


def _ogg_crc(data: bytes) -> int:
    crc = 0
    for b in data:
        crc ^= b << 24
        for _ in range(8):
            crc = ((crc << 1) ^ 0x04C11DB7) & 0xFFFFFFFF if crc & 0x80000000 else (crc << 1) & 0xFFFFFFFF
    return crc


def _neutral_vendor(path: str) -> None:
    """Vorbis コメントの vendor 欄（符号化ソフト名）を、同じ長さのコーデック名に置き換えて CRC を直す。"""
    with open(path, "rb") as f:
        d = bytearray(f.read())
    i = d.find(b"\x03vorbis")
    if i < 0:
        return
    vlen = int.from_bytes(d[i + 7:i + 11], "little")
    new = b"Vorbis".ljust(vlen, b" ")[:vlen]
    d[i + 11:i + 11 + vlen] = new
    # 該当ページを探して CRC を計算し直す
    pos = 0
    while pos < len(d):
        assert d[pos:pos + 4] == b"OggS"
        nseg = d[pos + 26]
        body = sum(d[pos + 27:pos + 27 + nseg])
        end = pos + 27 + nseg + body
        if pos <= i < end:
            d[pos + 22:pos + 26] = b"\0\0\0\0"
            d[pos + 22:pos + 26] = _ogg_crc(bytes(d[pos:end])).to_bytes(4, "little")
            break
        pos = end
    with open(path, "wb") as f:
        f.write(bytes(d))


def build_bgm(manifest: dict, only: list[str]) -> None:
    os.makedirs(LIB, exist_ok=True)
    entries = {e["key"]: e for e in manifest.get("bgm", [])}
    for key, (fname, fn) in bgm_jobs().items():
        if only and key not in only:
            continue
        t = time.time()
        s, out = fn()
        path = os.path.join(LIB, fname + ".ogg")
        encode_ogg(out, path, s.L)
        # 検証用：ogg 化する前の原音の、すべての小節頭の前後 1024 サンプル（0 番目が継ぎ目）
        os.makedirs(os.path.join(HERE, "seam_ref"), exist_ok=True)
        W = 1024
        ext = np.concatenate([out[:, -W:], out, out[:, :W]], axis=1)
        heads = [s.smp(b * s.bpb) for b in range(s.bars)]
        segs = np.stack([ext[:, h:h + 2 * W] for h in heads]).astype(np.float32)
        # 対照実験：半周ずらして符号化し、継ぎ目と同じ音がファイルの真ん中にある場合のデコード結果も残す
        rot = np.roll(out, s.L // 2, axis=1)  # 元の 0 サンプル目が L//2 に来る
        with tempfile.TemporaryDirectory() as td:
            tmp_ogg = os.path.join(td, "rot.ogg")
            encode_ogg(rot, tmp_ogg, s.L)
            p = subprocess.run([FFMPEG, "-v", "error", "-i", tmp_ogg, "-f", "f32le", "-ac", "2", "-"],
                               capture_output=True, check=True)
        dr = np.frombuffer(p.stdout, dtype=np.float32).reshape(-1, 2).T
        c = s.L // 2
        rot_dec = dr[:, c - W:c + W].astype(np.float32)
        np.savez_compressed(os.path.join(HERE, "seam_ref", key + ".npz"), W=W, heads=np.array(heads), segs=segs,
                            rot_dec=rot_dec)
        entries[key] = {"key": key, "file": fname + ".ogg", "bpm": s.bpm, "bars": s.bars,
                        "beats_per_bar": s.bpb, "loop_start": 0, "loop_end": s.L, "samples": s.L,
                        "seconds": round(s.L / SR, 4), "lufs_master": round(dsp.integrated_lufs(out), 2),
                        "true_peak_master": round(dsp.true_peak_db(out), 2),
                        "bus_lufs": {k: round(v, 1) for k, v in s.levels.items()}}
        print(f"  {fname:24s} {s.L / SR:6.2f}s  {s.bpm} BPM  I={entries[key]['lufs_master']:.2f}"
              f"  TP={entries[key]['true_peak_master']:.2f}  ({time.time() - t:.0f}s)", flush=True)
        del s, out
    order = list(bgm_jobs().keys())
    manifest["bgm"] = [entries[k] for k in order if k in entries]


def main(argv: list[str]) -> None:
    what = argv[0] if argv else "all"
    manifest = {}
    if os.path.exists(MANIFEST):
        with open(MANIFEST) as f:
            manifest = json.load(f)
    if what in ("all", "sfx"):
        print("効果音を生成:")
        build_sfx(manifest)
    if what in ("all", "bgm"):
        print("BGM を生成:")
        build_bgm(manifest, argv[1:] if what == "bgm" else [])
    manifest["sample_rate"] = SR
    with open(MANIFEST, "w") as f:
        json.dump(manifest, f, ensure_ascii=False, indent=1)
    print("manifest:", os.path.relpath(MANIFEST, ROOT))


if __name__ == "__main__":
    main(sys.argv[1:])
