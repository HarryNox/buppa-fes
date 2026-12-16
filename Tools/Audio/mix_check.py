#!/usr/bin/env python3
# tako:run python3 Tools/Audio/mix_check.py
"""ゲーム内で鳴る音の大きさを、素材の計測値とシーンの音量設定から機械的に求める。

  python3 Tools/Audio/mix_check.py            # 表を出す
  python3 Tools/Audio/mix_check.py --json out.json

1. Assets/_Project/Scenes/Game.unity を読み、音を鳴らすコンポーネント（SfxPlayer・WeaponAudio・
   FestivalAudio・MusicPlayer・MenuSounds・SkyFireworks・レーザーのループ）ごとに、使う素材と volume を集める。
2. 素材ごとに ffmpeg の ebur128 で計測する。効果音は「1 回鳴ったときの大きさ」として、
   後ろに 0.4 秒の無音を足してからモーメンタリ（400 ms 窓）の最大値を取る。BGM は統合ラウドネス。
   モノラルの効果音は、Unity が 2D の音源として左右に同じ大きさで出すので、両耳（デュアルモノ）で測る。
3. ゲーム内の大きさ = 素材の値 + 20·log10(volume)（BGM は × MusicPlayer.MasterVolume）。
   設定画面の全体・BGM・効果音の音量（既定はどれも 100%）はかけない。

volume の読み方：SfxGroup は Volume、FestivalAudio は種類ごとの *Volume、MenuSounds は volume、
SkyFireworks は popVolume、BGM は曲の Volume × MasterVolume。スクリプトの中で掛けている倍率
（結果画面のカウントアップ音の UiVolume × 0.6 など）は EXTRA に書く。
"""
from __future__ import annotations

import argparse
import glob
import json
import math
import os
import re
import subprocess
import sys

sys.dont_write_bytecode = True

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
PROJECT = os.path.join(ROOT, "Assets", "_Project")
SCENE = os.path.join(PROJECT, "Scenes", "Game.unity")
FFMPEG = os.environ.get("FFMPEG", "ffmpeg")

# Gains applied in code on top of the serialized volume (component, field) -> (factor, note).
EXTRA = {
    ("FestivalAudio", "Tick"): (0.6, "UiVolume × 0.6"),
}

# FestivalAudio fields -> the volume field that plays them.
FESTIVAL_VOLUME = {
    "ComboSteps": "ComboVolume",
    "Jingles": "JingleVolume",
    "GaugeFull": "EventVolume",
    "Bomb": "BombVolume",
    "FeverStart": "EventVolume",
    "HighScore": "EventVolume",
    "Deny": "UiVolume",
    "Tick": "UiVolume",
    "Confirm": "UiVolume",
}


def audio_guids() -> dict[str, str]:
    out = {}
    for meta in glob.glob(os.path.join(PROJECT, "Audio", "**", "*.meta"), recursive=True):
        m = re.search(r"guid: (\w+)", open(meta, encoding="utf-8").read())
        if m and not os.path.isdir(meta[:-5]):
            out[m.group(1)] = meta[:-5]
    return out


def scene_usages(guids: dict[str, str]) -> list[dict]:
    """(component, field, files, volume) for every sound the scene can play."""
    text = open(SCENE, encoding="utf-8").read()
    usages = []
    for block in text.split("\n--- "):
        if not any(g in block for g in guids):
            continue
        cls = re.search(r"m_EditorClassIdentifier: \S+::\S+\.(\w+)", block)
        lines = block.split("\n")
        if cls is None:
            # A plain AudioSource (the laser's held beam): LaserGun raises it to loopVolume while firing.
            loop_volume = re.search(r"^  loopVolume: ([\d.]+)", text, re.M)
            for line in lines:
                m = re.search(r"guid: (\w+)", line)
                if m and m.group(1) in guids:
                    usages.append(dict(component="LaserGun", field="loop", files=[guids[m.group(1)]],
                                       volume=float(loop_volume.group(1)) if loop_volume else 1.0, note="LaserGun.loopVolume"))
            continue
        comp = cls.group(1)
        fields: dict[str, dict] = {}
        top = None
        scalars: dict[str, float] = {}
        for line in lines:
            m = re.match(r"^  (\w+):(.*)$", line)
            if m:
                top = m.group(1)
                rest = m.group(2).strip()
                g = re.search(r"guid: (\w+)", rest)
                if g and g.group(1) in guids:
                    fields.setdefault(top, {"files": [], "volume": None})["files"].append(guids[g.group(1)])
                try:
                    scalars[top] = float(rest)
                except ValueError:
                    pass
                continue
            if top is None:
                continue
            g = re.search(r"guid: (\w+)", line)
            if g and g.group(1) in guids:
                fields.setdefault(top, {"files": [], "volume": None})["files"].append(guids[g.group(1)])
            v = re.match(r"^    Volume: ([\d.eE+-]+)", line)
            if v and top in fields:
                fields[top]["volume"] = float(v.group(1))

        master = scalars.get("MasterVolume", 1.0)
        for name, f in fields.items():
            vol = f["volume"]
            note = ""
            if comp == "FestivalAudio":
                vf = FESTIVAL_VOLUME.get(name)
                vol = scalars.get(vf, 1.0) if vf else 1.0
                note = vf or ""
            elif comp == "MenuSounds":
                vol = scalars.get("volume", 1.0)
            elif comp == "SkyFireworks":
                vol = scalars.get("popVolume", 1.0)
            elif comp == "MusicPlayer":
                vol = (vol if vol is not None else 1.0) * master
                note = f"Volume × MasterVolume {master:g}"
            if vol is None:
                vol = 1.0
            extra = EXTRA.get((comp, name))
            if extra:
                vol *= extra[0]
                note = extra[1]
            usages.append(dict(component=comp, field=name, files=f["files"], volume=vol, note=note))
    return usages


_cache: dict[str, dict] = {}


def measure(path: str) -> dict:
    """Momentary max (short sounds, padded with 0.4 s of silence) and integrated loudness, true peak."""
    if path in _cache:
        return _cache[path]
    # Unity plays a mono clip on a 2D source at full level in both speakers, so mono clips are
    # measured as dual mono (+3 LU against a mono reading) to compare them with the stereo music.
    mono = channels(path) == 1
    chain = ("pan=stereo|c0=c0|c1=c0," if mono else "") + "apad=pad_dur=0.4,ebur128=peak=true:framelog=verbose"
    cmd = [FFMPEG, "-hide_banner", "-nostats", "-v", "verbose", "-i", path, "-af", chain, "-f", "null", "-"]
    err = subprocess.run(cmd, capture_output=True, text=True).stderr
    moment = [float(x) for x in re.findall(r"\bM:\s*(-?[\d.]+|-inf)", err) if x != "-inf"]
    integ = re.findall(r"I:\s+(-?[\d.]+) LUFS", err)
    peak = re.findall(r"Peak:\s+(-?[\d.]+|-inf) dBFS", err)
    dur = re.search(r"Duration: (\d+):(\d+):([\d.]+)", err)
    r = {
        "m_max": max(moment) if moment else -70.0,
        "integrated": float(integ[-1]) if integ else -70.0,
        "true_peak": float(peak[-1]) if peak and peak[-1] != "-inf" else -70.0,
        "seconds": (int(dur.group(1)) * 3600 + int(dur.group(2)) * 60 + float(dur.group(3))) if dur else 0.0,
    }
    _cache[path] = r
    return r


def channels(path: str) -> int:
    out = subprocess.run([FFMPEG.replace("ffmpeg", "ffprobe"), "-v", "error", "-select_streams", "a:0", "-show_entries",
                          "stream=channels", "-of", "csv=p=0", path], capture_output=True, text=True).stdout.strip()
    return int(out) if out.isdigit() else 2


def db(x: float) -> float:
    return 20.0 * math.log10(max(x, 1e-6))


# ------------------------------------------------------------------ combat mix render

SR = 44100


def decode(path: str):
    import numpy as np
    raw = subprocess.run([FFMPEG, "-v", "error", "-i", path, "-f", "f32le", "-ac", "2", "-ar", str(SR), "-"],
                         capture_output=True).stdout
    return np.frombuffer(raw, dtype=np.float32).reshape(-1, 2).copy()


# Each scene: seconds, music cue, and per sound group a rate (plays per second) the way the game
# fires them. Group limits (MinInterval / MaxVoices) come from the scene, like SfxPlayer applies them.
SCENES = {
    "通常戦闘（マシンガン連射・撃破 3 体/秒・歩く）": dict(music="MusicPlayer.battle", seconds=20, events={
        "SfxPlayer.Shot": 12.0, "SfxPlayer.Shell": 12.0, "SfxPlayer.Hit": 9.0, "SfxPlayer.Explode": 3.0,
        "SfxPlayer.Debris": 3.0, "SfxPlayer.Footstep": 3.4, "FestivalAudio.ComboSteps": 0.6}),
    "フィーバー（連射 1.5 倍・撃破 6 体/秒）": dict(music="MusicPlayer.fever", seconds=20, events={
        "SfxPlayer.Shot": 18.0, "SfxPlayer.Shell": 18.0, "SfxPlayer.Hit": 12.0, "SfxPlayer.Explode": 6.0,
        "SfxPlayer.Debris": 6.0, "SfxPlayer.Footstep": 3.4, "FestivalAudio.ComboSteps": 1.2}),
    "ロケット（1.4 発/秒・1 発で 3 体）": dict(music="MusicPlayer.battle", seconds=20, events={
        "WeaponAudio.RocketLaunch": 1.4, "WeaponAudio.RocketBlast": 1.4, "SfxPlayer.Explode": 4.2,
        "SfxPlayer.Debris": 4.2, "FestivalAudio.ComboSteps": 0.8}),
    "レーザー（照射し続け・撃破 4 体/秒）": dict(music="MusicPlayer.battle", seconds=20, events={
        "LaserGun.loop": 1.0, "SfxPlayer.Hit": 10.0, "SfxPlayer.Explode": 4.0, "SfxPlayer.Debris": 4.0,
        "FestivalAudio.ComboSteps": 0.8}),
    "祭り爆弾（炸裂で 150 体を一掃）": dict(music="MusicPlayer.battle", seconds=6, events={
        "FestivalAudio.Bomb": 0.0, "SfxPlayer.Explode": (25.0, 1.35, 3.2), "SfxPlayer.Debris": (11.0, 1.35, 3.4),
        "FestivalAudio.Jingles": 0.0}, duck=(1.35, 3.2, 0.45)),
    "ボス戦（マシンガン・重いヒット）": dict(music="MusicPlayer.boss", seconds=20, events={
        "SfxPlayer.Shot": 12.0, "SfxPlayer.Shell": 12.0, "SfxPlayer.HitHeavy": 6.0, "SfxPlayer.Hit": 4.0,
        "SfxPlayer.Explode": 1.5, "SfxPlayer.Debris": 1.5}),
}


# Rate 0 in a scene = played once, at this second (the bomb's burst lands 1.35 s into its clip,
# the sweep is over about 1.8 s later and the big jingle rings).
# A rate given as (rate, from, to) plays only between those seconds (the bomb's sweep).
ONE_SHOT_AT = {"FestivalAudio.Bomb": (0.0, 0), "FestivalAudio.Jingles": (3.2, 2)}


def group_limits() -> dict[str, tuple[float, int]]:
    """MinInterval / MaxVoices per SfxGroup from the scene."""
    text = open(SCENE, encoding="utf-8").read()
    out = {}
    for block in text.split("\n--- "):
        cls = re.search(r"m_EditorClassIdentifier: \S+::\S+\.(\w+)", block)
        if not cls:
            continue
        for m in re.finditer(r"^  (\w+):\n(?:    .*\n)*?    MinInterval: ([\d.]+)\n    MaxVoices: (\d+)", block, re.M):
            out[f"{cls.group(1)}.{m.group(1)}"] = (float(m.group(2)), int(m.group(3)))
    return out


def render(usages: dict[str, dict], scene: dict, seed: int = 7):
    """Music and effects of one scene as separate stereo buffers (effects summed, no limiter)."""
    import numpy as np
    rng = np.random.default_rng(seed)
    n = int(scene["seconds"] * SR)
    music = np.zeros((n, 2), np.float32)
    fx = np.zeros((n, 2), np.float32)
    m = usages[scene["music"]]
    track = decode(m["files"][0])
    reps = int(np.ceil(n / len(track)))
    music[:] = np.tile(track, (reps, 1))[:n] * m["volume"]
    if "duck" in scene:  # FestivalDirector.bombDuck between the burst and the end of the sweep
        d0, d1, level = scene["duck"]
        music[int(d0 * SR):int(d1 * SR)] *= level
    limits = group_limits()
    for key, rate in scene["events"].items():
        if key not in usages:
            raise SystemExit(f"{key} is not in the scene (rebuild it first)")
        u = usages[key]
        clips = [decode(f) for f in u["files"]]
        min_gap, max_voices = limits.get(key, (0.0, 99))
        if key == "LaserGun.loop":
            loop = clips[0]
            reps = int(np.ceil(n / len(loop)))
            fx += np.tile(loop, (reps, 1))[:n] * u["volume"]
            continue
        if rate == 0.0:  # a single cue at its moment in the show
            at, clip_index = ONE_SHOT_AT.get(key, (0.0, 0))
            c = clips[min(clip_index, len(clips) - 1)]
            i = int(at * SR)
            j = min(n, i + len(c))
            fx[i:j] += c[: j - i] * u["volume"]
            continue
        steady = key.split(".")[1] in ("Shot", "Shell", "Footstep")  # gun cadence, stride; the rest is random
        start, stop = 0.0, scene["seconds"]
        if isinstance(rate, tuple):
            rate, start, stop = rate
        t = start
        voices: list = []  # (start sample, clip) still sounding
        last = -1
        played = -10.0
        while True:
            t += 1.0 / rate if steady else rng.exponential(1.0 / rate)
            t = max(t, played + min_gap)
            if t >= stop:
                break
            i = int(t * SR)
            voices = [v for v in voices if v[0] + len(v[1]) > i]
            if len(voices) >= max_voices:
                # SfxPlayer stops its own oldest voice and reuses it.
                v0, c0 = min(voices, key=lambda v: v[0] + len(v[1]))
                end = min(n, v0 + len(c0))
                if end > i:
                    fx[i:end] -= c0[i - v0: end - v0] * u["volume"]
                voices.remove((v0, c0))
            k = int(rng.integers(len(clips)))
            if len(clips) > 1 and k == last:
                k = (k + 1) % len(clips)
            last = k
            c = clips[k]
            j = min(n, i + len(c))
            fx[i:j] += c[: j - i] * u["volume"]
            voices.append((i, c))
            played = t
    return music, fx


def loudness(buf) -> dict:
    import numpy as np
    raw = np.ascontiguousarray(buf, dtype=np.float32).tobytes()
    err = subprocess.run([FFMPEG, "-hide_banner", "-nostats", "-f", "f32le", "-ar", str(SR), "-ac", "2", "-i", "-",
                          "-af", "ebur128=peak=true", "-f", "null", "-"], input=raw, capture_output=True).stderr.decode()
    integ = re.findall(r"I:\s+(-?[\d.]+) LUFS", err)
    peak = re.findall(r"Peak:\s+(-?[\d.]+|-inf) dBFS", err)
    return {"I": float(integ[-1]) if integ else -70.0, "TP": float(peak[-1]) if peak and peak[-1] != "-inf" else -70.0}


def render_report(usages_list: list[dict]) -> list[dict]:
    usages = {f"{u['component']}.{u['field']}": u for u in usages_list}
    rows = []
    for name, scene in SCENES.items():
        music, fx = render(usages, scene)
        lm, lf, lt = loudness(music), loudness(fx), loudness(music + fx)
        rows.append(dict(scene=name, music=lm["I"], fx=lf["I"], mix=lt["I"], mix_tp=lt["TP"], gap=round(lf["I"] - lm["I"], 1)))
    print()
    print(f"{'場面':40} {'BGM':>6} {'効果音':>6} {'差':>5} {'全体':>6} {'全体TP':>7}")
    for r in rows:
        print(f"{r['scene']:40} {r['music']:6.1f} {r['fx']:6.1f} {r['gap']:5.1f} {r['mix']:6.1f} {r['mix_tp']:7.1f}")
    return rows


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--json")
    ap.add_argument("--render", action="store_true", help="戦闘の場面を組み立てて BGM と効果音の比を測る")
    args = ap.parse_args()

    guids = audio_guids()
    usages_list = scene_usages(guids)
    rows = []
    for u in usages_list:
        ms = [measure(f) for f in u["files"]]
        is_music = u["component"] == "MusicPlayer" or os.path.basename(u["files"][0]).startswith("bgm_")
        src = [m["integrated"] if is_music else m["m_max"] for m in ms]
        level = sum(src) / len(src)
        rows.append(dict(
            component=u["component"], field=u["field"], volume=round(u["volume"], 3), note=u["note"],
            files=[os.path.relpath(f, PROJECT) for f in u["files"]],
            source_lufs=round(level, 1),
            game_lufs=round(level + db(u["volume"]), 1),
            true_peak=round(max(m["true_peak"] for m in ms), 1),
            kind="bgm" if is_music else "sfx",
            placeholder=any(os.path.dirname(os.path.relpath(f, PROJECT)) == "Audio" for f in u["files"]),
        ))

    rows.sort(key=lambda r: (r["kind"] != "bgm", -r["game_lufs"]))
    print(f"{'component.field':34} {'vol':>5} {'素材':>7} {'ゲーム内':>8} {'TP':>6}  files")
    for r in rows:
        tag = " [M0 仮音]" if r["placeholder"] else ""
        files = ", ".join(os.path.basename(f) for f in r["files"][:3]) + (" …" if len(r["files"]) > 3 else "")
        print(f"{r['component'] + '.' + r['field']:34} {r['volume']:5.2f} {r['source_lufs']:7.1f} {r['game_lufs']:8.1f} {r['true_peak']:6.1f}  {files}{tag}")
    scenes = render_report(usages_list) if args.render else []
    if args.json:
        with open(args.json, "w", encoding="utf-8") as f:
            json.dump({"sounds": rows, "scenes": scenes}, f, ensure_ascii=False, indent=1)
    return 0


if __name__ == "__main__":
    sys.exit(main())
