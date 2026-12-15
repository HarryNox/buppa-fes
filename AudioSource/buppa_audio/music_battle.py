"""通常戦闘とフィーバー：同じ曲（D マイナー、40 小節）。フィーバーはテンポを上げて音を厚くした版。

構成（小節番号は 0 始まり）
  A  0- 7  お囃子のリフ：笛の囃子モチーフ、ギターのリフ、太鼓と鉦
  B  8-15  平歌：笛の旋律 A（Dm Dm Bb C / Dm Dm Gm A）
  C 16-23  サビ：王道進行（Bb C Am Dm / Bb C A Dm）、スーパーソウの和音
  D 24-31  太鼓の見せ場：太鼓の合奏 → 2 小節のライザー
  E 32-39  最後のサビ：笛とリードのユニゾン、最終小節は太鼓のフィルで A へ戻る
"""
from __future__ import annotations

import numpy as np

from . import dsp, instruments as ins
from .song import Song, N, mixdown

# 小節ごとのコード（ルート名, 種類）
PROG = (
    ["Dm", "Dm", "Bb", "C", "Dm", "Dm", "Bb", "C"]          # A
    + ["Dm", "Dm", "Bb", "C", "Dm", "Dm", "Gm", "A"]        # B
    + ["Bb", "C", "Am", "Dm", "Bb", "C", "A", "Dm"]         # C
    + ["Dm", "Dm", "Dm", "Dm", "Dm", "Dm", "Bb", "C"]       # D
    + ["Bb", "C", "Am", "Dm", "Bb", "C", "A", "Dm"]         # E
)
SECTION = ["A"] * 8 + ["B"] * 8 + ["C"] * 8 + ["D"] * 8 + ["E"] * 8

ROOT = {"Dm": "D", "Bb": "Bb", "C": "C", "Am": "A", "Gm": "G", "A": "A", "F": "F"}
BASS = {"D": N("D2"), "Bb": N("Bb1"), "C": N("C2"), "A": N("A1"), "G": N("G1"), "F": N("F2")}
GTR = {"D": [N("D2"), N("A2"), N("D3")], "Bb": [N("Bb2"), N("F3"), N("Bb3")],
       "C": [N("C3"), N("G3"), N("C4")], "A": [N("A2"), N("E3"), N("A3")],
       "G": [N("G2"), N("D3"), N("G3")], "F": [N("F2"), N("C3"), N("F3")]}
PAD = {"Dm": ["A3", "D4", "F4", "A4"], "Bb": ["Bb3", "D4", "F4", "Bb4"], "C": ["C4", "E4", "G4", "C5"],
       "Am": ["A3", "C4", "E4", "A4"], "Gm": ["Bb3", "D4", "G4", "Bb4"], "A": ["A3", "C#4", "E4", "A4"]}
ARP = {"Dm": ["D5", "F5", "A5", "D6"], "Bb": ["D5", "F5", "Bb5", "D6"], "C": ["E5", "G5", "C6", "E6"],
       "Am": ["E5", "A5", "C6", "E6"], "Gm": ["D5", "G5", "Bb5", "D6"], "A": ["E5", "A5", "C#6", "E6"]}


def _m(bar, items):
    """(拍, 長さ, 音名[, 装飾]) の並びを、絶対拍の音符リストにする。"""
    out = []
    for it in items:
        b, l, nm = it[0], it[1], it[2]
        orn = it[3] if len(it) > 3 else None
        out.append((bar * 4 + b, l, N(nm), 1.0, orn))
    return out


def flute_score():
    s = []
    # A：囃子モチーフ（2 小節 ×4、後半は変化）
    for base in (0, 4):
        s += _m(base + 0, [(0, .5, "D6", "uchi"), (.5, .5, "C6"), (1, .5, "A5"), (1.5, .5, "C6"),
                           (2, 1, "D6"), (3, .5, "A5"), (3.5, .5, "C6")])
        s += _m(base + 1, [(0, .5, "D6"), (.5, .5, "F6"), (1, .5, "D6"), (1.5, .5, "C6"), (2, 1.75, "A5", "scoop")])
        s += _m(base + 2, [(0, .5, "G5"), (.5, .5, "A5"), (1, .5, "C6"), (1.5, .5, "A5"), (2, 1, "G5"),
                           (3, .5, "F5"), (3.5, .5, "G5")])
    s += _m(3, [(0, .5, "A5"), (.5, .5, "C6"), (1, 2.5, "G5", "scoop")])
    s += _m(7, [(0, 1, "G5"), (1, .5, "A5"), (1.5, .5, "C6"), (2, .25, "D6"), (2.25, .25, "F6"),
                (2.5, 1, "G6", "uchi")])
    # B：平歌
    s += _m(8, [(0, 1, "A5", "uchi"), (1, .5, "A5"), (1.5, .5, "C6"), (2, 1.5, "D6"), (3.5, .5, "C6")])
    s += _m(9, [(0, 1, "A5"), (1, .5, "G5"), (1.5, .5, "F5"), (2, 1.75, "G5", "scoop")])
    s += _m(10, [(0, .5, "F5"), (.5, .5, "G5"), (1, 1, "A5"), (2, 1, "D5"), (3, 1, "F5")])
    s += _m(11, [(0, 1.5, "G5"), (1.5, .5, "A5"), (2, 1, "C6"), (3, .75, "G5")])
    s += _m(12, [(0, 1, "A5", "uchi"), (1, .5, "A5"), (1.5, .5, "C6"), (2, 1, "D6"), (3, 1, "F6")])
    s += _m(13, [(0, .5, "E6"), (.5, .5, "D6"), (1, 1, "C6"), (2, 1.75, "A5", "scoop")])
    s += _m(14, [(0, 1, "Bb5"), (1, .5, "A5"), (1.5, .5, "G5"), (2, 1, "F5"), (3, 1, "G5")])
    s += _m(15, [(0, 1.5, "A5"), (1.5, .5, "E5"), (2, 1, "A5"), (3, .5, "C#6"), (3.5, .5, "E6")])
    # C / E：サビ
    chorus = [
        [(0, 1.5, "D6", "uchi"), (1.5, .5, "C6"), (2, 1, "D6"), (3, 1, "F6")],
        [(0, 1.5, "E6"), (1.5, .5, "D6"), (2, 1, "C6"), (3, 1, "G5")],
        [(0, 1, "A5"), (1, 1, "C6"), (2, 1.5, "E6"), (3.5, .5, "D6")],
        [(0, 3, "D6", "scoop"), (3, .5, "A5"), (3.5, .5, "C6")],
        [(0, 1.5, "D6", "uchi"), (1.5, .5, "C6"), (2, 1, "D6"), (3, 1, "F6")],
        [(0, 1.5, "G6"), (1.5, .5, "F6"), (2, 1, "E6"), (3, 1, "C6")],
        [(0, 1.5, "E6"), (1.5, .5, "D6"), (2, 1, "C#6"), (3, 1, "A5")],
        [(0, 2.5, "D6", "scoop")],
    ]
    for i, bar in enumerate(chorus):
        s += _m(16 + i, bar)
    for i, bar in enumerate(chorus):
        s += _m(32 + i, bar)
    s += _m(39, [(3, .25, "A5"), (3.25, .25, "C6"), (3.5, .5, "C6")])
    # D：太鼓の上で笛の掛け合い（26〜29 小節）
    s += _m(26, [(0, .5, "D6", "uchi"), (.5, .5, "D6"), (1, .5, "C6"), (1.5, .5, "D6"), (2, 2, "F6", "scoop")])
    s += _m(27, [(0, .5, "G6"), (.5, .5, "F6"), (1, .5, "D6"), (1.5, .5, "C6"), (2, 2, "D6")])
    s += _m(28, [(0, .5, "A5", "uchi"), (.5, .5, "C6"), (1, .5, "D6"), (1.5, .5, "F6"), (2, 1, "G6"), (3, 1, "F6")])
    s += _m(29, [(0, .5, "D6"), (.5, .5, "C6"), (1, .5, "A5"), (1.5, .5, "G5"), (2, 2, "A5", "scoop")])
    return s


def _phrases(notes, gap_beats=0.6):
    """休符で区切ってフレーズに分ける（フレーズ単位で息を描くため）。"""
    notes = sorted(notes, key=lambda x: x[0])
    out, cur = [], []
    for nt in notes:
        if cur and nt[0] - (cur[-1][0] + cur[-1][1]) > gap_beats:
            out.append(cur); cur = []
        cur.append(nt)
    if cur:
        out.append(cur)
    return out


def build(fever: bool = False, seed: int = 150):
    bpm = 168 if fever else 150
    s = Song("battle_fever" if fever else "battle_normal", bpm, 40, seed=seed)
    rng = s.rng
    spb = s.spb
    sx = spb / 4  # 16 分

    # ---------------------------------------------------------- ドラム
    for bar in range(40):
        sec = SECTION[bar]
        b0 = bar * 4
        kick_on = sec != "D" or fever
        if sec == "D" and not fever:
            kick_on = False
        if kick_on:
            if sec == "D" and fever:
                beats = [0, 2.5] if bar < 30 else [0, 1, 2, 3]
            else:
                beats = [0, 1, 2, 3]
            for bt in beats:
                s.place("drums", ins.kick(rng, 1.0), b0 + bt)
                s.kicks.append(b0 + bt)
            if sec == "B" and bar % 2 == 1:
                s.place("drums", ins.kick(rng, 0.7), b0 + 3.5); s.kicks.append(b0 + 3.5)
        # スネア／クラップ
        if sec in "ABCE":
            for bt in (1, 3):
                s.place("drums", ins.snare(rng, 0.95), b0 + bt, jitter_ms=1)
                if sec in "CE" or fever:
                    s.place("drums", ins.clap(rng, 0.8), b0 + bt, pan=0.0)
            if bar % 8 == 7 and sec != "E":
                for k, bt in enumerate([3.25, 3.5, 3.75]):
                    s.place("drums", ins.snare(rng, 0.5 + 0.15 * k), b0 + bt)
        # ハイハット
        if sec in "ABCE" or fever:
            for k in range(16):
                bt = k / 4
                if k % 4 == 2 and (sec in "ACE" or fever):
                    s.place("hats", ins.hat(rng, 0.9, open_=True), b0 + bt, pan=0.15)
                elif sec in "BCE" or fever:
                    v = [0.75, 0.35, 0.55, 0.35][k % 4]
                    s.place("hats", ins.hat(rng, v), b0 + bt, pan=-0.2, jitter_ms=2)
        # シンバル
        if bar in (0, 8, 16, 32):
            s.place("hats", ins.crash(rng, 1.0), b0, pan=-0.3)
            s.place("fx", ins.impact(rng, 2.0, 0.9), b0)
        if bar == 24:
            s.place("fx", ins.impact(rng, 2.5, 1.0), b0)
            s.place("hats", ins.crash(rng, 0.9), b0, pan=0.3)

    # ライザー（30〜31 小節）とスネアロール
    s.place("fx", ins.noise_riser(rng, 8 * spb), 30 * 4)
    for k in range(32):
        bt = 30 * 4 + k * (0.5 if k < 8 else (0.25 if k < 24 else 0.125))
        if k >= 24:
            bt = 30 * 4 + 6 + (k - 24) * 0.25
        v = 0.3 + 0.7 * k / 31
        s.place("drums", ins.snare(rng, v, tone=0.6), bt)
    for k in range(8):
        s.place("drums", ins.snare(rng, 0.6 + 0.05 * k, tone=0.6), 31 * 4 + 2 + k * 0.25)
    # サビ前の逆再生風スウェル（15 小節目の後半）
    sw = ins.noise_riser(rng, 2 * spb, 800, 12000)
    s.place("fx", sw, 15 * 4 + 2)

    # ---------------------------------------------------------- 太鼓・締太鼓・鉦
    for bar in range(40):
        sec = SECTION[bar]
        b0 = bar * 4
        if sec == "A":
            s.place("taiko", ins.taiko(rng, 1.0), b0, pan=-0.1)
            if bar % 4 == 3:
                for bt, v in [(2.5, .8), (3, 1.0), (3.5, .9)]:
                    s.place("taiko", ins.taiko(rng, v), b0 + bt, pan=0.1)
            else:
                s.place("taiko", ins.taiko(rng, .75, f0=80), b0 + 2.5, pan=0.1)
        elif sec == "B":
            if bar % 2 == 0:
                s.place("taiko", ins.taiko(rng, 0.9), b0, pan=-0.1)
            if bar == 15:
                for bt, v in [(2, .8), (2.5, .85), (3, .9), (3.5, 1.0)]:
                    s.place("taiko", ins.taiko(rng, v), b0 + bt)
        elif sec in "CE":
            s.place("taiko", ins.taiko(rng, 1.0, f0=62, dur=1.8), b0, pan=-0.1)
            s.place("taiko", ins.taiko(rng, 0.85), b0 + 2, pan=0.1)
            if fever:
                s.place("taiko", ins.taiko(rng, 0.7, f0=80), b0 + 1.5, pan=0.2)
                s.place("taiko", ins.taiko(rng, 0.7, f0=80), b0 + 3.5, pan=-0.2)
        elif sec == "D":
            _taiko_ensemble(s, bar, fever)
        # 最終小節：A へ戻る太鼓のフィル
        if bar == 39:
            for k in range(8):
                v = 0.55 + 0.06 * k
                s.place("taiko", ins.taiko(rng, v, f0=76), b0 + 2 + k * 0.25, pan=(-1) ** k * 0.25)
        # 締太鼓：細かい刻み
        if sec in "ADE" or fever:
            pat = [1.0, .35, .6, .35, .8, .35, .55, .7, 1.0, .35, .6, .35, .8, .5, .7, .45]
            for k, v in enumerate(pat):
                s.place("shime", ins.shime(rng, v), b0 + k / 4, pan=0.35, jitter_ms=2)
        elif sec == "B":
            for k in range(8):
                s.place("shime", ins.shime(rng, 0.8 if k % 2 == 0 else 0.45), b0 + k / 2, pan=0.35)
        # 鉦：チャン・チキ
        if sec in "ADE" or (fever and sec != "B"):
            for bt in range(4):
                s.place("kane", ins.kane(rng, 0.9, True), b0 + bt, pan=-0.4, jitter_ms=2)
                s.place("kane", ins.kane(rng, 0.55, False), b0 + bt + 0.5, pan=-0.4, jitter_ms=2)
                s.place("kane", ins.kane(rng, 0.45, False), b0 + bt + 0.75, pan=-0.4, jitter_ms=2)
        elif sec == "C" or (fever and sec == "B"):
            for bt in (0, 2):
                s.place("kane", ins.kane(rng, 0.8, True), b0 + bt, pan=-0.4)

    # ---------------------------------------------------------- ベース
    for bar in range(40):
        sec = SECTION[bar]
        root = ROOT[PROG[bar]]
        m = BASS[root]
        b0 = bar * 4
        if sec == "A":
            for pos, ln in [(0, 3), (3, 1), (4, 2), (6, 2), (8, 1), (9, 1), (10, 2), (12, 2), (14, 2)]:
                oct_ = 12 if pos in (6, 14) else 0
                s.place("bass", ins.rock_bass(rng, m + oct_, ln * sx * 0.9), b0 + pos / 4)
                s.place("sub", ins.sub_bass(m, ln * sx * 0.9), b0 + pos / 4)
        elif sec == "D" and bar < 30 and not fever:
            if bar % 2 == 0:
                s.place("sub", ins.sub_bass(N("D1") + 12, 8 * spb * 0.97, 0.9), b0)
        elif sec == "D" and bar >= 30:
            for k in range(8 if bar == 30 else 16):
                step = 0.5 if bar == 30 else 0.25
                s.place("bass", ins.rock_bass(rng, m, step * spb * 0.8, 0.8), b0 + k * step)
        else:
            for k in range(8):
                oct_ = 12 if (k % 2 == 1 and (sec in "CE" or fever)) else 0
                s.place("bass", ins.rock_bass(rng, m + oct_, 0.5 * spb * 0.85), b0 + k * 0.5)
                if k % 2 == 0:
                    s.place("sub", ins.sub_bass(m, spb * 0.95), b0 + k * 0.5)

    # ---------------------------------------------------------- ギター（左右 2 本）
    for side, p in ((0, -0.85), (1, 0.85)):
        grng = np.random.default_rng(seed * 10 + side)
        for bar in range(40):
            sec = SECTION[bar]
            ch = GTR[ROOT[PROG[bar]]]
            b0 = bar * 4
            hits = []
            if sec == "A":
                hits = [(0, 2, 1), (2, 1, 0), (3, 1, 0), (4, 2, 0), (6, 2, 1), (8, 1, 0), (9, 1, 0),
                        (10, 2, 0), (12, 1, 0), (13, 1, 0), (14, 2, 1)]
            elif sec == "B":
                hits = [(0, 3, 1)] + [(k, 1, 0) for k in (4, 6, 8, 10, 12, 14)]
            elif sec in "CE":
                hits = [(0, 6, 1), (6, 6, 1), (12, 4, 1)]
            elif sec == "D":
                if fever and bar < 30:
                    hits = [(k, 1, 0) for k in range(0, 16, 2)]
                elif bar in (28, 29):
                    hits = [(k, 1, 0) for k in range(0, 16, 2)]
                elif bar >= 30:
                    hits = [(k, 1, 0) for k in range(16)]
            for pos, ln, open_ in hits:
                v = 1.0 if open_ else 0.85
                if sec == "D" and bar >= 30:
                    v = 0.6 + 0.4 * ((bar - 30) * 16 + pos) / 32
                a = ins.guitar_chord(grng, ch if open_ else ch[:2], ln * sx * (0.95 if open_ else 0.7),
                                     mute=not open_, vel=v)
                s.place("guitar", a, b0 + pos / 4, pan=p, jitter_ms=4)

    # ---------------------------------------------------------- シンセ（和音・アルペジオ）
    for bar in range(40):
        sec = SECTION[bar]
        chord = PROG[bar]
        b0 = bar * 4
        if sec in "CE" or (fever and sec != "D") or (fever and bar >= 30):
            for half in (0, 2):
                pad = ins.saw_pad(rng, [N(x) for x in PAD[chord]], 2 * spb * 0.95, 1.0,
                                  cutoff=5200 if fever else 4200, attack=0.006, release=0.12)
                s.place("pad", pad, b0 + half)
        elif sec == "B":
            pad = ins.saw_pad(rng, [N(x) for x in PAD[chord]], 4 * spb, 0.8, cutoff=1800,
                              attack=0.25, release=0.5, voices=5, detune=14)
            s.place("pad", pad, b0)
        elif sec == "D" and bar < 30:
            if bar % 2 == 0:
                pad = ins.saw_pad(rng, [N("D3"), N("A3"), N("D4")], 8 * spb, 0.7, cutoff=900,
                                  attack=1.0, release=1.0, voices=5, detune=10)
                s.place("pad", pad, b0)
        # アルペジオ
        if sec in "BE" or fever:
            notes = ARP[chord]
            order = [0, 1, 2, 3, 2, 1, 2, 3, 0, 1, 2, 3, 2, 3, 1, 2]
            for k in range(16):
                m = N(notes[order[k]])
                if fever:
                    m += 12 if k % 8 >= 4 else 0
                v = 0.9 if k % 4 == 0 else 0.6
                s.place("arp", ins.pluck_synth(rng, m, 0.25, v), b0 + k / 4, pan=0.3 * np.sin(k))

    # ---------------------------------------------------------- 笛とリード
    score = flute_score()
    for ph in _phrases(score):
        st, aud = ins.shinobue_phrase(ph, rng, spb, breath=0.13, vib_depth=20)
        s.place_at_sample("flute", aud, st, pan=0.05)
    # リード（サビ E と、フィーバーではサビ C も）：笛の 1 オクターブ下でユニゾン
    lead_bars = set(range(32, 40)) | (set(range(16, 24)) if fever else set())
    lead_notes = [n for n in score if int(n[0] // 4) in lead_bars]
    for ph in _phrases(lead_notes):
        _lead_phrase(s, ph, rng, -12)
    if fever:
        # フィーバー：笛を 1 オクターブ下でも重ねる（厚み）
        low = [(a, b, m - 12, v * 0.8, o) for (a, b, m, v, o) in score if int(a // 4) in range(8, 16)]
        for ph in _phrases(low):
            _lead_phrase(s, ph, rng, 0, gain=0.7)

    targets = {
        "drums": -19.0, "hats": -29.0, "taiko": -21.5, "shime": -30.0, "kane": -30.0,
        "bass": -23.0, "sub": -24.0, "guitar": -22.5, "pad": -25.0, "arp": -29.5,
        "flute": -19.5, "lead": -25.0, "fx": -30.0,
    }
    if fever:
        targets.update({"pad": -23.5, "arp": -27.5, "lead": -23.5, "hats": -27.5, "kane": -28.5,
                        "shime": -28.5, "guitar": -22.0})
    sends = {"flute": 0.22, "taiko": 0.18, "pad": 0.12, "kane": 0.25, "shime": 0.1, "lead": 0.15,
             "drums": 0.05, "arp": 0.2, "fx": 0.2, "guitar": 0.04}
    sidechain = {"pad": 0.55, "bass": 0.35, "sub": 0.6, "arp": 0.4, "guitar": 0.15, "lead": 0.15}
    bus_eq = {
        "guitar": [("peak", 2500, 1.0, -2.0), ("lowshelf", 150, 0.7, -3.0)],
        "pad": [("peak", 2500, 1.0, -2.5)],
        "flute": [("peak", 3000, 1.2, 1.5), ("highshelf", 9000, 0.7, 2.0)],
        "taiko": [("peak", 300, 1.0, -2.0)],
    }
    ir = dsp.reverb_ir(2.8, np.random.default_rng(seed + 7), decay=2.2, damp_hz=6000, predelay=0.02)
    out = mixdown(s, targets, sends, sidechain, ir, delay_bus="flute", delay_beats=0.75,
                  delay_fb=0.3, delay_mix=0.22, bus_eq=bus_eq)
    return s, out


def _lead_phrase(s: Song, notes, rng, transpose: int, gain: float = 1.0):
    spb = s.spb
    t0 = notes[0][0] * spb
    t1 = max(a + b for a, b, *_ in notes) * spb + 0.3
    n = dsp.n_of(t1 - t0)
    pitch = np.zeros(n); amp = np.zeros(n)
    last = notes[0][2]
    for (a, b, m, v, o) in notes:
        i0 = dsp.n_of(a * spb - t0); i1 = dsp.n_of((a + b) * spb - t0)
        seg = np.arange(i1 - i0) / dsp.SR
        pitch[i0:i1] = m + transpose + (last - m) * np.exp(-seg / 0.012)
        e = np.ones(i1 - i0) * v
        k = min(len(e), dsp.n_of(0.03))
        e[-k:] *= np.linspace(1, 0.2, k)
        amp[i0:i1] = e
        last = m
    # 無音部分の音程は前の値で埋める
    nz = pitch == 0
    if nz.any():
        idx = np.where(~nz, np.arange(n), 0)
        np.maximum.accumulate(idx, out=idx)
        pitch = pitch[idx]
    amp = dsp.lp(amp, 200, 1)
    freq = 440 * 2 ** ((pitch - 69) / 12)
    a = ins.saw_lead(rng, freq, amp, cutoff=4200)
    s.place_at_sample("lead", a * gain, dsp.n_of(t0))


def _taiko_ensemble(s: Song, bar: int, fever: bool):
    """D セクションの太鼓合奏。大太鼓（低）・長胴（中）・縁（カッ）。"""
    rng = s.rng
    b0 = bar * 4
    k = bar - 24
    if bar >= 30:
        # ライザー中：16 分で詰めていく
        n = 8 if bar == 30 else 16
        for i in range(n):
            st = 4 / n
            v = 0.5 + 0.5 * ((bar - 30) * n + i) / (2 * n)
            s.place("taiko", ins.taiko(rng, v, f0=74), b0 + i * st, pan=(-1) ** i * 0.3)
        return
    pats = [
        # (16 分の位置, 種類, 強さ)  種類: O=大太鼓 D=長胴 K=縁
        [(0, "O", 1), (3, "D", .7), (6, "D", .8), (8, "O", .9), (10, "K", .6), (11, "K", .5),
         (12, "D", .9), (14, "D", .7)],
        [(0, "O", 1), (2, "K", .5), (3, "D", .7), (6, "D", .8), (8, "O", .9), (11, "D", .7),
         (12, "D", .85), (13, "D", .7), (14, "D", .9), (15, "D", .8)],
    ]
    if k >= 4:
        pats = [[(i, "D" if i % 4 else "O", 0.6 + (0.4 if i % 4 == 0 else 0.1 * (i % 2))) for i in range(16)]]
    pat = pats[k % len(pats)]
    for pos, kind, v in pat:
        if kind == "O":
            a = ins.taiko(rng, v, f0=55, dur=2.0)
            p = 0.0
        elif kind == "D":
            a = ins.taiko(rng, v, f0=74 + rng.uniform(-2, 2))
            p = 0.25 * (-1) ** pos
        else:
            a = ins.taiko_ka(rng, v)
            p = 0.4
        s.place("taiko", a, b0 + pos / 4, pan=p, jitter_ms=3)
