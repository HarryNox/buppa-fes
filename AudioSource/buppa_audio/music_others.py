"""ボス戦・タイトル・リザルトの BGM。"""
from __future__ import annotations

import numpy as np

from . import dsp, instruments as ins
from .song import Song, N, mixdown
from .music_battle import _m, _phrases, _lead_phrase, GTR, BASS, PAD

PAD2 = dict(PAD)
PAD2.update({"Eb": ["G3", "Bb3", "Eb4", "G4"], "F": ["A3", "C4", "F4", "A4"], "Dm": ["A3", "D4", "F4", "A4"],
             "D5": ["A3", "D4", "A4"]})
GTR2 = dict(GTR)
GTR2.update({"Eb": [N("Eb2"), N("Bb2"), N("Eb3")]})
BASS2 = dict(BASS)
BASS2.update({"Eb": N("Eb2"), "F": N("F1")})


def _root(ch):
    return {"Dm": "D", "D5": "D", "Bb": "Bb", "C": "C", "Am": "A", "Gm": "G", "A": "A", "Eb": "Eb", "F": "F"}[ch]


# ==================================================================== ボス戦
def boss(seed: int = 140):
    s = Song("boss", 140, 32, seed=seed)
    rng = s.rng
    spb = s.spb
    sx = spb / 4
    prog = (["D5", "D5", "Eb", "D5", "D5", "D5", "Bb", "A"]
            + ["Dm", "Bb", "Gm", "A", "Dm", "Bb", "Eb", "A"]
            + ["Bb", "A", "Dm", "Dm", "Gm", "Eb", "A", "A"]
            + ["D5"] * 6 + ["Eb", "A"])
    sec = ["A"] * 8 + ["B"] * 8 + ["C"] * 8 + ["D"] * 8

    for bar in range(32):
        S = sec[bar]
        b0 = bar * 4
        ch = prog[bar]
        r = _root(ch)
        # ドラム
        if S in "BC" or (S == "D" and bar >= 30):
            kpos = [0, 0.75, 1.5, 2, 2.75, 3.5] if S != "C" else [k / 4 for k in range(16) if k % 4 != 3 or k == 15]
            if S == "D":
                kpos = [k / 4 for k in range(16)] if bar == 31 else [k / 2 for k in range(8)]
            for bt in kpos:
                s.place("drums", ins.kick(rng, 0.9 if bt % 1 else 1.0, f_hi=150, f_lo=44, dur=0.3), b0 + bt)
                s.kicks.append(b0 + bt)
            for bt in (1, 3):
                s.place("drums", ins.snare(rng, 1.0), b0 + bt)
                s.place("drums", ins.clap(rng, 0.6), b0 + bt)
        elif S == "A" or (S == "D" and bar < 30):
            for bt in (0, 1.5) if S == "A" else (0,):
                s.place("drums", ins.kick(rng, 1.0, f_hi=150, f_lo=40, dur=0.5), b0 + bt)
                s.kicks.append(b0 + bt)
            s.place("drums", ins.snare(rng, 1.0), b0 + 2)
        if S in "ABC":
            for k in range(8):
                s.place("hats", ins.hat(rng, 0.7 if k % 2 == 0 else 0.4, open_=(S == "C" and k % 2 == 1)),
                        b0 + k / 2, pan=0.2)
        if bar in (0, 8, 16, 24):
            s.place("hats", ins.crash(rng, 1.0, 3.0), b0, pan=-0.3)
            s.place("fx", ins.impact(rng, 2.5, 1.0), b0)
        if bar == 30:
            s.place("fx", ins.noise_riser(rng, 8 * spb, 200, 8000), b0)
        # 太鼓
        s.place("taiko", ins.taiko(rng, 1.0, f0=52, dur=2.2), b0, pan=0.0)
        if S in "AD":
            for bt, v in ([(1.5, .8), (2, .9), (3, .85), (3.5, .9)] if S == "A" else [(2, .9), (2.75, .8), (3.25, .85), (3.5, .95)]):
                s.place("taiko", ins.taiko(rng, v, f0=70), b0 + bt, pan=0.2 * (-1) ** int(bt * 2))
        else:
            s.place("taiko", ins.taiko(rng, 0.9, f0=68), b0 + 2, pan=0.15)
        if S in "CD":
            for k in range(16):
                s.place("shime", ins.shime(rng, 0.9 if k % 4 == 0 else 0.45, f0=380), b0 + k / 4, pan=0.4)
        if S in "AC":
            s.place("kane", ins.kane(rng, 0.9, True, f0=980), b0, pan=-0.4)
            s.place("kane", ins.kane(rng, 0.7, True, f0=980), b0 + 2, pan=-0.4)
        # ベース
        m = BASS2[r]
        for k in range(16):
            if S == "D" and bar < 30 and k % 8:
                continue
            ln = 2 if (S == "D" and bar < 30) else 1
            s.place("bass", ins.rock_bass(rng, m, (8 if ln == 2 else 1) * sx * 0.85), b0 + k / 4)
            if k % 4 == 0:
                s.place("sub", ins.sub_bass(m, spb * 0.95), b0 + k / 4)
        # ギター
        for side, p in ((0, -0.85), (1, 0.85)):
            grng = np.random.default_rng(seed * 10 + side + bar * 100)
            g = GTR2[r]
            if S == "D" and bar < 30:
                hits = [(0, 8, 1)] if bar % 2 == 0 else [(0, 2, 0), (8, 4, 1)]
            elif S == "D":
                hits = [(k, 1, 0) for k in range(16)]
            else:
                hits = [(0, 1, 0), (1, 1, 0), (2, 2, 1), (4, 1, 0), (5, 1, 0), (6, 2, 1), (8, 1, 0), (9, 1, 0),
                        (10, 1, 0), (11, 1, 0), (12, 3, 1), (15, 1, 0)]
            for pos, ln, op in hits:
                a = ins.guitar_chord(grng, g if op else g[:2], ln * sx * (0.95 if op else 0.7), mute=not op,
                                     vel=1.0 if op else 0.85, gain=28)
                s.place("guitar", a, b0 + pos / 4, pan=p, jitter_ms=3)
        # パッド（暗い和音）と金管のスタブ
        if S in "BCD":
            pad = ins.saw_pad(rng, [N(x) for x in PAD2[ch if ch in PAD2 else "Dm"]], 4 * spb * 0.97, 0.8,
                              cutoff=1600 if S != "C" else 3200, attack=0.3, release=0.4, voices=5, detune=14)
            s.place("pad", pad, b0)
        if S == "C":
            chord = [N(x) for x in PAD2[ch][:3]]
            for bt, ln in [(0, .5), (.75, .5), (1.5, .5), (3, .75)]:
                s.place("brass", ins.brass(rng, chord, ln * spb), b0 + bt)

    # 笛（B と C は同じ旋律、C はリードと重ねる）
    mel = [
        [(0, 1.5, "A5", "uchi"), (1.5, .5, "Bb5"), (2, 1, "A5"), (3, 1, "G5")],
        [(0, 1, "Eb5"), (1, 1, "D5"), (2, 1.75, "G5", "scoop")],
        [(0, 1.5, "Bb5"), (1.5, .5, "A5"), (2, 1, "G5"), (3, 1, "D6")],
        [(0, 3, "A5", "scoop"), (3, .5, "G5"), (3.5, .5, "A5")],
        [(0, 1.5, "D6", "uchi"), (1.5, .5, "Eb6"), (2, 1, "D6"), (3, 1, "Bb5")],
        [(0, 1, "A5"), (1, 1, "G5"), (2, 1.75, "D6", "scoop")],
        [(0, 1.5, "Eb6"), (1.5, .5, "D6"), (2, 1, "Bb5"), (3, 1, "G5")],
        [(0, 3, "A5"), (3, 1, "C#6")],
    ]
    score = []
    for i, b in enumerate(mel):
        score += _m(8 + i, b)
        score += _m(16 + i, b)
    score += _m(26, [(0, 4, "D6", "uchi")])
    score += _m(27, [(0, .5, "Eb6"), (.5, 3.5, "D6")])
    score += _m(28, [(0, 4, "A6", "scoop")])
    score += _m(29, [(0, .5, "Bb6"), (.5, 1.5, "A6"), (2, 2, "G6")])
    score += _m(5, [(2, .25, "D6"), (2.25, .25, "Eb6"), (2.5, 1.5, "D6", "uchi")])
    score += _m(7, [(2, .25, "A5"), (2.25, .25, "Bb5"), (2.5, 1.5, "A5", "uchi")])
    for ph in _phrases(score):
        st, aud = ins.shinobue_phrase(ph, rng, spb, breath=0.15, vib_depth=26)
        s.place_at_sample("flute", aud, st)
    for ph in _phrases([n for n in score if 16 <= n[0] // 4 < 24]):
        _lead_phrase(s, ph, rng, -12)

    targets = {"drums": -19.0, "hats": -30.0, "taiko": -20.5, "shime": -30.0, "kane": -31.0, "bass": -22.5,
               "sub": -24.0, "guitar": -21.5, "pad": -27.0, "brass": -25.0, "flute": -20.0, "lead": -25.5,
               "fx": -28.0}
    sends = {"flute": 0.25, "taiko": 0.22, "pad": 0.15, "kane": 0.3, "brass": 0.15, "lead": 0.15, "fx": 0.25,
             "drums": 0.05, "shime": 0.1, "guitar": 0.04}
    sidechain = {"pad": 0.35, "sub": 0.5, "bass": 0.2}
    bus_eq = {"guitar": [("peak", 2500, 1.0, -2.0), ("lowshelf", 150, 0.7, -2.0)],
              "taiko": [("peak", 300, 1.0, -2.0)], "flute": [("peak", 3000, 1.2, 1.5)]}
    ir = dsp.reverb_ir(3.2, np.random.default_rng(seed + 7), decay=2.6, damp_hz=5000, predelay=0.025)
    out = mixdown(s, targets, sends, sidechain, ir, delay_bus="flute", delay_beats=0.75, delay_fb=0.3,
                  delay_mix=0.2, bus_eq=bus_eq)
    return s, out


# ==================================================================== タイトル
def title(seed: int = 120):
    """タイトル：戦闘曲の囃子モチーフとサビの旋律を、ゆったりした祭りのノリで。D マイナー、120 BPM。"""
    s = Song("title", 120, 16, seed=seed)
    rng = s.rng
    spb = s.spb
    prog = ["Dm", "Dm", "Bb", "C", "Dm", "Dm", "Bb", "C", "Bb", "C", "Am", "Dm", "Bb", "C", "A", "Dm"]
    for bar in range(16):
        b0 = bar * 4
        ch = prog[bar]
        r = _root(ch)
        second = bar >= 8
        # ゆったりしたキック（1・3 拍）とクラップ（2・4 拍）
        for bt in (0, 2) if not second else (0, 1, 2, 3):
            s.place("drums", ins.kick(rng, 0.9, dur=0.35), b0 + bt)
            s.kicks.append(b0 + bt)
        for bt in (1, 3):
            s.place("drums", ins.clap(rng, 0.8), b0 + bt)
        for k in range(8):
            s.place("hats", ins.hat(rng, 0.6 if k % 2 else 0.35, open_=(k % 2 == 1 and second)), b0 + k / 2, pan=0.2)
        # 太鼓・締太鼓・鉦（祭囃子）
        s.place("taiko", ins.taiko(rng, 0.9), b0, pan=-0.1)
        s.place("taiko", ins.taiko(rng, 0.6, f0=80), b0 + 1.5, pan=0.15)
        s.place("taiko", ins.taiko(rng, 0.75), b0 + 2, pan=0.1)
        if bar % 4 == 3:
            for bt in (3, 3.25, 3.5, 3.75):
                s.place("taiko", ins.taiko(rng, 0.55 + (bt - 3) * 0.5, f0=78), b0 + bt, pan=0.2)
        for k in range(16):
            v = [0.9, .3, .5, .3][k % 4]
            s.place("shime", ins.shime(rng, v), b0 + k / 4, pan=0.4, jitter_ms=2)
        for bt in range(4):
            s.place("kane", ins.kane(rng, 0.8, True), b0 + bt, pan=-0.45, jitter_ms=2)
            s.place("kane", ins.kane(rng, 0.45, False), b0 + bt + 0.5, pan=-0.45, jitter_ms=2)
        # ベース
        m = BASS2[r]
        for k in range(8):
            s.place("bass", ins.rock_bass(rng, m + (12 if k % 4 == 3 else 0), 0.5 * spb * 0.8, 0.9), b0 + k / 2)
        # 三味線のかき鳴らし（8 分で和音の構成音）
        tones = [N(x) for x in PAD2[ch]]
        for k in range(8):
            mm = tones[[0, 2, 1, 3, 0, 2, 1, 2][k]]
            s.place("shamisen", ins.shamisen(rng, mm, 0.9 if k % 2 == 0 else 0.6, 0.6), b0 + k / 2,
                    pan=0.3 * (-1) ** k)
        # パッド（後半のみ厚く）
        pad = ins.saw_pad(rng, [N(x) for x in PAD2[ch]], 4 * spb * 0.97, 0.8,
                          cutoff=2600 if second else 1400, attack=0.15, release=0.4, voices=5, detune=16)
        s.place("pad", pad, b0)
        if bar in (0, 8):
            s.place("hats", ins.crash(rng, 0.8), b0, pan=-0.3)
    score = []
    for base in (0, 4):
        score += _m(base + 0, [(0, .5, "D6", "uchi"), (.5, .5, "C6"), (1, .5, "A5"), (1.5, .5, "C6"),
                               (2, 1, "D6"), (3, .5, "A5"), (3.5, .5, "C6")])
        score += _m(base + 1, [(0, .5, "D6"), (.5, .5, "F6"), (1, .5, "D6"), (1.5, .5, "C6"), (2, 1.75, "A5", "scoop")])
        score += _m(base + 2, [(0, .5, "G5"), (.5, .5, "A5"), (1, .5, "C6"), (1.5, .5, "A5"), (2, 1, "G5"),
                               (3, .5, "F5"), (3.5, .5, "G5")])
    score += _m(3, [(0, .5, "A5"), (.5, .5, "C6"), (1, 2.5, "G5", "scoop")])
    score += _m(7, [(0, 1, "G5"), (1, .5, "A5"), (1.5, .5, "C6"), (2, 1.75, "D6", "uchi")])
    chorus = [
        [(0, 1.5, "D6", "uchi"), (1.5, .5, "C6"), (2, 1, "D6"), (3, 1, "F6")],
        [(0, 1.5, "E6"), (1.5, .5, "D6"), (2, 1, "C6"), (3, 1, "G5")],
        [(0, 1, "A5"), (1, 1, "C6"), (2, 1.5, "E6"), (3.5, .5, "D6")],
        [(0, 3, "D6", "scoop"), (3, .5, "A5"), (3.5, .5, "C6")],
        [(0, 1.5, "D6", "uchi"), (1.5, .5, "C6"), (2, 1, "D6"), (3, 1, "F6")],
        [(0, 1.5, "G6"), (1.5, .5, "F6"), (2, 1, "E6"), (3, 1, "C6")],
        [(0, 1.5, "E6"), (1.5, .5, "D6"), (2, 1, "C#6"), (3, 1, "A5")],
        [(0, 3, "D6", "scoop")],
    ]
    for i, b in enumerate(chorus):
        score += _m(8 + i, b)
    for ph in _phrases(score):
        st, aud = ins.shinobue_phrase(ph, rng, spb, breath=0.12, vib_depth=20)
        s.place_at_sample("flute", aud, st)
    targets = {"drums": -21.0, "hats": -31.0, "taiko": -22.0, "shime": -30.0, "kane": -29.5, "bass": -24.0,
               "shamisen": -25.5, "pad": -27.5, "flute": -19.5}
    sends = {"flute": 0.25, "taiko": 0.2, "kane": 0.3, "shamisen": 0.15, "pad": 0.15, "shime": 0.1, "drums": 0.05}
    sidechain = {"pad": 0.4, "bass": 0.25}
    ir = dsp.reverb_ir(2.8, np.random.default_rng(seed + 7), decay=2.2, damp_hz=6000, predelay=0.02)
    out = mixdown(s, targets, sends, sidechain, ir, delay_bus="flute", delay_beats=0.75, delay_fb=0.3,
                  delay_mix=0.2, bus_eq={"flute": [("peak", 3000, 1.2, 1.5)]})
    return s, out


# ==================================================================== リザルト
def result(seed: int = 100):
    """リザルト：祭りのあと。F メジャー、100 BPM、琴のアルペジオと笛。"""
    s = Song("result", 100, 16, seed=seed)
    rng = s.rng
    spb = s.spb
    prog = ["F", "C", "Dm", "Am", "Bb", "F", "Gm", "C"] * 2
    voic = {"F": ["F3", "C4", "F4", "A4"], "C": ["E3", "C4", "E4", "G4"], "Dm": ["D3", "A3", "D4", "F4"],
            "Am": ["E3", "A3", "C4", "E4"], "Bb": ["D3", "Bb3", "D4", "F4"], "Gm": ["D3", "Bb3", "D4", "G4"]}
    bassn = {"F": "F1", "C": "C2", "Dm": "D2", "Am": "A1", "Bb": "Bb1", "Gm": "G1"}
    for bar in range(16):
        b0 = bar * 4
        ch = prog[bar]
        for bt in (0, 2.5):
            s.place("drums", ins.kick(rng, 0.7, punch=0.4, dur=0.4, f_hi=120), b0 + bt)
            s.kicks.append(b0 + bt)
        for bt in (1, 3):
            s.place("drums", ins.snare(rng, 0.45, tone=0.5), b0 + bt)
        for k in range(16):
            s.place("hats", ins.shaker(rng, [0.8, .4, .6, .4][k % 4]), b0 + k / 4, pan=0.3, jitter_ms=4)
        s.place("taiko", ins.taiko(rng, 0.5, f0=78), b0, pan=-0.2)
        if bar % 2 == 1:
            s.place("kane", ins.kane(rng, 0.35, True, f0=1100, dur=1.2), b0 + 3, pan=-0.4)
        s.place("sub", ins.sub_bass(N(bassn[ch]) + 12, 4 * spb * 0.95, 0.9), b0)
        s.place("bass", ins.rock_bass(rng, N(bassn[ch]) + 12, 1.5 * spb, 0.5), b0 + 2.5)
        tones = [N(x) for x in voic[ch]]
        arp = [0, 1, 2, 3, 2, 1, 3, 2]
        for k in range(8):
            mm = tones[arp[k]] + 12
            s.place("koto", ins.koto(rng, mm, 0.85 if k % 2 == 0 else 0.6, 1.4), b0 + k / 2,
                    pan=-0.35 + 0.1 * arp[k], jitter_ms=4)
        pad = ins.saw_pad(rng, tones, 4 * spb * 0.98, 0.7, cutoff=1100, attack=0.5, release=0.8, voices=5, detune=10)
        s.place("pad", pad, b0)
    mel = [
        [(0, 1.5, "C6", "uchi"), (1.5, .5, "A5"), (2, 1.75, "G5")],
        [(0, 1, "G5"), (1, 1, "A5"), (2, 1.75, "C6", "scoop")],
        [(0, 1.5, "D6"), (1.5, .5, "C6"), (2, 1, "A5"), (3, 1, "G5")],
        [(0, 3, "A5", "scoop")],
        [(0, 1.5, "F5"), (1.5, .5, "G5"), (2, 1.75, "A5")],
        [(0, 1, "C6"), (1, 1, "A5"), (2, 1.75, "F5", "scoop")],
        [(0, 1.5, "G5"), (1.5, .5, "A5"), (2, 1, "Bb5"), (3, 1, "A5")],
        [(0, 3, "G5", "scoop")],
        [(0, 1.5, "F6", "uchi"), (1.5, .5, "D6"), (2, 1.75, "C6")],
        [(0, 1, "A5"), (1, 1, "C6"), (2, 1.75, "D6", "scoop")],
        [(0, 1.5, "F6"), (1.5, .5, "D6"), (2, 1, "C6"), (3, 1, "A5")],
        [(0, 3, "C6", "scoop")],
        [(0, 1.5, "D6"), (1.5, .5, "C6"), (2, 1.75, "A5")],
        [(0, 1, "G5"), (1, 1, "A5"), (2, 1.75, "C6")],
        [(0, 1.5, "Bb5"), (1.5, .5, "A5"), (2, 1, "G5"), (3, 1, "D5")],
        [(0, 2, "F5", "scoop"), (2, 1.5, "G5")],
    ]
    score = []
    for i, b in enumerate(mel):
        score += _m(i, b)
    for ph in _phrases(score):
        st, aud = ins.shinobue_phrase(ph, rng, spb, breath=0.16, vib_depth=16, bright=0.8)
        s.place_at_sample("flute", aud, st)
    targets = {"drums": -25.0, "hats": -32.0, "taiko": -27.0, "kane": -33.0, "sub": -24.0, "bass": -29.0,
               "koto": -22.5, "pad": -26.0, "flute": -19.5}
    sends = {"flute": 0.3, "koto": 0.25, "pad": 0.2, "kane": 0.35, "taiko": 0.2, "drums": 0.05}
    sidechain = {"pad": 0.2, "sub": 0.3}
    ir = dsp.reverb_ir(3.2, np.random.default_rng(seed + 7), decay=2.6, damp_hz=4500, predelay=0.03)
    out = mixdown(s, targets, sends, sidechain, ir, delay_bus="flute", delay_beats=0.75, delay_fb=0.35,
                  delay_mix=0.25, bus_eq={"flute": [("peak", 3000, 1.2, 1.0)]}, glue=True)
    return s, out
